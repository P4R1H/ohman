// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: the Battery page. Read-only HP BIOS battery telemetry (health, cycles,
// voltage, temperature, per-cell voltages, capacities, and Adaptive Battery Extender).
// Built in code with the exact styles and helpers shared by OverlayPage, BenchPage and Ui.xaml.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace Ohman {

    sealed class BatteryPage : Grid {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public readonly Grid Head = new Grid { Background = Brushes.Transparent };
        public event Action RefreshClicked;

        readonly TextBlock status = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        readonly Border chargeRow = new Border {
            Margin = new Thickness(0, 24, 0, 0),
            BorderBrush = Ui.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 18)
        };
        readonly Run bigCharge = new Run("--");
        readonly TextBlock subCharge = new TextBlock { Margin = new Thickness(0, 6, 0, 0) };
        readonly Grid hero = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        readonly Run bigHealth = new Run("--"), bigCycles = new Run("--"), bigTemp = new Run("--");
        readonly TextBlock subHealth = new TextBlock { Margin = new Thickness(0, 6, 0, 0) };
        readonly TextBlock subCycles = new TextBlock { Margin = new Thickness(0, 6, 0, 0) };
        readonly TextBlock subTemp = new TextBlock { Margin = new Thickness(0, 6, 0, 0) };

        readonly StackPanel cellsSection = new StackPanel { Margin = new Thickness(0, 22, 0, 0), Visibility = Visibility.Collapsed };
        readonly UniformGrid cellsGrid = new UniformGrid { Rows = 1, Margin = new Thickness(0, 10, 0, 0) };
        readonly StackPanel detailsSection = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
        readonly StackPanel detailsRows = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };

        readonly TextBlock valDesign, valFull;
        readonly Border rowOptimizer;
        readonly TextBlock valOptimizer;

        readonly TextBlock foot = new TextBlock();
        readonly TextBlock btnRefresh = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        readonly ScrollViewer scrollView;

        public BatteryPage() {
            Margin = new Thickness(24, 24, 24, 20);
            Visibility = Visibility.Collapsed;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = new TextBlock { Text = L.T("Battery") };
            title.SetResourceReference(StyleProperty, "Title");
            status.SetResourceReference(StyleProperty, "Mono");
            Head.Children.Add(title);
            Head.Children.Add(status);
            Add(Head, 0);

            var body = new StackPanel();
            BuildChargeHero();
            body.Children.Add(chargeRow);
            BuildHero();
            body.Children.Add(hero);

            var cellsLabel = Ink.Label(L.T("CELLS"));
            cellsLabel.HorizontalAlignment = HorizontalAlignment.Left;
            cellsSection.Children.Add(cellsLabel);
            cellsSection.Children.Add(cellsGrid);
            body.Children.Add(cellsSection);

            var detailsLabel = Ink.Label(L.T("PACK"));
            detailsLabel.HorizontalAlignment = HorizontalAlignment.Left;
            detailsSection.Children.Add(detailsLabel);

            // Keep the core capacity rows in place from the first frame so navigating to Battery never shrinks then expands.
            detailsRows.Children.Add(DetailRow(L.T("Design capacity"), "--", true, out valDesign));
            detailsRows.Children.Add(DetailRow(L.T("Full charge"), "--", false, out valFull));
            rowOptimizer = DetailRow(L.T("Adaptive Battery Optimizer"), "--", false, out valOptimizer);
            rowOptimizer.Visibility = Visibility.Collapsed;
            detailsRows.Children.Add(rowOptimizer);

            detailsSection.Children.Add(detailsRows);
            body.Children.Add(detailsSection);

            scrollView = new ScrollViewer {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false
            };
            Add(scrollView, 1);

            var footGrid = new Grid();
            foot.SetResourceReference(StyleProperty, "MonoFoot");
            foot.Text = L.T("Read-only BIOS WMI");
            btnRefresh.SetResourceReference(StyleProperty, "Link");
            btnRefresh.Text = L.T("Refresh");
            btnRefresh.MouseLeftButtonUp += delegate { var h = RefreshClicked; if (h != null) h(); };
            footGrid.Children.Add(foot);
            footGrid.Children.Add(btnRefresh);
            var footWrap = new Border {
                Margin = new Thickness(0, 20, 0, 0),
                BorderBrush = Ui.Line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 14, 0, 0),
                Child = footGrid
            };
            Add(footWrap, 2);

            subCharge.Text = L.T("Battery level");
            subHealth.Text = L.T("Effective capacity");
            subCycles.Text = L.T("Charge cycles");
            subTemp.Text = L.T("Battery pack");
            SetLoading();
        }

        void Add(UIElement e, int row) { SetRow(e, row); Children.Add(e); }

        void BuildChargeHero() {
            subCharge.SetResourceReference(StyleProperty, "Cap");
            chargeRow.Child = MetricBlock(bigCharge, "%", 42, 46, 18, subCharge, new Thickness(0));
        }

        void BuildHero() {
            hero.ColumnDefinitions.Add(new ColumnDefinition());
            hero.ColumnDefinitions.Add(new ColumnDefinition());
            hero.ColumnDefinitions.Add(new ColumnDefinition());

            subHealth.SetResourceReference(StyleProperty, "Cap");
            subCycles.SetResourceReference(StyleProperty, "Cap");
            subTemp.SetResourceReference(StyleProperty, "Cap");

            var c0 = MetricBlock(bigHealth, "%", 30, 34, 14, subHealth, new Thickness(0, 0, 10, 0));
            SetColumn(c0, 0); hero.Children.Add(c0);

            var c1 = MetricBlock(bigCycles, "", 30, 34, 14, subCycles, new Thickness(10, 0, 10, 0));
            SetColumn(c1, 1); hero.Children.Add(c1);

            var c2 = MetricBlock(bigTemp, "°C", 30, 34, 14, subTemp, new Thickness(10, 0, 0, 0));
            SetColumn(c2, 2); hero.Children.Add(c2);
        }

        static StackPanel MetricBlock(Run big, string unit, double fontSize, double lineHeight, double unitSize, TextBlock sub, Thickness margin) {
            var sp = new StackPanel { Margin = margin };
            var tb = new TextBlock { FontSize = fontSize, LineHeight = lineHeight };
            tb.SetResourceReference(StyleProperty, "Big");
            tb.Inlines.Add(big);
            if (!string.IsNullOrEmpty(unit))
                tb.Inlines.Add(new Run(unit) { FontSize = unitSize, FontWeight = FontWeights.Normal, Foreground = Ui.Sub });
            sp.Children.Add(tb);
            sp.Children.Add(sub);
            return sp;
        }

        static Border DetailRow(string label, string value, bool first, out TextBlock valBlock) {
            var g = new Grid { MinHeight = 26 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var t = new TextBlock { Text = label, Margin = new Thickness(0, 0, 12, 0) };
            t.SetResourceReference(StyleProperty, "Row");

            valBlock = Ink.Mono(12.5, Ui.TextB);
            valBlock.Text = value;
            valBlock.TextAlignment = TextAlignment.Right;
            valBlock.HorizontalAlignment = HorizontalAlignment.Right;
            SetColumn(valBlock, 1);

            g.Children.Add(t);
            g.Children.Add(valBlock);
            return new Border {
                BorderBrush = first ? Brushes.Transparent : Ui.Brush("#272320"),
                BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0),
                Padding = new Thickness(0, 8, 0, 8),
                Child = g
            };
        }

        public void SetLoading() {
            status.Text = L.T("reading...");
            btnRefresh.IsEnabled = false;
            btnRefresh.Opacity = 0.45;
        }

        /// <summary>Updates the page in place and returns true only if visible section/row layout changed.</summary>
        public bool Show(BatteryHealth h) {
            btnRefresh.IsEnabled = true;
            btnRefresh.Opacity = 1;
            if (h == null) h = new BatteryHealth();

            Visibility wasCells = cellsSection.Visibility;
            Visibility wasOpt = rowOptimizer.Visibility;

            if (h.HasPowerStatus && h.ChargePercent >= 0) {
                bigCharge.Text = h.ChargePercent.ToString(Inv);
                string state;
                if (h.OnBattery)
                    state = h.Valid && h.CurrentMa < 0 ? L.T("On battery · discharging") : L.T("On battery");
                else if (h.Valid && h.CurrentMa > 0)
                    state = L.T("Plugged in · charging");
                else if (h.ChargePercent >= 100)
                    state = L.T("Plugged in · fully charged");
                else
                    state = L.T("Plugged in");
                subCharge.Text = state;
                status.Text = h.OnBattery ? L.T("on battery") : L.T("plugged in");
            } else if (h.HasPowerStatus) {
                bigCharge.Text = "--";
                subCharge.Text = h.OnBattery ? L.T("On battery") : L.T("Plugged in");
                status.Text = h.OnBattery ? L.T("on battery") : L.T("plugged in");
            } else {
                bigCharge.Text = "--";
                subCharge.Text = L.T("Battery level");
                status.Text = "";
            }

            if (h.Valid) {
                bigHealth.Text = double.IsNaN(h.HealthPercent) ? "--" : h.HealthPercent.ToString("0.0", Inv);
                subHealth.Text = L.T("Effective capacity");

                bigCycles.Text = h.CycleCount >= 0 ? h.CycleCount.ToString(Inv) : "--";
                subCycles.Text = L.T("Charge cycles");

                bigTemp.Text = double.IsNaN(h.TemperatureC) ? "--" : h.TemperatureC.ToString("0.#", Inv);
                subTemp.Text = L.T("Battery pack");

                valDesign.Text = h.DesignCapacityMah > 0 ? FormatCapacity(h.DesignCapacityWh, h.DesignCapacityMah) : "--";
                valFull.Text = h.FullChargeCapacityMah > 0 ? FormatCapacity(h.FullChargeCapacityWh, h.FullChargeCapacityMah) : "--";
            } else {
                bigHealth.Text = "--";
                subHealth.Text = L.T("Effective capacity");
                bigCycles.Text = "--";
                subCycles.Text = L.T("Charge cycles");
                bigTemp.Text = "--";
                subTemp.Text = L.T("Battery pack");
                valDesign.Text = "--";
                valFull.Text = "--";
            }

            // Cells: show only when at least one cell voltage is non-zero.
            cellsGrid.Children.Clear();
            int nonZeroCells = 0;
            if (h.Valid && h.CellVoltagesMv != null) {
                for (int i = 0; i < h.CellVoltagesMv.Length; i++) {
                    if (h.CellVoltagesMv[i] <= 0) continue;
                    nonZeroCells++;
                    var cell = new Border {
                        Background = Ui.Sunken,
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(8, 7, 8, 7),
                        Margin = new Thickness(nonZeroCells == 1 ? 0 : 6, 0, 0, 0)
                    };
                    var sp = new StackPanel();
                    var v = Ink.Mono(12.5, Ui.TextB);
                    v.Text = (h.CellVoltagesMv[i] / 1000.0).ToString("0.00", Inv) + " V";
                    var lbl = Ink.Mono(10, Ui.Desc);
                    lbl.Text = L.F("Cell {0}", i + 1);
                    lbl.Margin = new Thickness(0, 2, 0, 0);
                    sp.Children.Add(v);
                    sp.Children.Add(lbl);
                    cell.ToolTip = h.CellVoltagesMv[i].ToString(Inv) + " mV";
                    cell.Child = sp;
                    cellsGrid.Children.Add(cell);
                }
            }
            cellsSection.Visibility = nonZeroCells > 0 ? Visibility.Visible : Visibility.Collapsed;

            // Optional Adaptive Battery Optimizer row (gracefully omitted when not exposed).
            string opt = FormatOptimizer(h.AdaptiveExtenderStatus, h.AdaptiveExtender);
            bool hasOpt = !string.IsNullOrEmpty(opt);
            valOptimizer.Text = hasOpt ? opt : "--";
            rowOptimizer.Visibility = hasOpt ? Visibility.Visible : Visibility.Collapsed;

            foot.Text = h.IsDemo
                ? L.T("Simulated hardware")
                : (!h.Valid ? L.T("BIOS battery telemetry unavailable")
                : (h.ReadAt > DateTime.MinValue ? L.F("Updated {0}", h.ReadAt.ToString("HH:mm:ss", Inv)) : L.T("Read-only BIOS WMI")));

            return cellsSection.Visibility != wasCells
                || rowOptimizer.Visibility != wasOpt;
        }

        static string FormatOptimizer(string status, string setting) {
            string st = string.IsNullOrEmpty(status) ? "" : status.Trim();
            string sg = string.IsNullOrEmpty(setting) ? "" : setting.Trim();
            if (sg.Equals("Enable", StringComparison.OrdinalIgnoreCase)) sg = "Enabled";
            else if (sg.Equals("Disable", StringComparison.OrdinalIgnoreCase)) sg = "Disabled";
            if (st.Length > 0 && sg.Length > 0) return st + " / " + sg;
            return st.Length > 0 ? st : sg;
        }

        static string FormatCapacity(double wh, int mah) {
            if (wh > 0) return Ink.F1(wh) + " Wh · " + mah.ToString(Inv) + " mAh";
            return mah.ToString(Inv) + " mAh";
        }

        public double Fit(double avail) {
            Height = double.NaN;
            Measure(new Size(398, double.PositiveInfinity));
            double natural = Math.Ceiling(DesiredSize.Height), cap = Math.Max(360, avail);
            Height = Math.Min(natural, cap) - Margin.Top - Margin.Bottom;
            return Math.Min(natural, cap);
        }
    }
}
