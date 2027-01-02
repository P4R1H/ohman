// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: the in-game overlay. OverlayView draws the numbers, OverlayWindow puts them over the game,
// OverlayHost decides when, and OverlayPage is where the owner says how. The page draws with the same view the game gets,
// and while it is open the real window is on the screen too, where it will be in a game.
//
// What it costs the game is the design: a small window that is only a window (nothing is loaded into the game),
// repainted once a second and only when a number changed, drawn by the processor so it asks nothing of the GPU the
// game is using, and no timer, no trace and no window at all while there is no game in front.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace Ohman {

    /// <summary>Everything the overlay can show, at one moment.</summary>
    sealed class OverlayData {
        public bool Game;                                    // a game is in front: without one there are no frames to talk about
        public bool Blank;                                   // no game, but asked for with nothing else picked: the frame numbers read "--"
        public FrameWindow.Reading Frames = new FrameWindow.Reading();
        public SensorSnapshot S = new SensorSnapshot();
        public int[] Fans;
        public int RpmPerLevel, FanCeiling;
        public Color Accent = Ui.BalColor;                   // the mode's colour
        public double WarnAt = 90, HotAt = 95;
        public DateTime Now = DateTime.Now;
    }

    // ================================================================== the numbers ===============================
    /// <summary>The overlay's content, drawn in one pass. Fields keep the width of their widest usual value, so the
    /// panel does not breathe while the numbers move.</summary>
    sealed class OverlayView : FrameworkElement {
        OverlayLook look = new OverlayLook();
        OverlayData data = new OverlayData();
        string shown = "";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Brush Value = Ui.Brush("#F4F1EF"), Dim = Ui.Brush("#B5B0AC"), Label = Ui.Brush("#9A9591"), CpuB = Ui.Brush(Ink.Cpu), GpuB = Ui.Brush(Ink.Gpu),
            Rule = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), WarnB = Ui.Brush("#F9A04A"), HotB = Ui.Brush("#FF7A6E");
        Typeface bold, plain, mono;

        /// <summary>True when what is on screen changed: the window repaints for nothing less.</summary>
        public bool Set(OverlayLook l, OverlayData d) {
            look = l; data = d;
            string now = Key();
            if (now == shown) return false;
            shown = now;
            InvalidateMeasure();
            InvalidateVisual();
            return true;
        }
        string Key() {
            var sb = new System.Text.StringBuilder();
            sb.Append(look.Layout).Append('|').Append((int)look.Show).Append('|').Append(data.Accent).Append('|');
            foreach (var row in Rows()) foreach (Piece p in row) sb.Append(p.Text).Append(p.Ink).Append(',');
            if (Head(OverlayItem.Fps)) sb.Append(Ink.F0(Fps));
            if (Head(OverlayItem.Low)) sb.Append('/').Append(Ink.F0(data.Frames.Low));
            if (Head(OverlayItem.FrameTime)) { sb.Append('/').Append(Ink.F1(data.Frames.Ms)); if (data.Frames.Graph != null) foreach (float v in data.Frames.Graph) sb.Append((int)(v * 10)).Append(' '); }
            return sb.ToString();
        }
        bool Head(OverlayItem i) { return (data.Game || data.Blank) && look.Has(i); }
        double Fps { get { return data.Frames.Fps > 0 ? data.Frames.Fps : double.NaN; } }

        // ---------- the pieces ----------
        enum Kind { Label, Value, Dim }
        sealed class Piece {
            public Kind Kind; public string Text, Room; public Brush Ink;
            public Piece(Kind k, string text, string room, Brush ink) { Kind = k; Text = text; Room = room; Ink = ink; }
        }
        static Piece L(string t, Brush b) { return new Piece(Kind.Label, t, null, b); }
        static Piece V(string t, string room, Brush b) { return new Piece(Kind.Value, t, room, b); }
        static Piece D(string t, string room) { return new Piece(Kind.Dim, t, room, Dim); }
        Brush Heat(double t) { return double.IsNaN(t) || t < data.WarnAt ? Value : t < data.HotAt ? WarnB : HotB; }

        /// <summary>One row for each part of the machine: a label, the number that matters, then the quieter ones. A number
        /// this machine does not report is left out; a row the owner asked for and nothing answers says "--".</summary>
        List<List<Piece>> Rows() {
            var rows = new List<List<Piece>>();
            SensorSnapshot s = data.S;
            bool clocks = look.Has(OverlayItem.Clocks);
            if (look.Has(OverlayItem.Cpu)) {
                var r = new List<Piece> { L("CPU", CpuB), V(Ink.F0(s.CpuTemp) + "°", "00°", Heat(s.CpuTemp)) };
                if (clocks && !double.IsNaN(s.CpuMhz) && s.CpuMhz > 0) r.Add(D(Ink.F1(s.CpuMhz / 1000) + " GHz", "0.0 GHz"));
                if (!double.IsNaN(s.CpuWatts)) r.Add(D(Ink.F0(s.CpuWatts) + " W", "00 W"));
                if (!double.IsNaN(s.CpuLoad)) r.Add(D(Ink.F0(s.CpuLoad) + "%", "00%"));
                rows.Add(r);
            }
            if (look.Has(OverlayItem.Gpu)) {
                var r = new List<Piece> { L("GPU", GpuB) };
                if (s.GpuAsleep) r.Add(D("asleep", null));
                else {
                    r.Add(V(Ink.F0(s.GpuTemp) + "°", "00°", Heat(s.GpuTemp)));
                    if (clocks && !double.IsNaN(s.GpuMhz)) r.Add(D(Ink.F1(s.GpuMhz / 1000) + " GHz", "0.0 GHz"));
                    if (!double.IsNaN(s.GpuWatts)) r.Add(D(Ink.F0(s.GpuWatts) + " W", "000 W"));
                    if (!double.IsNaN(s.GpuLoad)) r.Add(D(Ink.F0(s.GpuLoad) + "%", "00%"));
                }
                rows.Add(r);
            }
            if (look.Has(OverlayItem.Fans)) {
                var r = new List<Piece> { L("FAN", Label) };
                int[] f = data.Fans;
                bool rpm = data.RpmPerLevel > 0;
                if (f == null || f.Length < 2 || (f[0] < 0 && f[1] < 0)) r.Add(V("--", null, Value));
                else {
                    int hi = Math.Max(f[0], f[1]);
                    r.Add(V(rpm ? (hi * data.RpmPerLevel).ToString(Inv) : (100 * hi / Math.Max(1, data.FanCeiling)).ToString(Inv) + "%", rpm ? "0000" : "00%", Value));
                    if (rpm) r.Add(D("rpm", null));
                }
                rows.Add(r);
            }
            if (look.Has(OverlayItem.Ram)) rows.Add(Memory("RAM", s.RamUsed, s.RamTotal));
            if (look.Has(OverlayItem.Vram)) rows.Add(Memory("VRAM", s.GpuMemUsed, s.GpuMemTotal));
            if (look.Has(OverlayItem.Battery)) {
                bool known = s.BatteryPercent >= 0 && s.BatteryPercent <= 100;
                var r = new List<Piece> { L("BAT", Label), V(known ? s.BatteryPercent.ToString(Inv) + "%" : "--", "00%", known && s.OnBattery && s.BatteryPercent <= 20 ? WarnB : Value) };
                if (known) r.Add(D(s.OnBattery ? "in use" : "plugged in", null));
                rows.Add(r);
            }
            if (look.Has(OverlayItem.Time)) rows.Add(new List<Piece> { L("TIME", Label), V(data.Now.ToString("t", CultureInfo.CurrentCulture), null, Value) });
            return rows;
        }
        static List<Piece> Memory(string name, double used, double total) {
            var r = new List<Piece> { L(name, Label), V(Ink.F1(used), used >= 10 ? "00.0" : "0.0", Value) };
            r.Add(D(double.IsNaN(total) ? "GB" : "of " + Math.Ceiling(total - 0.3).ToString("0", Inv) + " GB", null));
            return r;
        }

        // ---------- text ----------
        static double SizeOf(Kind k) { return k == Kind.Label ? 10.5 : k == Kind.Value ? 14.5 : 13; }
        FormattedText Text(string t, Typeface f, double size, Brush b) { return new FormattedText(t, Inv, FlowDirection.LeftToRight, f, size, b, 1.0); }
        /// <summary>Text on a baseline; returns how far it moved the pen. Nothing is drawn without a context, only measured.</summary>
        double Put(DrawingContext dc, double x, double baseline, string t, Typeface f, double size, Brush b, double tracking) {
            if (tracking <= 0) {
                var one = Text(t, f, size, b);
                if (dc != null) dc.DrawText(one, new Point(x, baseline - one.Baseline));
                return one.WidthIncludingTrailingWhitespace;
            }
            double w = 0;
            foreach (char c in t) { var g = Text(c.ToString(), f, size, b); if (dc != null) dc.DrawText(g, new Point(x + w, baseline - g.Baseline)); w += g.WidthIncludingTrailingWhitespace + tracking; }
            return w - tracking;
        }
        double Put(DrawingContext dc, double x, double baseline, Piece p) {
            Typeface f = p.Kind == Kind.Label ? mono : p.Kind == Kind.Value ? bold : plain;
            double size = SizeOf(p.Kind), tr = p.Kind == Kind.Label ? 0.7 : 0, w = Put(dc, x, baseline, p.Text, f, size, p.Ink, tr);
            return p.Room == null ? w : Math.Max(w, Put(null, 0, 0, p.Room, f, size, p.Ink, tr));
        }
        double Width(Piece p) { return Put(null, 0, 0, p); }
        void Faces() {
            if (bold != null) return;
            bold = new Typeface(Ui.UiFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            plain = new Typeface(Ui.UiFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            mono = new Typeface(Ui.MonoFont, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        }

        protected override Size MeasureOverride(Size a) { Faces(); return look.Layout == OverlayLook.Line ? LayLine(null) : LayCard(null); }
        protected override void OnRender(DrawingContext dc) { Faces(); if (look.Layout == OverlayLook.Line) LayLine(dc); else LayCard(dc); }

        // ---------- Line: one slim strip ----------
        const double LineH = 34;
        Size LayLine(DrawingContext dc) {
            const double pad = 14, base_ = 22, gap = 12;
            double x = pad;
            // the mark, in the mode's colour: the same diamond as everywhere else in Ohman
            if (dc != null) {
                var d = new StreamGeometry();
                using (var c = d.Open()) { c.BeginFigure(new Point(x + 4.5, LineH / 2 - 4.5), true, true); c.PolyLineTo(new[] { new Point(x + 9, LineH / 2), new Point(x + 4.5, LineH / 2 + 4.5), new Point(x, LineH / 2) }, false, false); }
                dc.DrawGeometry(Ui.Brush(data.Accent), null, d);
            }
            x += 9;
            bool first = true;
            Action start = delegate {
                x += gap;
                if (!first) { if (dc != null) dc.DrawRectangle(Rule, null, new Rect(Math.Round(x), 10, 1, LineH - 20)); x += 1 + gap; }
                first = false;
            };
            if (Head(OverlayItem.Fps)) { start(); x += Put(dc, x, base_, V(Ink.F0(Fps), "000", Value)) + 6; x += Put(dc, x, base_, L("FPS", Label)); }
            if (Head(OverlayItem.Low)) { start(); x += Put(dc, x, base_, L("1%", Label)) + 7; x += Put(dc, x, base_, V(Ink.F0(data.Frames.Low), "000", Value)); }
            if (Head(OverlayItem.FrameTime)) { start(); Graph(dc, new Rect(x, 9, 74, LineH - 18)); x += 74 + 8; x += Put(dc, x, base_, D(Ink.F1(data.Frames.Ms) + " ms", "00.0 ms")); }
            foreach (var row in Rows()) {
                start();
                for (int i = 0; i < row.Count; i++) { if (i > 0) x += i == 1 ? 7 : 8; x += Put(dc, x, base_, row[i]); }
            }
            return new Size(Math.Ceiling(x + pad), LineH);
        }

        // ---------- Card: the FPS big, the rest in quiet rows ----------
        const double RowH = 21;
        Size LayCard(DrawingContext dc) {
            const double pad = 16;
            var rows = Rows();
            // The columns, each as wide as its widest entry, right-aligned; the last two are always the same two things
            // (watts, then load), so the eye finds them in the same place in both rows.
            double labelW = 0, valueW = 0;
            var cols = new List<double>();                     // from the right edge inwards
            foreach (var r in rows) {
                labelW = Math.Max(labelW, Width(r[0]));
                if (r.Count > 1 && r[1].Kind == Kind.Value) valueW = Math.Max(valueW, Width(r[1]));
                if (Tabular(r)) for (int i = 2; i < r.Count; i++) { int k = r.Count - 1 - i; while (cols.Count <= k) cols.Add(0); cols[k] = Math.Max(cols[k], Width(r[i])); }
            }
            double need = labelW + 12 + valueW;
            foreach (double c in cols) need += 14 + c;
            double inner = Math.Max(need, 176), y = 12;
            bool fps = Head(OverlayItem.Fps), low = Head(OverlayItem.Low), ft = Head(OverlayItem.FrameTime);
            if (fps || low) {
                double b = y + 34;
                string big = Ink.F0(fps ? Fps : data.Frames.Low);
                double w = Put(dc, pad - 2, b, big, bold, 42, Value, 0);
                Put(dc, pad - 2 + w + 5, b, fps ? "fps" : "1% low", plain, 13, Dim, 0);
                if (fps && low) RightPair(dc, pad + inner, b - (ft ? 18 : 0), Ink.F0(data.Frames.Low), "1% low");
                if (ft) RightPair(dc, pad + inner, b, Ink.F1(data.Frames.Ms), "ms");
                y = b + (ft ? 11 : 8);
            } else if (ft) { RightPair(dc, pad + inner, y + 12, Ink.F1(data.Frames.Ms), "ms"); Put(dc, pad, y + 12, "FRAME TIME", mono, 10.5, Label, 0.7); y += 22; }
            if (ft) { Graph(dc, new Rect(pad, y, inner, 26)); y += 26 + 8; }
            if (rows.Count > 0) {
                if (fps || low || ft) { y += 3; if (dc != null) dc.DrawRectangle(Rule, null, new Rect(pad, y, inner, 1)); y += 7; }
                foreach (var r in rows) {
                    double b = y + 15;
                    Put(dc, pad, b, r[0]);
                    double x = pad + labelW + 12;
                    if (r.Count > 1) x += Put(dc, x, b, r[1]);
                    if (Tabular(r)) {
                        double right = pad + inner;
                        for (int i = r.Count - 1; i >= 2; i--) { int k = r.Count - 1 - i; Put(dc, right - Put(null, 0, 0, r[i].Text, plain, SizeOf(Kind.Dim), Dim, 0), b, r[i].Text, plain, SizeOf(Kind.Dim), r[i].Ink, 0); right -= cols[k] + 14; }
                    } else if (r.Count > 2) { string t = r[2].Text; Put(dc, pad + inner - Put(null, 0, 0, t, plain, SizeOf(Kind.Dim), Dim, 0), b, t, plain, SizeOf(Kind.Dim), Dim, 0); }
                    y += RowH;
                }
            }
            return new Size(Math.Ceiling(inner + 2 * pad), Math.Ceiling(y + 11));
        }
        static bool Tabular(List<Piece> r) { return r[0].Text == "CPU" || r[0].Text == "GPU"; }
        void RightPair(DrawingContext dc, double right, double baseline, string v, string unit) {
            double u = Put(null, 0, 0, unit, plain, 12.5, Dim, 0), n = Put(null, 0, 0, v, bold, 14.5, Value, 0);
            Put(dc, right - u, baseline, unit, plain, 12.5, Dim, 0);
            Put(dc, right - u - 5 - n, baseline, v, bold, 14.5, Value, 0);
        }

        /// <summary>The last ten seconds of frame times, the slowest frame of each slice. A steady game is a flat line near
        /// the bottom, and a hitch stands up out of it. The scale follows the usual frame, so flat looks the same at 40 fps as at 200.</summary>
        void Graph(DrawingContext dc, Rect r) {
            float[] g = data.Frames.Graph;
            if (dc == null) return;
            var known = new List<float>();
            if (g != null) foreach (float v in g) if (!float.IsNaN(v)) known.Add(v);
            if (known.Count < 2) { dc.DrawRectangle(Rule, null, new Rect(r.X, r.Bottom - 3, r.Width, 1)); return; }
            known.Sort();
            double mid = known[known.Count / 2], lo = mid * 0.55, hi = Math.Max(mid * 2.6, Math.Min(known[known.Count - 1], mid * 6));
            var line = new StreamGeometry();
            using (var c = line.Open()) {
                bool open = false;
                for (int i = 0; i < g.Length; i++) {
                    if (float.IsNaN(g[i])) { open = false; continue; }
                    var p = new Point(r.X + r.Width * i / (g.Length - 1), r.Bottom - Math.Max(0, Math.Min(1, (g[i] - lo) / (hi - lo))) * r.Height);
                    if (!open) { c.BeginFigure(p, false, false); open = true; } else c.LineTo(p, true, true);
                }
            }
            dc.DrawGeometry(null, new Pen(Ui.Brush(Ui.Mix(data.Accent, Colors.White, 0.12)), 1.4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
        }
    }

    /// <summary>The view on its panel. At 0 the panel is gone and the text carries a shadow of its own instead.</summary>
    sealed class OverlayPanel : Border {
        readonly OverlayView view = new OverlayView();
        int shade = -1, layout = -1;
        public OverlayPanel() { Child = view; IsHitTestVisible = false; TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale); TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal); }
        public static readonly double[] Scales = { 0.85, 1.0, 1.25 };
        public bool Set(OverlayLook l, OverlayData d) {
            bool changed = view.Set(l, d);
            if (l.Shade != shade || l.Layout != layout) {
                shade = l.Shade; layout = l.Layout;
                CornerRadius = new CornerRadius(l.Layout == OverlayLook.Line ? 17 : 14);
                Background = Ui.Brush(Color.FromArgb((byte)Math.Round(shade * 2.55), 0x0F, 0x0D, 0x0B));
                view.Effect = shade >= 45 ? null : new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.95 };
                changed = true;
            }
            return changed;
        }
    }

    // ================================================================== over the game =============================
    sealed class OverlayWindow : Window {
        readonly OverlayPanel panel = new OverlayPanel();
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        IntPtr h;
        int hiddenFrom = -1;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int val);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Games.RECT r);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        static readonly IntPtr TopMost = new IntPtr(-1);
        const uint NoSize = 0x1, NoMove = 0x2, NoZ = 0x4, NoActivate = 0x10, NoOwnerZ = 0x200;

        public OverlayWindow() {
            Title = Program.AppName + " overlay";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            Focusable = false; IsHitTestVisible = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            Left = -10000; Top = -10000;
            panel.LayoutTransform = scale;
            Content = panel;
            SourceInitialized += delegate {
                h = new WindowInteropHelper(this).Handle;
                // Never takes the focus, never in Alt-Tab, and every click goes through to the game.
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000);          // TRANSPARENT | TOOLWINDOW | NOACTIVATE
                // Drawn by the processor. It is a few thousand pixels once a second, and the GPU has a game to run.
                var s = HwndSource.FromHwnd(h);
                if (s != null && s.CompositionTarget != null) s.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
            };
        }
        /// <summary>Put these numbers over the window the owner is looking at.</summary>
        /// <param name="behind">Ohman's own window while its Overlay page is open, else none: there it is shown under it, not over it.</param>
        public void Display(OverlayLook l, OverlayData d, IntPtr over, IntPtr behind) {
            var screen = WF.Screen.FromHandle(behind != IntPtr.Zero ? behind : over);
            // A game owns its whole screen; on the desktop the taskbar keeps its place.
            SD.Rectangle area = d.Game && behind == IntPtr.Zero ? screen.Bounds : screen.WorkingArea;
            double s = OverlayPanel.Scales[Math.Max(0, Math.Min(2, l.Size))];
            panel.Set(l, d);
            if (scale.ScaleX != s) scale.ScaleX = scale.ScaleY = s;
            if (!IsVisible) Show();
            int hide = l.Private ? 1 : 0;
            if (hide != hiddenFrom) { hiddenFrom = hide; if (!SetWindowDisplayAffinity(h, l.Private ? 0x11u : 0u)) Log.Write("overlay: hiding from capture failed, error " + Marshal.GetLastWin32Error()); }   // WDA_EXCLUDEFROMCAPTURE
            UpdateLayout();
            // Another topmost window (the Game Bar, a launcher's toast) can land above it.
            IntPtr above = GetWindow(h, 3);
            if (above != behind) SetWindowPos(h, behind != IntPtr.Zero ? behind : TopMost, 0, 0, 0, 0, NoMove | NoSize | NoActivate | NoOwnerZ);
            // Twice when it changes screens: the first move can change the scale, and with it the size the second one needs.
            for (int pass = 0; pass < 2; pass++) if (!Place(area, l.Spot)) break;
        }
        /// <summary>True when it had to move.</summary>
        bool Place(SD.Rectangle a, int spot) {
            Games.RECT r;
            if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return false;
            int w = r.Right - r.Left, t = r.Bottom - r.Top, m = Math.Max(8, a.Height / 72), col = spot % 3;        // 15 px at 1080p, 20 at 1440p
            int x = col == 0 ? a.Left + m : col == 1 ? a.Left + (a.Width - w) / 2 : a.Right - m - w;
            int y = spot < 3 ? a.Top + m : a.Bottom - m - t;
            x = Math.Max(a.Left, x);                                                                               // everything switched on, on a small screen: the start of the strip wins
            if (x == r.Left && y == r.Top) return false;
            SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, NoSize | NoActivate | NoOwnerZ | NoZ);
            UpdateLayout();
            return true;
        }
        public void Off() { if (IsVisible) Hide(); }
    }

    /// <summary>When the overlay is up, and what is in it. Everything here is on the window's thread except the read of
    /// the frame counter. Windows says when another window comes to the front, so with the desktop or a browser there
    /// nothing runs at all.</summary>
    sealed class OverlayHost : IDisposable {
        readonly Func<OverlayData> gather;                    // the sensors and the mode, from the window
        readonly Dispatcher ui;
        readonly FrameMeter meter = new FrameMeter();
        readonly DispatcherTimer tick;
        readonly HashSet<string> asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);      // shown there by the hotkey: a game nobody listed
        readonly Dictionary<int, string> stems = new Dictionary<int, string>();
        readonly int self = Process.GetCurrentProcess().Id;
        OverlayLook look;
        OverlayWindow window;
        IntPtr hook, over;                                    // over: the window the overlay belongs to right now
        IntPtr page;                                          // Ohman's window while its Overlay page is open
        int front;                                            // whose window was in front at the last look
        int game, steady;                                     // the game's pid, and for how many seconds it has been drawing
        bool confirmed, held, reading, disposed;
        bool pinned;                                          // the shortcut brought it up with no game in front: everywhere until the next press
        delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
        readonly WinEvent onFront;
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent cb, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);

        public OverlayHost(OverlayLook l, Dispatcher d, Func<OverlayData> g) {
            look = l; ui = d; gather = g;
            onFront = delegate { if (!disposed) Check(); };
            tick = new DispatcherTimer(DispatcherPriority.Background, d) { Interval = TimeSpan.FromSeconds(1) };
            tick.Tick += delegate { Check(); };
        }
        /// <summary>It is on screen, or about to be: the sensors keep a second's pace for it.</summary>
        public bool Showing { get { return window != null && window.IsVisible; } }
        bool Everywhere { get { return look.Always || pinned; } }
        const OverlayItem NeedsGame = OverlayItem.Fps | OverlayItem.Low | OverlayItem.FrameTime | OverlayItem.Clocks;
        public bool Held { get { return held; } }
        public event Action ShowingChanged;

        public void Set(OverlayLook l) { if (!l.On || l.Always != look.Always) pinned = false; look = l; Check(); }
        /// <summary>The Overlay page is open in this window, or no longer: while it is, the real thing sits on the owner's
        /// screen where it will be in a game, with the page's made-up frames.</summary>
        public void Preview(IntPtr w) { if (page == w) return; page = w; Check(); }
        /// <summary>Only while Ohman is what the owner is looking at: made-up numbers have no business over their work.</summary>
        bool Previewing { get { return page != IntPtr.Zero && front == self && !IsIconic(page); } }
        /// <summary>A benchmark is measuring, or the display is off: nothing drawn and nothing traced until it is over.</summary>
        public void Hold(bool on) { if (held == on) return; held = on; Check(); }
        /// <summary>The hotkey was pressed to see it: here and now, whatever is in front and whichever tab is picked. Over a
        /// game it goes when the game goes; anywhere else it stays until the next press. True when that changed anything.</summary>
        public bool ShowHere() {
            if (held) return false;
            IntPtr w;
            int pid = Games.Foreground(out w);
            string stem = Stem(pid);
            bool could = !Games.Denied(stem), news = could && asked.Add(stem);     // asked for: its frames are counted, on any list or not
            if (could && pid == game && !confirmed) news = confirmed = true;
            if (!(could && (Games.Known(stem) || Covers(w))) && !pinned) news = pinned = true;
            return news;
        }

        /// <summary>The program in front. Windows gives a finished program's number to a later one, so a name is only
        /// remembered while the same program stays in front.</summary>
        string Stem(int pid) {
            if (pid != front) { front = pid; stems.Clear(); }
            return pid <= 0 || pid == self ? "" : Games.Stem(pid, stems);
        }

        /// <summary>Look at what is in front and settle what should be on screen.</summary>
        void Check() {
            bool on = look.On && !held && !disposed;
            if (on && hook == IntPtr.Zero) hook = SetWinEventHook(3, 3, IntPtr.Zero, onFront, 0, 0, 0);      // EVENT_SYSTEM_FOREGROUND, delivered through this thread's messages
            if (!on) {
                if (hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; }
                Leave(); tick.Stop(); Hide();
                return;
            }
            IntPtr w;
            int pid = Games.Foreground(out w);
            string stem = Stem(pid);
            bool could = !Games.Denied(stem);                 // a program that might be a game, if not yet
            bool named = could && (asked.Contains(stem) || Games.Known(stem));
            if (could && (named || Covers(w))) {
                if (pid != game) { game = pid; steady = 0; confirmed = asked.Contains(stem); meter.Follow(pid); }
                over = w;
            } else if (game != 0 && Elsewhere(w)) {
                // Clicked on the other screen while the game keeps running on its own: leave it be.
                could = true;
            } else { Leave(); over = w; }

            if (game != 0) Read();
            else Idle();
            // Nothing to follow and nothing to show: Windows says when that changes. A program that is not a game yet may
            // still go full screen without coming to the front again, so that one is looked at now and then.
            bool fast = game != 0 || Everywhere || Previewing;
            if (!fast && !could) { tick.Stop(); return; }
            TimeSpan want = TimeSpan.FromSeconds(fast ? 1 : 3);
            if (tick.Interval != want) tick.Interval = want;
            if (!tick.IsEnabled) tick.Start();
        }
        void Leave() { if (game == 0) return; game = 0; steady = 0; confirmed = false; meter.Follow(0); }
        static bool Covers(IntPtr w) {
            Games.RECT m; int hz, cw, ch;
            if (!Games.Monitor(w, out m, out hz)) return false;
            Games.ClientSize(w, out cw, out ch);
            return cw >= m.Right - m.Left && ch >= m.Bottom - m.Top;
        }
        bool Elsewhere(IntPtr front) {
            return over != IntPtr.Zero && front != IntPtr.Zero && IsWindowVisible(over) && !IsIconic(over) && MonitorFromWindow(front, 2) != MonitorFromWindow(over, 2);
        }
        /// <summary>Ask the frame counter off this thread, then draw. Never two at once.</summary>
        void Read() {
            if (reading) return;
            reading = true;
            int pid = game;
            bool low = look.Has(OverlayItem.Low);
            int slices = look.Has(OverlayItem.FrameTime) ? 100 : 0;
            ThreadPool.QueueUserWorkItem(delegate {
                FrameWindow.Reading r;
                try { r = meter.Read(low, slices); } catch (Exception ex) { Log.Write("overlay: " + ex.Message); r = new FrameWindow.Reading(); }
                ui.BeginInvoke((Action)delegate {
                    reading = false;
                    if (disposed || pid != game) return;
                    // A full-screen window that draws steadily is a game. One that paints now and then is a slide show.
                    // With no frames to count at all, being in front like a game has to do: the other numbers still work.
                    if (!confirmed) { steady = r.Fps >= 10 || meter.Failed ? steady + 1 : 0; if (steady >= 2) { confirmed = true; Log.Write("overlay: showing over " + Games.Stem(pid, stems)); } }
                    if (confirmed) Show(r, false); else Idle();
                });
            });
        }
        /// <summary>No game: the page's preview, the desktop's numbers, or nothing.</summary>
        void Idle() {
            if (Previewing) Show(OverlayPage.Sample(), true);
            else if (Everywhere) Show(new FrameWindow.Reading(), false);
            else Hide();
        }
        void Show(FrameWindow.Reading r, bool preview) {
            OverlayData d = gather();
            d.Game = preview || (confirmed && game != 0);
            d.Frames = r;
            // Every number switched off, or only frames asked for with no game to count: there is nothing to put a panel round.
            // Unless the shortcut asked: then it comes up all the same, and is itself the answer.
            bool framesOnly = !d.Game && (look.Show & ~NeedsGame) == 0;
            d.Blank = framesOnly && pinned && look.WantsFrames;
            if (look.Show == OverlayItem.None || (framesOnly && !d.Blank)) { Hide(); return; }
            bool was = Showing;
            if (!Draw(d, preview)) return;
            if (!was) Tell();
        }
        bool Draw(OverlayData d, bool preview) {
            for (int attempt = 0; attempt < 2; attempt++) {
                if (window == null) window = new OverlayWindow();
                try {
                    window.Display(look, d, over, preview ? page : IntPtr.Zero);
                    return true;
                } catch (Exception ex) {
                    Log.Write("overlay: window failed, " + (attempt == 0 ? "rebuilding: " : "giving up: ") + ex);
                    OverlayWindow broken = window;
                    window = null;
                    try { broken.Close(); } catch { }
                }
            }
            return false;
        }
        void Hide() { if (!Showing) return; window.Off(); Tell(); }
        void Tell() { var c = ShowingChanged; if (c != null) c(); }
        public void Dispose() {
            if (disposed) return;
            disposed = true;
            tick.Stop();
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            meter.Dispose();
            if (window != null) window.Close();
        }
    }

    // ================================================================== the page ==================================
    sealed class OverlayPage : Grid {
        readonly Func<OverlayData> gather;
        OverlayLook look;
        /// <summary>The owner changed something. The look is a new object each time.</summary>
        public event Action<OverlayLook> Changed;
        public event Action KeysClicked;
        public Func<Hotkey> Key;
        /// <summary>Why there is no shortcut to show, in the owner's words.</summary>
        public Func<string> NoKey;
        readonly Grid head = new Grid { Background = Brushes.Transparent };
        public FrameworkElement Head { get { return head; } }
        readonly ToggleButton priv = new ToggleButton { VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock status = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        readonly LinkSeg when = new LinkSeg(L.All(new[] { "Off", "In-game", "Always" }), 22, 13.5, 4, new[] { null, L.T("Comes up by itself when a game is in front. The shortcut brings it up anywhere"), L.T("On the desktop as well") });
        // The top is laid out by hand, so that a line and a card can glide into each other.
        readonly Canvas stage = new Canvas { Margin = new Thickness(0, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Width = StageW };
        readonly Canvas strip = new Canvas { Width = StageW, Height = StripH, ClipToBounds = true };
        readonly OverlayPanel[] panels = { new OverlayPanel(), new OverlayPanel() };          // by layout
        readonly ScaleTransform[] scales = { new ScaleTransform(1, 1), new ScaleTransform(1, 1) };
        readonly TranslateTransform below = new TranslateTransform();                         // the rows under the top, on their way
        readonly SpotPicker spots = new SpotPicker();
        int arranged = -1;
        readonly Seg layout = new Seg(L.All(new[] { "Line", "Card" }), L.All(new[] { "One slim strip", "The FPS big, the rest in rows" }), null, Seg.Kind.Compact);
        readonly Seg size = new Seg(new[] { "S", "M", "L" }, L.All(new[] { "Small", "Medium", "Large" }), null, Seg.Kind.Compact);
        readonly Slider clear = new Slider { Minimum = 0, Maximum = 100, Width = 132, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
        readonly WrapPanel chips = new WrapPanel { Margin = new Thickness(0, 8, -6, 0) };
        readonly StackPanel keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock keysSub = new TextBlock();
        bool syncing;

        public OverlayPage(OverlayLook l, Func<OverlayData> g) {
            look = l; gather = g;
            Margin = new Thickness(24, 24, 24, 20);
            Visibility = Visibility.Collapsed;
            for (int i = 0; i < 3; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            var title = new TextBlock { Text = L.T("Overlay") };
            title.SetResourceReference(StyleProperty, "Title");
            status.SetResourceReference(StyleProperty, "Mono");
            priv.SetResourceReference(StyleProperty, "Switch");
            clear.SetResourceReference(StyleProperty, "Sl");
            head.Children.Add(title); head.Children.Add(status);
            Add(head, 0);
            when.Margin = new Thickness(0, 24, 0, 0); when.HorizontalAlignment = HorizontalAlignment.Left;
            Add(when, 1);
            for (int i = 0; i < 2; i++) { panels[i].RenderTransform = scales[i]; panels[i].Opacity = 0; }
            strip.Children.Add(panels[OverlayLook.Line]);
            layout.Width = size.Width = SideW; layout.Height = size.Height = SegH;
            foreach (UIElement e in new UIElement[] { strip, panels[OverlayLook.Card], layout, size, spots }) stage.Children.Add(e);
            spots.Picked += delegate(int spot) { Edit(delegate(OverlayLook x) { x.Spot = spot; }); };
            Add(stage, 2);

            var body = new StackPanel();
            var label = Ink.Label(L.T("SHOWS")); label.Margin = new Thickness(0, 16, 0, 0); label.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(label);
            for (int i = 0; i < OverlayLook.Items.Length; i++) chips.Children.Add(Chip(OverlayLook.Items[i], L.T(OverlayLook.ItemNames[i])));
            body.Children.Add(chips);
            body.Children.Add(Row(L.T("Transparency"), null, clear, 8));
            body.Children.Add(Row(L.T("Keep out of recordings"), new TextBlock { Text = L.T("Screenshots and streams leave it out") }, priv, 0));
            body.Children.Add(Row(L.T("Show or hide"), keysSub, keys, 0));
            keys.Background = Brushes.Transparent; keys.Cursor = Cursors.Hand;
            keys.MouseLeftButtonUp += delegate { var k = KeysClicked; if (k != null) k(); };
            Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, RenderTransform = below }, 3);

            priv.Click += delegate { Edit(delegate(OverlayLook x) { x.Private = priv.IsChecked == true; }); };
            layout.Picked += delegate(int i) { Edit(delegate(OverlayLook x) { x.Layout = i; }); };
            size.Picked += delegate(int i) { Edit(delegate(OverlayLook x) { x.Size = i; }); };
            when.Picked += delegate(int i) { Edit(delegate(OverlayLook x) { x.On = i > 0; if (i > 0) x.Always = i == 2; }); };
            clear.ValueChanged += delegate { if (!syncing) Edit(delegate(OverlayLook x) { x.Shade = 100 - (int)Math.Round(clear.Value); }); };
            IsVisibleChanged += delegate { if (IsVisible) Sync(look, false); };
        }
        void Add(UIElement e, int row) { SetRow(e, row); Children.Add(e); }
        static Border Row(string name, TextBlock sub, FrameworkElement control, double top) {
            var g = new Grid { MinHeight = 28 };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = new TextBlock { Text = name };
            t.SetResourceReference(StyleProperty, "Row");
            words.Children.Add(t);
            if (sub != null) { sub.SetResourceReference(StyleProperty, "RowSub"); words.Children.Add(sub); }
            SetColumn(control, 1);
            control.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(words); g.Children.Add(control);
            return new Border { BorderBrush = Ui.Brush("#272320"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 8), Margin = new Thickness(0, top, 0, 0), Child = g };
        }
        Border Chip(OverlayItem item, string name) {
            var b = new Border { Tag = item, CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 5, 10, 6), Margin = new Thickness(0, 0, 6, 6), Cursor = Cursors.Hand,
                Child = new TextBlock { Text = name, FontFamily = Ui.UiFont, FontSize = 12.5 } };
            if (item == OverlayItem.Clocks) b.ToolTip = L.T("CPU and GPU clock speeds, beside their temperatures");
            b.MouseLeftButtonUp += delegate { Edit(delegate(OverlayLook x) { x.Show ^= item; }); };
            b.MouseEnter += delegate { Paint(b); }; b.MouseLeave += delegate { Paint(b); };
            return b;
        }
        void Paint(Border b) {
            bool has = look.Has((OverlayItem)b.Tag);
            b.Background = has ? Ui.Brush("#322D29") : b.IsMouseOver ? Ui.Pill : Ui.Sunken;
            ((TextBlock)b.Child).Foreground = has ? Ui.TextHi : b.IsMouseOver ? Ui.SegText : Ui.Foot;
        }
        void Edit(Action<OverlayLook> change) {
            var next = look.Clone();
            change(next);
            Sync(next, true);
            var h = Changed; if (h != null) h(next);
        }
        /// <summary>Show this look, from the page itself or from the hotkey.</summary>
        public void Sync(OverlayLook l, bool animate) {
            look = l;
            syncing = true;
            priv.IsChecked = l.Private;
            Arrange(l.Layout, animate); layout.Select(l.Layout, animate); size.Select(l.Size, animate); spots.Select(l.Spot); when.Select(!l.On ? 0 : l.Always ? 2 : 1, animate);
            clear.Value = 100 - l.Shade;
            status.Text = !l.On ? L.T("off") : l.Always ? L.T("on the desktop too") : L.T("borderless or windowed games");
            foreach (Border b in chips.Children) Paint(b);
            ShowKeys(null);
            syncing = false;
            Refresh(animate);
        }
        /// <summary>The shortcut as key caps, or the cap that is waiting for a new one.</summary>
        public void ShowKeys(Border waiting) {
            keys.Children.Clear();
            keysSub.Text = waiting != null ? L.T("Esc keeps the old one, Backspace removes it") : L.T("Click the keys to change them");
            if (waiting != null) { keys.Children.Add(waiting); return; }
            Hotkey k = Key == null ? Hotkey.None : Key();
            if (k.IsEmpty) { keysSub.Text = NoKey == null ? L.T("No shortcut set") : NoKey(); keys.Children.Add(Cap(L.T("Set"))); }
            else foreach (string part in k.Parts()) keys.Children.Add(Cap(part));
        }
        static Border Cap(string t) {
            return new Border { Background = Ui.Pill, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(4, 0, 0, 0),
                Child = new TextBlock { Text = t, FontFamily = Ui.MonoFont, FontSize = 11, Foreground = Ui.TextB } };
        }
        const double StageW = 350, StripH = 27, SegH = 36, SideW = 130, SideX = StageW - SideW, CardW = 206, CardH = 174, LineH = 75;
        /// <summary>A card stands beside its controls; a line runs across the page with them under it. Going from one to
        /// the other everything moves at once, on the spring the window's own edge is on.</summary>
        void Arrange(int l, bool animate) {
            if (l == arranged) return;
            bool line = l == OverlayLook.Line, move = animate && arranged >= 0 && IsVisible && SystemParameters.ClientAreaAnimation;
            arranged = l;
            double by = (line ? CardH : LineH) - (line ? LineH : CardH);
            stage.Height = line ? LineH : CardH;
            Place(layout, line ? 0 : SideX, line ? 39 : 0, !line, move);
            Place(size, line ? SideW + 10 : SideX, line ? 39 : SegH + 10, !line, move);
            Place(spots, line ? StageW - 70 : SideX, line ? 39 : 2 * (SegH + 10), !line, move);
            To(spots, WidthProperty, line ? 70 : SideW, !line, move);
            To(spots, HeightProperty, line ? SegH : CardH - 2 * (SegH + 10), !line, move);
            // The rows are already where they will end up: start them where they were.
            double from = below.Y + by;
            below.BeginAnimation(TranslateTransform.YProperty, null);
            below.Y = move ? from : 0;
            if (move) To(below, TranslateTransform.YProperty, 0, !line, true);
        }
        static void Place(UIElement e, double x, double y, bool grow, bool move) { To(e, Canvas.LeftProperty, x, grow, move); To(e, Canvas.TopProperty, y, grow, move); }
        /// <summary>Send a value there from wherever it is now, on the way somewhere else or not.</summary>
        static void To(DependencyObject o, DependencyProperty p, double to, bool grow, bool move) {
            var a = (IAnimatable)o;
            double from = (double)o.GetValue(p);
            a.BeginAnimation(p, null);
            o.SetValue(p, to);
            if (!move || double.IsNaN(from) || from == to) return;
            var ease = new WindowEase(grow);
            a.BeginAnimation(p, new DoubleAnimation(from, to, TimeSpan.FromSeconds(ease.Seconds)) { FillBehavior = FillBehavior.Stop, EasingFunction = ease });
        }
        static readonly double[] Zoom = { 0.8, 0.9, 1 };              // of the room there is: the true size is on the screen
        const double LeastLine = 0.6, MostLine = 0.78;
        /// <summary>New sensor readings, or a new mode: what is on the page is live.</summary>
        public void Refresh(bool animate) {
            if (!IsVisible) return;
            OverlayData d = gather();
            d.Game = true;
            d.Frames = Sample();
            bool line = look.Layout == OverlayLook.Line, move = animate && SystemParameters.ClientAreaAnimation;
            OverlayPanel panel = panels[look.Layout];
            bool was = panel.Opacity > 0;                                 // one that is only now coming up has nowhere to grow from
            panel.Set(look, d);
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size full = panel.DesiredSize;
            double fit = Math.Min(1, Math.Min((line ? StageW : CardW) / Math.Max(1, full.Width), CardH / Math.Max(1, full.Height)));
            // A line with everything on it is wider than the page can show and still be read: its end fades out instead.
            double z = line ? Math.Max(LeastLine, Math.Min(MostLine, fit)) : fit * Zoom[Math.Max(0, Math.Min(2, look.Size))];
            strip.OpacityMask = line && fit < LeastLine ? Fade : null;
            if ((double)scales[look.Layout].GetAnimationBaseValue(ScaleTransform.ScaleXProperty) != z) {
                To(scales[look.Layout], ScaleTransform.ScaleXProperty, z, false, move && was);
                To(scales[look.Layout], ScaleTransform.ScaleYProperty, z, false, move && was);
            }
            if (line) Canvas.SetTop(panel, (StripH - full.Height * z) / 2);
            for (int i = 0; i < 2; i++) {
                double to = i != look.Layout || look.Show == OverlayItem.None ? 0 : look.On ? 1 : 0.45;
                if (move) Ui.Fade(panels[i], to, to == 0 ? 110 : 220);
                else if (!animate && panels[i].HasAnimatedProperties && panels[i].Opacity != to) continue;      // a reading in the middle of a fade
                else { panels[i].BeginAnimation(OpacityProperty, null); panels[i].Opacity = to; }
            }
        }
        static readonly Brush Fade = MakeFade();
        static Brush MakeFade() {
            var b = new LinearGradientBrush(Colors.Black, Colors.Transparent, new Point(StageW - 70, 0), new Point(StageW, 0)) { MappingMode = BrushMappingMode.Absolute };
            b.Freeze();
            return b;
        }
        static FrameWindow.Reading sample;
        /// <summary>Frames for a game that is not running: steady, with the odd hitch, the same every time.</summary>
        internal static FrameWindow.Reading Sample() {
            if (sample != null) return sample;
            var g = new float[100];
            var rnd = new Random(12);
            for (int i = 0; i < g.Length; i++) g[i] = (float)(7.0 + rnd.NextDouble() * 1.5);
            g[13] = 12.6f; g[14] = 9.4f; g[37] = 15.8f; g[38] = 10.2f; g[41] = 11.6f; g[66] = 13.1f; g[88] = 11.2f;
            return sample = new FrameWindow.Reading { Fps = 142, Low = 118, Ms = 7.0, Graph = g };
        }
        public double Fit(double avail) {
            Height = double.NaN;
            Measure(new Size(398, double.PositiveInfinity));
            double natural = Math.Ceiling(DesiredSize.Height), cap = Math.Max(360, avail);
            Height = Math.Min(natural, cap) - Margin.Top - Margin.Bottom;      // too tall for this screen: the rows scroll, the overlay stays
            return Math.Min(natural, cap);
        }
    }

    /// <summary>The spring the window's edge is on, as an easing: what moves with it arrives with it.</summary>
    sealed class WindowEase : EasingFunctionBase {
        readonly bool grow;
        public readonly double Seconds;
        public WindowEase() : this(true) { }
        public WindowEase(bool g) { grow = g; Seconds = g ? 0.7 : 0.55; EasingMode = EasingMode.EaseIn; }
        protected override double EaseInCore(double t) {
            if (t >= 1) return 1;
            double x = 1, v = 0;
            Ui.SpringStep(ref x, ref v, 0, t * Seconds, 2 * Math.PI / (grow ? MainWindow.GrowDur : MainWindow.ShrinkDur), 1 - (grow ? MainWindow.GrowBounce : MainWindow.ShrinkBounce));
            return 1 - x;
        }
        protected override Freezable CreateInstanceCore() { return new WindowEase(grow); }
    }

    /// <summary>The screen as six places. Click where the overlay should sit.</summary>
    sealed class SpotPicker : Border {
        readonly Border[] cells = new Border[OverlayLook.Spots];
        int sel = -1;
        public event Action<int> Picked;                      // user clicks only
        public SpotPicker() {
            Background = Ui.Sunken; CornerRadius = new CornerRadius(9); Padding = new Thickness(4);
            var g = new UniformGrid { Rows = 2, Columns = 3 };
            for (int i = 0; i < cells.Length; i++) {
                int idx = i;
                // The gap between two cells is theirs to click, so there is no dead strip.
                var hit = new Border { Background = Brushes.Transparent, Padding = new Thickness(2), Cursor = Cursors.Hand, ToolTip = OverlayLook.SpotNames[i] };
                cells[i] = new Border { CornerRadius = new CornerRadius(4), MinHeight = 8 };
                hit.Child = cells[i];
                hit.MouseLeftButtonUp += delegate { if (idx == sel) return; var p = Picked; if (p != null) p(idx); };
                hit.MouseEnter += delegate { Paint(idx, true); }; hit.MouseLeave += delegate { Paint(idx, false); };
                g.Children.Add(hit);
            }
            Child = g;
            Select(0);
        }
        void Paint(int i, bool over) { cells[i].Background = i == sel ? (Brush)Ui.Accent : Ui.Brush(over ? "#3A3531" : "#241F1C"); }
        public void Select(int i) { if (i == sel) return; sel = i; for (int k = 0; k < cells.Length; k++) Paint(k, false); }
    }
}
