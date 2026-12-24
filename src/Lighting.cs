// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: keyboard lighting.
// HP laptops expose the keyboard backlight through the same BIOS mailbox as the performance controls, under a
// second command id (0x20009). Zone colours sit in a 128-byte table, brightness/backlight in one byte whose bit 7
// is the "on" flag. Which keyboard a model has comes from the performance mailbox (0x20008 / 0x2B).
// Layout from OMEN Gaming Hub's own lighting module (HP.Omen.Background.FourZone), cross-checked with OmenMon.
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

namespace Ohman {

    public enum LightKind { None = 0, Zones = 1, PerKey = 2 }

    public struct Rgb {
        public byte R, G, B;
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
        public string Hex { get { return R.ToString("X2") + G.ToString("X2") + B.ToString("X2"); } }
        public static bool TryParse(string s, out Rgb c) {
            c = new Rgb();
            int v;
            if (s == null || s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }
        /// <summary>Hue 0..360 at full saturation and value.</summary>
        public static Rgb FromHue(double h) {
            h = ((h % 360) + 360) % 360;
            double x = 1 - Math.Abs((h / 60) % 2 - 1);
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = 1; g = x; } else if (h < 120) { r = x; g = 1; } else if (h < 180) { g = 1; b = x; }
            else if (h < 240) { g = x; b = 1; } else if (h < 300) { r = x; b = 1; } else { r = 1; b = x; }
            return new Rgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
        }
        public static Rgb FromHsv(double h, double sat, double val) {
            h = ((h % 360) + 360) % 360;
            sat = Math.Max(0, Math.Min(1, sat));
            val = Math.Max(0, Math.Min(1, val));
            double c = val * sat, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = val - c, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return new Rgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }
        public void ToHsv(out double h, out double sat, out double val) {
            double r = R / 255.0, g = G / 255.0, b = B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            val = max;
            sat = max <= 0 ? 0 : d / max;
            h = Hue;
        }
        public Rgb Scale(double f) { f = Math.Max(0, Math.Min(1, f)); return new Rgb((byte)Math.Round(R * f), (byte)Math.Round(G * f), (byte)Math.Round(B * f)); }
        public double Hue {
            get {
                double r = R / 255.0, g = G / 255.0, b = B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
                if (d < 1e-6) return 0;
                double h = max == r ? ((g - b) / d) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
                return ((h * 60) + 360) % 360;
            }
        }
    }

    public interface ILighting {
        LightKind Kind { get; }
        int Zones { get; }                 // addressable colour groups (1 or 4 on HP firmware)
        /// <summary>The firmware answers every lighting call but does not drive this keyboard. True on the per-key
        /// boards: they keep the four-zone colour table and the backlight byte, both of which change nothing on the
        /// hardware. Colours there need the keyboard's own USB HID interface, which Ohman does not speak yet.</summary>
        bool Inert { get; }
        bool Numpad { get; }               // layout hint for the drawing
        string Describe { get; }           // "4 zones", "1 zone", "per-key"
        Rgb[] GetColors();
        void SetColors(Rgb[] zones);
        /// <summary>Backlight byte: bit 7 = on, low bits = level 0..100 (OGH itself only ever writes 100).</summary>
        int GetBacklight();
        void SetBacklight(bool on, int level);
    }

