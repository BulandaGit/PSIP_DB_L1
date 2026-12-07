using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle(PsipGis.Program.DisplayName)]
[assembly: AssemblyProduct(PsipGis.Program.DisplayName)]
[assembly: AssemblyDescription("Mapa IOP powiatu biłgorajskiego z bazy PostGIS w Dockerze")]
[assembly: AssemblyVersion("1.2.5.0")]

namespace PsipGis
{
    internal static class Program
    {
        public const string DisplayName = "BULGIS";

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string pointFile = Path.Combine(Application.StartupPath, "warstwy-punktowe.json");
            string instanceName;
            using (var digest = SHA256.Create())
                instanceName = Convert.ToBase64String(digest.ComputeHash(Encoding.UTF8.GetBytes(pointFile.ToUpperInvariant()))).Replace('/', '_');
            bool first;
            using (var instance = new Mutex(true, @"Local\PSIP-GIS-" + instanceName, out first))
            {
                if (!first)
                {
                    MessageBox.Show(DisplayName + " jest już otwarty.", DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.Run(new MainWindow(pointFile));
            }
        }
    }

    internal static class Theme
    {
        public static readonly Color Ink = Color.FromArgb(25, 55, 44);
        public static readonly Color Green = Color.FromArgb(37, 90, 69);
        public static readonly Color Muted = Color.FromArgb(75, 101, 86);
        public static readonly Color Wash = Color.FromArgb(237, 242, 233);
        public static readonly Color Paper = Color.FromArgb(252, 253, 248);
        public static readonly Color Edge = Color.FromArgb(205, 220, 207);
        public static readonly Color Field = Color.FromArgb(249, 251, 246);
        public static readonly Color Notice = Color.FromArgb(233, 243, 232);
        public static readonly Color Success = Color.FromArgb(36, 101, 57);
        public static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");
        private static readonly Color ButtonFill = Color.FromArgb(244, 248, 240);
        private static readonly Color[,] Colors =
        {
            { Ink, Color.FromArgb(225, 235, 229) },
            { Muted, Color.FromArgb(173, 195, 183) },
            { Wash, Color.FromArgb(24, 32, 28) },
            { Paper, Color.FromArgb(34, 44, 39) },
            { Field, Color.FromArgb(28, 36, 32) },
            { Notice, Color.FromArgb(42, 59, 50) },
            { ButtonFill, Color.FromArgb(46, 59, 52) },
            { Green, Color.FromArgb(37, 106, 80) },
            { Edge, Color.FromArgb(82, 102, 91) },
            { Success, Color.FromArgb(151, 218, 170) },
            { Color.Maroon, Color.FromArgb(255, 165, 152) }
        };

        public static Color Translate(Color color, bool dark)
        {
            int from = dark ? 0 : 1;
            for (int index = 0; index < Colors.GetLength(0); index++)
                if (color == Colors[index, from]) return Colors[index, 1 - from];
            return color;
        }

        public static void Apply(Control control, bool dark)
        {
            if (control.Name == "PointColorPreview") return;
            if (control is ComboBox || control is TextBox || control is CheckedListBox)
            {
                control.ForeColor = dark ? Translate(Ink, true) : Ink;
                control.BackColor = dark ? Translate(Field, true) : Field;
            }
            else
            {
                if (!(control is Label) || control.BackColor == Notice || control.BackColor == Translate(Notice, true))
                    control.BackColor = Translate(control.BackColor, dark);
                control.ForeColor = Translate(control.ForeColor, dark);
                var button = control as Button;
                if (button != null)
                    button.FlatAppearance.BorderColor = Translate(button.FlatAppearance.BorderColor, dark);
            }
            foreach (Control child in control.Controls) Apply(child, dark);
        }

