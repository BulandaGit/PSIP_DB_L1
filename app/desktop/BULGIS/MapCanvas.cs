using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PsipGis
{
    internal sealed class MapCanvas : Control
    {
        private readonly SolidBrush[] palette = new SolidBrush[511];
        private IopMap map;
        private double scale = .007;
        private PointF center;
        private Point mouseStart;
        private PointF dragCenter;
        private bool dragging;
        private bool moved;
        private bool detailed = true;
        private bool placing;
        private object selectedFeature;
        private LayerItem selectedLayer;
        private double[] customRange;
        private bool darkMode;
        private MapPoint measurementStart;
        private MapPoint measurementEnd;
        private List<LayerItem> layers = new List<LayerItem>();

        public event Action<MapPoint> CursorCoordinatesChanged;
        public event Action<MapPoint> PositionPicked;
        public event Action SelectionChanged;
        public event Action ViewChanged;

        public MapCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = "Interaktywna mapa IOP";
            BackColor = Color.FromArgb(239, 242, 234);
            for (int i = 0; i < 256; i++)
            {
                palette[i] = new SolidBrush(Color.FromArgb(255, 255 - i, 255 - i));
                if (i != 0)
                    palette[255 + i] = new SolidBrush(Color.FromArgb(255 - i,
                        (int)Math.Round(255 - 95 * i / 255.0), 255 - i));
            }
        }

        public IopMap CurrentMap { get { return map; } }
        public Cell SelectedCell { get { return selectedFeature as Cell; } }
        public MapPoint SelectedPoint { get { return selectedFeature as MapPoint; } }
        public ShapeFeature SelectedShape { get { return selectedFeature as ShapeFeature; } }
        public bool CanExport { get { return layers.Exists(layer => layer.Visible && (!layer.IsIop || map != null)); } }
        public MapPoint MeasurementStart { get { return measurementStart; } }
        public bool HasMeasurement { get { return measurementEnd != null; } }
        private Color MapText { get { return darkMode ? Theme.Translate(Theme.Ink, true) : Color.DarkSlateGray; } }
        public bool Placing
        {
            get { return placing; }
            set { placing = value; Cursor = placing ? Cursors.Cross : Cursors.Default; }
        }
        private double Low { get { return customRange != null ? customRange[0] : detailed ? Math.Min(0, map.Min) : -1; } }
        private double Middle { get { return customRange != null ? customRange[1] : 0; } }
        private double High { get { return customRange != null ? customRange[2] : detailed ? Math.Max(0, map.Max) : 1; } }
        private double MetersPerPixel
        {
            get { return Math.Cos(Projection.Unproject(center).lat * Math.PI / 180) / scale; }
        }
        public double DisplayScale { get { return MetersPerPixel * 96 / 0.0254; } }

        public void SetMap(IopMap updated)
        {
            if (map != null) map.Dispose();
            map = updated;
            SetSelection(null, null);
            RefreshIop();
            FitMap();
        }

        public void SetDarkMode(bool dark)
        {
            darkMode = dark;
            BackColor = dark ? Color.FromArgb(30, 37, 34) : Color.FromArgb(239, 242, 234);
            Invalidate();
        }

        public void SetMeasurement(MapPoint start, MapPoint end)
        {
            measurementStart = start;
            measurementEnd = end;
            Invalidate();
        }

        public void SetLayers(List<LayerItem> updated)
        {
            layers = updated;
            Invalidate();
        }

        public void SetStyleVariant(bool detailed)
        {
            this.detailed = detailed;
            SetColorRange(null);
        }

        public double[] ColorRange() { return new[] { Low, Middle, High }; }

        public void SetColorRange(double[] range)
        {
            customRange = range;
            RefreshIop();
        }

        public void RefreshIop()
        {
            if (map == null) return;
            foreach (var cell in map.Cells)
            {
                bool negative = cell.Iop < Middle;
                double endpoint = negative ? Middle - Low : High - Middle;
                int tint = endpoint <= 0 ? 0 : (int)Math.Round(255 * Math.Min(1, Math.Abs(cell.Iop - Middle) / endpoint));
                cell.PaletteIndex = negative || tint == 0 ? tint : tint + 255;
            }
            Invalidate();
        }

        public void FitMap()
        {
            if (map != null) Fit(map.Bounds, .4);
        }

        public void FitSelection()
        {
            var point = SelectedPoint;
            if (point != null)
            {
                Fit(new RectangleF(Projection.Project(point), SizeF.Empty), .14);
                return;
            }
            var cell = SelectedCell;
            var shape = SelectedShape;
            if (cell == null && shape == null) return;
            var bounds = cell != null ? cell.Bounds : shape.Bounds;
            bounds.Inflate(bounds.Width * .5f, bounds.Height * .5f);
            Fit(bounds, bounds.Width == 0 && bounds.Height == 0 ? .14 : 4);
        }

        public void RefreshLayers()
        {
            if (selectedLayer != null && (!selectedLayer.Visible || !layers.Contains(selectedLayer)))
                SetSelection(null, null);
            Invalidate();
        }

        public void SetSelection(LayerItem layer, object feature)
        {
            selectedLayer = layer;
            selectedFeature = feature;
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }

        private bool Near(Point screen, PointF world)
        {
            var display = ToScreen(world);
            float dx = screen.X - display.X, dy = screen.Y - display.Y;
            return dx * dx + dy * dy <= 64;
        }

        private bool HitShape(ShapeLayer layer, ShapeFeature feature, Point screen, PointF world, Pen tolerance)
        {
            if (feature.Markers != null) return Array.Exists(feature.Markers, marker => Near(screen, marker));
            var bounds = feature.Bounds;
            bounds.Inflate(tolerance.Width, tolerance.Width);
            return bounds.Contains(world) && (layer.Kind == 5 ? feature.Path.IsVisible(world) :
                feature.Path.IsOutlineVisible(world, tolerance));
        }

        private void SelectObject(Point screen, PointF world)
        {
            using (var tolerance = new Pen(Color.Black, (float)(10 / scale)))
            {
                foreach (var layer in layers)
                {
                    if (!layer.Visible) continue;
                    object feature;
                    if (layer.IsIop)
                        feature = map == null ? null : map.Cells.Find(cell => cell.Bounds.Contains(world) && cell.Path.IsVisible(world));
                    else if (layer.Points != null)
                        feature = layer.Points.points.FindLast(point => Near(screen, Projection.Project(point)));
                    else
                        feature = layer.Shape.Features.FindLast(shape => HitShape(layer.Shape, shape, screen, world, tolerance));
                    if (feature != null)
                    {
                        SetSelection(layer, feature);
                        return;
                    }
                }
            }
            SetSelection(null, null);
        }

        public void FitLayer(LayerItem layer)
        {
            if (layer == null) return;
            if (layer.IsIop) FitMap();
            else if (layer.Shape != null) Fit(layer.Shape.Bounds, .4);
            else FitPoints(layer.Points);
        }

        public void FitPoints(PointLayer layer)
        {
            if (layer == null || layer.points.Count == 0) return;
            Fit(Projection.Bounds(layer.points.ConvertAll(Projection.Project)), .14);
        }

        private void Fit(RectangleF bounds, double maxScale)
        {
            if (ClientSize.Width < 100 || ClientSize.Height < 100) return;
            center = new PointF(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            scale = Math.Min(maxScale, Math.Min((Width - 60) / Math.Max(1.0, bounds.Width),
                                                (Height - 54) / Math.Max(1.0, bounds.Height)));
            Changed();
        }

        private PointF ToWorld(Point screen)
        {
            return new PointF((float)(center.X + (screen.X - Width / 2.0) / scale),
                              (float)(center.Y + (screen.Y - Height / 2.0) / scale));
        }

        private PointF ToScreen(PointF position)
        {
            return new PointF((float)(Width / 2.0 + (position.X - center.X) * scale),
                              (float)(Height / 2.0 + (position.Y - center.Y) * scale));
        }

        public void Zoom(double factor) { Zoom(factor, new Point(Width / 2, Height / 2)); }

        private void Zoom(double factor, Point anchor)
        {
            PointF world = ToWorld(anchor);
            scale = Math.Max(.00003, Math.Min(4, scale * factor));
            PointF after = ToWorld(anchor);
            center = new PointF(center.X + world.X - after.X, center.Y + world.Y - after.Y);
            Changed();
        }

        private void Changed()
        {
            Invalidate();
            if (ViewChanged != null) ViewChanged();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left || placing) return;
            dragging = true;
            moved = false;
            mouseStart = e.Location;
            dragCenter = center;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                int dx = e.X - mouseStart.X, dy = e.Y - mouseStart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 3) moved = true;
                if (moved)
                {
                    Cursor = Cursors.SizeAll;
                    center = new PointF((float)(dragCenter.X - dx / scale), (float)(dragCenter.Y - dy / scale));
                    Changed();
                }
            }
            if (CursorCoordinatesChanged != null) CursorCoordinatesChanged(Projection.Unproject(ToWorld(e.Location)));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (CursorCoordinatesChanged != null) CursorCoordinatesChanged(null);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF world = ToWorld(e.Location);
            if (placing)
            {
                Placing = false;
                if (PositionPicked != null) PositionPicked(Projection.Unproject(world));
                return;
            }
            if (!dragging) return;
            dragging = false;
            Capture = false;
            Cursor = Cursors.Default;
            if (!moved) SelectObject(e.Location, world);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragging && !Capture)
            {
                dragging = false;
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Zoom(Math.Pow(1.2, e.Delta / 120.0), e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            PointF topLeft = ToWorld(Point.Empty);
            PointF bottomRight = ToWorld(new Point(Width, Height));
            var viewport = RectangleF.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
            PointF origin = ToScreen(PointF.Empty);
            using (var transform = new Matrix((float)scale, 0, 0, (float)scale, origin.X, origin.Y))
            {
                for (int index = layers.Count - 1; index >= 0; index--)
                {
                    var layer = layers[index];
                    if (!layer.Visible) continue;
                    if (layer.IsIop)
                    {
                        if (map != null) PaintIop(graphics, transform, viewport);
                    }
                    else if (layer.Points != null)
                        PaintPoints(graphics, layer.Points.points.Select(Projection.Project), layer.Color, 1.8f);
                    else PaintShapes(graphics, layer.Shape, transform, viewport);
                }
                var cell = SelectedCell;
                var shape = SelectedShape;
                var outline = cell != null ? cell.Path : shape == null ? null : shape.Path;
                if (outline != null)
                {
                    graphics.Transform = transform;
                    using (var halo = new Pen(Color.White, (float)(4.0 / scale)))
                    using (var selected = new Pen(Color.FromArgb(25, 65, 102), (float)(2.0 / scale)))
                    {
                        graphics.DrawPath(halo, outline);
                        graphics.DrawPath(selected, outline);
                    }
                    graphics.ResetTransform();
                }
            }
            var point = SelectedPoint;
            if (point != null) MarkSelection(graphics, Projection.Project(point));
            var selectedShape = SelectedShape;
            if (selectedShape != null && selectedShape.Markers != null)
                foreach (var marker in selectedShape.Markers) MarkSelection(graphics, marker);
            if (measurementStart != null) PaintMeasurement(graphics);
            if (CanExport) { PaintLegend(graphics); PaintScale(graphics); }
        }

        private void PaintIop(Graphics graphics, Matrix transform, RectangleF viewport)
        {
            bool showOutlines = map.Level == 7 || scale > (map.Level == 8 ? .008 : .019);
            graphics.Transform = transform;
            using (var border = new Pen(Color.FromArgb(112, 85, 85, 85),
                (float)((map.Level == 7 ? .47 : map.Level == 8 ? .24 : .12) / scale)))
            {
                foreach (var cell in map.Cells)
                {
                    if (!cell.Bounds.IntersectsWith(viewport)) continue;
                    graphics.FillPath(palette[cell.PaletteIndex], cell.Path);
                    if (showOutlines) graphics.DrawPath(border, cell.Path);
                }
            }
            graphics.ResetTransform();
        }

        private void PaintPoints(Graphics graphics, IEnumerable<PointF> points, Color color, float rimWidth)
        {
            using (var rim = new Pen(Color.White, rimWidth))
            using (var brush = new SolidBrush(color))
                foreach (var point in points) PaintMarker(graphics, point, brush, rim);
        }

        private void PaintMarker(Graphics graphics, PointF world, Brush fill, Pen rim)
        {
            PointF screen = ToScreen(world);
            var box = new RectangleF(screen.X - 5, screen.Y - 5, 10, 10);
            if (!box.IntersectsWith(ClientRectangle)) return;
            graphics.FillEllipse(fill, box);
            graphics.DrawEllipse(rim, box);
        }

        private void PaintShapes(Graphics graphics, ShapeLayer layer, Matrix transform, RectangleF viewport)
        {
            if (layer.Kind == 1 || layer.Kind == 8)
            {
                PaintPoints(graphics, layer.Features.SelectMany(feature => feature.Markers), layer.Color, 1.5f);
                return;
            }
            graphics.Transform = transform;
            using (var fill = new SolidBrush(Color.FromArgb(70, layer.Color)))
            using (var edge = new Pen(layer.Color, (float)(1.4 / scale)))
            {
                foreach (var feature in layer.Features)
                {
                    var bounds = feature.Bounds;
                    bounds.Inflate(edge.Width, edge.Width);
                    if (!bounds.IntersectsWith(viewport)) continue;
                    if (layer.Kind == 5) graphics.FillPath(fill, feature.Path);
                    graphics.DrawPath(edge, feature.Path);
                }
            }
            graphics.ResetTransform();
        }

        private void MarkSelection(Graphics graphics, PointF position)
        {
            PointF screen = ToScreen(position);
            if (!ClientRectangle.Contains(Point.Round(screen))) return;
            using (var halo = new Pen(Color.White, 3))
            using (var rim = new Pen(Color.FromArgb(25, 65, 102), 1.5f))
            {
                graphics.DrawEllipse(halo, screen.X - 8, screen.Y - 8, 16, 16);
                graphics.DrawEllipse(rim, screen.X - 8, screen.Y - 8, 16, 16);
            }
        }

        private void PaintMeasurement(Graphics graphics)
        {
            PointF first = ToScreen(Projection.Project(measurementStart));
            using (var halo = new Pen(Color.White, 4))
            using (var line = new Pen(Color.FromArgb(25, 91, 148), 2))
            {
                if (measurementEnd != null)
                {
                    PointF second = ToScreen(Projection.Project(measurementEnd));
                    graphics.DrawLine(halo, first, second);
                    graphics.DrawLine(line, first, second);
                    graphics.FillEllipse(Brushes.White, second.X - 5, second.Y - 5, 10, 10);
                    graphics.DrawEllipse(line, second.X - 5, second.Y - 5, 10, 10);
                }
                graphics.FillEllipse(Brushes.White, first.X - 5, first.Y - 5, 10, 10);
                graphics.DrawEllipse(line, first.X - 5, first.Y - 5, 10, 10);
            }
        }

        private void PaintLegend(Graphics graphics)
        {
            bool showIop = map != null && layers.Exists(layer => layer.IsIop && layer.Visible);
            var visible = layers.FindAll(layer => !layer.IsIop && layer.Visible);
            int labelHeight = showIop ? 74 : 27;
            int entries = Math.Min(visible.Count, Math.Max(0, Math.Min(12, (Height / 2 - labelHeight) / 17)));
            int boxHeight = labelHeight + entries * 17 + (visible.Count > entries ? 17 : 0);
            var box = new Rectangle(12, Height - boxHeight - 12, 228, boxHeight);
            using (var paper = new SolidBrush(Theme.Translate(Theme.Paper, darkMode)))
            using (var outline = new Pen(Theme.Translate(Theme.Edge, darkMode)))
            using (var ink = new SolidBrush(MapText))
            using (var bold = new Font(Font, FontStyle.Bold))
            {
                graphics.FillRectangle(paper, box);
                graphics.DrawRectangle(outline, box);
                graphics.DrawString("Legenda", bold, ink, box.X + 8, box.Y + 5);
                if (showIop)
                {
                    string mode = customRange != null ? "własny zakres" : detailed ? "szczegółowa" : "zwykła";
                    graphics.DrawString("IOP · H" + map.Level + " · " + mode, Font, ink, box.X + 8, box.Y + 23);
                    var bar = new Rectangle(box.X + 8, box.Y + 43, box.Width - 16, 8);
                    float midpoint = High > Low ? (float)((Middle - Low) / (High - Low)) : .5f;
                    midpoint = Math.Max(.005f, Math.Min(.995f, midpoint));
                    using (var gradient = new LinearGradientBrush(bar, Color.Red, Color.FromArgb(0, 160, 0), LinearGradientMode.Horizontal))
                    {
                        gradient.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, midpoint, 1f },
                            Colors = new[] { Color.Red, Color.White, Color.FromArgb(0, 160, 0) }
                        };
                        graphics.FillRectangle(gradient, bar);
                    }
                    string min = Low.ToString("0.#####", Theme.Polish), max = High.ToString("0.#####", Theme.Polish);
                    string middle = Middle.ToString("0.#####", Theme.Polish);
                    graphics.DrawString(min, Font, ink, bar.Left - 1, bar.Bottom + 2);
                    if (Middle > Low && Middle < High)
                    {
                        float textWidth = graphics.MeasureString(middle, Font).Width;
                        float left = Math.Max(bar.Left + 59, Math.Min(bar.Right - 59 - textWidth, bar.Left + midpoint * bar.Width - textWidth / 2));
                        graphics.DrawString(middle, Font, ink, left, bar.Bottom + 2);
                    }
                    graphics.DrawString(max, Font, ink, bar.Right - graphics.MeasureString(max, Font).Width, bar.Bottom + 2);
                }
                for (int index = 0; index < entries; index++)
                {
                    int y = box.Y + labelHeight + index * 17;
                    using (var brush = new SolidBrush(visible[index].Color))
                        graphics.FillEllipse(brush, box.X + 9, y + 3, 8, 8);
                    TextRenderer.DrawText(graphics, visible[index].Name, Font,
                        new Rectangle(box.X + 22, y, box.Width - 26, 17), MapText,
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                }
                if (visible.Count > entries)
                    graphics.DrawString("Pozostałe warstwy: " + (visible.Count - entries), Font, ink,
                        box.X + 8, box.Y + labelHeight + entries * 17);
            }
        }

        private void PaintScale(Graphics graphics)
        {
            double distance = MetersPerPixel * 100;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(distance)));
            double step = distance / magnitude;
            double length = magnitude * (step >= 5 ? 5 : step >= 2 ? 2 : 1);
            float pixels = (float)(length / MetersPerPixel);
            float right = Width - 14, y = Height - 15;
            string text = length >= 1000 ? (length / 1000).ToString("0.##", Theme.Polish) + " km" :
                length.ToString("0.##", Theme.Polish) + " m";
            float textWidth = graphics.MeasureString(text, Font).Width;
            float width = Math.Max(textWidth, pixels) + 12;
            using (var background = new SolidBrush(Theme.Translate(Theme.Paper, darkMode)))
                graphics.FillRectangle(background, right + 6 - width, y - 24, width, 30);
            using (var pen = new Pen(MapText, 1.5f))
            {
                graphics.DrawLine(pen, right - pixels, y, right, y);
                graphics.DrawLine(pen, right - pixels, y - 5, right - pixels, y);
                graphics.DrawLine(pen, right, y - 5, right, y);
            }
            using (var ink = new SolidBrush(MapText))
                graphics.DrawString(text, Font, ink, right - textWidth, y - 23);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (map != null) map.Dispose();
                foreach (var brush in palette) if (brush != null) brush.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