    /// <summary>The firmware path: 0x20008/0x2B for the keyboard type, 0x20009 for colours and backlight.</summary>
    public sealed class BiosLighting : ILighting {
        public const uint CMD = 0x20009;                        // WMI_CMD_LED_LIGHTING_CONTROL in OGH
        public const uint OP_KBD_TYPE = 0x2B;                   // under 0x20008: out4 [0] = keyboard type (see KbdType)
        public const uint OP_PLATFORM_INFO = 0x01;              // legacy models: out128 [0] bit 0 = lighting supported
        public const uint OP_COLOR_GET = 0x02, OP_COLOR_SET = 0x03, OP_LIGHT_GET = 0x04, OP_LIGHT_SET = 0x05, OP_COLOR_STORE = 0x0B;
        public const int COLOR_OFFSET = 25;                     // zone i = bytes 25+3i .. 27+3i (R, G, B)
        public const int ON_FLAG = 0x80;
        // keyboard type byte (OGH NbKeyboardLightingType): 0 standard layout, 1/2 four zones (with/without numpad), 3 per-key RGB, 4/5 one zone
        public readonly int KbdType;
        readonly LightKind kind;
        readonly int zones;
        public LightKind Kind { get { return kind; } }
        public int Zones { get { return zones; } }
        public string Describe { get { return WhiteOnly ? "white backlight" : kind == LightKind.PerKey ? "per-key" : zones == 1 ? "1 zone" : zones + " zones"; } }
        public bool Numpad { get { return KbdType == 1 || KbdType == 4; } }
        public bool Inert { get { return kind == LightKind.PerKey; } }
        /// <summary>The firmware's answers match a single-colour white backlight: there is no colour to set, and on
        /// 88F8 the 0x20009 backlight byte did not move the light either (Fn does it in firmware). See Detect.</summary>
        public bool WhiteOnly { get; private set; }

        BiosLighting(int kbdType, LightKind k, int z) { KbdType = kbdType; kind = k; zones = z; }

        /// <summary>The colour-table slot of each of Ohman's zones on this board, or null when slot i is zone i
        /// (Platforms.ZoneSlots). Only a four-zone table is reordered.</summary>
        public int[] Slots;
        int SlotOf(int zone) { return Slots != null && zones == 4 && Slots.Length == 4 && zone < 4 ? Slots[zone] : zone; }

        /// <summary>This board shows only what is stored in the keyboard (Platforms.StoresColours).</summary>
        public bool Stored;
        string kept;
        /// <summary>The next SetColors stores again, whatever was stored last: somebody else may have painted since.</summary>
        public void ForgetStored() { kept = null; }
        /// <summary>The command HP's own OMENLighting.sys sends (#176): seven header bytes, then WASD, left, middle, right.
        /// All four zones go out together, since black here is off. It survives a restart, so it is written memory: once
        /// for a colour somebody chose, never for a frame of an animation and never twice for the same colours.</summary>
        void Store(Rgb[] c) {
            if (zones != 4 || c.Length < 4 || Join(c) == kept) return;
            var buf = new byte[128];
            buf[0] = 0x01; buf[3] = 0xFF; buf[6] = 0x04;
            int[] order = { KeyboardLayouts.ZoneWasd, KeyboardLayouts.ZoneLeft, KeyboardLayouts.ZoneMiddle, KeyboardLayouts.ZoneRight };
            for (int i = 0; i < 4; i++) { Rgb x = c[order[i]]; buf[7 + 3 * i] = x.R; buf[8 + 3 * i] = x.G; buf[9 + 3 * i] = x.B; }
            Bios.Call(CMD, OP_COLOR_STORE, buf, 128);
            kept = Join(c);
        }

