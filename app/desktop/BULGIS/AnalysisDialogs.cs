using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PsipGis
{
    internal sealed class WeightWindow : Form
    {
        private readonly ComboBox criteria = Theme.MapChoice("Kryterium");
        private readonly TrackBar slider = new TrackBar { Minimum = -100, Maximum = 100, TickFrequency = 20, LargeChange = 10 };
        private readonly Label value = Theme.Label("", 13, true);
        private readonly Label summary = Theme.Label("", 11, false);
        private readonly Label fieldCode = Theme.Label("", 10, false);
        private bool choosing;

        public WeightWindow(IopMap analysis, bool dark, Action updated)
        {
            var weights = analysis.Weights;
            Text = "Analiza wag · H" + analysis.Level;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            Font = new Font("Times New Roman", 11);
            BackColor = Theme.Paper;
            ClientSize = new Size(530, 293);
            Theme.Place(this, Theme.Label("Kryterium BDOT10k", 11, true), 14, 13, 496, 22);
            foreach (string field in weights.Names) criteria.Items.Add(BdotCriterionLabels.Caption(field));
            Theme.Place(this, criteria, 14, 37, 500, 25);
            fieldCode.ForeColor = Theme.Muted;
            Theme.Place(this, fieldCode, 14, 65, 500, 20);
            slider.AccessibleName = "Waga kryterium";
            Theme.Place(this, Theme.Label("−1", 11, false), 14, 102, 26, 25);
            Theme.Place(this, slider, 39, 96, 387, 44);
            Theme.Place(this, Theme.Label("+1", 11, false), 427, 102, 26, 25);
            Theme.Place(this, value, 457, 101, 64, 26);
            Theme.Place(this, summary, 14, 146, 500, 23);
            Theme.Place(this, Theme.Label("IOP to suma iloczynów wartości i wag podzielona przez", 11, false), 14, 175, 500, 20);
            Theme.Place(this, Theme.Label("liczbę kryteriów z niezerową wagą.", 11, false), 14, 195, 500, 20);
            var restore = Theme.Button("Przywróć wagi z bazy");
            var close = Theme.Button("Zamknij");
            Theme.Place(this, restore, 14, 244, 175, 32);
            Theme.Place(this, close, 418, 244, 96, 32);
            close.Click += (sender, args) => Close();
            Action showWeight = () =>
            {
                choosing = true;
                fieldCode.Text = "Pole w bazie · " + BdotCriterionLabels.BaseField(weights.Names[criteria.SelectedIndex]);
                double weight = weights.Current[criteria.SelectedIndex];
                slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, (int)Math.Round(weight * 100)));
                value.Text = weight.ToString("0.00", Theme.Polish);
                int count = Array.FindAll(weights.Current, item => item != 0).Length;
                summary.Text = count == 0 ? "Wszystkie wagi są zerowe. Na mapie IOP = 0." :
                    "Kryteria z niezerową wagą: " + count + " z " + weights.Names.Length;
                choosing = false;
            };
            criteria.SelectedIndexChanged += (sender, args) => showWeight();
            slider.ValueChanged += (sender, args) =>
            {
                if (choosing) return;
                weights.Current[criteria.SelectedIndex] = slider.Value / 100.0;
                analysis.ComputeIop();
                showWeight();
                updated();
            };
            restore.Click += (sender, args) =>
            {
                Array.Copy(weights.Default, weights.Current, weights.Default.Length);
                analysis.ComputeIop();
                showWeight();
                updated();
            };
            criteria.SelectedIndex = 0;
            Theme.Apply(this, dark);
        }
    }

    internal sealed class RangeDialog : Form
    {
        public double[] Range { get; private set; }

        public RangeDialog(double[] initial, bool dark)
        {
            Theme.FixedDialog(this, "Zakres barw IOP", 445, 200);
            string[] labels = { "Czerwony · minimum", "Biały · środek", "Zielony · maksimum" };
            var values = new TextBox[3];
            for (int index = 0; index < values.Length; index++)
            {
                Theme.Place(this, Theme.Label(labels[index], 11, false), 13, 12 + index * 34, 205, 25);
                values[index] = new TextBox { AccessibleName = labels[index], Text = initial[index].ToString("G", Theme.Polish) };
                Theme.Place(this, values[index], 221, 12 + index * 34, 209, 25);
            }
            var error = Theme.Label("", 10, false);
            error.ForeColor = Color.Maroon;
            Theme.Place(this, error, 13, 116, 417, 26);
            var reset = Theme.Button("Przywróć domyślny");
            Theme.Place(this, reset, 13, 155, 147, 31);
            Theme.AddCancel(this, 244, 155, 87, 31);
            reset.Click += (sender, args) => { Range = null; DialogResult = DialogResult.OK; };
            Theme.AddSubmit(this, "Zastosuj", 338, 155, 92, 31, (sender, args) =>
            {
                var range = new double[3];
                for (int index = 0; index < values.Length; index++)
                {
                    if (!Theme.TryReadNumber(values[index].Text, 1, out range[index]) ||
                        (index > 0 && range[index] <= range[index - 1]))
                    {
                        error.Text = "Wpisz rosnące wartości od −1 do +1.";
                        return;
                    }
                }
                Range = range;
                DialogResult = DialogResult.OK;
            });
            Theme.Apply(this, dark);
        }
    }

    internal sealed class AttributeDialog : Form
    {
        public AttributeMatch SelectedMatch { get; private set; }

        public AttributeDialog(string layer, string[] fields, bool dark, Func<string, string, Task<List<AttributeMatch>>> find)
        {
            Theme.FixedDialog(this, "Szukaj w atrybutach", 648, 438);
            var selector = Theme.MapChoice("Atrybut");
            selector.Items.AddRange(fields);
            selector.SelectedIndex = 0;
            var query = new TextBox { MaxLength = 180, AccessibleName = "Szukana wartość" };
            var search = Theme.Button("Szukaj", true);
            var go = Theme.Button("Pokaż obiekt");
            go.Enabled = false;
            var status = Theme.Label("Wybierz pole i wpisz fragment wartości.", 10, false);
            var results = new ListView
            {
                View = View.Details, FullRowSelect = true, MultiSelect = false, GridLines = true,
                HideSelection = false, BackColor = Color.White, ForeColor = Theme.Ink
            };
            results.Columns.Add("Identyfikator obiektu", 187);
            results.Columns.Add("Wartość atrybutu", 414);
            Theme.Place(this, Theme.Label("Atrybut", 11, true), 14, 9, 261, 20);
            Theme.Place(this, Theme.Label("Szukana wartość", 11, true), 280, 9, 260, 20);
            Theme.Place(this, selector, 14, 32, 256, 27);
            Theme.Place(this, query, 280, 32, 267, 26);
            Theme.Place(this, search, 554, 30, 80, 29);
            Theme.Place(this, Theme.Label("Tabela 1. Wyniki wyszukiwania w warstwie „" + layer + "”.", 11, false), 14, 69, 620, 25);
            Theme.Place(this, results, 14, 98, 620, 274);
            Theme.Place(this, status, 14, 385, 465, 30);
            Theme.Place(this, go, 492, 386, 142, 30);
            AcceptButton = search;
            search.Click += async (sender, args) =>
            {
                search.Enabled = selector.Enabled = query.Enabled = false;
                results.Items.Clear();
                go.Enabled = false;
                status.Text = "Wyszukiwanie…";
                try
                {
                    var items = await find(selector.Text, query.Text.Trim());
                    if (IsDisposed) return;
                    int count = Math.Min(500, items.Count);
                    results.BeginUpdate();
                    for (int index = 0; index < count; index++)
                    {
                        var item = new ListViewItem(items[index].Id) { Tag = items[index] };
                        item.SubItems.Add(items[index].Value ?? "");
                        results.Items.Add(item);
                    }
                    results.EndUpdate();
                    status.Text = items.Count > 500 ? "Wyświetlono pierwsze 500 wyników." : "Znalezione obiekty: " + count;
                }
                catch (Exception error) { if (!IsDisposed) status.Text = error.Message; }
                finally { if (!IsDisposed) search.Enabled = selector.Enabled = query.Enabled = true; }
            };
            results.SelectedIndexChanged += (sender, args) => go.Enabled = results.SelectedItems.Count == 1;
            Action select = () =>
            {
                if (results.SelectedItems.Count == 0) return;
                SelectedMatch = (AttributeMatch)results.SelectedItems[0].Tag;
                DialogResult = DialogResult.OK;
            };
            results.DoubleClick += (sender, args) => select();
            go.Click += (sender, args) => select();
            Theme.Apply(this, dark);
            results.ForeColor = Theme.Ink;
        }
    }
}
