// SPDX-License-Identifier: GPL-3.0-or-later
// Run build.cmd board-tests. The real Windows mailbox is excluded from this test build.
using System;
using System.Reflection;
using Ohman;

namespace Ohman {
    static class Mailbox {
        public const string Describe = "test";
        public static int writes, rgb, last, stored;
        public static byte[] store;
        public static bool Takes;                  // the colour table accepts a write
        public static byte[] Invoke(uint command, uint op, byte[] data, int size, out uint rc) {
            rc = 0;
            var d = new byte[size];
            if (command == Bios.CMD_DEFAULT && op == BiosLighting.OP_KBD_TYPE) return d;
            if (command != BiosLighting.CMD) throw new Exception("unexpected mailbox");
            switch (op) {
                case BiosLighting.OP_PLATFORM_INFO: d[0] = 1; break;
                case BiosLighting.OP_COLOR_GET: break;
                case BiosLighting.OP_COLOR_SET: rgb++; rc = Takes ? 0u : 3u; break;
                case BiosLighting.OP_COLOR_STORE: stored++; store = data; break;
                case BiosLighting.OP_LIGHT_GET: d[0] = 0x64; break;
                case BiosLighting.OP_LIGHT_SET: writes++; last = data[0]; break;
                default: throw new Exception("unexpected lighting command");
            }
            return d;
        }
    }
}

/// <summary>A board that drives modes and max fan but refuses to say how fast its fans turn (8787, 8603).</summary>
sealed class SilentFans : IHardware {
    public int FanReads, ChassisReads, MaxOn, Levels, Pl1, Pl2, Budget;
    public bool Firmware, RefuseMode;
    public bool Answers;
    public bool IsDemo { get { return false; } }
    public int GetFanCount() { return 2; }
    public int GetFanCountPassive() { return 2; }
    public int GetFanTableMax() { return -1; }
    public int[] GetFanLevels() { FanReads++; if (!Answers) throw new BiosException(Bios.OP_FAN_LEVEL_GET, 3); return new[] { 25, 25 }; }
    public int GetTemperature() { ChassisReads++; throw new Exception("Generic failure"); }
    public bool GetMaxFan() { return false; }
    public GpuPowerState GetGpuPower() { return new GpuPowerState(); }
    public SystemInfo GetSystemInfo() { return new SystemInfo(); }
    public void SetMode(byte mode, bool byBios) { if (RefuseMode) throw new Exception("mode refused"); Firmware = byBios; }
    public void SetMaxFan(bool on) { if (on) MaxOn++; }
    public void SetFanLevels(int a, int b) { Levels++; }
    public void SetConcurrentTdp(int w) { Budget = w; }
    public void SetCpuPowerLimits(int a, int b) { Pl1 = a; Pl2 = b; }
    public void SetGpuPower(bool c, bool p, int t) { }
    public int GetGpuMode() { return 0; }
    public void SetGpuMode(int m) { }
}
sealed class LimitPort : CpuPort {
    public ulong Value = Pair;
    public const ulong Pair = 77ul * 8 | (77ul * 8 << 32) | (1ul << 15) | (1ul << 47) | (1ul << 17);
    public int Writes;
    public override bool ReadMsr(uint reg, out ulong value) { value = reg == 0x606 ? 3ul : Value; return reg == 0x606 || reg == 0x610; }
    public override bool WriteMsr(uint reg, ulong value) { if (reg != 0x610) throw new Exception(); Writes++; Value = value; return true; }
    public override bool ReadPair(uint a, uint b, out ulong x, out ulong y) { x = y = 0; return false; }
}
sealed class Registers : IEcRegisters {
    public readonly byte[] Ram = new byte[256];
    public int Read(byte r, out byte v) { v = Ram[r]; return 0; }
    public int Write(byte r, byte v) { Ram[r] = v; return 0; }
}
sealed class GpuPowerStub : IHardware {
    public GpuPowerState Gpu = new GpuPowerState { CustomTgp = false, Ppab = true, PeakTemp = 87 };
    public bool Fail, LastCustomTgp, LastPpab;
    public int Writes, LastPeakTemp;
    public bool IsDemo { get { return false; } }
    public int GetFanCount() { return 2; }
    public int GetFanCountPassive() { return 2; }
    public int GetFanTableMax() { return 43; }
    public int[] GetFanLevels() { return new[] { 20, 20 }; }
    public int GetTemperature() { return 45; }
    public bool GetMaxFan() { return false; }
    public GpuPowerState GetGpuPower() { if (Fail) throw new BiosException(Bios.OP_GPU_POWER_GET, 3); return Gpu; }
    public SystemInfo GetSystemInfo() { return new SystemInfo { Valid = true, ThermalPolicy = 0 }; }
    public void SetMode(byte mode, bool byBios) { }
    public void SetMaxFan(bool on) { }
    public void SetFanLevels(int a, int b) { }
    public void SetConcurrentTdp(int w) { }
    public void SetCpuPowerLimits(int a, int b) { }
    public void SetGpuPower(bool c, bool p, int t) { if (Fail) throw new BiosException(Bios.OP_GPU_POWER_SET, 3); Writes++; LastCustomTgp = c; LastPpab = p; LastPeakTemp = t; }
    public int GetGpuMode() { return 0; }
    public void SetGpuMode(int m) { }
}

