// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: the fan curve graph: seven points on a temperature axis, dragged vertically. The y axis is percent of the
// fan's top speed. What the chip reads right now is a dot on the curve with a label above it, so the number the fans
// are following is always legible. Read-only it shows a curve without handles (Auto and Max).
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Ohman {

    public sealed class CurveView : FrameworkElement {
        public int[] Temps = { 30, 40, 50, 60, 70, 80, 90 };
        public int[] Levels = { 18, 20, 24, 30, 38, 48, 57 };
        public int Floor = 18, Ceiling = 57, UserFloor = 0;   // UserFloor > Floor: the lowest level the curve may drive (drawn as a line)
        public bool ReadOnly;
        /// <summary>False where the fans cannot be stopped (FanCurve.CanStop): a point dragged to the bottom lands on Floor, never on 0.</summary>
        public bool CanStop = true;
        public double LiveTemp = double.NaN;
        public int LiveLevel = -1;
        public event Action<int[]> Changed;          // fires while dragging (the caller debounces) and on release
        int drag = -1, hover = -1;
        /// <summary>A point is being dragged: the levels on screen are ahead of anything saved.</summary>
        public bool Dragging { get { return drag >= 0; } }
        const double PlotH = 196, PillH = 20, LabelW = 22, LabelGap = 8, AxisGap = 10, AxisH = 14;
        static Typeface face;
        static readonly Brush GridH = Ui.Brush("#292623"), GridV = Ui.Brush("#211D1A"), Axis = Ui.Brush("#847F7B"),
            Live = Ui.Brush("#847F7B"), Bg = Ui.Brush("#161311"), PillBg = Ui.Brush("#312D2A"), PillFg = Ui.Brush("#EDEAE8");

        protected override Size MeasureOverride(Size a) { return new Size(double.IsInfinity(a.Width) ? 400 : a.Width, PillH + PlotH + AxisGap + AxisH); }
        double X0 { get { return LabelW + LabelGap; } }
        double X1 { get { return ActualWidth - 7; } }
        double X(double t) { return X0 + (t - Temps[0]) / (double)(Temps[Temps.Length - 1] - Temps[0]) * (X1 - X0); }
        double Y(double lvl) { return PillH + PlotH * (1 - lvl / (double)Ceiling); }          // the axis is 0..100 % of top speed
        int LevelAt(double y) { return (int)Math.Round((1 - (y - PillH) / PlotH) * Ceiling); }
        public void Repaint() { InvalidateVisual(); }
        public CurveView() {
            IsVisibleChanged += delegate {
                if (IsVisible) InvalidateVisual();
                else StopPulse();
            };
        }

        // Animate only the halo. Repainting the whole graph for every frame also reshaped all the axis labels.
        EllipseGeometry halo;
        SolidColorBrush haloBrush;
        Pen haloPen;
        static DoubleAnimationUsingKeyFrames Pulse(double from, double to) {
            var animation = new DoubleAnimationUsingKeyFrames {
                Duration = TimeSpan.FromSeconds(2.2), RepeatBehavior = RepeatBehavior.Forever
            };
            Timeline.SetDesiredFrameRate(animation, 30);        // a slow breath, drawn on a 240 Hz panel for as long as the page is open
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.1))));
            return animation;
        }
        void StopPulse() {
            if (halo == null) return;
            halo.BeginAnimation(EllipseGeometry.RadiusXProperty, null);
            halo.BeginAnimation(EllipseGeometry.RadiusYProperty, null);
            haloBrush.BeginAnimation(Brush.OpacityProperty, null);
            halo = null;
            haloBrush = null;
            haloPen = null;
        }
        void DrawPulse(DrawingContext dc, Point center, Color color) {
            if (!IsVisible || !SystemParameters.ClientAreaAnimation) { StopPulse(); return; }
            if (halo == null) {
                halo = new EllipseGeometry();
                haloBrush = new SolidColorBrush();
                haloPen = new Pen(haloBrush, 1.5);
                var radius = Pulse(5, 14);
                halo.BeginAnimation(EllipseGeometry.RadiusXProperty, radius);
                halo.BeginAnimation(EllipseGeometry.RadiusYProperty, radius);
                haloBrush.BeginAnimation(Brush.OpacityProperty, Pulse(80.0 / 255, 0));
            }
            halo.Center = center;
            haloBrush.Color = color;
            dc.DrawGeometry(null, haloPen, halo);
        }

        FormattedText Text(string s, double size, Brush b) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, b, 1.0); }

        protected override void OnRender(DrawingContext dc) {
            if (face == null) face = new Typeface(Ui.MonoFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            Color ac = Ui.Accent.Color;
            var accent = Ui.Accent;
            var gridH = new Pen(GridH, 1);
            var gridV = new Pen(GridV, 1);
            foreach (int pct in new[] { 100, 75, 50, 25, 0 }) {
                double y = Math.Round(Y(Ceiling * pct / 100.0)) + 0.5;
                dc.DrawLine(gridH, new Point(X0, y), new Point(X1, y));
                var ft = Text(pct.ToString(CultureInfo.InvariantCulture), 10, Axis);
                dc.DrawText(ft, new Point(LabelW - ft.Width, Math.Min(PillH + PlotH - ft.Height, Math.Max(PillH, y - ft.Height / 2))));
            }
            for (int i = 0; i < Temps.Length; i++) {
                double x = Math.Round(X(Temps[i])) + 0.5;
                dc.DrawLine(gridV, new Point(x, PillH), new Point(x, PillH + PlotH));
                var ft = Text(Temps[i] + "°", 10.5, Axis);
                double tx = i == 0 ? X0 : i == Temps.Length - 1 ? X1 - ft.Width : x - ft.Width / 2;
                dc.DrawText(ft, new Point(tx, PillH + PlotH + AxisGap));
            }
            // the curve: a flat fill below it, then the line
            var geo = new StreamGeometry();
            using (var g = geo.Open()) {
                g.BeginFigure(new Point(X0, PillH + PlotH), true, true);
                for (int i = 0; i < Temps.Length; i++) g.LineTo(new Point(X(Temps[i]), Y(Levels[i])), false, false);
                g.LineTo(new Point(X1, PillH + PlotH), false, false);
            }
            geo.Freeze();
            dc.DrawGeometry(Ui.Brush(Color.FromArgb(0x1F, ac.R, ac.G, ac.B)), null, geo);
            var linePen = new Pen(accent, 2.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            for (int i = 1; i < Temps.Length; i++) dc.DrawLine(linePen, new Point(X(Temps[i - 1]), Y(Levels[i - 1])), new Point(X(Temps[i]), Y(Levels[i])));
            if (UserFloor > Floor) {
                double y = Math.Round(Y(Math.Min(Ceiling, UserFloor))) + 0.5;
                dc.DrawLine(new Pen(Ui.Brush(Color.FromArgb(0x90, ac.R, ac.G, ac.B)), 1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, new Point(X0, y), new Point(X1, y));
            }
            if (!ReadOnly)
                for (int i = 0; i < Temps.Length; i++) {
                    double r = (i == drag || i == hover) ? 6 : 4.5;
                    dc.DrawEllipse(Bg, new Pen(accent, 2.5), new Point(X(Temps[i]), Y(Levels[i])), r, r);
                }
            // where the chips are right now: a line down the graph, a dot on the curve, and the reading above it
            if (double.IsNaN(LiveTemp) || LiveLevel <= 0) { StopPulse(); return; }
            double lx = Math.Round(X(Math.Max(Temps[0], Math.Min(Temps[Temps.Length - 1], LiveTemp)))) + 0.5;
            double ly = Y(Math.Max(Floor, Math.Min(Ceiling, LiveLevel)));
            dc.DrawLine(new Pen(Live, 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) }, new Point(lx, PillH), new Point(lx, PillH + PlotH));
            DrawPulse(dc, new Point(lx, ly), ac);
            dc.DrawEllipse(accent, new Pen(Ui.Brush("#FCFAF9"), 2), new Point(lx, ly), 4, 4);
            var label = Text((int)Math.Round(LiveTemp) + "° → " + (int)Math.Round(100.0 * LiveLevel / Ceiling) + "%", 10, PillFg);
            double pw = label.Width + 14, px = Math.Max(X0, Math.Min(X1 - pw, lx - pw / 2));
            dc.DrawRoundedRectangle(PillBg, null, new Rect(px, 0, pw, 16), 5, 5);
            dc.DrawText(label, new Point(px + 7, (16 - label.Height) / 2));
        }

        int HandleAt(Point p) {
            if (ReadOnly) return -1;
            for (int i = 0; i < Temps.Length; i++) if (Math.Abs(p.X - X(Temps[i])) <= 13 && Math.Abs(p.Y - Y(Levels[i])) <= 40) return i;
            return -1;
        }
        /// <summary>What Engine.SetCurve will keep (FanCurve.ClampOrOff): 0 is off, 1..Floor-1 is not a speed a fan
        /// holds. A point dragged into that gap goes to off in its lower half and to Floor in its upper half: with
        /// only an exact 0 counting as off, off was the last pixel of a band a third of the plot tall, and owners
        /// asked for a way to set it. Drawn that way while dragging, so the point does not jump on release.</summary>
        int Legal(int lvl) { lvl = Math.Max(0, Math.Min(Ceiling, lvl)); return CanStop && lvl * 2 < Floor ? 0 : Math.Max(Math.Min(Floor, Ceiling), lvl); }
        protected override void OnMouseMove(MouseEventArgs e) {
            var p = e.GetPosition(this);
            if (drag >= 0 && e.LeftButton == MouseButtonState.Pressed) {
                int lvl = Legal(LevelAt(p.Y));
                if (lvl != Levels[drag]) {
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) {                  // shift-drag moves the whole curve
                        int d = lvl - Levels[drag];
                        for (int i = 0; i < Levels.Length; i++) Levels[i] = Legal(Levels[i] + d);
                    } else {
                        Levels[drag] = lvl;
                        for (int i = drag + 1; i < Levels.Length; i++) if (Levels[i] < lvl) Levels[i] = lvl;     // a fan curve never falls as it gets hotter
                        for (int i = drag - 1; i >= 0; i--) if (Levels[i] > lvl) Levels[i] = lvl;
                    }
                    InvalidateVisual();
                    var h = Changed;
                    if (h != null) h((int[])Levels.Clone());
                }
                return;
            }
            int hv = HandleAt(p);
            if (hv != hover) { hover = hv; Cursor = hv >= 0 ? Cursors.Hand : Cursors.Arrow; InvalidateVisual(); }
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
            drag = HandleAt(e.GetPosition(this)); if (drag >= 0) { CaptureMouse(); InvalidateVisual(); }
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
            if (drag >= 0) { drag = -1; ReleaseMouseCapture(); InvalidateVisual(); var h = Changed; if (h != null) h((int[])Levels.Clone()); }
        }
        // Alt+Tab, the Win key or a UAC prompt mid-drag take the capture away without a button-up; left alone, the
        // drag never ended and the page stopped repainting this curve from settings.
        protected override void OnLostMouseCapture(MouseEventArgs e) {
            if (drag >= 0) { drag = -1; InvalidateVisual(); var h = Changed; if (h != null) h((int[])Levels.Clone()); }
            base.OnLostMouseCapture(e);
        }
        protected override void OnMouseLeave(MouseEventArgs e) { if (hover != -1 && drag < 0) { hover = -1; InvalidateVisual(); } }
    }
}