        public static Label Label(string text, float size, bool bold)
        {
            return new Label
            {
                Text = text, Font = new Font("Times New Roman", size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = Ink, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
        }

        public static Button Button(string text, bool primary = false)
        {
            var button = new ThemedButton
            {
                Text = text, FlatStyle = FlatStyle.Flat,
                ForeColor = primary ? Color.White : Ink,
                BackColor = primary ? Green : ButtonFill,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = primary ? Green : Edge;
            return button;
        }

        private sealed class ThemedButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Enabled || BackColor != Translate(ButtonFill, true))
                {
                    base.OnPaint(e);
                    return;
                }
                e.Graphics.Clear(BackColor);
                using (var border = new Pen(FlatAppearance.BorderColor))
                    e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Translate(Muted, true),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }

        public static ComboBox MapChoice(string name)
        {
            var choice = new ComboBox
            {
                AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Field, ForeColor = Ink, FlatStyle = FlatStyle.Flat, DrawMode = DrawMode.OwnerDrawFixed
            };
            choice.DrawItem += (sender, args) =>
            {
                bool selected = (args.State & DrawItemState.Selected) != 0 &&
                    (args.State & DrawItemState.ComboBoxEdit) == 0;
                Color background = selected ? SystemColors.Highlight : choice.BackColor;
                Color ink = selected ? SystemColors.HighlightText : choice.ForeColor;
                using (var brush = new SolidBrush(background)) args.Graphics.FillRectangle(brush, args.Bounds);
                if (args.Index >= 0)
                    TextRenderer.DrawText(args.Graphics, choice.GetItemText(choice.Items[args.Index]),
                        args.Font, args.Bounds, ink, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                args.DrawFocusRectangle();
            };
            return choice;
        }

        public static void FixedDialog(Form dialog, string title, int width, int height, Font font = null)
        {
            dialog.Text = title;
            dialog.Font = font ?? new Font("Times New Roman", 11);
            dialog.BackColor = Paper;
            dialog.StartPosition = FormStartPosition.CenterParent;
            dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
            dialog.MinimizeBox = dialog.MaximizeBox = dialog.ShowInTaskbar = false;
            dialog.ClientSize = new Size(width, height);
        }

        public static bool TryReadNumber(string text, double limit, out double value)
        {
            return Double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && Math.Abs(value) <= limit;
        }

        public static void AddSubmit(Form dialog, string text, int x, int y, int width, int height, EventHandler submit)
        {
            var button = Button(text, true);
            button.Click += submit;
            Place(dialog, button, x, y, width, height);
            dialog.AcceptButton = button;
        }

        public static void AddCancel(Form dialog, int x, int y, int width, int height)
        {
            var button = Button("Anuluj");
            button.DialogResult = DialogResult.Cancel;
            Place(dialog, button, x, y, width, height);
            dialog.CancelButton = button;
        }

        public static void Place(Control parent, Control child, int x, int y, int width, int height)
        {
            child.SetBounds(x, y, width, height);
            parent.Controls.Add(child);
        }
    }

    internal sealed partial class MainWindow : Form
    {
        private readonly PointStore store;
        private readonly List<PointLayer> layers;
        private readonly MapCanvas map = new MapCanvas();
        private readonly ComboBox level = Theme.MapChoice("Poziom siatki");
        private readonly ComboBox variant = Theme.MapChoice("Wariant");
        private readonly CheckedListBox layerList = new CheckedListBox();
        private readonly Button load = Theme.Button("Wczytaj mapę z Dockera");
        private readonly Button newLayer = Theme.Button("+  Dodaj warstwę punktową", true);
        private readonly Button pick = Theme.Button("Dodaj punkt");
        private readonly Button coordinatesButton = Theme.Button("Wpisz współrzędne");
        private readonly Button zoomLayer = Theme.Button("Przybliż do warstwy");
        private readonly Button reset = Theme.Button("Zasięg mapy");
        private readonly Button zoomObject = Theme.Button("Przybliż do obiektu");
        private readonly Button measure = Theme.Button("Zmierz odległość");
        private readonly Button cancel = Theme.Button("Anuluj");
        private readonly Button themeButton = Theme.Button("Tryb ciemny");
        private readonly Label connection = Theme.Label("●  Łączenie z Dockerem…", 10, false);
        private readonly Label active = Theme.Label("Utwórz warstwę punktową.", 10, false);
        private readonly Label notice = Theme.Label("Wczytywanie danych przejezdności…", 10.5f, false);
        private readonly Label cursor = Theme.Label("φ —  ·  λ —", 10, false);
        private readonly Label scale = Theme.Label("Skala —", 10, false);
        private FlowLayoutPanel toolbar;
        private bool refreshingLayers;
        private bool darkMode;
        private enum MapAction { None, AddPoint, Measure }
        private MapAction mapAction;
        private const string MapHint = "Przesuwaj mapę myszą, użyj kółka do zbliżania lub kliknij obiekt.";

        public MainWindow(string pointFile)
        {
            Text = Program.DisplayName;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(910, 655);
            Size = new Size(1280, 810);
            Font = new Font("Times New Roman", 11);
            BackColor = Theme.Wash;
            ForeColor = Theme.Ink;
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;

            store = new PointStore(pointFile);
            try { layers = store.Read(); }
            catch (Exception error)
            {
                layers = new List<PointLayer>();
                newLayer.Enabled = false;
                MessageBox.Show(this, "Nie udało się wczytać zapisanych punktów. " + error.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            Build();
            BindActions();
            for (int index = layers.Count - 1; index >= 0; index--)
                stack.Add(new LayerItem { Points = layers[index] });
            stack.Add(iopLayer);
            map.SetLayers(stack);
            RefreshLayers(0);
            SetSession(false);
        }

        private void Build()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 73));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.FromArgb(29, 64, 53),
                ColumnCount = 3, RowCount = 1
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var heading = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 7, 0, 8), ColumnCount = 1, RowCount = 2
            };
            heading.RowStyles.Add(new RowStyle(SizeType.Percent, 65));
            heading.RowStyles.Add(new RowStyle(SizeType.Percent, 35));
            var brand = Theme.Label(Program.DisplayName, 23, true);
            brand.ForeColor = Color.White;
            var subtitle = Theme.Label("Przestrzeń analiz geoprzestrzennych", 10.5f, false);
            subtitle.ForeColor = Color.FromArgb(214, 231, 216);
            foreach (var label in new[] { brand, subtitle })
            {
                label.Dock = DockStyle.Fill;
                label.Margin = Padding.Empty;
                label.TextAlign = ContentAlignment.MiddleCenter;
            }
            heading.Controls.Add(brand, 0, 0);
            heading.Controls.Add(subtitle, 0, 1);
            header.Controls.Add(heading, 1, 0);

