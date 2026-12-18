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
    }
}