static class BoardTests {
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }
    static Engine.FanRoute Route(Engine engine) {
        return (Engine.FanRoute)typeof(Engine).GetMethod("ChooseRoute", Private).Invoke(engine, null);
    }
    static Release Parse(string json) {
        using (var stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
            return Update.ParseRelease(stream, "Ohman.exe", true);
    }
    static void Main() {
        string json = @"{""name"": ""Ohman.exe"", ""tag_name"": ""v1.4.7"", ""assets"": [
            {""name"": ""Ohman-win-arm64.exe"", ""size"": 3, ""browser_download_url"": ""wrong""},
            {""name"": ""Ohman-win-x64.exe"", ""size"": 4, ""browser_download_url"": ""fallback""},
            {""browser_download_url"": ""expected"", ""uploader"": {""name"": ""other""},
             ""size"": 1716224, ""name"" : ""Ohman.exe""}]}";
        var release = Parse(json);
        Check(release.Tag == "1.4.7" && release.AssetUrl == "expected" && release.Size == 1716224, "formatted GitHub response, reordered properties");
        Check(Parse(json.Replace(" ", "")).AssetUrl == "expected", "compact response");
        Check(Parse(json.Replace("Ohman.exe", "Ohman.zip")).AssetUrl == "fallback", "prefer x64 over ARM");
        Check(Parse(@"{""tag_name"":""v9"",""assets"":[{""name"":""Ohman.exe""},{""size"":12,""browser_download_url"":""wrong""}]}").AssetUrl == null, "never borrow a neighbouring asset URL");
        // Evaluate laptop profiles on desktop build hosts too. Never start the engine or call real firmware.
        typeof(Platforms).GetField("desktop", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, 0);
        var info = new SystemInfo { Valid = true, ThermalPolicy = 0 };
        var s = new Settings { NoPersist = true, Light = 1, LightEffect = 0 };
        var e = new Engine(new DemoHardware(), s) { Scripted = true, P = Platforms.Generic("8a4f", info) };
        Check(e.EcFanRouteWanted && Route(e) == Engine.FanRoute.Mailbox, "8A4F without driver");
        e.Ec = new EmbeddedController(new DemoEcPorts(), e.P.Ec);
        Check(Route(e) == Engine.FanRoute.Mailbox, "8A4F unverified map");
        typeof(Engine).GetField("ecVerified", Private).SetValue(e, true);
        Check(Route(e) == Engine.FanRoute.Ec, "8A4F verified map on first launch");
        info.SwFanControl = true;
        e.P = Platforms.Generic("8A4F", info);
        Check(Route(e) == Engine.FanRoute.Mailbox, "firmware advertising software fan control");
        info.ThermalPolicy = 1;
        info.SwFanControl = false;
        Check(Platforms.Generic("8A4F", info).DriverFor == DriverFor.None, "different thermal policy retains default");
        e.P = Platforms.Generic("8E9A", info);
        Check(e.P.Ec == null && e.P.ModeCool == e.P.ModeEco, "8E9A has no legacy EC or distinct Cool profile");
        Check(Families.EcCandidate("8C58") && !Families.EcCandidate("8D88"), "existing controller rules");
        Check(Platforms.Generic("8575", new SystemInfo()) == null, "8575 unknown thermal policy");
        var b = (BiosLighting)Activator.CreateInstance(typeof(BiosLighting), Private, null, new object[] { 1, LightKind.Zones, 4 }, null);
        b.Slots = Platforms.ZoneSlots("8F21");
        var table = new byte[128];
        for (int slot = 0; slot < 4; slot++) table[25 + slot * 3] = (byte)(slot + 1);
        Check(b.TableReport(table).EndsWith("040000,010000,030000,020000"), "8F21 physical zones");
        b.Slots = Platforms.ZoneSlots("8EDE");
        Check(b.TableReport(table).EndsWith("040000,030000,020000,010000"), "8EDE physical zones");
        Check(b.TableReport(null) == "" && b.TableReport(new byte[36]) == "", "short or refused colour read");
        e.Light = b;
        e.LightColors = new Rgb[4];
        Check(e.BlackZones, "8EDD all-black Static");
        s.LightEffect = 3;
        Check(!e.BlackZones, "Wave has its own colours");
        s.LightEffect = 0;
        b = BiosLighting.Detect();
        e.Light = b;
        Check(e.WhiteBacklight && !e.BlackZones && b.TableReport(table) == "", "white backlight has no RGB controls");
        e.SetLight(1, 3, false);
        Check(Mailbox.last == 0xE4 && Mailbox.writes == 1 && s.LightEffect == 0, "white backlight on");
        e.SetLight(0, 0, false);
        Check(Mailbox.last == 0x64 && Mailbox.writes == 2 && Mailbox.rgb == 0, "white backlight off without RGB writes");
        e.SetLightColor(null, new Rgb(255, 0, 0));
        Check(e.LightColors[0].R == 0, "ignore colour edits on white backlights");
        SilentFanTests();
        EcRetryTests();
        EffectTests();
        UnleashedTests();
        DecemberBoards();
        StoredColourTests();
        MaxFanTests();
        FanStopTests();
        ExitQueueTests();
        OverlayTests();
        GpuPowerTests();
    }
    static void Set(Engine e, string field, object value) { typeof(Engine).GetField(field, Private).SetValue(e, value); }
    static Engine Laptop(IHardware hw, string board, int budget = 0) {
        var info = new SystemInfo { Valid = true, ThermalPolicy = budget > 0 ? 1 : 0, DefaultConcurrentTdp = budget };
        return new Engine(hw, new Settings { NoPersist = true, Light = 0, LightEffect = 0 }) { Scripted = true, BiosOk = true, Supported = true, Board = board, P = Platforms.Generic(board, info) };
    }
    static void Tick(Engine e, char which, int seconds) { e.ScriptedNow = e.ScriptedNow.AddSeconds(seconds); e.ScriptedTick(which); }
    static void SilentFanTests() {
        var hw = new SilentFans();
        var e = Laptop(hw, "8787");
        e.CpuTemp = 60;
        for (int i = 0; i < 8; i++) Tick(e, 'g', 10);
        Check(!e.GuardActive && hw.MaxOn == 0, "guard stays out of the way while cool, fan speeds unknown");
        e.CpuTemp = 100;
        for (int i = 0; i < 8; i++) Tick(e, 'g', 10);
        Check(e.GuardActive && hw.MaxOn > 0, "guard engages on CPU heat when the firmware refuses fan speeds");
        Check(hw.FanReads == 5, "a reading refused five times is not asked for again");
        Check(hw.ChassisReads == 16, "a call that fails as a call is still retried");
        hw = new SilentFans { Answers = true };
        e = Laptop(hw, "8787");
        Tick(e, 'g', 10);
        hw.Answers = false;
        for (int i = 0; i < 9; i++) Tick(e, 'g', 10);
        hw.Answers = true;
        int[] f = e.ReadFans();
        Check(hw.FanReads == 11 && f != null && f[0] == 25, "a reading that has answered once is never given up");
    }
    static void EcRetryTests() {
        var regs = new Registers();
        regs.Ram[0x57] = 5; regs.Ram[0xB0] = 0xC4; regs.Ram[0xB1] = 9; regs.Ram[0xB2] = 0xC4; regs.Ram[0xB3] = 9;   // 2500 rpm; 5 is not a temperature
        var e = Laptop(new SilentFans(), "8A4F");
        e.P.DriverFor = DriverFor.FanLevels;
        e.Ec = new EmbeddedController(new EcRegisterPorts(regs), e.P.Ec);
        Set(e, "ecVerifyQuickLeft", 24);
        e.CpuTemp = 50;
        Tick(e, 'f', 5);
        Check(!e.EcVerified && e.Route == Engine.FanRoute.Mailbox && regs.Ram[0x62] == 0, "a map that does not fit is not written");
        regs.Ram[0x57] = 45;
        Tick(e, 'f', 5);
        Check(e.EcVerified && e.Route == Engine.FanRoute.Ec && regs.Ram[0x62] == 6 && regs.Ram[0x34] >= 18, "the fan tick takes the EC route as soon as the map fits (#205)");
        e.Route = Engine.FanRoute.Mailbox;               // as after three failed EC writes
        Tick(e, 'f', 60);
        Check(e.Route == Engine.FanRoute.Ec, "a board known to refuse levels gets its EC route back on the next write");
    }
    static void EffectTests() {
        var e = new Engine(new DemoHardware(), new Settings { NoPersist = true }) { Scripted = true, Light = new DemoLighting(), LightColors = new Rgb[4] };
        int frames = 0;
        e.FrameChanged += delegate { System.Threading.Interlocked.Increment(ref frames); };
        e.SetLight(1, 2, false);
        System.Threading.Thread.Sleep(700);
        Check(frames > 1, "effect runs with the display on");
        e.OnDisplay(false);
        System.Threading.Thread.Sleep(200);
        int at = frames;
        System.Threading.Thread.Sleep(700);
        Check(frames == at, "effect rests while the display is off");
        e.SetLight(1, 3, false);
        System.Threading.Thread.Sleep(500);
        Check(frames == at, "an effect picked with the display off waits for it");
        e.OnDisplay(true);
        System.Threading.Thread.Sleep(700);
        Check(frames > at + 1, "effect carries on when the display returns");
        e.SetLight(1, 0, false);
        e.OnDisplay(false); e.OnDisplay(true);
        System.Threading.Thread.Sleep(200); at = frames;
        System.Threading.Thread.Sleep(500);
        Check(frames == at, "a stopped effect is not started by the display");
    }
    /// <summary>The overlay's arithmetic, on frames whose numbers are known, and its settings through the file's own text.</summary>
    static void OverlayTests() {
        const long S = 10000000;
        var w = new FrameWindow(S);
        long t = 50 * S;
        for (int i = 0; i < 20 * 100; i++) { w.Add(t); t += S / 100; }                       // 20 s at 100 fps
        long last = t - S / 100;
        var r = w.Read(last, true, 100);
        Check(Math.Abs(r.Fps - 100) < 0.01 && Math.Abs(r.Ms - 10) < 0.01, "a steady 100 fps reads 100 (" + r.Fps + ")");
        Check(Math.Abs(r.Low - 100) < 0.01, "and its 1% low is the same");
        Check(r.Graph.Length == 100 && Math.Abs(r.Graph[99] - 10) < 0.01 && Math.Abs(r.Graph[0] - 10) < 0.01, "the graph is flat at 10 ms, end to end");
        Check(w.Read(last + 2 * S, true, 0).Fps == 0, "nothing for two seconds is not a frame rate");
        // #229: one late buffer from another core can arrive after the newest game frames.
        w.Add(last - 3 * S);
        Check(Math.Abs(w.Read(last, false, 0).Fps - 100) < 0.01, "a late event cannot hide the FPS-only window");
        w.Add(last - 65 * S);
        r = w.Read(last, true, 100);
        Check(Math.Abs(r.Fps - 100) < 0.01 && Math.Abs(r.Low - 100) < 0.01 && r.Graph != null, "a late event cannot hide the longer windows");
        w.Clear();
        w.Add(last); w.Add(last);
        Check(w.Read(last, false, 0).Fps == 0, "one distinct timestamp is not a frame rate");
        w.Add(last - S / 100);
        Check(Math.Abs(w.Read(last, false, 0).Fps - 100) < 0.01, "the same timestamp twice does not double the rate");
        w.Add(last + 3 * S);
        Check(Math.Abs(w.Read(last, false, 0).Fps - 100) < 0.01, "a sample ahead of the read clock waits for its turn");
        // one hitch of 50 ms, five seconds back
        w.Clear(); t = 50 * S;
        for (int i = 0; i < 1000; i++) { w.Add(t); t += i == 499 ? S / 20 : S / 100; }
        r = w.Read(t - S / 100, true, 100);
        int peak = 0; for (int i = 0; i < 100; i++) if (r.Graph[i] > r.Graph[peak]) peak = i;
        Check(Math.Abs(r.Graph[peak] - 50) < 0.01 && peak >= 48 && peak <= 51, "a hitch stands where it happened (" + peak + ")");
        Check(double.IsNaN(r.Low), "999 frame times are too few for a 1% low");
        // events of two processor cores, out of order; a loading screen is not a frame
        w.Clear();
        for (int i = 0; i < 1200; i += 2) { w.Add(60 * S + (i + 1) * S / 200); w.Add(60 * S + i * S / 200); }
        for (int i = 0; i < 1200; i++) w.Add(72 * S + i * S / 200);
        r = w.Read(72 * S + 1199 * S / 200, true, 0);
        Check(Math.Abs(r.Fps - 200) < 0.01 && Math.Abs(r.Low - 200) < 0.01 && r.Graph == null, "out of order and across a loading screen, still 200 (" + r.Fps + ", " + r.Low + ")");
        // more than it holds
        w.Clear();
        for (int i = 0; i < 70000; i++) w.Add(80 * S + i * S / 1000);
        Check(Math.Abs(w.Read(80 * S + 69999 * S / 1000, true, 100).Fps - 1000) < 0.01, "a menu at 1000 fps fits");
        w.Add(5 * S);
        Check(Math.Abs(w.Read(80 * S + 69999 * S / 1000, false, 0).Fps - 1000) < 0.01, "a wrapped buffer also tolerates a late event");

        var a = new Settings { NoPersist = true };
        Check(!a.Overlay.On && a.Overlay.Has(OverlayItem.Fps) && !a.Overlay.Has(OverlayItem.Ram), "off until asked for");
        a.Overlay = new OverlayLook { On = true, Always = true, Private = false, Layout = OverlayLook.Line, Size = 2, Spot = 4, Shade = 35, Show = OverlayItem.Fps | OverlayItem.Vram | OverlayItem.Time };
        var text = new System.Text.StringBuilder();
        a.Overlay.Write(text);
        var b = new Settings { NoPersist = true };
        foreach (string line in text.ToString().Split('\n')) { int eq = line.IndexOf('='); if (eq > 0) b.Apply(line.Substring(0, eq), line.Substring(eq + 1)); }
        var again = new System.Text.StringBuilder();
        b.Overlay.Write(again);
        Check(b.Overlay.On && b.Overlay.Spot == 4 && again.ToString() == text.ToString(), "the overlay's settings come back as they were written");
        b.Apply("Overlay.Show", "Fps, Nonsense, 8, Cpu"); b.Apply("Overlay.Shade", "900"); b.Apply("Overlay.Spot", "Middle");
        Check(b.Overlay.Show == (OverlayItem.Fps | OverlayItem.Cpu) && b.Overlay.Shade == 100 && b.Overlay.Spot == 4, "what it does not know is left alone");
        var e = new Engine(new DemoHardware(), new Settings { NoPersist = true });
        Hotkey k; Hotkey.TryParse("Ctrl+Alt+O", out k);
        Check(e.GetHotkey(HotkeyAction.Overlay).Same(k), "Ctrl+Alt+O by default");
        e.S.HotkeyText[(int)HotkeyAction.MaxFan] = "Ctrl+Alt+O";
        Check(e.GetHotkey(HotkeyAction.Overlay).IsEmpty, "unless the owner already gave it to something else");
    }
    /// <summary>The keyboards that show only what is stored in them (#176, #196, #206).</summary>
    static void StoredColourTests() {
        Check(Platforms.StoresColours("8F21") && Platforms.StoresColours("8F1E") && Platforms.StoresColours("8EDE") && !Platforms.StoresColours("8EEC"), "only the boards it was seen on store their colours");
        Mailbox.Takes = true;
        var l = BiosLighting.Detect();
        var c = new[] { new Rgb(1, 2, 3), new Rgb(4, 5, 6), new Rgb(7, 8, 9), new Rgb(10, 11, 12) };      // right, middle, left, WASD
        l.SetColors(c);
        Check(Mailbox.stored == 0, "any other keyboard is never sent the storing command");
        l.Stored = true;
        l.SetColors(c); l.SetColors(c);
        Check(Mailbox.stored == 1, "the same colours are stored once");
        Check(BitConverter.ToString(Mailbox.store, 0, 20) == "01-00-00-FF-00-00-04-0A-0B-0C-07-08-09-04-05-06-01-02-03-00" && Mailbox.store.Length == 128, "HP's header, then WASD, left, middle, right");
        c[0] = new Rgb(9, 9, 9); l.SetColors(c);
        Check(Mailbox.stored == 2, "another colour is stored");
        l.ForgetStored(); l.SetColors(c);
        Check(Mailbox.stored == 3, "and again after somebody else had the keyboard");
        Mailbox.Takes = false;
        var e = Laptop(new DemoHardware(), "8F21"); e.Light = new DemoLighting();
        e.SetLight(1, 3, false);
        Check(e.StillOnly && e.S.LightEffect == 0 && !e.EffectOn, "nothing animates there");
        // the owner's colours stay until they pick one here; the table cannot say what the keys show
        Mailbox.Takes = true; Mailbox.stored = Mailbox.rgb = 0;
        l = BiosLighting.Detect(); l.Stored = true; e.Light = l; e.LightColors = c;
        typeof(BiosLighting).GetProperty("WhiteOnly").SetValue(l, false, null);                       // the stub answers like a white backlight
        e.SetLight(1, 0, false); e.SetLightLevel(60); e.ApplyAll(false);
        Check(Mailbox.stored == 0 && Mailbox.rgb == 0, "a first start leaves the stored colours alone");
        e.SetLightColor(null, new Rgb(200, 0, 0));
        Check(Mailbox.stored == 1 && e.S.StoredChosen, "a colour picked here is stored");
        e.SetLightLevel(100);
        Check(Mailbox.stored == 2, "and from then on brightness reaches the keys");
        var again = new Settings { NoPersist = true }; again.Apply("StoredChosen", "True");
        Check(again.StoredChosen, "the choice is in the settings file");
        Mailbox.Takes = false;
    }
    /// <summary>HP's fourth mode, on the boards it was seen on and nowhere else.</summary>
    static void UnleashedTests() {
        var plain = Laptop(new DemoHardware(), "8BCD");
        Check(!plain.HasUnleashed && plain.ModeCount == 3, "a board nobody saw it on has three modes");
        plain.SetMode(Engine.Unleashed, false);
        Check(plain.ModeIndex == 2 && plain.ModeByte == plain.P.ModePerformance, "and asking for a fourth is Performance");
        Check(plain.GetHotkey(HotkeyAction.Unleashed).IsEmpty && Array.IndexOf(HotkeyTable.Shown(false), HotkeyAction.Unleashed) < 0, "with no key taken for it");

        var max = Laptop(new DemoHardware(), "8D88", 95);
        max.SetMode(Engine.Unleashed, false);
        Check(max.ModeCount == 4 && max.ModeByte == 0x04 && max.EffectiveGpu == GpuLevel.Max, "8D88: 0x04 and the GPU at its maximum");
        Check(max.CurrentTdp == 125, "8D88: the whole +30 W by default (" + max.CurrentTdp + ")");
        max.BatteryPercent = 39;
        Check(max.CurrentTdp == max.BaseTdp && max.ModeByte == 0x04, "under 40% battery the extra budget waits");
        int told = 0; max.StateChanged += delegate { told++; };
        max.ApplyAll(false); told = 0; Tick(max, 'h', 45);
        Check(told == 0, "a heartbeat with nothing new tells the window nothing");
        max.BatteryPercent = 40;
        Check(max.CurrentTdp == max.BaseTdp + 30, "and comes back at 40%");
        Tick(max, 'h', 45);
        Check(told == 1, "and the window hears of it");
        told = 0;
        max.OnPowerSource(true);
        Check(max.ModeByte == 0x31 && max.CurrentTdp == max.BaseTdp && max.ModeIndex == Engine.Unleashed, "on battery it runs as Performance and stays the chosen mode");
        Check(told == 1, "and the window hears of that too");
        max.OnPowerSource(false);
        Check(max.ModeByte == 0x04, "and is itself again on the charger");
        max.SetMode(2, false);
        Check(max.HasPowerGain && max.CurrentTdp == max.BaseTdp + 15, "8D88: Performance keeps a gain of its own");

        var amd = Laptop(new DemoHardware(), "8D26", 45);
        amd.SetMode(2, false);
        Check(!amd.HasPowerGain && amd.CurrentTdp == 45, "8D26: no slider in Performance, the plain budget");
        amd.SetMode(Engine.Unleashed, false);
        Check(amd.HasPowerGain && amd.CurrentTdp == 65, "8D26: +20 W in Unleashed");

        var arrow = Laptop(new DemoHardware(), "8D2F", 45);
        arrow.SetMode(2, false);
        Check(arrow.HasPowerGain && arrow.CurrentTdp == 60, "8D2F: Performance keeps the gain it had");
        arrow.SetMode(Engine.Unleashed, false);
        Check(arrow.ModeByte == 0x04 && arrow.CurrentTdp == 75, "8D2F: 75 W in Unleashed (#212)");

        var s = new Settings { NoPersist = true };
        s.Apply("ModeIndex", "3"); s.Apply("M3.Fan", "Max");
        Check(s.ModeIndex == 3 && s.Cur == s.Modes[3], "the settings file carries it");
    }
    static void DecemberBoards() {
        foreach (string board in new[] { "8F21", "8f1e", "8912" }) {
            bool wide = Platforms.WideGamingZone(board);
            string keys = board == "8912" ? "WASD" : "QWERASDF";
            var layout = KeyboardLayouts.Build(true, 4, wide);
            Check(layout.FindAll(k => k.Zone == KeyboardLayouts.ZoneWasd).Count == keys.Length &&
                layout.TrueForAll(k => k.Zone != KeyboardLayouts.ZoneWasd || (k.Label.Length == 1 && keys.Contains(k.Label))) &&
                KeyboardLayouts.ZoneName(4, KeyboardLayouts.ZoneWasd, wide) == keys, board + " fourth lighting zone");
        }
        var hw = new SilentFans();
        var e = Laptop(hw, "878A");
        Check(e.P.Ec == null && e.P.FirmwareFansOnly && e.P.DriverFor == DriverFor.None, "878A skips PawnIO EC only");
        e.S.FirmwareFansOnly = e.P.FirmwareFansOnly;
        e.S.Cur.Fan = FanMode.Custom;
        e.ApplyAll(false);
        Check(hw.Firmware && e.S.Fan == FanMode.Auto && e.S.Cur.Fan == FanMode.Custom, "BIOS takes over without erasing the saved curve");
        e.SetFan(FanMode.Max, 20, 20, false);
        e.SetFan(FanMode.Manual, 20, 20, false);
        Check(hw.MaxOn > 0 && hw.Levels == 0 && hw.Firmware && !e.CanSetFanLevels, "878A keeps Max and sends no fan levels");
        e.Park();
        Check(hw.Levels == 0 && hw.Firmware, "firmware-only fans stay with the BIOS on exit");
        Check(Laptop(hw, "8786").P.Ec != null, "neighbour keeps EC");
        var linux = Platforms.Generic("878A", new SystemInfo { Valid = true, ThermalPolicy = 1 }, false);
        Check(!linux.FirmwareFansOnly && linux.Ec != null && linux.DriverFor == DriverFor.FanLevels, "Linux keeps the fan route verified in #225");

        e = Laptop(hw, "8D87", 60);
        e.BatteryPercent = 80;
        hw.RefuseMode = true;
        e.SetMode(3, false);
        Check(hw.Pl1 == 0, "no raised package limit after refused mode");
        hw.RefuseMode = false;
        e.SetMode(3, false);
        Check(e.ModeByte == 4 && hw.Pl1 == 100 && hw.Pl2 == 100 && hw.Budget == 0 && !e.HasPowerGain, "8D87 uses package pair in L8");
        e.OnPowerSource(true);
        Check(hw.Pl1 == 60 && hw.Pl2 == 60, "8D87 restores base when unplugged");
        e.OnPowerSource(false);
        e.SetMode(1, false);
        Check(hw.Pl1 == 60 && hw.Pl2 == 60, "8D87 restores base in Balanced");
        e.BatteryPercent = -1;
        e.SetMode(3, false);
        Check(hw.Pl1 == 60, "8D87 waits for a battery reading");
        e.BatteryPercent = 255;
        e.ApplyAll(false);
        Check(hw.Pl1 == 60 && e.GainHeld, "an invalid charge reading cannot enable 100 W");
        e.BatteryPercent = 40;
        e.ApplyAll(false);
        Check(hw.Pl1 == 100, "8D87 accepts the documented minimum on AC");
        e.BatteryPercent = -1;
        e.ApplyAll(false);
        Check(hw.Pl1 == 60 && e.GainHeld, "8D87 returns to base when the battery reading disappears");
        bool bat; int pct;
        Check(Power.Decode(1, 8, 40, out bat, out pct) && !bat && pct == 40, "Windows AC and charge are read together");
        Check(Power.Decode(0, 1, 80, out bat, out pct) && bat && pct == 80, "Windows DC remains DC");
        Check(!Power.Decode(255, 1, 80, out bat, out pct) && pct == -1, "unknown line state is not AC");
        Check(Power.Decode(1, 1, 255, out bat, out pct) && pct == -1, "unknown charge is not 100 percent");
        Check(Power.Decode(1, 128, 100, out bat, out pct) && pct == -1, "no system battery gives no charge reading");
        Check(Power.Decode(1, 255, 100, out bat, out pct) && pct == -1, "unknown battery flags give no charge reading");
        e.BatteryPercent = 80;
        e.ApplyAll(false);
        Check(hw.Pl1 == 100, "8D87 eligible again");
        e.Park(true);
        Check(hw.Pl1 == 60 && hw.Pl2 == 60, "8D87 drops the high limit on exit");
        e = Laptop(hw, "8D87", 60);
        e.BatteryPercent = 39;
        e.SetMode(3, false);
        Check(hw.Pl1 == 60 && !Laptop(hw, "8D87", 45).HasUnleashed, "8D87 battery and budget gates");

        var port = new LimitPort();
        e = Laptop(new DemoHardware(), "8D2F", 45);
        e.Cpu = new IntelCpu(port);
        e.SetMode(3, false);
        e.SetTdpOffset(10, false);
        Check(e.CurrentTdp == 55 && port.Writes == 0, "shared budget does not change PL1");
        e.SetMode(0, false);
        Check(port.Value == (LimitPort.Pair & ~0x7ffful | 45ul * 8), "8D2F restores PL1 only in Eco");
        e.SetMode(2, false);
        Check(port.Value == LimitPort.Pair && port.Writes == 2, "higher mode undoes our PL1 reduction");
        e.SetMode(1, false);
        port.Value ^= 1ul << 18;
        e.SetMode(2, false);
        Check(port.Writes == 3, "external time-window change cancels our restore");
        foreach (ulong other in new[] { LimitPort.Pair | (1ul << 63), LimitPort.Pair - 8, LimitPort.Pair & ~(1ul << 15), LimitPort.Pair - (8ul << 32) }) {
            port.Value = other;
            e.SetMode(1, false);
            Check(port.Value == other && port.Writes == 3, "locked, disabled or different limits left alone");
        }
    }
    // #214: a mode change can be sitting behind a slow operation when the window exits.
    static void ExitQueueTests() {
        var hw = new SilentFans();
        var e = Laptop(hw, "8D87", 60);
        e.BatteryPercent = 80;
        e.SetMode(3, false);
        using (var entered = new System.Threading.ManualResetEvent(false))
        using (var resume = new System.Threading.ManualResetEvent(false)) {
            e.Post(delegate { entered.Set(); resume.WaitOne(5000); });
            Check(entered.WaitOne(3000), "the engine worker is busy");
            var worker = (System.Threading.Thread)typeof(Engine).GetField("worker", Private).GetValue(e);
            bool ran = false;
            e.Post(delegate { ran = true; e.SetMode(3, false); });
            e.Park(true);
            resume.Set();
            Check(worker.Join(3000) && !ran && hw.Pl1 == 60 && hw.Firmware, "queued work cannot raise power after exit");
        }
        int max = hw.MaxOn;
        e.OnPowerSource(true);
        e.OnPowerSource(false);
        e.ApplyAll(false);
        e.ToggleMaxFan();
        Check(hw.Pl1 == 60 && hw.MaxOn == max && hw.Firmware, "a late power or fan action cannot undo the exit handoff");
        e.Dispose();
    }
    static int Level(Engine e, int fan) { return (int)typeof(Engine).GetField("curLevel" + fan, Private).GetValue(e); }
    /// <summary>A curve that stops the fans under 70 degrees, on a chip that sits right there (#210).</summary>
    static void FanStopTests() {
        var e = Laptop(new DemoHardware(), "8C58");
        e.S.Cur.CurveRamp = 1;
        e.SetCurve(new[] { 0, 0, 0, 0, 0, 40, 57 }, false);
        e.GpuTemp = 40; e.CpuTemp = 60;
        e.SetFan(FanMode.Custom, 30, 30, false);
        Tick(e, 'f', 5);
        Check(Level(e, 1) == 0, "off while cool");
        e.CpuTemp = 76; Tick(e, 'f', 5);
        Check(Level(e, 1) >= 18, "on past the start point");
        int stops = 0;
        for (int i = 0; i < 40; i++) { e.CpuTemp = i % 8 < 4 ? 68 : 72; Tick(e, 'f', 5); if (Level(e, 1) == 0) stops++; }
        Check(stops == 0, "a chip swinging round the start point leaves them on (" + stops + ")");
        e.CpuTemp = 67;
        for (int i = 0; i < 10; i++) Tick(e, 'f', 5);
        Check(Level(e, 1) == 18 && Level(e, 2) == 18, "at their lowest speed");
        e.CpuTemp = 62;
        for (int i = 0; i < 10; i++) Tick(e, 'f', 5);
        Check(Level(e, 1) == 0 && Level(e, 2) == 0, "and off once it is properly cooler");
        e.CpuTemp = 69; Tick(e, 'f', 5);
        Check(Level(e, 1) == 0, "stopped fans wait for the start point itself");
    }
    /// <summary>The Fans page shows a picked mode before the engine has run it, so S.Fan already reads as the new one.</summary>
    static void MaxFanTests() {
        var e = Laptop(new DemoHardware(), "8C58");
        e.SetFan(FanMode.Custom, 30, 30, false);
        FanMode was = e.S.Fan;
        e.S.Fan = FanMode.Max;
        e.SetFan(FanMode.Max, 30, 30, false, was);
        e.ToggleMaxFan();
        Check(e.S.Fan == FanMode.Custom, "leaving Max goes back to the curve it interrupted, picked on the Fans page");
        e.SetFan(FanMode.Manual, 30, 30, false);
        e.ToggleMaxFan(); e.ToggleMaxFan();
        Check(e.S.Fan == FanMode.Manual, "and the same from the hotkey");
    }
    /// <summary>Boards where 0x1A drives GPU power on its own: skip 0x22 and heal only old Eco's PPAB=0 / 75 C.</summary>
    static void GpuPowerTests() {
        Check(Platforms.NoGpuPower("8C2F") && !Platforms.NoGpuPower("8BCD"), "8C2F leaves GPU power to 0x1A; other boards keep 0x22");
        var heal = typeof(Engine).GetMethod("HealGpuPower", Private);
        var hw = new GpuPowerStub();
        var e = Laptop(hw, "8C2F");
        e.SetMode(0, false); e.SetMode(1, false); e.SetMode(2, false); e.ApplyAll(false);
        Check(!e.P.HasGpuPower && hw.Writes == 0, "8C2F never writes 0x22 across modes");

        hw.Gpu = new GpuPowerState { CustomTgp = false, Ppab = false, PeakTemp = 75 };
        heal.Invoke(e, null);
        Check(hw.Writes == 1 && !hw.LastCustomTgp && hw.LastPpab && hw.LastPeakTemp == 87, "startup heals PPAB=0 / 75 C back to Dynamic Boost and 87 C");

        hw.Gpu = new GpuPowerState { CustomTgp = true, Ppab = false, PeakTemp = 75 };
        heal.Invoke(e, null);
        Check(hw.Writes == 2 && hw.LastCustomTgp && hw.LastPpab && hw.LastPeakTemp == 87, "startup heal preserves cTGP");

        hw.Gpu = new GpuPowerState { CustomTgp = false, Ppab = true, PeakTemp = 80 };
        heal.Invoke(e, null);
        hw.Gpu = new GpuPowerState { CustomTgp = false, Ppab = false, PeakTemp = 87 };
        heal.Invoke(e, null);
        Check(hw.Writes == 2, "startup heal ignores states other than PPAB=0 and 75 C");

        hw.Fail = true;
        heal.Invoke(e, null);
        Check(hw.Writes == 2, "startup heal handles firmware failure cleanly");

        hw.Fail = false;
        hw.Gpu = new GpuPowerState { CustomTgp = false, Ppab = false, PeakTemp = 75 };
        heal.Invoke(Laptop(hw, "8BCD"), null);
        Check(hw.Writes == 2, "startup heal does not touch boards outside BiosManagesGpuPower");
    }
}