            var account = new FlowLayoutPanel
            {
                Dock = DockStyle.Right, Width = 340, Margin = Padding.Empty,
                Padding = new Padding(4, 18, 10, 0), WrapContents = false
            };
            login.Size = logout.Size = new Size(75, 31);
            themeButton.Size = new Size(139, 31);
            account.Controls.AddRange(new Control[] { login, logout, themeButton });
            header.Controls.Add(account, 2, 0);
            layout.Controls.Add(header, 0, 0);
            toolbar = BuildToolbar();
            layout.Controls.Add(toolbar, 0, 1);

            workspace = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(12),
                ColumnCount = 2, RowCount = 1
            };
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 319));
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var workspaceHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            layout.Controls.Add(workspaceHost, 0, 2);
            workspaceHost.Controls.Add(workspace);
            lockScreen = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Wash };
            Theme.Place(lockScreen, Theme.Label("Zaloguj się do " + Program.DisplayName, 20, true), 28, 22, 458, 43);
            Theme.Place(lockScreen, Theme.Label("Użyj przycisku „Zaloguj” w górnym pasku.", 12, false), 28, 70, 548, 27);
            workspaceHost.Controls.Add(lockScreen);
            var sidebar = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 0, 9, 0) };
            workspace.Controls.Add(sidebar, 0, 0);
            BuildSidebar(sidebar);
            workspace.Controls.Add(BuildMapCard(), 1, 0);
        }

        private FlowLayoutPanel BuildToolbar()
        {
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = Theme.Paper, Margin = Padding.Empty,
                Padding = new Padding(12, 5, 12, 5), WrapContents = true,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, AccessibleName = "Narzędzia mapy"
            };
            measure.Enabled = false;
            bar.Controls.Add(ToolbarGroup(weightsButton, styleButton, searchButton, shpButton, pdfButton));
            bar.Controls.Add(ToolbarGroup(newLayer, pick, coordinatesButton, measure));
            return bar;
        }

        private static FlowLayoutPanel ToolbarGroup(params Button[] buttons)
        {
            var group = new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Margin = new Padding(0, 0, 10, 0)
            };
            foreach (var button in buttons)
            {
                button.AutoSize = true;
                button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                button.MinimumSize = new Size(0, 30);
                button.Margin = new Padding(0, 2, 5, 2);
                button.Padding = new Padding(5, 0, 5, 0);
                group.Controls.Add(button);
            }
            return group;
        }

        private static Panel Card(Control parent, int top, int height, string section, string title)
        {
            var panel = new Panel { BackColor = Theme.Paper, BorderStyle = BorderStyle.FixedSingle };
            Theme.Place(parent, panel, 0, top, 291, height);
            var tag = Theme.Label(section, 8.5f, true);
            tag.ForeColor = Theme.Muted;
            Theme.Place(panel, tag, 11, 6, 260, 17);
            Theme.Place(panel, Theme.Label(title, 17, true), 11, 22, 266, 31);
            return panel;
        }

        private void BuildSidebar(Panel sidebar)
        {
            var data = Card(sidebar, 0, 170, "01 / ŹRÓDŁO DANYCH", "Mapa IOP");
            connection.BackColor = Theme.Notice;
            connection.Padding = new Padding(6, 0, 0, 0);
            Theme.Place(data, connection, 11, 53, 267, 24);
            level.Items.AddRange(new object[] { "H7", "H8", "H9" });
            variant.Items.AddRange(new object[] { "Szczegółowa", "Zwykła" });
            level.SelectedIndex = 2;
            variant.SelectedIndex = 0;
            Theme.Place(data, Theme.Label("Poziom siatki", 10, false), 11, 80, 115, 17);
            Theme.Place(data, Theme.Label("Wariant", 10, false), 144, 80, 134, 17);
            Theme.Place(data, level, 11, 98, 125, 26);
            Theme.Place(data, variant, 144, 98, 134, 26);
            Theme.Place(data, load, 11, 132, 267, 29);

            var user = Card(sidebar, 178, 249, "02 / WARSTWY", "Kolejność na mapie");
            layerList.BackColor = Theme.Field;
            layerList.BorderStyle = BorderStyle.FixedSingle;
            layerList.CheckOnClick = false;
            layerList.IntegralHeight = false;
            layerList.AccessibleName = "Warstwy mapy";
            layerList.AllowDrop = true;
            Theme.Place(user, Theme.Label("Przeciągnij warstwę, aby zmienić jej pozycję.", 10, false), 11, 54, 267, 20);
            Theme.Place(user, layerList, 11, 77, 267, 117);
            active.ForeColor = Theme.Muted;
            Theme.Place(user, active, 11, 198, 267, 20);
            Theme.Place(user, zoomLayer, 11, 221, 267, 23);
        }

        private Control BuildMapCard()
        {
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Theme.Paper,
                BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(10), ColumnCount = 1, RowCount = 6
            };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

            var titles = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var tag = Theme.Label("WIDOK MAPOWY · POWIAT BIŁGORAJSKI", 9, true);
            tag.ForeColor = Theme.Muted;
            Theme.Place(titles, tag, 2, 0, 306, 20);
            Theme.Place(titles, Theme.Label("Mapa przejezdności", 19, true), 2, 20, 390, 31);
            var crs = Theme.Label("Kursor · EPSG:4326", 10, false);
            crs.Dock = DockStyle.Right;
            crs.Width = 125;
            crs.TextAlign = ContentAlignment.MiddleRight;
            titles.Controls.Add(crs);
            card.Controls.Add(titles, 0, 0);

            var navigation = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            var plus = Theme.Button("+");
            plus.Size = new Size(35, 28); plus.AccessibleName = "Przybliż";
            plus.Click += (sender, args) => map.Zoom(1.25);
            var minus = Theme.Button("−");
            minus.Size = new Size(35, 28); minus.AccessibleName = "Oddal";
            minus.Click += (sender, args) => map.Zoom(1 / 1.25);
            reset.Size = new Size(102, 28); reset.Enabled = false;
            zoomObject.Size = new Size(145, 28); zoomObject.Enabled = false;
            cancel.Size = new Size(116, 28); cancel.Visible = false;
            navigation.Controls.AddRange(new Control[] { plus, minus, reset, zoomObject });
            card.Controls.Add(navigation, 0, 1);
            var feedback = new Panel { Dock = DockStyle.Fill, Margin = new Padding(1, 2, 1, 4), BackColor = Theme.Notice };
            notice.Dock = DockStyle.Fill;
            notice.Padding = new Padding(6, 0, 0, 0);
            cancel.Dock = DockStyle.Right;
            feedback.Controls.AddRange(new Control[] { notice, cancel });
            card.Controls.Add(feedback, 0, 2);

            map.Dock = DockStyle.Fill;
            map.Margin = Padding.Empty;
            card.Controls.Add(map, 0, 3);
            var status = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Theme.Wash };
            cursor.Dock = DockStyle.Left; cursor.Width = 260;
            cursor.Padding = new Padding(6, 0, 0, 0);
            scale.Dock = DockStyle.Right; scale.Width = 176;
            scale.TextAlign = ContentAlignment.MiddleRight;
            scale.Padding = new Padding(0, 0, 6, 0);
            status.Controls.AddRange(new Control[] { cursor, scale });
            card.Controls.Add(status, 0, 4);
            var caption = Theme.Label("Rys. 1. Mapa przejezdności powiatu biłgorajskiego, województwo lubelskie.", 10, false);
            caption.Dock = DockStyle.Fill;
            caption.ForeColor = Theme.Muted;
            card.Controls.Add(caption, 0, 5);
            return card;
        }

        private void BindActions()
        {
            load.Click += async (sender, args) => await LoadMap();
            level.SelectedIndexChanged += async (sender, args) => await LoadMap();
            variant.SelectedIndexChanged += (sender, args) => map.SetStyleVariant(variant.SelectedIndex == 0);
            themeButton.Click += (sender, args) =>
            {
                darkMode = !darkMode;
                Theme.Apply(this, darkMode);
                map.SetDarkMode(darkMode);
                if (weightWindow != null) Theme.Apply(weightWindow, darkMode);
                themeButton.Text = darkMode ? "Tryb jasny" : "Tryb ciemny";
            };
            reset.Click += (sender, args) => map.FitMap();
            zoomObject.Click += (sender, args) => map.FitSelection();
            measure.Click += (sender, args) =>
                BeginMapAction(MapAction.Measure, "Kliknij pierwszy punkt pomiaru. Esc anuluje.");
            cancel.Click += (sender, args) => CancelMapAction();
            KeyDown += (sender, args) =>
            {
                if (args.KeyCode == Keys.Escape && (mapAction != MapAction.None || map.HasMeasurement))
                    CancelMapAction();
            };
            map.CursorCoordinatesChanged += position =>
            {
                cursor.Text = position == null ? "φ —  ·  λ —" :
                    String.Format(Theme.Polish, "φ {0:F6}°  ·  λ {1:F6}°", position.lat, position.lng);
            };
            map.ViewChanged += () => scale.Text = "Skala ok. 1:" + map.DisplayScale.ToString("N0", Theme.Polish);
            map.PositionPicked += PositionPicked;
            map.SelectionChanged += ShowSelection;
            newLayer.Click += (sender, args) => CreateLayer();
            coordinatesButton.Click += (sender, args) => { CancelMapAction(); AddPoint(null); };
            zoomLayer.Click += (sender, args) => map.FitLayer(SelectedEntry);
            pick.Click += (sender, args) =>
            {
                if (SelectedLayer != null)
                    BeginMapAction(MapAction.AddPoint, "Kliknij na mapie, aby dodać punkt. Esc anuluje.");
            };
            layerList.SelectedIndexChanged += (sender, args) =>
            {
                if (refreshingLayers) return;
                if (mapAction == MapAction.AddPoint) CancelMapAction();
                UpdateLayerButtons();
            };
            layerList.ItemCheck += (sender, args) =>
            {
                if (refreshingLayers) return;
                var layer = stack[args.Index];
                bool before = layer.Visible;
                layer.Visible = args.NewValue == CheckState.Checked;
                if (layer.Points != null && !SavePoints())
                {
                    layer.Visible = before;
                    args.NewValue = args.CurrentValue;
                }
                map.RefreshLayers();
                UpdateLayerButtons();
            };
            BindTools();
        }

        private async Task LoadMap()
        {
            if (!signedIn || !load.Enabled) return;
            int session = sessionVersion;
            int requested = 7 + level.SelectedIndex;
            CloseWeights();
            CancelMapAction();
            level.Enabled = load.Enabled = false;
            measure.Enabled = false;
            UpdateLayerButtons();
            connection.ForeColor = Theme.Translate(Theme.Muted, darkMode);
            connection.Text = "●  Wczytywanie H" + requested + " z PostGIS…";
            notice.Text = "Pobieranie heksagonów i wartości IOP z kontenera Docker…";
            try
            {
                var result = await Task.Run(() => DockerMaps.Load(requested));
                if (!IsCurrentSession(session))
                {
                    result.Dispose();
                    return;
                }
                if (!stack.Contains(iopLayer))
                {
                    int selected = layerList.SelectedIndex;
                    iopLayer.Visible = true;
                    stack.Add(iopLayer);
                    RefreshLayers(selected >= 0 ? selected : stack.Count - 1);
                }
                map.SetMap(result);
                reset.Enabled = true;
                connection.ForeColor = Theme.Translate(Theme.Success, darkMode);
                connection.AccessibleDescription = "";
                connection.Text = "●  PostGIS · H" + requested + " · " +
                    result.Cells.Count.ToString("N0", Theme.Polish) + " heksagonów";
                notice.Text = MapHint;
            }
            catch (Exception error)
            {
                if (!IsCurrentSession(session)) return;
                connection.ForeColor = Theme.Translate(Color.Maroon, darkMode);
                connection.Text = "●  Brak dostępu do PostGIS";
                notice.Text = "Sprawdź Docker Desktop i kontener env-test. Następnie wybierz Wczytaj mapę z Dockera.";
                connection.AccessibleDescription = error.Message;
            }
            finally
            {
                if (IsCurrentSession(session))
                {
                    level.Enabled = load.Enabled = true;
                    measure.Enabled = map.CurrentMap != null;
                    UpdateLayerButtons();
                }
            }
        }

        private PointLayer SelectedLayer
        {
            get { return SelectedEntry == null ? null : SelectedEntry.Points; }
        }

        private void RefreshLayers(int selection)
        {
            refreshingLayers = true;
            layerList.BeginUpdate();
            layerList.Items.Clear();
            foreach (var layer in stack) layerList.Items.Add(layer, layer.Visible);
            layerList.SelectedIndex = selection;
            layerList.EndUpdate();
            refreshingLayers = false;
            UpdateLayerButtons();
            map.Invalidate();
        }

        private void UpdateLayerButtons()
        {
            var layer = SelectedEntry;
            pick.Enabled = coordinatesButton.Enabled = SelectedLayer != null;
            bool mapReady = map.CurrentMap != null && load.Enabled;
            zoomLayer.Enabled = layer != null && (layer.IsIop ? mapReady : layer.Shape != null || layer.Points.points.Count != 0);
            active.Text = layer == null ? "Zaznacz warstwę." : "Aktywna warstwa · " + layer.Name;
            weightsButton.Enabled = mapReady && !readingWeights;
            styleButton.Enabled = mapReady;
            searchButton.Enabled = !readingAttributes && layer != null && (!layer.IsIop || mapReady);
            pdfButton.Enabled = map.CanExport;
        }

        private void ShowSelection()
        {
            var cell = map.SelectedCell;
            var point = map.SelectedPoint;
            var shape = map.SelectedShape;
            zoomObject.Enabled = point != null || cell != null || shape != null;
            if (mapAction != MapAction.None || map.HasMeasurement) return;
            if (point != null) notice.Text = "Punkt · " + point.name;
            else if (shape != null) notice.Text = "Obiekt SHP · " + shape.Id;
            else if (cell != null) notice.Text = "Heksagon " + cell.Id + "  ·  IOP " + cell.Iop.ToString("0.00000", Theme.Polish);
            else notice.Text = MapHint;
        }

        private void BeginMapAction(MapAction action, string hint)
        {
            CancelMapAction();
            mapAction = action;
            map.Placing = true;
            cancel.Text = "Anuluj";
            cancel.Visible = true;
            notice.Text = hint;
            map.Focus();
        }

        private void CancelMapAction()
        {
            if (mapAction == MapAction.None && !map.HasMeasurement) return;
            mapAction = MapAction.None;
            map.Placing = false;
            map.SetMeasurement(null, null);
            cancel.Visible = false;
            ShowSelection();
        }

        private void PositionPicked(MapPoint position)
        {
            if (mapAction == MapAction.AddPoint)
            {
                CancelMapAction();
                AddPoint(position);
                return;
            }
            if (mapAction != MapAction.Measure) return;
            var first = map.MeasurementStart;
            if (first == null)
            {
                map.SetMeasurement(position, null);
                map.Placing = true;
                notice.Text = "Kliknij drugi punkt pomiaru.";
                return;
            }
            map.SetMeasurement(first, position);
            mapAction = MapAction.None;
            cancel.Text = "Wyczyść pomiar";
            notice.Text = "Odległość między punktami ≈ " +
                Projection.DistanceMeters(first, position).ToString("N1", Theme.Polish) + " m";
        }

        private bool SavePoints()
        {
            try { store.Write(layers); return true; }
            catch (Exception error)
            {
                MessageBox.Show(this, "Nie udało się zapisać warstw punktowych. " + error.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private void CreateLayer()
        {
            CancelMapAction();
            using (var editor = new EntryDialog(null, null))
            {
                Theme.Apply(editor, darkMode);
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                if (layers.Exists(layer => String.Equals(layer.name, editor.EntryName, StringComparison.CurrentCultureIgnoreCase)))
                {
                    MessageBox.Show(this, "Warstwa o tej nazwie już istnieje.", Text);
                    return;
                }
                layers.Add(new PointLayer
                {
                    name = editor.EntryName, color = ColorTranslator.ToHtml(editor.PointColor),
                    points = new List<MapPoint>(), visible = true
                });
                if (!SavePoints()) { layers.RemoveAt(layers.Count - 1); return; }
                stack.Insert(0, new LayerItem { Points = layers[layers.Count - 1] });
                RefreshLayers(0);
                notice.Text = "Warstwa gotowa. Kliknij „Dodaj punkt” albo „Wpisz współrzędne”.";
            }
        }

        private void AddPoint(MapPoint position)
        {
            var layer = SelectedLayer;
            if (layer == null) return;
            using (var editor = new EntryDialog(layer, position))
            {
                Theme.Apply(editor, darkMode);
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                var point = editor.Position;
                point.name = editor.EntryName.Length > 0 ? editor.EntryName : "Punkt " + (layer.points.Count + 1);
                bool? visible = layer.visible;
                layer.visible = true;
                layer.points.Add(point);
                if (!SavePoints())
                {
                    layer.visible = visible;
                    layer.points.RemoveAt(layer.points.Count - 1);
                    return;
                }
                RefreshLayers(layerList.SelectedIndex);
                notice.Text = "Zapisano punkt „" + point.name + "” w warstwie „" + layer.name + "”.";
            }
        }
    }

    internal sealed class EntryDialog : Form
    {
        private readonly TextBox name = new TextBox();
        private readonly TextBox latitude = new TextBox();
        private readonly TextBox longitude = new TextBox();
        private readonly Label error = Theme.Label("", 10, false);
        public string EntryName { get { return name.Text.Trim(); } }
        public MapPoint Position { get; private set; }
        public Color PointColor { get; private set; }

        public EntryDialog(PointLayer layer, MapPoint position)
        {
            bool point = layer != null;
            AutoScaleMode = AutoScaleMode.Dpi;
            Theme.FixedDialog(this, point ? "Dodaj punkt" : "Nowa warstwa punktowa", 430, point ? 235 : 185);
            Theme.Place(this, Theme.Label(point ? "Warstwa · " + layer.name : "Warstwa na własne punkty", 14, true), 13, 8, 401, 28);
            Theme.Place(this, Theme.Label(point ? "Nazwa punktu (opcjonalna)" : "Nazwa warstwy", 10.5f, false), 13, 43, 401, 19);
            name.MaxLength = point ? 100 : 70;
            Theme.Place(this, name, 13, 64, 402, 24);
            PointColor = Theme.Green;
            if (point)
            {
                Theme.Place(this, Theme.Label("Szerokość φ", 10.5f, false), 13, 100, 189, 19);
                Theme.Place(this, Theme.Label("Długość λ", 10.5f, false), 220, 100, 193, 19);
                Theme.Place(this, latitude, 13, 123, 194, 24);
                Theme.Place(this, longitude, 220, 123, 195, 24);
                if (position != null)
                {
                    latitude.Text = position.lat.ToString("F8", Theme.Polish);
                    longitude.Text = position.lng.ToString("F8", Theme.Polish);
                }
            }
            else
            {
                var color = Theme.Button("Wybierz kolor punktów");
                Theme.Place(this, color, 13, 95, 169, 29);
                var swatch = new Panel { Name = "PointColorPreview", BackColor = PointColor, BorderStyle = BorderStyle.FixedSingle };
                Theme.Place(this, swatch, 192, 99, 22, 22);
                color.Click += (sender, args) =>
                {
                    using (var picker = new ColorDialog { Color = PointColor })
                        if (picker.ShowDialog(this) == DialogResult.OK) swatch.BackColor = PointColor = picker.Color;
                };
            }

            error.ForeColor = Color.Maroon;
            Theme.Place(this, error, 13, point ? 151 : 125, 402, 31);
            int buttonY = point ? 191 : 151;
            Theme.AddSubmit(this, point ? "Zapisz punkt" : "Utwórz warstwę", 285, buttonY, 130, 29, (sender, args) =>
            {
                if (!point && EntryName.Length == 0) { error.Text = "Podaj nazwę warstwy."; return; }
                if (point)
                {
                    double lat, lng;
                    if (!Theme.TryReadNumber(latitude.Text, 85.051128, out lat) ||
                        !Theme.TryReadNumber(longitude.Text, 180, out lng))
                    {
                        error.Text = "Wpisz poprawne współrzędne w stopniach dziesiętnych.";
                        return;
                    }
                    Position = new MapPoint { lat = lat, lng = lng };
                }
                DialogResult = DialogResult.OK;
            });
            Theme.AddCancel(this, 190, buttonY, 86, 29);
        }
    }
}