        /// <summary>Asks the firmware what keyboard this is. Read-only. Null when there is nothing to control.</summary>
        public static BiosLighting Detect() {
            // There are two independent questions here and we used to ask only one of them.
            //
            // 0x20009/0x01 bit 0 is whether this keyboard has a controllable backlight at all. OmenMon's
            // HasBacklight() and OpenRGB's isLightingSupported() both read exactly that bit, and both ignore the
            // BIOS return code while doing it. 0x2B is the keyboard *layout* -- OmenMon names the values
            // Standard / WithNumPad / TenKeyLess / PerKeyRgb -- and both projects fall back to 0 ("standard") when
            // the call fails. We were treating 0x2B as the capability and bailing out on type 0, so every board
            // reporting a standard layout lost its keyboard page before we ever asked whether it had a backlight.
            bool declared = false;
            int sup0 = -1, sup1 = -1;                      // the whole first two bytes, for WhiteOnly below
            try {
                var d = Bios.Call(CMD, OP_PLATFORM_INFO, new byte[0], 128);
                if (d.Length > 0) { declared = (d[0] & 1) != 0; sup0 = d[0]; }
                if (d.Length > 1) sup1 = d[1];
            }
            catch (Exception ex) { Log.Write("lighting support probe: " + ex.Message); }

            int type = 0;                                  // what both reference implementations assume on failure
            bool typeAnswered = false;                     // 0 the firmware said, not 0 because it refused (8574)
            try { var d = Bios.Call(Bios.CMD_DEFAULT, OP_KBD_TYPE, new byte[0], 4); if (d.Length > 0) { type = (sbyte)d[0]; typeAnswered = true; } }
            catch (Exception ex) { Log.Write("keyboard type query: " + ex.Message + "; assuming standard layout"); }
            if (type < 0) type = 0;                        // -1 arrives as 0xFF and means the same thing as 0 here

            LightKind k;
            int z;
            // Type 3 keeps the four-zone table and the backlight byte, and neither does anything: reported by three
            // separate owners (OMEN 17-ck, board 88FE, Transcend 16) and confirmed by OmenMon's maintainer. The real
            // interface is the keyboard's own USB HID device. See docs/research.md, "Per-key keyboards".
            if (type == 3) { k = LightKind.PerKey; z = 4; }
            else if (type == 4 || type == 5) { k = LightKind.Zones; z = 1; }
            else { k = LightKind.Zones; z = 4; }           // 0 standard, 1 numpad, 2 tenkeyless: all four-zone boards

            var l = new BiosLighting(type, k, z);
            // The colour table is the final word in both directions, which is what keeps a board with no lighting
            // from being handed an editor: it has to actually answer. A board that answers while declaring nothing
            // plainly has lighting -- board 8574 returns rc 3 for every 0x20008 command and still answers 0x20009.
            try {
                var c = l.GetColors();
                int b = l.GetBacklight();
                // White-only backlights, from every report that has the support bytes, the layout byte and an
                // owner saying what the keyboard is. OGH's own FourZoneHelper.IsSupported offers four-zone colour
                // only for layout types 1, 2, 4..7 (type 0 is "Normal") outside a handful of older device types,
                // and OpenRGB drives type 2 alone, so a type-0 board with colours is the exception, not the rule.
                // But 8BA9 (support 07 3D, type 0) is a four-zone board whose owner confirmed the zones, so type 0
                // alone is not enough: these are the two shapes no RGB board has ever answered with.
                //   support 01 00, colour table byte 0 = 00 and black: 88F8, 8BB1, 8DCD (white, owners), 8A26
                //   support byte 0 = 06 (bit 0 clear) with type 0:     878A (#46), 88ED, 8E10, 8E5C, 8DD0 (white, owners)
                // Every RGB or per-key board reports 03, 07 or 0F with a non-zero second byte and 03 at byte 0 of
                // the colour table; the one 06 among them (8BAD) is type 3. Type must have been answered: 8574
                // refuses all of 0x20008 and its layout is unknown, not standard.
                // Its own try: a failed extra read only means "not known to be white", never "no keyboard at all".
                try {
                    bool black = true;
                    foreach (var x in c) if (x.R != 0 || x.G != 0 || x.B != 0) black = false;
                    int t0 = l.Table()[0];                 // OmenMon's ColorTable.ZoneCount; 03 on every RGB board seen
                    l.WhiteOnly = typeAnswered && type == 0
                        && ((sup0 == 0x01 && sup1 == 0 && t0 == 0 && black) || sup0 == 0x06);
                } catch (Exception ex) { Log.Write("keyboard lighting: white-only check skipped: " + ex.Message); }
                // Open question, deliberately not guessed at. Firmware with no lighting could in principle answer
                // 0x20009/0x02 with rc 0 and a buffer of zeros, and since type 0 now means "standard layout"
                // rather than "none", nothing would catch it. The obvious veto -- reject when the support bit is
                // 0, the layout is standard, the colours are black and the backlight is off -- describes board
                // 8574 exactly, and that board answers every lighting call while refusing every 0x20008 one. So
                // the veto would re-break the machine this change was written for. The support report now records
                // the bit for every reporter; decide it when a board that genuinely has no lighting turns up.
                Log.Write("keyboard lighting: type " + type + " -> " + l.Describe + ", firmware "
                    + (declared ? "declares support" : "declares no support") + " (" + (sup0 < 0 ? "--" : sup0.ToString("X2") + " " + (sup1 < 0 ? "--" : sup1.ToString("X2")))
                    + "), colours " + Join(c) + ", backlight 0x" + b.ToString("X2"));
            } catch (Exception ex) {
                Log.Write("keyboard lighting: none (type " + type + ", support bit " + (declared ? "1" : "0") + ", colour table: " + ex.Message + ")");
                return null;
            }
            if (k == LightKind.PerKey) Log.Write("keyboard lighting: type 3 (per-key). The firmware interface answers but drives nothing on these boards; colours are left to Windows Dynamic Lighting.");
            return l;
        }

