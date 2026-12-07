using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PsipGis
{
    internal sealed class LayerItem
    {
        public PointLayer Points;
        public ShapeLayer Shape;
        private bool visible = true;
        public bool IsIop { get { return Points == null && Shape == null; } }
        public string Name { get { return IsIop ? "Mapa IOP" : Points != null ? Points.name : Shape.Name; } }
        public Color Color { get { return Points != null ? Points.DrawingColor : Shape.Color; } }
        public bool Visible
        {
            get { return Points != null ? Points.visible != false : visible; }
            set { if (Points != null) Points.visible = value; else visible = value; }
        }
        public override string ToString()
        {
            return Name + (IsIop ? "" : " (" + (Points != null ? Points.points.Count : Shape.Features.Count) + ")");
        }
    }

    internal sealed class ShapeLayer : IDisposable
    {
        public string Name;
        public Color Color = Color.FromArgb(45, 113, 160);
        public int Kind;
        public RectangleF Bounds;
        public string[] Fields = new string[0];
        public readonly List<ShapeFeature> Features = new List<ShapeFeature>();

        public void Dispose()
        {
            foreach (var feature in Features) if (feature.Path != null) feature.Path.Dispose();
        }
    }

    internal sealed class ShapeFeature
    {
        public int Id;
        public string[] Values;
        public PointF[] Markers;
        public GraphicsPath Path;
        public RectangleF Bounds;
    }

    internal static class ShapeImport
    {
        private const int MaxVertices = 500000;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private sealed class ShapeRecord
        {
            public int Id;
            public int Offset;
            public int Count;
            public int[] Parts;
        }

        public static int GuessEpsg(string path)
        {
            string prj = Path.ChangeExtension(path, ".prj");
            if (!File.Exists(prj)) return 0;
            string wkt = File.ReadAllText(prj);
            var authority = Regex.Match(wkt, @"(?:AUTHORITY|ID)\s*\[\s*""EPSG""\s*,\s*""?(\d+)""?\s*\]\s*\]\s*$", RegexOptions.IgnoreCase);
            if (authority.Success) return Int32.Parse(authority.Groups[1].Value, Invariant);
            string key = Regex.Replace(wkt.ToUpperInvariant(), "[^A-Z0-9]", "");
            if (key.Contains("PUWG1992") || key.Contains("POLANDCS92") || key.Contains("POLAND1992") || key.Contains("POLANDCS1992")) return 2180;
            if (key.Contains("WEBMERCATOR") || key.Contains("PSEUDOMERCATOR")) return 3857;
            if (wkt.TrimStart().StartsWith("GEOG", StringComparison.OrdinalIgnoreCase) &&
                (key.Contains("WGS1984") || key.Contains("WGS84"))) return 4326;
            return 0;
        }

        private static int BigEndian(BinaryReader reader)
        {
            return System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt32());
        }

        private static int Kind(int type)
        {
            switch (type)
            {
                case 1: case 11: case 21: return 1;
                case 3: case 13: case 23: return 3;
                case 5: case 15: case 25: return 5;
                case 8: case 18: case 28: return 8;
                default: throw new InvalidDataException("SHP musi zawierać punkty, wielopunkty, linie albo poligony.");
            }
        }

        public static ShapeLayer Load(string path, int epsg)
        {
            if (epsg < 1 || epsg > 999999) throw new ArgumentOutOfRangeException("epsg");
            var coordinates = new List<double[]>();
            var records = new List<ShapeRecord>();
            var layer = new ShapeLayer { Name = System.IO.Path.GetFileNameWithoutExtension(path) };
            using (var input = new BinaryReader(File.OpenRead(path)))
            {
                var stream = input.BaseStream;
                if (stream.Length < 100 || BigEndian(input) != 9994) throw new InvalidDataException("Niepoprawny nagłówek SHP.");
                stream.Position = 24;
                long fileLength = BigEndian(input) * 2L;
                if (fileLength < 100 || fileLength > stream.Length || input.ReadInt32() != 1000)
                    throw new InvalidDataException("Niepoprawna długość lub wersja SHP.");
                layer.Kind = Kind(input.ReadInt32());
                stream.Position = 100;
                int row = 0;
                while (stream.Position < fileLength)
                {
                    if (fileLength - stream.Position < 12) throw new InvalidDataException("Niekompletny rekord SHP.");
                    BigEndian(input);
                    long bytes = BigEndian(input) * 2L;
                    long end = stream.Position + bytes;
                    int type = input.ReadInt32();
                    row++;
                    if (bytes < 4 || end > fileLength) throw new InvalidDataException("Niekompletna geometria SHP.");
                    if (type != 0)
                    {
                        if (Kind(type) != layer.Kind) throw new InvalidDataException("Niespójne typy geometrii w SHP.");
                        var record = new ShapeRecord { Id = row, Offset = coordinates.Count, Count = 1 };
                        if (layer.Kind != 1)
                        {
                            stream.Position += 32;
                            int parts = layer.Kind == 8 ? 0 : input.ReadInt32();
                            record.Count = input.ReadInt32();
                            if (parts < 0 || parts > record.Count || record.Count < 1 || record.Count > MaxVertices ||
                                stream.Position + parts * 4L + record.Count * 16L > end)
                                throw new InvalidDataException("Niepoprawna liczba punktów lub części w SHP.");
                            if (layer.Kind != 8)
                            {
                                if (parts == 0) throw new InvalidDataException("Geometria SHP nie zawiera części.");
                                record.Parts = new int[parts + 1];
                                for (int index = 0; index < parts; index++)
                                {
                                    int part = input.ReadInt32();
                                    if (part >= record.Count || (index == 0 ? part != 0 : part <= record.Parts[index - 1]))
                                        throw new InvalidDataException("Niepoprawna część geometrii w SHP.");
                                    record.Parts[index] = part;
                                }
                                record.Parts[parts] = record.Count;
                            }
                        }
                        if (stream.Position + 16L * record.Count > end || coordinates.Count + record.Count > MaxVertices)
                            throw new InvalidDataException("Import obsługuje do 500 000 wierzchołków w jednym pliku SHP.");
                        for (int index = 0; index < record.Count; index++)
                        {
                            double x = input.ReadDouble(), y = input.ReadDouble();
                            if (Double.IsNaN(x) || Double.IsInfinity(x) || Double.IsNaN(y) || Double.IsInfinity(y))
                                throw new InvalidDataException("SHP zawiera niepoprawne współrzędne.");
                            coordinates.Add(new[] { x, y });
                        }
                        records.Add(record);
                    }
                    stream.Position = end;
                }
            }
            if (records.Count == 0) throw new InvalidDataException("Plik SHP nie zawiera geometrii.");
            PointF[] projected = Transform(coordinates, epsg);
            var attributes = ReadDbf(path, layer);
            try
            {
                foreach (var record in records)
                {
                    string[] values;
                    if (!attributes.TryGetValue(record.Id, out values)) values = new string[layer.Fields.Length];
                    if (values == null) continue;
                    var feature = new ShapeFeature { Id = record.Id, Values = values };
                    layer.Features.Add(feature);
                    if (record.Parts == null)
                    {
                        feature.Markers = new PointF[record.Count];
                        Array.Copy(projected, record.Offset, feature.Markers, 0, record.Count);
                        feature.Bounds = Projection.Bounds(feature.Markers);
                    }
                    else
                    {
                        feature.Path = new GraphicsPath(FillMode.Alternate);
                        for (int part = 0; part < record.Parts.Length - 1; part++)
                        {
                            int count = record.Parts[part + 1] - record.Parts[part];
                            if (count < (layer.Kind == 5 ? 4 : 2)) throw new InvalidDataException("Niekompletna geometria SHP.");
                            var points = new PointF[count];
                            Array.Copy(projected, record.Offset + record.Parts[part], points, 0, count);
                            feature.Path.StartFigure();
                            if (layer.Kind == 5) feature.Path.AddPolygon(points);
                            else feature.Path.AddLines(points);
                        }
                        feature.Bounds = feature.Path.GetBounds();
                    }
                    layer.Bounds = layer.Features.Count == 1 ? feature.Bounds : RectangleF.Union(layer.Bounds, feature.Bounds);
                }
                if (layer.Features.Count == 0) throw new InvalidDataException("Brak aktywnych rekordów SHP.");
                return layer;
            }
            catch
            {
                layer.Dispose();
                throw;
            }
        }

        private static PointF[] Transform(List<double[]> source, int epsg)
        {
            var points = new PointF[source.Count];
            if (epsg == 4326)
            {
                for (int index = 0; index < source.Count; index++)
                    points[index] = Geographic(source[index][0], source[index][1]);
                return points;
            }
            const int batchSize = 8000;
            for (int offset = 0; offset < source.Count; offset += batchSize)
            {
                var sql = new StringBuilder("SELECT json_agg(json_build_array(ST_X(g), ST_Y(g)) ORDER BY id) FROM (SELECT id, " +
                    "ST_Transform(ST_SetSRID(ST_MakePoint(x,y)," + epsg.ToString(Invariant) + "), 4326) g FROM (VALUES ");
                int size = Math.Min(batchSize, source.Count - offset);
                for (int index = 0; index < size; index++)
                {
                    if (index != 0) sql.Append(',');
                    var pair = source[offset + index];
                    sql.AppendFormat(Invariant, "({0},{1:R},{2:R})", index, pair[0], pair[1]);
                }
                sql.Append(") coords(id,x,y)) converted;");
                var rows = (object[])DockerMaps.Deserialize(DockerMaps.Query(sql.ToString()));
                for (int index = 0; index < rows.Length; index++)
                {
                    var pair = (object[])rows[index];
                    points[offset + index] = Geographic(Convert.ToDouble(pair[0], Invariant), Convert.ToDouble(pair[1], Invariant));
                }
            }
            return points;
        }

        private static PointF Geographic(double x, double y)
        {
            if (Double.IsNaN(x) || Double.IsNaN(y) || Math.Abs(x) > 180 || Math.Abs(y) > 85.051128)
                throw new InvalidDataException("Współrzędne poza zasięgiem mapy. Sprawdź kod EPSG.");
            return Projection.Project(y, x);
        }

        private static Dictionary<int, string[]> ReadDbf(string path, ShapeLayer layer)
        {
            var result = new Dictionary<int, string[]>();
            string dbf = Path.ChangeExtension(path, ".dbf");
            if (!File.Exists(dbf)) return result;
            string cpg = Path.ChangeExtension(path, ".cpg");
            var encoding = Encoding.GetEncoding(1250);
            if (File.Exists(cpg))
            {
                string name = File.ReadAllText(cpg).Trim();
                int code;
                encoding = Int32.TryParse(name, out code) ? Encoding.GetEncoding(code) : Encoding.GetEncoding(name);
            }
            var names = new List<string>();
            var widths = new List<int>();
            using (var input = new BinaryReader(File.OpenRead(dbf)))
            {
                var stream = input.BaseStream;
                stream.Position = 4;
                int rows = input.ReadInt32();
                int header = input.ReadUInt16(), rowSize = input.ReadUInt16();
                if (rows < 0 || rows > MaxVertices || header < 33 || rowSize < 1 ||
                    header + (long)rows * rowSize > stream.Length) throw new InvalidDataException("Niepoprawny plik DBF.");
                stream.Position = 32;
                int used = 1;
                while (stream.Position < header && input.ReadByte() != 13)
                {
                    stream.Position--;
                    if (stream.Position + 32 > header) throw new InvalidDataException("Niepoprawne pola w DBF.");
                    var field = input.ReadBytes(32);
                    int end = Array.IndexOf(field, (byte)0, 0, 11);
                    names.Add(encoding.GetString(field, 0, end < 0 ? 11 : end).Trim());
                    widths.Add(field[16]);
                    used += field[16];
                }
                if (used > rowSize) throw new InvalidDataException("Niepoprawna długość pól DBF.");
                layer.Fields = names.ToArray();
                stream.Position = header;
                for (int index = 1; index <= rows; index++)
                {
                    var entry = input.ReadBytes(rowSize);
                    string[] values = null;
                    if (entry[0] != '*')
                    {
                        values = new string[names.Count];
                        int start = 1;
                        for (int field = 0; field < widths.Count; field++)
                        {
                            values[field] = encoding.GetString(entry, start, widths[field]).Trim(' ', '\0');
                            start += widths[field];
                        }
                    }
                    result.Add(index, values);
                }
            }
            return result;
        }
    }
}
