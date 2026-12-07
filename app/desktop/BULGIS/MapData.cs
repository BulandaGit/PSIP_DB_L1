using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PsipGis
{
    internal static class Projection
    {
        public const double Radius = 6378137;
        private const double Radians = Math.PI / 180;
        private const double OriginLongitude = 22.75;
        private static readonly double OriginY = MercatorY(50.57);

        private static double MercatorY(double latitude)
        {
            latitude = Math.Max(-85.051128, Math.Min(85.051128, latitude));
            return Radius * Math.Log(Math.Tan(Math.PI / 4 + latitude * Radians / 2));
        }

        public static PointF Project(double latitude, double longitude)
        {
            return new PointF((float)((longitude - OriginLongitude) * Radians * Radius),
                              (float)(OriginY - MercatorY(latitude)));
        }

        public static PointF Project(MapPoint point)
        {
            return Project(point.lat, point.lng);
        }

        public static RectangleF Bounds(IList<PointF> points)
        {
            float left = points[0].X, right = left, top = points[0].Y, bottom = top;
            foreach (var point in points)
            {
                left = Math.Min(left, point.X); right = Math.Max(right, point.X);
                top = Math.Min(top, point.Y); bottom = Math.Max(bottom, point.Y);
            }
            return RectangleF.FromLTRB(left, top, right, bottom);
        }

        public static MapPoint Unproject(PointF position)
        {
            return new MapPoint
            {
                lat = (2 * Math.Atan(Math.Exp((OriginY - position.Y) / Radius)) - Math.PI / 2) / Radians,
                lng = position.X / (Radians * Radius) + OriginLongitude
            };
        }

        public static double DistanceMeters(MapPoint first, MapPoint second)
        {
            const double meanEarthRadius = 6371008.8;
            double fromLatitude = first.lat * Radians;
            double toLatitude = second.lat * Radians;
            double sinLatitude = Math.Sin((toLatitude - fromLatitude) / 2);
            double sinLongitude = Math.Sin((second.lng - first.lng) * Radians / 2);
            double haversine = sinLatitude * sinLatitude +
                Math.Cos(fromLatitude) * Math.Cos(toLatitude) * sinLongitude * sinLongitude;
            return 2 * meanEarthRadius * Math.Asin(Math.Sqrt(Math.Max(0, Math.Min(1, haversine))));
        }
    }

    public sealed class MapPoint
    {
        public string name { get; set; }
        public double lat { get; set; }
        public double lng { get; set; }
    }

    public sealed class PointLayer
    {
        public string name { get; set; }
        public string color { get; set; }
        public List<MapPoint> points { get; set; }
        public bool? visible { get; set; }

        [ScriptIgnore]
        public Color DrawingColor
        {
            get { return ColorTranslator.FromHtml(color ?? "#245b46"); }
        }
    }

    public sealed class PointDocument
    {
        public List<PointLayer> layers { get; set; }
    }

    internal sealed class PointStore
    {
        private readonly string path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public PointStore(string path)
        {
            this.path = path;
        }

        public List<PointLayer> Read()
        {
            if (!File.Exists(path)) return new List<PointLayer>();
            var document = json.Deserialize<PointDocument>(File.ReadAllText(path, Encoding.UTF8));
            if (document == null || document.layers == null) throw new InvalidDataException("Brak listy warstw punktowych.");
            foreach (var layer in document.layers)
            {
                if (layer == null || String.IsNullOrWhiteSpace(layer.name) || layer.points == null)
                    throw new InvalidDataException("Zapisana warstwa punktowa jest niekompletna.");
                if (layer.DrawingColor.IsEmpty) throw new InvalidDataException("Zapisana warstwa ma nieprawidłowy kolor.");
                foreach (var point in layer.points)
                    if (point == null || Double.IsNaN(point.lat) || Double.IsNaN(point.lng) ||
                        Math.Abs(point.lat) > 85.051128 || Math.Abs(point.lng) > 180)
                        throw new InvalidDataException("Zapisana warstwa ma nieprawidłowe współrzędne.");
            }
            return document.layers;
        }

        public void Write(List<PointLayer> layers)
        {
            AtomicFile.Write(path, temporary =>
                File.WriteAllText(temporary, json.Serialize(new PointDocument { layers = layers }), new UTF8Encoding(false)));
        }
    }

    internal static class AtomicFile
    {
        public static void Write(string path, Action<string> write)
        {
            string temporary = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            try
            {
                write(temporary);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }

    internal sealed class Cell : IDisposable
    {
        public readonly string Id;
        public readonly double BaseIop;
        public double Iop;
        public readonly GraphicsPath Path;
        public readonly RectangleF Bounds;
        public int PaletteIndex;

        public Cell(string id, double iop, GraphicsPath path)
        {
            Id = id;
            BaseIop = Iop = iop;
            Path = path;
            Bounds = path.GetBounds();
        }

        public void Dispose() { Path.Dispose(); }
    }

    internal sealed class IopMap : IDisposable
    {
        public int Level;
        public double Min;
        public double Max;
        public RectangleF Bounds;
        public readonly List<Cell> Cells = new List<Cell>();
        public WeightData Weights;

        public void ComputeIop()
        {
            if (Weights == null) return;
            int divisor = Array.FindAll(Weights.Current, weight => weight != 0).Length;
            bool original = true;
            for (int i = 0; i < Weights.Current.Length; i++)
                if (Weights.Current[i] != Weights.Default[i]) original = false;
            Min = Double.PositiveInfinity;
            Max = Double.NegativeInfinity;
            foreach (var cell in Cells)
            {
                double sum = 0;
                if (!original)
                {
                    var values = Weights.Values[cell.Id];
                    for (int i = 0; i < values.Length; i++) sum += values[i] * Weights.Current[i];
                }
                cell.Iop = original ? cell.BaseIop : divisor == 0 ? 0 : sum / divisor;
                Min = Math.Min(Min, cell.Iop);
                Max = Math.Max(Max, cell.Iop);
            }
        }

        public void Dispose()
        {
            foreach (var cell in Cells) cell.Dispose();
        }
    }

    internal sealed class WeightData
    {
        public string[] Names;
        public double[] Default;
        public double[] Current;
        public readonly Dictionary<string, double[]> Values = new Dictionary<string, double[]>();
    }

    internal sealed class AttributeMatch
    {
        public string Id;
        public string Value;
        public object Feature;

        public static bool Matches(string value, string query)
        {
            return value != null && value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }
    }

    internal static class DockerMaps
    {
        public const string Container = "remote-db-env-test-postgis-1";

        public static IopMap Load(int level)
        {
            string sql = @"SELECT json_build_object(
    'min', min(iop),
    'max', max(iop),
    'cells', COALESCE(json_agg(json_build_array(
        h3_id::text, iop, ST_AsGeoJSON(ST_Transform(geom_clipped, 4326), 8, 0)::json
    )), '[]'::json)
)
FROM " + Table(level) + @"
WHERE geom_clipped IS NOT NULL AND NOT ST_IsEmpty(geom_clipped) AND iop IS NOT NULL;";
            return Parse(level, Query(sql));
        }

        private static string Table(int level)
        {
            if (level != 7 && level != 8 && level != 9) throw new ArgumentOutOfRangeException("level");
            return "grid.h3_r" + level.ToString(CultureInfo.InvariantCulture) + "_iop";
        }

        private static string Identifier(string name)
        {
            if (!Regex.IsMatch(name, @"\A[a-z_][a-z0-9_]*\z")) throw new ArgumentException("Nieprawidłowa nazwa pola.");
            return "\"" + name + "\"";
        }

        public static string[] Fields(int level)
        {
            string table = Table(level).Substring("grid.".Length);
            return Query("SELECT column_name FROM information_schema.columns WHERE table_schema='grid' AND table_name='" +
                table + "' AND data_type <> 'USER-DEFINED' ORDER BY ordinal_position;")
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public static List<AttributeMatch> Search(int level, string field, string query)
        {
            string name = Identifier(field);
            string literal = BitConverter.ToString(Encoding.UTF8.GetBytes(query)).Replace("-", "");
            string sql = "SELECT coalesce(json_agg(json_build_array(id,value)), '[]'::json) FROM (" +
                "SELECT h3_id::text AS id, " + name + "::text AS value FROM " + Table(level) +
                " WHERE geom_clipped IS NOT NULL AND NOT ST_IsEmpty(geom_clipped) AND iop IS NOT NULL AND " +
                " strpos(lower(" + name + "::text), lower(convert_from(decode('" + literal + "','hex'),'UTF8'))) > 0" +
                " ORDER BY h3_id LIMIT 501) matches;";
            var results = new List<AttributeMatch>();
            foreach (object[] pair in (object[])Deserialize(Query(sql)))
                results.Add(new AttributeMatch { Id = (string)pair[0], Value = (string)pair[1] });
            return results;
        }

        public static WeightData LoadWeights(int level)
        {
            var fields = Fields(level);
            string[] normalized = Array.FindAll(fields, name => name.EndsWith("_norm", StringComparison.Ordinal));
            if (normalized.Length == 0) throw new InvalidDataException("Brak kryteriów normalizacji.");
            var values = Array.ConvertAll(normalized, name => Identifier(name));
            var weights = Array.ConvertAll(normalized, name => Identifier(name.Substring(0, name.Length - 5) + "_weight"));
            string table = Table(level);
            var data = new WeightData
            {
                Names = normalized,
                Default = Array.ConvertAll((object[])Deserialize(Query("SELECT to_json(ARRAY[" +
                    String.Join(",", weights) + "]) FROM " + table + " LIMIT 1;")), Number)
            };
            data.Current = (double[])data.Default.Clone();
            string sql = "SELECT json_build_array(h3_id::text, ARRAY[" + String.Join(",", values) +
                "]) FROM " + table + " WHERE geom_clipped IS NOT NULL AND NOT ST_IsEmpty(geom_clipped) AND iop IS NOT NULL;";
            var parser = new JavaScriptSerializer();
            using (var lines = new StringReader(Query(sql)))
            {
                string line;
                while ((line = lines.ReadLine()) != null)
                {
                    var row = (object[])parser.DeserializeObject(line);
                    data.Values.Add((string)row[0], Array.ConvertAll((object[])row[1], Number));
                }
            }
            return data;
        }

        internal static object Deserialize(string source)
        {
            return new JavaScriptSerializer { MaxJsonLength = 50000000 }.DeserializeObject(source);
        }

        internal static string Query(string sql)
        {
            string docker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                         @"Docker\Docker\resources\bin\docker.exe");
            if (!File.Exists(docker)) docker = "docker.exe";
            string shell = @"PGPASSWORD=""$POSTGRES_PASSWORD"" PGOPTIONS=""-c default_transaction_read_only=on -c statement_timeout=30000"" \
exec psql -X -q -w -v ON_ERROR_STOP=1 -U ""$POSTGRES_USER"" -d ""$POSTGRES_DB"" -At <<'PSIP_SQL_END'
" + sql.Replace("\r\n", "\n") + "\nPSIP_SQL_END\n";
            var start = new ProcessStartInfo(docker, "exec -i " + Container + " sh -s")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(start))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                process.StandardInput.Write(shell);
                process.StandardInput.Close();
                if (!process.WaitForExit(36000))
                {
                    process.Kill();
                    throw new TimeoutException("PostGIS nie odpowiedział w wyznaczonym czasie.");
                }
                if (process.ExitCode != 0) throw new InvalidOperationException(errors.GetAwaiter().GetResult().Trim());
                return output.GetAwaiter().GetResult();
            }
        }

        private static IopMap Parse(int level, string source)
        {
            var data = (Dictionary<string, object>)Deserialize(source);
            var rows = (object[])data["cells"];
            if (rows.Length == 0) throw new InvalidDataException("Widok IOP w PostGIS nie zawiera danych.");
            var map = new IopMap { Level = level, Min = Number(data["min"]), Max = Number(data["max"]) };
            try
            {
                foreach (object[] row in rows)
                {
                    var geometry = (Dictionary<string, object>)row[2];
                    var coordinates = (object[])geometry["coordinates"];
                    var path = new GraphicsPath(FillMode.Alternate);
                    try
                    {
                        switch ((string)geometry["type"])
                        {
                            case "Polygon":
                                AddPolygon(path, coordinates);
                                break;
                            case "MultiPolygon":
                                foreach (object[] polygon in coordinates) AddPolygon(path, polygon);
                                break;
                            default:
                                throw new InvalidDataException("Widok IOP zawiera geometrię innego typu niż poligon.");
                        }
                        var cell = new Cell((string)row[0], Number(row[1]), path);
                        map.Bounds = map.Cells.Count == 0 ? cell.Bounds : RectangleF.Union(map.Bounds, cell.Bounds);
                        map.Cells.Add(cell);
                    }
                    catch
                    {
                        path.Dispose();
                        throw;
                    }
                }
                return map;
            }
            catch
            {
                map.Dispose();
                throw;
            }
        }

        private static void AddPolygon(GraphicsPath path, object[] rings)
        {
            foreach (object[] ring in rings)
            {
                var points = new PointF[ring.Length];
                for (int index = 0; index < ring.Length; index++)
                {
                    var pair = (object[])ring[index];
                    points[index] = Projection.Project(Number(pair[1]), Number(pair[0]));
                }
                if (points.Length >= 3) path.AddPolygon(points);
            }
        }

        private static double Number(object value) { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
    }
}
