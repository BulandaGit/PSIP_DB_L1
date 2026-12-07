using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PsipGis
{
    internal sealed partial class MainWindow
    {
        private readonly Button login = Theme.Button("Zaloguj");
        private readonly Button logout = Theme.Button("Wyloguj");
        private readonly Button weightsButton = Theme.Button("Analiza wag");
        private readonly Button styleButton = Theme.Button("Zakres barw IOP");
        private readonly Button searchButton = Theme.Button("Szukaj atrybutów");
        private readonly Button shpButton = Theme.Button("Wczytaj SHP");
        private readonly Button pdfButton = Theme.Button("Eksportuj PDF");
        private readonly List<LayerItem> stack = new List<LayerItem>();
        private readonly LayerItem iopLayer = new LayerItem();
        private readonly LocalAccount account = new LocalAccount(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PSIP GIS", "konto-v1.txt"));
        private TableLayoutPanel workspace;
        private Panel lockScreen;
        private int sessionVersion;
        private bool signedIn;
        private WeightWindow weightWindow;
        private bool readingWeights;
        private bool readingAttributes;
        private int sourceRow = -1;
        private Point dragOrigin;
        private const string DragFormat = "PsipGis.LayerRow";

        private LayerItem SelectedEntry { get { return layerList.SelectedItem as LayerItem; } }

        private void BindTools()
        {
            login.Click += async (sender, args) =>
            {
                using (var dialog = new AccountDialog(account, darkMode))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                }
                SetSession(true);
                await LoadMap();
            };
            logout.Click += (sender, args) => SetSession(false);
            weightsButton.Click += async (sender, args) => await OpenWeights();
            styleButton.Click += (sender, args) => EditStyle();
            searchButton.Click += async (sender, args) => await SearchAttributes();
            shpButton.Click += async (sender, args) => await ImportShape();
            pdfButton.Click += (sender, args) => ExportMap();
            layerList.MouseDown += (sender, args) =>
            {
                sourceRow = args.Button == MouseButtons.Left && args.X >= layerList.ItemHeight + 3
                    ? layerList.IndexFromPoint(args.Location) : -1;
                dragOrigin = args.Location;
            };
            layerList.MouseMove += (sender, args) =>
            {
                int from = sourceRow;
                if (from < 0 || args.Button != MouseButtons.Left) return;
                var threshold = SystemInformation.DragSize;
                if (Math.Abs(args.X - dragOrigin.X) < threshold.Width / 2 &&
                    Math.Abs(args.Y - dragOrigin.Y) < threshold.Height / 2) return;
                var payload = new DataObject();
                payload.SetData(DragFormat, false, from.ToString(CultureInfo.InvariantCulture));
                layerList.DoDragDrop(payload, DragDropEffects.Move);
                sourceRow = -1;
            };
            var layerMenu = new ContextMenuStrip { Name = "LayerActions", AccessibleName = "Operacje na warstwie", Font = Font };
            var remove = new ToolStripMenuItem("Usuń");
            layerMenu.Items.Add(remove);
            remove.Click += (sender, args) =>
            {
                var layer = (LayerItem)remove.Tag;
                if (layer == null || !stack.Contains(layer)) return;
                if (layer.Points != null && layer.Points.points.Count > 0 &&
                    MessageBox.Show(this, "Usunąć warstwę „" + layer.Name + "” razem z jej zapisanymi punktami?",
                        "Usuń warstwę", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                RemoveLayer(layer);
            };
            layerList.MouseUp += (sender, args) =>
            {
                sourceRow = -1;
                if (args.Button != MouseButtons.Right) return;
                int clicked = layerList.IndexFromPoint(args.Location);
                if (clicked < 0 || !layerList.GetItemRectangle(clicked).Contains(args.Location)) return;
                layerList.SelectedIndex = clicked;
                var layer = stack[clicked];
                remove.Tag = layer;
                remove.Enabled = !layer.IsIop || load.Enabled;
                layerMenu.Show(layerList, args.Location);
            };
            layerList.DragOver += (sender, args) =>
            {
                args.Effect = sourceRow >= 0 && args.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move : DragDropEffects.None;
                if (args.Effect == DragDropEffects.None || layerList.Items.Count == 0) return;
                Point location = layerList.PointToClient(new Point(args.X, args.Y));
                if (location.Y < 12 && layerList.TopIndex > 0) layerList.TopIndex--;
                if (location.Y > layerList.Height - 12 && layerList.TopIndex < layerList.Items.Count - 1) layerList.TopIndex++;
            };
            layerList.DragDrop += (sender, args) =>
            {
                if (sourceRow < 0 || !args.Data.GetDataPresent(DragFormat)) return;
                Point location = layerList.PointToClient(new Point(args.X, args.Y));
                int to = layerList.IndexFromPoint(location);
                if (to < 0) to = location.Y < 0 ? 0 : stack.Count;
                else
                {
                    Rectangle bounds = layerList.GetItemRectangle(to);
                    if (location.Y >= bounds.Top + bounds.Height / 2) to++;
                }
                ReorderLayer(sourceRow, to);
            };
            layerList.KeyDown += (sender, args) =>
            {
                int from = layerList.SelectedIndex;
                if (!args.Alt || from < 0) return;
                if (args.KeyCode == Keys.Up && from > 0) ReorderLayer(from, from - 1);
                else if (args.KeyCode == Keys.Down && from + 1 < stack.Count) ReorderLayer(from, from + 2);
                else return;
                args.Handled = args.SuppressKeyPress = true;
            };
            var hints = new ToolTip();
            hints.SetToolTip(layerList, "Przeciągnij warstwę, aby zmienić kolejność. Kliknij prawym przyciskiem, aby ją usunąć.");
            Disposed += (sender, args) =>
            {
                hints.Dispose();
                layerMenu.Dispose();
                foreach (var layer in stack) if (layer.Shape != null) layer.Shape.Dispose();
            };
        }

        private void SetSession(bool activeSession)
        {
            sessionVersion++;
            signedIn = activeSession;
            login.Enabled = !activeSession;
            logout.Enabled = activeSession;
            toolbar.Visible = activeSession;
            workspace.Visible = activeSession;
            lockScreen.Visible = !activeSession;
            if (activeSession) return;
            CloseWeights();
            CancelMapAction();
            readingWeights = readingAttributes = false;
            level.Enabled = load.Enabled = shpButton.Enabled = true;
            ClearMap();
            UpdateLayerButtons();
        }

        private bool IsCurrentSession(int session)
        {
            return !IsDisposed && session == sessionVersion;
        }

        private void ClearMap()
        {
            map.SetMap(null);
            map.SetColorRange(null);
            reset.Enabled = measure.Enabled = false;
        }

        private void ReorderLayer(int from, int insertion)
        {
            if (insertion > from) insertion--;
            if (from == insertion) return;
            var layer = stack[from];
            stack.RemoveAt(from);
            stack.Insert(insertion, layer);
            RefreshLayers(insertion);
            layerList.TopIndex = Math.Max(0, insertion - 1);
            notice.Text = "Zmieniono kolejność warstw na mapie.";
        }

        private void RemoveLayer(LayerItem layer)
        {
            int index = stack.IndexOf(layer);
            if (index < 0 || (layer.IsIop && !load.Enabled)) return;
            if (layer.Points != null)
            {
                int storedIndex = layers.IndexOf(layer.Points);
                layers.RemoveAt(storedIndex);
                if (!SavePoints())
                {
                    layers.Insert(storedIndex, layer.Points);
                    return;
                }
            }
            if (layer.IsIop || mapAction == MapAction.AddPoint) CancelMapAction();
            stack.RemoveAt(index);
            if (layer.IsIop)
            {
                CloseWeights();
                ClearMap();
                connection.ForeColor = Theme.Translate(Theme.Muted, darkMode);
                connection.AccessibleDescription = "";
                connection.Text = "●  Mapa IOP usunięta z widoku";
            }
            map.RefreshLayers();
            if (layer.Shape != null) layer.Shape.Dispose();
            RefreshLayers(Math.Min(index, stack.Count - 1));
            if (mapAction == MapAction.None && !map.HasMeasurement)
                notice.Text = "Usunięto warstwę „" + layer.Name + "”.";
        }

        private void CloseWeights()
        {
            if (weightWindow != null) weightWindow.Close();
        }

        private async Task OpenWeights()
        {
            if (weightWindow != null) { weightWindow.Activate(); return; }
            var current = map.CurrentMap;
            int session = sessionVersion;
            if (current == null) return;
            readingWeights = true;
            UpdateLayerButtons();
            try
            {
                if (current.Weights == null)
                {
                    notice.Text = "Wczytywanie kryteriów i wag z PostGIS…";
                    var data = await Task.Run(() => DockerMaps.LoadWeights(current.Level));
                    if (!IsCurrentSession(session) || current != map.CurrentMap || !load.Enabled) return;
                    if (current.Cells.Exists(cell => !data.Values.ContainsKey(cell.Id)))
                        throw new InvalidDataException("Kryteria nie odpowiadają wczytanej siatce. Odśwież mapę.");
                    current.Weights = data;
                }
                weightWindow = new WeightWindow(current, darkMode, () =>
                {
                    map.RefreshIop();
                    ShowSelection();
                    if (map.SelectedCell == null && !map.HasMeasurement && mapAction == MapAction.None)
                        notice.Text = "Przeliczono IOP według wag z suwaka.";
                });
                weightWindow.FormClosed += (sender, args) => weightWindow = null;
                notice.Text = "Wybierz kryterium i zmień jego wagę.";
                weightWindow.Show(this);
            }
            catch (Exception error) { if (IsCurrentSession(session)) Report("Analiza wag", error); }
            finally
            {
                if (IsCurrentSession(session))
                {
                    readingWeights = false;
                    UpdateLayerButtons();
                }
            }
        }

        private void EditStyle()
        {
            using (var dialog = new RangeDialog(map.ColorRange(), darkMode))
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    map.SetColorRange(dialog.Range);
                    notice.Text = dialog.Range == null ? "Przywrócono domyślny zakres barw." :
                        "Zastosowano własny zakres barw IOP.";
                }
        }

        private async Task SearchAttributes()
        {
            var target = SelectedEntry;
            var current = map.CurrentMap;
            int session = sessionVersion;
            readingAttributes = true;
            UpdateLayerButtons();
            try
            {
                string[] fields;
                if (target.IsIop) fields = await Task.Run(() => DockerMaps.Fields(current.Level));
                else if (target.Points != null) fields = new[] { "Nazwa", "Szerokość", "Długość" };
                else fields = new[] { "Numer rekordu SHP" }.Concat(target.Shape.Fields).ToArray();
                if (!IsCurrentSession(session) || (target.IsIop && current != map.CurrentMap)) return;
                using (var dialog = new AttributeDialog(target.Name, fields, darkMode,
                    (field, query) => FindAttributes(target, current, fields, field, query)))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    var match = dialog.SelectedMatch;
                    var feature = match.Feature ?? (target.IsIop ? current.Cells.Find(cell => cell.Id == match.Id) : null);
                    if (feature == null) return;
                    if (!target.Visible)
                    {
                        layerList.SetItemChecked(stack.IndexOf(target), true);
                        if (!target.Visible) return;
                    }
                    layerList.SelectedIndex = stack.IndexOf(target);
                    map.SetSelection(target, feature);
                    map.FitSelection();
                }
            }
            catch (Exception error) { if (IsCurrentSession(session)) Report("Wyszukiwanie", error); }
            finally
            {
                if (IsCurrentSession(session))
                {
                    readingAttributes = false;
                    UpdateLayerButtons();
                }
            }
        }

        private static Task<List<AttributeMatch>> FindAttributes(LayerItem layer, IopMap mapData, string[] fields, string field, string query)
        {
            int index = Array.IndexOf(fields, field);
            int weightIndex = layer.IsIop && mapData.Weights != null && field.EndsWith("_weight", StringComparison.Ordinal)
                ? Array.IndexOf(mapData.Weights.Names, field.Substring(0, field.Length - 7) + "_norm") : -1;
            if (layer.IsIop && field != "iop" && weightIndex < 0)
            {
                string value = field == "h3_id" || field == "county_code" ? query : query.Replace(',', '.');
                return Task.Run(() => DockerMaps.Search(mapData.Level, field, value));
            }
            if (layer.IsIop)
                return FindLocalMatches(mapData.Cells, query.Replace('.', ','), cell => cell.Id, cell =>
                {
                    double number = weightIndex >= 0 ? mapData.Weights.Current[weightIndex] : cell.Iop;
                    return number.ToString("G15", Theme.Polish);
                });
            if (layer.Points != null)
                return FindLocalMatches(layer.Points.points, index == 0 ? query : query.Replace('.', ','),
                    point => point.name, point => index == 0 ? point.name :
                        (index == 1 ? point.lat : point.lng).ToString("G9", Theme.Polish));

            Func<ShapeFeature, string> recordId = feature => feature.Id.ToString(CultureInfo.InvariantCulture);
            return FindLocalMatches(layer.Shape.Features, query, recordId,
                feature => index == 0 ? recordId(feature) : feature.Values[index - 1]);
        }

        private static Task<List<AttributeMatch>> FindLocalMatches<T>(IEnumerable<T> features, string query,
            Func<T, string> idOf, Func<T, string> valueOf)
        {
            var matches = new List<AttributeMatch>();
            foreach (var feature in features)
            {
                string value = valueOf(feature);
                if (!AttributeMatch.Matches(value, query)) continue;
                matches.Add(new AttributeMatch { Id = idOf(feature), Value = value, Feature = feature });
                if (matches.Count > 500) break;
            }
            return Task.FromResult(matches);
        }

        private async Task ImportShape()
        {
            if (!shpButton.Enabled) return;
            string path;
            using (var picker = new OpenFileDialog
            {
                Title = "Wczytaj warstwę SHP", Filter = "Pliki Shapefile (*.shp)|*.shp", CheckFileExists = true, RestoreDirectory = true
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                path = picker.FileName;
            }
            int session = sessionVersion;
            shpButton.Enabled = false;
            try
            {
                int epsg = ShapeImport.GuessEpsg(path);
                if (epsg == 0 && !AskEpsg(out epsg)) return;
                notice.Text = "Wczytywanie pliku SHP…";
                var shape = await Task.Run(() => ShapeImport.Load(path, epsg));
                if (!IsCurrentSession(session)) { shape.Dispose(); return; }
                var entry = new LayerItem { Shape = shape };
                stack.Insert(0, entry);
                RefreshLayers(0);
                map.FitLayer(entry);
                notice.Text = "Wczytano „" + shape.Name + "” · " + shape.Features.Count + " obiektów.";
            }
            catch (Exception error) { if (IsCurrentSession(session)) Report("Import SHP", error); }
            finally { if (IsCurrentSession(session)) shpButton.Enabled = true; }
        }

        private bool AskEpsg(out int epsg)
        {
            using (var dialog = new Form())
            {
                Theme.FixedDialog(dialog, "Układ współrzędnych SHP", 400, 117, Font);
                var input = new NumericUpDown { Minimum = 1, Maximum = 999999, Value = 4326, AccessibleName = "Kod EPSG" };
                Theme.Place(dialog, Theme.Label("Podaj kod EPSG zgodny ze źródłem SHP.", 11, false), 12, 9, 369, 22);
                Theme.Place(dialog, input, 12, 36, 216, 25);
                Theme.AddSubmit(dialog, "Wczytaj", 292, 75, 92, 28, (sender, args) => dialog.DialogResult = DialogResult.OK);
                Theme.Apply(dialog, darkMode);
                var result = dialog.ShowDialog(this);
                epsg = (int)input.Value;
                return result == DialogResult.OK;
            }
        }

        private void ExportMap()
        {
            using (var picker = new SaveFileDialog
            {
                Title = "Eksportuj widok mapy do PDF", Filter = "Dokument PDF (*.pdf)|*.pdf", DefaultExt = "pdf",
                InitialDirectory = Application.StartupPath, FileName = "Mapa " + Program.DisplayName + ".pdf", RestoreDirectory = true
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    MapPdf.Export(picker.FileName, map);
                    notice.Text = "Zapisano PDF · " + Path.GetFileName(picker.FileName);
                }
                catch (Exception error) { Report("Eksport PDF", error); }
            }
        }

        private void Report(string action, Exception error)
        {
            notice.Text = action + " · " + error.Message;
            MessageBox.Show(this, error.Message, action, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
