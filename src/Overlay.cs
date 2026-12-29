// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: what the in-game overlay shows and where, as data. The settings file carries it, the page edits it and the
// overlay window draws it. Shared by both systems; what draws it is src\OverlayUi.cs on Windows and linux\app\OverlayUi.cs
// on Linux, and the frames are counted by Frames.cs in src\win and src\linux.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Ohman {

    /// <summary>One number, or one group of them, the overlay can show. The order here is the order on screen.</summary>
    [Flags]
    public enum OverlayItem { None = 0, Fps = 1, Low = 2, FrameTime = 4, Cpu = 8, Gpu = 16, Clocks = 32, Fans = 64, Ram = 128, Vram = 256, Battery = 512, Time = 1024 }

    public sealed class OverlayLook {
        public const int Line = 0, Card = 1;
        /// <summary>The six places it can sit, by index: top left, top, top right, bottom left, bottom, bottom right.</summary>
        public const int Spots = 6;
        public static readonly string[] SpotNames = { "Top left", "Top", "Top right", "Bottom left", "Bottom", "Bottom right" };
        static readonly string[] SpotKeys = { "TopLeft", "Top", "TopRight", "BottomLeft", "Bottom", "BottomRight" };
        public static readonly OverlayItem[] Items = { OverlayItem.Fps, OverlayItem.Low, OverlayItem.FrameTime, OverlayItem.Cpu, OverlayItem.Gpu, OverlayItem.Clocks,
            OverlayItem.Fans, OverlayItem.Ram, OverlayItem.Vram, OverlayItem.Battery, OverlayItem.Time };
        public static readonly string[] ItemNames = { "FPS", "1% low", "Frame time", "CPU", "GPU", "Clocks", "Fans", "RAM", "VRAM", "Battery", "Time" };

        public bool On;                          // off until the owner asks for it
        public bool Always;                      // on the desktop too, not only in games
        public bool Private = true;              // left out of screenshots, recordings and streams, unless the owner wants it in them
        public int Layout = Card;
        public int Size = 1;                     // S, M, L
        public int Spot;
        public int Shade = 80;                   // how solid the panel behind the numbers is, in percent; 0 = no panel
        public OverlayItem Show = OverlayItem.Fps | OverlayItem.Low | OverlayItem.FrameTime | OverlayItem.Cpu | OverlayItem.Gpu | OverlayItem.Fans;

        public bool Has(OverlayItem i) { return (Show & i) != 0; }
        /// <summary>Anything that needs frames counted.</summary>
        public bool WantsFrames { get { return (Show & (OverlayItem.Fps | OverlayItem.Low | OverlayItem.FrameTime)) != 0; } }
        public bool WantsAny { get { return (Show & ~OverlayItem.Clocks) != 0; } }     // clocks sit beside a temperature, never alone
        public OverlayLook Clone() { return (OverlayLook)MemberwiseClone(); }

        // ---------- the settings file: Overlay.On=True, Overlay.Show=Fps,Low,Cpu ----------
        public const string Prefix = "Overlay.";
        public void Apply(string key, string v) {
            bool b;
            int n;
            v = v.Trim();
            switch (key) {
                case "On": if (bool.TryParse(v, out b)) On = b; break;
                case "Always": if (bool.TryParse(v, out b)) Always = b; break;
                case "Private": if (bool.TryParse(v, out b)) Private = b; break;
                case "Layout": Layout = v.Equals("Line", StringComparison.OrdinalIgnoreCase) ? Line : Card; break;
                case "Size": if (v.Length == 1) { n = "SML".IndexOf(char.ToUpperInvariant(v[0])); if (n >= 0) Size = n; } break;
                case "Spot": for (n = 0; n < Spots; n++) if (SpotKeys[n].Equals(v, StringComparison.OrdinalIgnoreCase)) Spot = n; break;
                case "Shade": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) Shade = Math.Max(0, Math.Min(100, n)); break;
                case "Show": {
                    var show = OverlayItem.None;
                    foreach (string name in v.Split(',')) {
                        OverlayItem i;                                                 // a name this version does not know is skipped
                        string t = name.Trim();
                        if (t.Length > 0 && char.IsLetter(t[0]) && Enum.TryParse(t, true, out i)) show |= i;
                    }
                    Show = show;
                    break;
                }
            }
        }
        public void Write(StringBuilder sb) {
            sb.AppendLine(Prefix + "On=" + On);
            sb.AppendLine(Prefix + "Always=" + Always);
            sb.AppendLine(Prefix + "Private=" + Private);
            sb.AppendLine(Prefix + "Layout=" + (Layout == Line ? "Line" : "Card"));
            sb.AppendLine(Prefix + "Size=" + "SML"[Math.Max(0, Math.Min(2, Size))]);
            sb.AppendLine(Prefix + "Spot=" + SpotKeys[Math.Max(0, Math.Min(Spots - 1, Spot))]);
            sb.AppendLine(Prefix + "Shade=" + Shade.ToString(CultureInfo.InvariantCulture));
            var names = new List<string>();
            foreach (OverlayItem i in Items) if (Has(i)) names.Add(i.ToString());
            sb.AppendLine(Prefix + "Show=" + string.Join(",", names.ToArray()));
        }
    }

    /// <summary>The frames of one process over the last minute, as the overlay reads them. Presents come in as the
    /// clock ticks at which the game made them; every number is worked out from those, never from when they arrived.
    /// Knows nothing about where they come from, so the arithmetic can be tested without a game.</summary>
    public sealed class FrameWindow {
        public const int WindowSec = 60;
        const int Cap = 1 << 15;                    // a minute at 540 fps; past that the window is shorter, not wrong
        readonly long freq;
        readonly long[] at = new long[Cap];
        int head, count;
        readonly object sync = new object();
        public FrameWindow(long ticksPerSecond) { freq = ticksPerSecond; }
        public void Add(long t) { lock (sync) { at[head] = t; head = (head + 1) % Cap; if (count < Cap) count++; } }
        public void Clear() { lock (sync) { head = 0; count = 0; } }

        public sealed class Reading {
            public double Fps, Low = double.NaN, Ms = double.NaN;      // Fps 0 = not drawing
            public float[] Graph;                                      // the slowest frame of each slice of the last ten seconds, oldest first, ms; NaN = none
        }
        /// <summary>The numbers now. Slices is how many columns the graph has; 0 for no graph.</summary>
        public Reading Read(long now, bool low, int slices) {
            var r = new Reading();
            long[] t;
            lock (sync) {
                // #229: buffers can arrive out of order. Stopping at the first old event could
                // discard every recent frame before the sort. Scan the occupied slots once a second.
                long from = now - (low ? WindowSec : slices > 0 ? GraphSec : 2) * freq;
                int n = 0;
                for (int i = 0; i < count; i++) if (at[i] >= from && at[i] <= now) n++;
                if (n < 2) return r;
                t = new long[n];
                for (int i = 0, j = 0; i < count; i++) if (at[i] >= from && at[i] <= now) t[j++] = at[i];
            }
            Array.Sort(t);
            // Equal timestamps are one sample. A zero interval must not turn into an infinite rate.
            int unique = 1;
            for (int i = 1; i < t.Length; i++) if (t[i] != t[unique - 1]) t[unique++] = t[i];
            if (unique < 2) return r;
            if (unique != t.Length) Array.Resize(ref t, unique);
            long newest = t[t.Length - 1];
            if (now - newest > 3 * freq / 2) return r;                 // nothing drawn for a second and a half: loading, or minimised
            int first = t.Length - 1;
            while (first > 0 && t[first - 1] >= newest - freq) first--;
            if (first < t.Length - 1) {
                r.Fps = (t.Length - 1 - first) * (double)freq / (newest - t[first]);
                r.Ms = 1000.0 / r.Fps;
            }
            if (low) {
                var ft = new List<double>(t.Length);
                for (int i = 1; i < t.Length; i++) { double ms = (t[i] - t[i - 1]) * 1000.0 / freq; if (ms < 1000) ft.Add(ms); }   // longer is a loading screen, not a frame
                // The benchmark's own rule: a 1% low from fewer than 1000 frames rests on fewer than ten of them.
                if (ft.Count >= FrameStats.MinFor1) { double[] x = ft.ToArray(); Array.Sort(x); r.Low = 1000.0 / FrameStats.Quantile(x, 0.99); }
            }
            if (slices > 0) {
                r.Graph = new float[slices];
                for (int i = 0; i < slices; i++) r.Graph[i] = float.NaN;
                for (int i = t.Length - 1; i > 0; i--) {
                    double ago = (newest - t[i]) / (double)freq;
                    if (ago >= GraphSec) break;
                    int k = slices - 1 - (int)(ago / GraphSec * slices);
                    double ms = (t[i] - t[i - 1]) * 1000.0 / freq;
                    if (k >= 0 && ms < 1000 && !(r.Graph[k] >= ms)) r.Graph[k] = (float)ms;
                }
            }
            return r;
        }
        public const int GraphSec = 10;
    }
}
