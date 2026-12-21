// SPDX-License-Identifier: GPL-3.0-or-later
// Run build.cmd board-tests. The real Windows mailbox is excluded from this test build.
using System;
using System.Reflection;
using Ohman;

namespace Ohman {
    static class Mailbox {
        public const string Describe = "test";
        public static int writes, rgb, last;
        public static byte[] Invoke(uint command, uint op, byte[] data, int size, out uint rc) {
            rc = 0;
            var d = new byte[size];
            if (command == Bios.CMD_DEFAULT && op == BiosLighting.OP_KBD_TYPE) return d;
            if (command != BiosLighting.CMD) throw new Exception("unexpected mailbox");
            switch (op) {
                case BiosLighting.OP_PLATFORM_INFO: d[0] = 1; break;
                case BiosLighting.OP_COLOR_GET: break;
                case BiosLighting.OP_COLOR_SET: rgb++; rc = 3; break;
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
    public int FanReads, ChassisReads, MaxOn;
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
    public void SetMode(byte mode, bool byBios) { }
    public void SetMaxFan(bool on) { if (on) MaxOn++; }
    public void SetFanLevels(int a, int b) { }
    public void SetConcurrentTdp(int w) { }
    public void SetCpuPowerLimits(int a, int b) { }
    public void SetGpuPower(bool c, bool p, int t) { }
    public int GetGpuMode() { return 0; }
    public void SetGpuMode(int m) { }
}
sealed class Registers : IEcRegisters {
    public readonly byte[] Ram = new byte[256];
    public int Read(byte r, out byte v) { v = Ram[r]; return 0; }
    public int Write(byte r, byte v) { Ram[r] = v; return 0; }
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
        MaxFanTests();
    }
    static void Set(Engine e, string field, object value) { typeof(Engine).GetField(field, Private).SetValue(e, value); }
    static Engine Laptop(IHardware hw, string board) {
        var info = new SystemInfo { Valid = true, ThermalPolicy = 0 };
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
}
