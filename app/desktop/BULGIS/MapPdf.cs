using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace PsipGis
{
    internal static class MapPdf
    {
        public static void Export(string file, MapCanvas map)
        {
            byte[] image;
            const int width = 2339, height = 1654;
            using (var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            using (var view = new Bitmap(map.Width, map.Height, PixelFormat.Format24bppRgb))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var title = new Font("Times New Roman", 43, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var text = new Font("Times New Roman", 28, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var output = new MemoryStream())
            {
                map.DrawToBitmap(view, map.ClientRectangle);
                graphics.Clear(Color.White);
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawString("Mapa przejezdności powiatu biłgorajskiego", title, Brushes.Black, 88, 58);
                string subtitle = map.CurrentMap != null ? Program.DisplayName + "   |   PostGIS   |   Siatka H" + map.CurrentMap.Level +
                    "   |   Skala widoku ok. 1:" + map.DisplayScale.ToString("N0", Theme.Polish) :
                    Program.DisplayName + "   |   Warstwy w bieżącym widoku";
                graphics.DrawString(subtitle, text, Brushes.DarkSlateGray, 90, 117);
                float factor = Math.Min((width - 176f) / view.Width, (height - 305f) / view.Height);
                var area = new RectangleF(88, 177, view.Width * factor, view.Height * factor);
                area.X = (width - area.Width) / 2;
                graphics.DrawImage(view, area);
                graphics.DrawRectangle(Pens.Silver, area.X, area.Y, area.Width, area.Height);
                graphics.DrawString("Rys. 1. Bieżący widok mapy wraz z legendą i podziałką liniową.",
                    text, Brushes.Black, area.X, area.Bottom + 19);
                bitmap.Save(output, ImageFormat.Jpeg);
                image = output.ToArray();
            }
            AtomicFile.Write(file, temporary => WritePdf(temporary, image, width, height));
        }

        private static void WritePdf(string path, byte[] image, int width, int height)
        {
            const string instructions = "q\n842 0 0 595 0 0 cm\n/Im0 Do\nQ\n";
            using (var stream = new FileStream(path, FileMode.CreateNew))
            {
                var offsets = new List<long> { 0 };
                Action<string> write = value =>
                {
                    byte[] data = Encoding.ASCII.GetBytes(value);
                    stream.Write(data, 0, data.Length);
                };
                Action<string> add = value =>
                {
                    int number = offsets.Count;
                    offsets.Add(stream.Position);
                    write(number + " 0 obj\n" + value);
                };
                write("%PDF-1.4\n");
                stream.Write(new byte[] { 37, 226, 227, 207, 211, 10 }, 0, 6);
                add("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                add("<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
                add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Resources " +
                    "<< /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
                add("<< /Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode " +
                    "/Width " + width + " /Height " + height + " /Length " + image.Length + " >>\nstream\n");
                stream.Write(image, 0, image.Length);
                write("\nendstream\nendobj\n");
                add("<< /Length " + instructions.Length + " >>\nstream\n" + instructions + "endstream\nendobj\n");
                long xref = stream.Position;
                write("xref\n0 " + offsets.Count + "\n0000000000 65535 f \n");
                for (int index = 1; index < offsets.Count; index++)
                    write(offsets[index].ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + " 00000 n \n");
                write("trailer\n<< /Size " + offsets.Count + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            }
        }
    }
}