        static string Join(Rgb[] c) { var s = new List<string>(); foreach (var x in c) s.Add(x.Hex); return string.Join(",", s.ToArray()); }

        byte[] Table() { var d = Bios.Call(CMD, OP_COLOR_GET, new byte[] { 0 }, 128); if (d.Length < COLOR_OFFSET + 3 * zones) throw new InvalidOperationException("short colour table (" + d.Length + " bytes)"); return d; }

        public Rgb[] GetColors() { return DecodeColors(Table()); }

        Rgb[] DecodeColors(byte[] d) {
            var c = new Rgb[zones];
            for (int i = 0; i < zones; i++) { int t = SlotOf(i); c[i] = new Rgb(d[COLOR_OFFSET + 3 * t], d[COLOR_OFFSET + 3 * t + 1], d[COLOR_OFFSET + 3 * t + 2]); }
            return c;
        }

        // Reuse the read-only support query. A matching table alone cannot prove the LEDs changed (#176, #196).
        public string TableReport(byte[] d) {
            if (WhiteOnly || Inert || d == null || d.Length < COLOR_OFFSET + 3 * zones) return "";
            return "  firmware colours (" + (zones == 4 ? "right, middle, left, WASD" : "single zone")
                + ", LED output unverified): " + Join(DecodeColors(d));
        }

        public void SetColors(Rgb[] c) {
            var d = Table();                                     // read-modify-write, exactly as OGH does; bytes 0..24 are left alone
            var buf = new byte[128];
            Array.Copy(d, buf, Math.Min(d.Length, 128));
            for (int i = 0; i < zones && i < c.Length; i++) { int t = SlotOf(i); buf[COLOR_OFFSET + 3 * t] = c[i].R; buf[COLOR_OFFSET + 3 * t + 1] = c[i].G; buf[COLOR_OFFSET + 3 * t + 2] = c[i].B; }
            Bios.Call(CMD, OP_COLOR_SET, buf, 4);
            if (Stored) Store(c);
        }

        public int GetBacklight() { var d = Bios.Call(CMD, OP_LIGHT_GET, new byte[] { 0 }, 128); return d.Length > 0 ? d[0] : -1; }

        public void SetBacklight(bool on, int level) {
            int v = Math.Max(0, Math.Min(100, level)) | (on ? ON_FLAG : 0);   // OGH writes 0xE4 (on) / 0x64 (off)
            Bios.Call(CMD, OP_LIGHT_SET, new byte[] { (byte)v, 0, 0, 0 }, 4);
        }
    }

    /// <summary>Simulated keyboard for the preview build.</summary>
    public sealed class DemoLighting : ILighting {
        // Zone ids are HP's (0 right, 1 middle, 2 left, 3 WASD), so written in that order this is a blue ramp
        // running light on the left to deep on the right, with the WASD cluster picked out in near-white.
        Rgb[] colors = { new Rgb(0x2E, 0x6B, 0xFF), new Rgb(0x33, 0xA5, 0xE6), new Rgb(0x5F, 0xCB, 0xE0), new Rgb(0xF2, 0xEC, 0xE6) };
        int light = 0xE4;
        public LightKind Kind { get { return LightKind.Zones; } }
        public bool Inert { get { return false; } }
        public int Zones { get { return 4; } }
        public string Describe { get { return "4 zones"; } }
        public bool Numpad { get { return false; } }
        public Rgb[] GetColors() { return (Rgb[])colors.Clone(); }
        public void SetColors(Rgb[] c) { for (int i = 0; i < 4 && i < c.Length; i++) colors[i] = c[i]; }
        public int GetBacklight() { return light; }
        public void SetBacklight(bool on, int level) { light = Math.Max(0, Math.Min(100, level)) | (on ? 0x80 : 0); }
    }
}
