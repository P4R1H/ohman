// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: control engine: settings, apply logic, keep-alive heartbeat, OMEN key watcher, OGH suppression.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Ohman {

    public enum FanMode { Auto = 0, Max = 1, Manual = 2, Custom = 3 }   // Custom = the user's own curve, per mode
    public enum KeyAction { Cycle = 0, Show = 1, MaxFan = 2, Off = 3, Run = 4 }
    public enum GpuLevel { Base = 0, Boost = 1, Max = 2 }   // {cTGP,PPAB} = {0,0} / {0,1} / {1,1}, the three payloads OGH sends

    /// <summary>Fan, power-gain and GPU choices are remembered per performance mode (like tabs): switching to a mode applies its own set.</summary>
    public sealed class ModeProfile {
        public FanMode Fan = FanMode.Auto;
        public int Fan1 = 30, Fan2 = 30;
        public int[] CurveLevels;                   // fan level at Engine.CurveTemps, the CPU fan (both when linked); null until seeded from the profile
        public int[] GpuCurveLevels;                // the GPU fan's own curve, used when CurveLinked is off
        public bool CurveLinked = true;             // one curve for both fans (the hotter chip wins)
        public int CurveFloor = 0;                  // lowest level the curve may drive (0 = the profile's own floor)
        public int CurveRamp = 5;                   // seconds the curve must want the fans before they start from off, and per 300 rpm step after (1 = at once, 10 = very gentle)
        public int TdpOffset = 0;
        public GpuLevel Gpu = GpuLevel.Boost;
        public bool GpuAuto = true;                 // follow the mode: Eco->Base, Balanced->Boost, Performance->Max (what OGH does)
        public void Apply(string k, string v) {
            int n;
            bool b;
            switch (k) {
                case "Fan": if (Settings.TryInt(v, out n)) Fan = (FanMode)Math.Max(0, Math.Min(3, n)); break;
                case "Curve": { var lv = ParseCurve(v); if (lv != null) CurveLevels = lv; break; }
                case "GpuCurve": { var lv = ParseCurve(v); if (lv != null) GpuCurveLevels = lv; break; }
                case "CurveLink": if (bool.TryParse(v, out b)) CurveLinked = b; break;
                case "CurveFloor": if (Settings.TryInt(v, out n)) CurveFloor = Math.Max(0, Math.Min(99, n)); break;
                case "CurveRamp": if (Settings.TryInt(v, out n)) CurveRamp = Math.Max(1, Math.Min(10, n)); break;
                case "Fan1": if (Settings.TryInt(v, out n)) Fan1 = n; break;
                case "Fan2": if (Settings.TryInt(v, out n)) Fan2 = n; break;
                case "TdpOffset": if (Settings.TryInt(v, out n)) TdpOffset = Math.Max(0, Math.Min(30, n)); break;   // the engine clamps again to the profile's range
                case "Gpu": if (Settings.TryInt(v, out n)) Gpu = (GpuLevel)Math.Max(0, Math.Min(2, n)); break;
                case "GpuAuto": if (bool.TryParse(v, out b)) GpuAuto = b; break;
            }
        }
        static int[] ParseCurve(string v) {
            var parts = v.Split(',');
            if (parts.Length != Engine.CurveTemps.Length) return null;
            var lv = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) if (!Settings.TryInt(parts[i].Trim(), out lv[i])) return null;
            return lv;
        }
        static string JoinCurve(int[] lv) { return string.Join(",", Array.ConvertAll(lv, delegate(int x) { return x.ToString(); })); }
        public void Write(StringBuilder sb, string prefix) {
            sb.AppendLine(prefix + "Fan=" + (int)Fan);
            sb.AppendLine(prefix + "Fan1=" + Fan1);
            sb.AppendLine(prefix + "Fan2=" + Fan2);
            sb.AppendLine(prefix + "TdpOffset=" + TdpOffset);
            sb.AppendLine(prefix + "Gpu=" + (int)Gpu);
            sb.AppendLine(prefix + "GpuAuto=" + GpuAuto);
            if (CurveLevels != null) sb.AppendLine(prefix + "Curve=" + JoinCurve(CurveLevels));
            if (GpuCurveLevels != null) sb.AppendLine(prefix + "GpuCurve=" + JoinCurve(GpuCurveLevels));
            sb.AppendLine(prefix + "CurveLink=" + CurveLinked);
            sb.AppendLine(prefix + "CurveFloor=" + CurveFloor);
            sb.AppendLine(prefix + "CurveRamp=" + CurveRamp);
        }
    }

    public sealed class Settings {
        public int ModeIndex = 1;                   // 0 Eco, 1 Balanced, 2 Performance, 3 Unleashed (where the board has it)
        // one profile per mode; Performance defaults to OGH's +15 W gain, Unleashed to all of it (Init brings it down to the board's own), the others to +0
        public readonly ModeProfile[] Modes = { new ModeProfile(), new ModeProfile(), new ModeProfile { TdpOffset = 15 }, new ModeProfile { TdpOffset = 30 } };
        public ModeProfile Cur { get { return Modes[Math.Max(0, Math.Min(Modes.Length - 1, ModeIndex))]; } }
        // Runtime restriction only. Preserve saved curves for another OS or a later fix.
        public bool FirmwareFansOnly;
        public FanMode Fan { get { return FirmwareFansOnly && Cur.Fan != FanMode.Max ? FanMode.Auto : Cur.Fan; } set { Cur.Fan = value; } }
        public int Fan1 { get { return Cur.Fan1; } set { Cur.Fan1 = value; } }
        public int Fan2 { get { return Cur.Fan2; } set { Cur.Fan2 = value; } }
        public int TdpOffset { get { return Cur.TdpOffset; } set { Cur.TdpOffset = value; } }
        public GpuLevel Gpu { get { return Cur.Gpu; } set { Cur.Gpu = value; } }
        public bool GpuAuto { get { return Cur.GpuAuto; } set { Cur.GpuAuto = value; } }
        public KeyAction Key = KeyAction.Show;      // what the OMEN key does; Shift+F11 (a normal hotkey) cycles modes
        public uint KeyId = 0, KeyData = 0;         // hpqBEvnt EventID / EventData of the OMEN key; 0 = use the platform profile's values
        public bool SuppressOgh = true;
        public bool Hotkeys = true;
        public bool EcoOnBattery = false;
        public bool SyncWinPower = true;            // mirror mode into the Windows power-mode overlay
        public bool EcoCool = false;                // true: Eco uses the BIOS "cool" fan policy (0x50). Off = exactly what OGH sends for Eco (0x30).
        public int HeartbeatSec = 45;               // firmware forgets fan settings after 120 s without a call
        // Both off unless asked for: Max is something a person turns on, and it stays on until they turn it off.
        // They were on by default, and an idle machine at max fan is below 60 C within a minute, so "Max" lasted
        // about four minutes and then read as the app dropping the setting (the maintainer's own log, 2026-11-13).
        public bool MaxBackWhenCool = false;        // leave max fan once the CPU has been below 60 C for two minutes
        public int MaxStopAfterMin = 0;             // leave max fan after this many minutes (0 = never)
        public bool ManualLinked = true;            // the two manual sliders move together
        public long UpdateChecked = 0;              // ticks of the last successful update check
        public string Lang = "auto";                // "auto", "en", "zh-CN"
        public string CheckedFrom = "";             // the build that did that check; a different one means the cache is not ours
        public string LatestVersion = "";           // newest release tag GitHub reported
        public int WinX = -1, WinY = -1;
        public bool StartHidden = false;
        public string Name = "";                    // display name shown in the window/tray (empty = "Ohman")
        public int Light = -1;                      // keyboard: 0 off, 1 Ohman's colours, 2 Windows Dynamic Lighting; -1 = not chosen yet
        public string LightColors = "";             // zone colours RRGGBB,RRGGBB,... (seeded from the firmware on first run)
        public int LightLevel = 100;                // brightness 0..100, applied by scaling the colours (firmware level byte is unverified)
        public int LightEffect = 0;                 // 0 static, 1 breathe, 2 cycle, 3 wave (software effects, ~8 frames/s)
        public int LightSpeed = 3;                  // 1..5
        public bool HideLight = false;              // the owner turned the keyboard controls off: nothing is read or written to it
        public bool WhiteLightSeen = false;         // a white-only backlight was detected and HideLight set for it, once
        public int RefreshHz = 0;                  // chosen panel refresh rate (0 = leave Windows alone)
        public bool LowHzOnBattery = false;         // lowest refresh rate on battery, back to RefreshHz (or the highest) on AC
        public bool ChargeLimit = false;            // stop charging at 80% (Linux, tested boards)
        public bool TrayTemp = true;                // CPU temperature drawn on the tray icon
        public bool TrayDigits;                     // #227: large mode-coloured digits without the diamond
        public int PollMs = 2000;                   // sensor refresh while the window is open
        public bool TookWinLighting = false;        // we switched Windows Dynamic Lighting off and owe it back
        public bool PerKeyReset = false;            // the one-time clear of the all-white per-key array
        public bool McuLightChosen = false;         // a Primax per-key keyboard is left alone until its owner picks a mode
        public bool StoredChosen = false;           // a keyboard that keeps its colours in memory keeps them until its owner picks one here
        public bool McuLayoutMigrated = false;      // 1.2.3: keys first drawn in 1.2.3 took their old neighbour's colour
        public string AutostartExe = "";            // the exe the logon task was last registered for
        public int FanBeforeMax = 0;                // FanMode that Max interrupted; survives a restart
        public int DeadZone = 0;                    // the ACPI zone reading (tenths of a kelvin) that proved to be a constant here, 0 = none
        public bool InfoDismissed = false;          // the first-on-this-board note, closed by the user
        public bool Guard = true;                   // thermal guard: force max fan when the machine runs away
        public int GuardCpu, GuardChassis;          // the guard's own limits, 0 = the profile's
        public int GuardLevel;                      // what it forces: 0 = max fan, else a fan level
        public int GuardHold;                       // seconds below the limits before it lets go, 0 = the profile's
        public bool UpdateOnLaunch = true;          // ask GitHub for the latest release when Ohman starts (once a day)
        public string KeyCommand = "";              // KeyAction.Run: command line the OMEN key starts
        public string[] HotkeyText = new string[HotkeyTable.Count];   // per action: null = default, "" = none, else "Ctrl+Alt+E"
        public bool DriverUse = true;               // use the PawnIO driver when it is installed
        public int FanCeilingSeen;                  // top fan level measured on this machine, 0 = not learned yet
        public int FanCeilingRule;                  // 1: FanCeilingSeen was learned under the rule that a lower ceiling needs max fan
        public bool MaxIgnored;                     // this firmware takes the max-fan command and does nothing with it
        public string FanLevelsRefusedOn = "";       // board whose firmware refused fan levels with its own error code in an earlier session
        public bool DriverInstalledByOhman = false; // we put it there, so Uninstall may offer to take it away
        public bool DriverRestartPending = false;   // the installer asked for a restart and has not had one
        public string DriverNudgeDismissed = "";    // the Ohman version whose Home-page nudge was closed
        public bool NoPersist;                      // set when --set overrides are in effect: never write them back to the file
        public int SavedModeOverride = -1;          // while battery forces Eco, the file keeps the user's own mode
        public int BenchWarm = 0, BenchMeasure = 1; // benchmark: warm up auto / 2:00 / skip, measure 0:30 / 1:00 / 3:00
        public int ShareLayout = 0;                 // share card: 0 Summary, 1 Graphs, 2 Square
        public bool BenchPill = true;               // the small overlay over the game during a run
        public OverlayLook Overlay = new OverlayLook();   // the in-game overlay; replaced whole, never edited in place
        public readonly Dictionary<string, string> GameSettings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // per game (exe name, lower case): the settings line the owner typed

        static readonly string File_ = AppPaths.StateFile;

        public bool FirstRun;                       // no state file yet: first launch on this machine
        public int Ver;                             // version of the file this was read from; 0 = written before versioning
        public const int FileVer = 3;
        public static Settings Load() {
            var s = new Settings();
            try {
                if (!File.Exists(File_)) { s.FirstRun = true; return s; }
                foreach (string raw in File.ReadAllLines(File_)) {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.Length == 0 || line[0] == '#' || eq < 1) continue;
                    s.Apply(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
                }
                s.Migrate();
            } catch (Exception ex) { Log.Write("settings load: " + ex.Message); }
            return s;
        }

        /// <summary>Carry an older file forward. A default that changes is invisible to anyone who already has a file:
        /// the old default is sitting in it as if they had chosen it. Each step here undoes exactly one such change.</summary>
        void Migrate() {
            // v1: the OMEN key defaulted to Cycle. It now opens the window (Shift+F11 cycles), so a file that never
            // saw the new default and still says Cycle is the old default, not a choice.
            if (Ver < 2 && Key == KeyAction.Cycle) { Key = KeyAction.Show; Log.Write("settings: OMEN key moved to the new default (open the window)"); }
            // v2: max fan ended by itself by default, when cool and after 30 minutes. Both are off by default now. A
            // file holding exactly that pair never had either one touched; anyone who changed one keeps both.
            if (Ver < 3 && MaxBackWhenCool && MaxStopAfterMin == 30) {
                MaxBackWhenCool = false;
                MaxStopAfterMin = 0;
                Log.Write("settings: max fan no longer stops by itself (the new default); both switches are on the Fans page");
            }
            if (Ver != FileVer) { Ver = FileVer; Save(); }
        }

        /// <summary>Apply one key=value pair (used by Load and by the --set command-line override).</summary>
        public void Apply(string k, string v) {
            var s = this;
            try {
                // per-mode keys: M0.Fan=… M1.TdpOffset=… (M0 Eco, M1 Balanced, M2 Performance, M3 Unleashed)
                if (k.Length > 3 && k[0] == 'M' && char.IsDigit(k[1]) && k[2] == '.') { int mi = k[1] - '0'; if (mi >= 0 && mi < Modes.Length) Modes[mi].Apply(k.Substring(3), v); return; }
                if (k.StartsWith("Game.", StringComparison.Ordinal)) {
                    string g = k.Substring(5).Trim().ToLowerInvariant();
                    if (g.Length > 0 && v.Trim().Length > 0) s.GameSettings[g] = v.Trim().Length > 80 ? v.Trim().Substring(0, 80) : v.Trim();
                    return;
                }
                if (k.StartsWith(OverlayLook.Prefix, StringComparison.Ordinal)) { s.Overlay.Apply(k.Substring(OverlayLook.Prefix.Length), v); return; }
                if (k.StartsWith("Hotkey.", StringComparison.Ordinal)) {
                    int hi = Array.IndexOf(HotkeyTable.Keys, k.Substring(7));
                    if (hi >= 0) s.HotkeyText[hi] = v.Trim();
                    return;
                }
                // un-prefixed keys apply to every mode (handy for hand edits and --set)
                if (k == "Fan" || k == "Fan1" || k == "Fan2" || k == "TdpOffset" || k == "Gpu" || k == "GpuAuto" || k == "Curve") { foreach (var m in Modes) m.Apply(k, v); return; }
                {
                    int n;
                    bool b;
                    switch (k) {
                        case "Ver": if (TryInt(v, out n)) s.Ver = n; break;
                        case "ModeIndex": if (TryInt(v, out n)) s.ModeIndex = Math.Max(0, Math.Min(Modes.Length - 1, n)); break;
                        case "EcoCool": if (bool.TryParse(v, out b)) s.EcoCool = b; break;
                        case "Key": if (TryInt(v, out n)) s.Key = (KeyAction)Math.Max(0, Math.Min(4, n)); break;
                        case "KeyId": if (TryInt(v, out n)) s.KeyId = (uint)n; break;
                        case "KeyData": if (TryInt(v, out n)) s.KeyData = (uint)n; break;
                        case "SuppressOgh": if (bool.TryParse(v, out b)) s.SuppressOgh = b; break;
                        case "Hotkeys": if (bool.TryParse(v, out b)) s.Hotkeys = b; break;
                        case "EcoOnBattery": if (bool.TryParse(v, out b)) s.EcoOnBattery = b; break;
                        case "SyncWinPower": if (bool.TryParse(v, out b)) s.SyncWinPower = b; break;
                        case "HeartbeatSec": if (TryInt(v, out n)) s.HeartbeatSec = Math.Max(10, Math.Min(110, n)); break;
                        case "MaxBackWhenCool": if (bool.TryParse(v, out b)) s.MaxBackWhenCool = b; break;
                        case "MaxStopAfterMin": if (TryInt(v, out n)) s.MaxStopAfterMin = Math.Max(0, Math.Min(240, n)); break;
                        case "ManualLinked": if (bool.TryParse(v, out b)) s.ManualLinked = b; break;
                        case "UpdateChecked": { long l; if (long.TryParse(v, out l)) s.UpdateChecked = l; break; }
                        case "CheckedFrom": s.CheckedFrom = v; break;
                        case "PollMs": { int pm; if (int.TryParse(v, out pm) && pm >= 500 && pm <= 5000) s.PollMs = pm; break; }
                        case "Lang": if (v == "auto" || v == "en" || v == "zh-CN") { s.Lang = v; L.Mode = v; } break;
                        case "TookWinLighting": if (bool.TryParse(v, out b)) s.TookWinLighting = b; break;
                        case "PerKeyReset": if (bool.TryParse(v, out b)) s.PerKeyReset = b; break;
                        case "McuLightChosen": if (bool.TryParse(v, out b)) s.McuLightChosen = b; break;
                        case "StoredChosen": if (bool.TryParse(v, out b)) s.StoredChosen = b; break;
                        case "McuLayoutMigrated": if (bool.TryParse(v, out b)) s.McuLayoutMigrated = b; break;
                        case "AutostartExe": s.AutostartExe = v.Length > 400 ? "" : v; break;
                        case "FanBeforeMax": if (TryInt(v, out n)) s.FanBeforeMax = Math.Max(0, Math.Min(3, n)); break;
                        case "DeadZone": if (TryInt(v, out n)) s.DeadZone = n >= 2830 && n <= 3980 ? n : 0; break;
                        case "LatestVersion": s.LatestVersion = v.Length > 24 ? v.Substring(0, 24) : v; break;
                        case "WinX": if (TryInt(v, out n)) s.WinX = n; break;
                        case "WinY": if (TryInt(v, out n)) s.WinY = n; break;
                        case "StartHidden": if (bool.TryParse(v, out b)) s.StartHidden = b; break;
                        case "Name": s.Name = v.Length > 24 ? v.Substring(0, 24) : v; break;
                        case "Light": if (TryInt(v, out n)) s.Light = Math.Max(-1, Math.Min(2, n)); break;
                        case "LightColors": s.LightColors = v; break;
                        case "LightLevel": if (TryInt(v, out n)) s.LightLevel = Math.Max(0, Math.Min(100, n)); break;
                        case "LightEffect": if (TryInt(v, out n)) s.LightEffect = Math.Max(0, Math.Min(3, n)); break;
                        case "LightSpeed": if (TryInt(v, out n)) s.LightSpeed = Math.Max(1, Math.Min(5, n)); break;
                        case "HideLight": if (bool.TryParse(v, out b)) s.HideLight = b; break;
                        case "WhiteLightSeen": if (bool.TryParse(v, out b)) s.WhiteLightSeen = b; break;
                        case "RefreshHz": if (TryInt(v, out n)) s.RefreshHz = Math.Max(0, Math.Min(500, n)); break;
                        case "LowHzOnBattery": if (bool.TryParse(v, out b)) s.LowHzOnBattery = b; break;
                        case "ChargeLimit": if (bool.TryParse(v, out b)) s.ChargeLimit = b; break;
                        case "TrayTemp": if (bool.TryParse(v, out b)) s.TrayTemp = b; break;
                        case "TrayDigits": if (bool.TryParse(v, out b)) s.TrayDigits = b; break;
                        case "Guard": if (bool.TryParse(v, out b)) s.Guard = b; break;
                        case "GuardCpu": if (int.TryParse(v, out n) && n >= 70 && n <= 105) s.GuardCpu = n; break;
                        case "GuardChassis": if (int.TryParse(v, out n) && n >= 40 && n <= 80) s.GuardChassis = n; break;
                        case "GuardLevel": if (int.TryParse(v, out n) && n >= 0 && n <= 255) s.GuardLevel = n; break;
                        case "GuardHold": if (int.TryParse(v, out n) && n >= 0 && n <= 900) s.GuardHold = n; break;
                        case "UpdateOnLaunch": if (bool.TryParse(v, out b)) s.UpdateOnLaunch = b; break;
                        case "KeyCommand": s.KeyCommand = v; break;
                        case "DriverUse": if (bool.TryParse(v, out b)) s.DriverUse = b; break;
                        case "DriverInstalledByOhman": if (bool.TryParse(v, out b)) s.DriverInstalledByOhman = b; break;
                        case "DriverRestartPending": if (bool.TryParse(v, out b)) s.DriverRestartPending = b; break;
                        case "DriverNudgeDismissed": s.DriverNudgeDismissed = v.Length > 24 ? v.Substring(0, 24) : v; break;
                        case "FanCeilingSeen": { int fc; if (int.TryParse(v, out fc) && fc >= 0 && fc <= 255) s.FanCeilingSeen = fc; break; }
                        case "FanCeilingRule": { int fr; if (int.TryParse(v, out fr)) s.FanCeilingRule = fr; break; }
                        case "MaxIgnored": s.MaxIgnored = v == "1"; break;
                        case "FanLevelsRefusedOn": s.FanLevelsRefusedOn = v.Length > 8 ? v.Substring(0, 8) : v; break;
                        case "BenchWarm": if (TryInt(v, out n)) s.BenchWarm = Math.Max(0, Math.Min(2, n)); break;
                        case "BenchMeasure": if (TryInt(v, out n)) s.BenchMeasure = Math.Max(0, Math.Min(2, n)); break;
                        case "ShareLayout": if (TryInt(v, out n)) s.ShareLayout = Math.Max(0, Math.Min(2, n)); break;
                        case "BenchPill": if (bool.TryParse(v, out b)) s.BenchPill = b; break;
                    }
                }
            } catch (Exception ex) { Log.Write("settings apply " + k + ": " + ex.Message); }
        }

        internal static bool TryInt(string v, out int n) {
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return int.TryParse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n);
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
        }

        static readonly object saveSync = new object();
        /// <summary>Remove the settings file. Only the reset uses this: it has just undone everything the file
        /// described, and leaving it would put all of it back the moment anything ran again.</summary>
        public void Delete() {
            NoPersist = true;
            try { if (System.IO.File.Exists(File_)) System.IO.File.Delete(File_); } catch { }
            // A save killed between the write and the replace leaves the tmp behind, and the reset has just
            // promised that nothing of the app is left.
            try { if (System.IO.File.Exists(File_ + ".tmp")) System.IO.File.Delete(File_ + ".tmp"); } catch { }
        }

        /// <summary>The settings line typed for a game (its exe name), or null. Through the save lock: the page writes
        /// these on the UI thread while a save may be copying them on another.</summary>
        public string GameLine(string exe) {
            string v;
            lock (saveSync) return GameSettings.TryGetValue((exe ?? "").ToLowerInvariant(), out v) ? v : null;
        }
        public void SetGameLine(string exe, string text) {
            string k = (exe ?? "").ToLowerInvariant();
            lock (saveSync) { if (string.IsNullOrEmpty(text)) GameSettings.Remove(k); else GameSettings[k] = text.Length > 80 ? text.Substring(0, 80) : text; }
        }
        public void Save() {
            if (NoPersist) return;
            try {
                lock (saveSync) { WriteFile(); }
            } catch (Exception ex) { Log.Write("save settings: " + ex.Message); }
        }
        void WriteFile() {
            {
                var sb = new StringBuilder();
                sb.AppendLine("# " + Program.AppName + " settings (edited by the app; safe to hand-edit while it is closed)");
                sb.AppendLine("Ver=" + FileVer);
                sb.AppendLine("ModeIndex=" + (SavedModeOverride >= 0 ? SavedModeOverride : ModeIndex));
                sb.AppendLine("EcoCool=" + EcoCool);
                sb.AppendLine("# per-mode profiles: M0 = Eco, M1 = Balanced, M2 = Performance, M3 = Unleashed");
                for (int i = 0; i < Modes.Length; i++) Modes[i].Write(sb, "M" + i + ".");
                sb.AppendLine("Key=" + (int)Key);
                sb.AppendLine("KeyId=" + KeyId);
                sb.AppendLine("KeyData=" + KeyData);
                sb.AppendLine("SuppressOgh=" + SuppressOgh);
                sb.AppendLine("Hotkeys=" + Hotkeys);
                sb.AppendLine("EcoOnBattery=" + EcoOnBattery);
                sb.AppendLine("SyncWinPower=" + SyncWinPower);
                sb.AppendLine("HeartbeatSec=" + HeartbeatSec);
                sb.AppendLine("Lang=" + Lang);
                sb.AppendLine("Light=" + Light);
                sb.AppendLine("LightColors=" + LightColors);
                sb.AppendLine("LightLevel=" + LightLevel);
                sb.AppendLine("LightEffect=" + LightEffect);
                sb.AppendLine("LightSpeed=" + LightSpeed);
                if (HideLight) sb.AppendLine("HideLight=True");
                if (WhiteLightSeen) sb.AppendLine("WhiteLightSeen=True");
                sb.AppendLine("RefreshHz=" + RefreshHz);
                sb.AppendLine("LowHzOnBattery=" + LowHzOnBattery);
                if (ChargeLimit) sb.AppendLine("ChargeLimit=True");
                sb.AppendLine("TrayTemp=" + TrayTemp);
                if (TrayDigits) sb.AppendLine("TrayDigits=True");
                sb.AppendLine("KeyCommand=" + KeyCommand);
                for (int i = 0; i < HotkeyTable.Count; i++) if (HotkeyText[i] != null) sb.AppendLine("Hotkey." + HotkeyTable.Keys[i] + "=" + HotkeyText[i]);   // only what differs from the defaults
                sb.AppendLine("Guard=" + Guard);
                if (GuardCpu > 0) sb.AppendLine("GuardCpu=" + GuardCpu);
                if (GuardChassis > 0) sb.AppendLine("GuardChassis=" + GuardChassis);
                if (GuardLevel > 0) sb.AppendLine("GuardLevel=" + GuardLevel);
                if (GuardHold > 0) sb.AppendLine("GuardHold=" + GuardHold);
                sb.AppendLine("UpdateOnLaunch=" + UpdateOnLaunch);
                sb.AppendLine("DriverUse=" + DriverUse);
                sb.AppendLine("DriverInstalledByOhman=" + DriverInstalledByOhman);
                sb.AppendLine("DriverRestartPending=" + DriverRestartPending);
                sb.AppendLine("DriverNudgeDismissed=" + DriverNudgeDismissed);
                sb.AppendLine("FanCeilingSeen=" + FanCeilingSeen);
                if (FanCeilingRule > 0) sb.AppendLine("FanCeilingRule=" + FanCeilingRule);
                if (MaxIgnored) sb.AppendLine("MaxIgnored=1");
                if (FanLevelsRefusedOn.Length > 0) sb.AppendLine("FanLevelsRefusedOn=" + FanLevelsRefusedOn);
                sb.AppendLine("MaxBackWhenCool=" + MaxBackWhenCool);
                sb.AppendLine("MaxStopAfterMin=" + MaxStopAfterMin);
                sb.AppendLine("ManualLinked=" + ManualLinked);
                sb.AppendLine("UpdateChecked=" + UpdateChecked);
                sb.AppendLine("LatestVersion=" + LatestVersion);
                sb.AppendLine("CheckedFrom=" + CheckedFrom);
                sb.AppendLine("PollMs=" + PollMs);
                sb.AppendLine("TookWinLighting=" + TookWinLighting);
                sb.AppendLine("PerKeyReset=" + PerKeyReset);
                sb.AppendLine("McuLightChosen=" + McuLightChosen);
                sb.AppendLine("StoredChosen=" + StoredChosen);
                if (McuLayoutMigrated) sb.AppendLine("McuLayoutMigrated=True");
                if (AutostartExe.Length > 0) sb.AppendLine("AutostartExe=" + AutostartExe);
                sb.AppendLine("FanBeforeMax=" + FanBeforeMax);
                if (DeadZone != 0) sb.AppendLine("DeadZone=" + DeadZone);
                sb.AppendLine("WinX=" + WinX);
                sb.AppendLine("WinY=" + WinY);
                sb.AppendLine("StartHidden=" + StartHidden);
                sb.AppendLine("BenchWarm=" + BenchWarm);
                sb.AppendLine("BenchMeasure=" + BenchMeasure);
                sb.AppendLine("ShareLayout=" + ShareLayout);
                sb.AppendLine("BenchPill=" + BenchPill);
                Overlay.Write(sb);
                var games = new List<string>(GameSettings.Keys);
                games.Sort(StringComparer.Ordinal);
                foreach (string g in games) if (g.IndexOf('=') < 0) sb.AppendLine("Game." + g + "=" + GameSettings[g].Replace('\r', ' ').Replace('\n', ' '));   // a key with '=' would read back as another
                sb.AppendLine("# Name=   (optional: a different display name for the window and tray; no rebuild needed)");
                if (!string.IsNullOrEmpty(Name)) sb.AppendLine("Name=" + Name);
                // Write beside the file and replace it in one step: a kill or a crash mid-save must not leave
                // a truncated file for Load to take half of - a cut-off curve line is dropped and the curve
                // quietly reseeds. The tmp exists only for the moment between the two. A filesystem without
                // an atomic replace (a FAT drive) gets the old in-place write back.
                string tmp = File_ + ".tmp";
                File.WriteAllText(tmp, sb.ToString());
                bool swapped = false;
                try { if (File.Exists(File_)) File.Replace(tmp, File_, null); else File.Move(tmp, File_); swapped = true; }
                catch (IOException) { File.WriteAllText(File_, sb.ToString()); }
                catch (PlatformNotSupportedException) { File.WriteAllText(File_, sb.ToString()); }
                finally { if (!swapped) { try { File.Delete(tmp); } catch { } } }   // whatever went wrong, no tmp stays beside the exe
            }
        }
    }

    public sealed class Engine : IDisposable {
        public readonly IHardware Hw;
        public readonly Settings S;
        public SystemInfo Info = new SystemInfo();
        public int FanCount = -1;
        public bool BiosOk;
        public string LastError = "";
        public DateTime LastHeartbeat = DateTime.MinValue;
        public volatile bool Learning;
        public uint LastEventId, LastEventData;
        public DateTime LastEventTime = DateTime.MinValue;

        public event Action StateChanged;                 // any setting applied (may fire on a worker thread)
        public event Action<string, bool> Toast;          // (message, isError)
        public event Action<KeyAction> KeyPressed;        // OMEN key matched
        public event Action<uint, uint> AnyKeyEvent;      // every hpqBEvnt
        public event Action<Rgb[]> FrameChanged;           // an effect frame was written to the keyboard (worker thread)

        public static readonly string[] ModeNames = { "Eco", "Balanced", "Performance", "Unleashed" };
        public const int Unleashed = 3;
        public bool HasUnleashed { get { return P.ModeUnleashed != 0; } }
        public int ModeCount { get { return HasUnleashed ? 4 : 3; } }
        /// <summary>Unleashed draws more than some chargers give and takes the rest from the battery, so it is a mode for
        /// the charger: on battery the laptop runs it as Performance.</summary>
        public byte[] ModeBytes { get { return new byte[] { S.EcoCool ? P.ModeCool : P.ModeEco, P.ModeBalanced, P.ModePerformance, HasUnleashed && !OnBattery ? P.ModeUnleashed : P.ModePerformance }; } }
        public bool OnBattery;                              // mirrored into the SetMode payload like OGH does (BiosAutoFanControlInDc)
        public volatile bool ScreenOff;                     // the console display is off (screen timeout, lid shut with no other screen, modern standby)

        // ---------- platform ----------
        public PlatformProfile P = new PlatformProfile { Name = "(detecting)", Boards = new string[0] };   // replaced by Init
        public string Board = "", Model = "";
        public bool Desktop;                                // a desktop: never driven, keyboard lighting left alone (#83)
        public bool Supported;                              // false = no performance writes. Lighting is probed independently.
        public bool Generic;                                // true = profile built at run time from the firmware (unverified model)
        public int GpuMode = -1;                            // graphics mode the firmware reports (0 Hybrid, 1 Discrete, 2 Optimus, 3 iGPU only), -1 unknown
        public int GpuModePending = -1;                     // mode written this session, live after a restart
        public static readonly string[] GpuModeNames = { "Hybrid", "Discrete", "Optimus", "iGPU only" };
        /// <summary>The order the choices are shown in. Optimus (2, OGH's GraphicsSwitcherMode, bit 8 of the offered set)
        /// was left out when only Hybrid boards had been seen. An OMEN 16 (8D3F) offers iGPU only, Discrete and Advanced
        /// Optimus, no Hybrid, so the automatic mode OGH gave it was the one choice missing (#128).</summary>
        public static readonly int[] GpuModeOrder = { 0, 2, 1, 3 };
        /// <summary>Modes the firmware offers (system-design byte 7): 1 iGPU only, 2 Hybrid, 4 Discrete, 8 Advanced Optimus.</summary>
        bool graphicsReadable;
        public bool GpuModeOffered(int mode) {
            if (!graphicsReadable && !Hw.IsDemo) return false;
            int bit = mode == 3 ? 1 : mode == 0 ? 2 : mode == 1 ? 4 : 8;
            return (Info.GpuModes & bit) != 0;
        }
        public ILighting Light;                             // null = lighting unavailable or hidden
        public Rgb[] LightColors = new Rgb[0];              // what the app believes the zones show
        public bool ReadOnly { get { return !Supported && !Hw.IsDemo; } }

        // ---------- the driver ----------
        // Optional, and only ever additive: with it the CPU's own temperature and power limits are read, and on
        // a board whose mailbox refuses fan levels the EC is written instead. Without it Ohman is what it was.
        public CpuRegisters Cpu;                            // null = no driver, switched off, or the CPU is not one we have a module for
        public EmbeddedController Ec;                       // null = no driver, or this board has no EC map (never guessed)
        public string DriverWhy = "";                       // why Cpu and Ec are null, for the row in Settings
        public volatile bool DriverBusy;                    // an install or removal is running
        public volatile string DriverProgress = "";         // its current step, for the row
        public enum FanRoute { Mailbox, Ec }
        public FanRoute Route = FanRoute.Mailbox;           // where fan levels go
        bool ecVerified;                                    // the EC recognised its own registers on this machine
        public string EcProof = "";                         // what it made of them, for the report
        public bool EcVerified { get { return ecVerified; } }
        public bool DriverReady { get { return Cpu != null || (Ec != null && ecVerified); } }
        /// <summary>The installed driver's version, read when the driver state changes rather than on every
        /// repaint: the row asking the registry four times a second for two values that change twice in the
        /// life of the process is exactly the kind of cost this app measures and removes.</summary>
        public Version DriverVersion;
        public bool DriverInstalled { get { return Hw.IsDemo ? DriverReady : DriverVersion != null; } }
        public bool DriverOutdated { get { return DriverVersion != null && DriverVersion < Driver.MinVersion; } }

        BiosEvents watcher;
        System.Threading.Timer heartbeat;
        DateTime lastKey = DateTime.MinValue;
        readonly object applySync = new object();
        bool ecoForcedByBattery;
        int modeBeforeBattery = 1;

        public Engine(IHardware hw, Settings s) { Hw = hw; S = s; }

        // ---------- the scripted run ----------
        // src\Scenario.cs drives an engine through a fixed script on simulated hardware and writes down every
        // call it makes, so the Windows and the Linux build can be shown to make the same ones. For that the
        // run has to be the same run every time: no timers firing when they please, no wall clock deciding an
        // outcome, nothing read from the machine it happens to be on. Scripted is that switch. It is set only
        // by the scenario, before Init, and an engine that never sets it behaves exactly as it always has:
        // Now is the wall clock, and Simulated is Hw.IsDemo.
        public bool Scripted;
        internal bool? ScriptedWindows;             // Scenario only, on simulated hardware
        /// <summary>The scripted run's clock; the scenario moves it forward between steps.</summary>
        public DateTime ScriptedNow = new DateTime(2026, 1, 1, 12, 0, 0);
        DateTime Now { get { return Scripted ? ScriptedNow : DateTime.Now; } }
        /// <summary>The same clock for what is kept in UTC and for every "how long since": local time steps an hour back
        /// in autumn, and more on a flight, and a keep-alive measured in it stops for as long. A scripted run has one
        /// clock and no time zone.</summary>
        DateTime NowUtc { get { return Scripted ? ScriptedNow : DateTime.UtcNow; } }
        /// <summary>Simulated hardware that is to be left alone by the parts that only make sense on a real
        /// laptop (the guard, the exit hand-off, the display hand-off). A scripted run wants those exercised.</summary>
        bool Simulated { get { return Hw.IsDemo && !Scripted; } }
        /// <summary>One turn of a timer's work, by hand: 'f' the fan tick, 'g' the guard, 'h' the heartbeat.
        /// The scripted run calls these in the order and at the clock times it chooses.</summary>
        public void ScriptedTick(char which) {
            if (!Scripted) return;
            if (which == 'f') FanTick(); else if (which == 'g') GuardTick(); else if (which == 'h') Heartbeat();
        }

        public int ModeIndex { get { return Math.Max(0, Math.Min(ModeCount - 1, S.ModeIndex)); } }
        public byte ModeByte { get { return ModeBytes[ModeIndex]; } }
        public string ModeName { get { return ModeNames[ModeIndex]; } }
        public int BaseTdp { get { return Info.Valid && Info.DefaultConcurrentTdp > 0 ? Info.DefaultConcurrentTdp : P.TdpBase; } }
        public int MaxOffset { get { return P.TdpGainMax; } }
        /// <summary>Whether this mode has a power gain to set. The slider follows it.</summary>
        public bool HasPowerGain { get { return !FixedPackage && P.HasPowerGain && !PowerRefused && (!P.GainOnlyUnleashed || ModeIndex == Unleashed); } }
        public volatile int BatteryPercent = -1;            // from the sensors, -1 unknown
        const int UnleashedMinBattery = 40;                 // UnleashedModeMinimumBatteryValue in OGH's log on 8D88 and 8D26
        /// <summary>Unleashed's extra budget is not sent on battery, nor with the charger in and the battery under OGH's
        /// own minimum: past what the charger gives it comes out of the battery, and a long game would empty it.</summary>
        public bool GainHeld {
            get {
                int charge = BatteryPercent;
                return ModeIndex == Unleashed && (OnBattery || (charge >= 0 && charge < UnleashedMinBattery)
                    || (FixedPackage && (charge < 0 || charge > 100)));
            }
        }
        bool FixedPackage { get { return ModeIndex == Unleashed && P.UnleashedPackageWatts > 0; } }
        public int CurrentTdp { get { return FixedPackage ? (GainHeld ? BaseTdp : P.UnleashedPackageWatts) : BaseTdp + (!HasPowerGain || GainHeld ? 0 : Math.Max(0, Math.Min(MaxOffset, S.TdpOffset))); } }   // clamped here too: the file is hand-editable
        public uint KeyId { get { return S.KeyId != 0 ? S.KeyId : P.KeyEventId; } }       // learned value wins, else the profile's
        public uint KeyData { get { return S.KeyId != 0 ? S.KeyData : P.KeyEventData; } }
        public GpuLevel EffectiveGpu { get { return S.GpuAuto ? GpuForMode(ModeIndex) : S.Gpu; } }
        public static GpuLevel GpuForMode(int modeIndex) { return modeIndex == 0 ? GpuLevel.Base : modeIndex == 1 ? GpuLevel.Boost : GpuLevel.Max; }

        // ---------- lifecycle ----------
        public DateTime LastUpdateCheck { get { return S.UpdateChecked == 0 ? DateTime.MinValue : new DateTime(S.UpdateChecked); } }
        public string LatestVersion { get { return S.LatestVersion; } }
        public bool UpdateAvailable { get { return Update.Newer(S.LatestVersion, Program.Version); } }
        int checkingUpdate;
        /// <summary>Check now bypasses the daily cache. Download explicitly requests staging even when automatic checks are off.</summary>
        public void CheckForUpdate(bool force, bool download = false) {
            if (Interlocked.Exchange(ref checkingUpdate, 1) != 0) return;
            try { CheckForUpdateCore(force, download); }
            finally { Interlocked.Exchange(ref checkingUpdate, 0); }
        }
        void CheckForUpdateCore(bool force, bool download) {
            // A cached answer belongs to the build that fetched it. Version numbers do not only go up: this one
            // went 1.2 -> 1.0 when it was renumbered for release, so a tag cached by an older build compares as
            // newer than anything we could actually offer and the update badge never clears. If the running build
            // is not the one that did the check, the cache is stale by definition and the day's wait is skipped.
            bool otherBuild = S.CheckedFrom != Program.Version;
            // A failed download should retry on the next launch even if we already know the tag.
            bool retry = UpdateAvailable && Staged == null && Update.CanReplace;
            if (!force && !otherBuild && !retry && S.UpdateChecked != 0 && (Now - LastUpdateCheck).TotalHours < 24) return;
            Release rel = Update.Latest();
            string tag = rel == null ? null : rel.Tag;
            // Only a check that actually reached GitHub may claim the cache for this build. Stamping it on a
            // failed fetch spends the new-build recheck on nothing and leaves a stale tag for another day - and
            // the day's wait with it: this runs at start, when the network is not always up yet, so a check
            // that never answered must not push the next automatic one a day out. UpdateChecked is "ticks of
            // the last successful update check" for the same reason.
            if (tag != null) { S.LatestVersion = tag; S.CheckedFrom = Program.Version; S.UpdateChecked = Now.Ticks; }
            S.Save();
            if (force && (!download || tag == null || !UpdateAvailable)) Say(tag == null ? "Update check failed" : Update.Newer(tag, Program.Version) ? "Version " + tag + " is available" : "Ohman is up to date");
            Changed();
            // Fetch it now rather than when the owner asks. This runs on a background thread already, and the
            // point of doing it here is that "restart to update" is offered only once there is something on disk
            // to restart into: a button that begins a download after it is pressed can fail after the promise.
            // Compare against what is already staged, not merely whether something is. Testing for presence meant
            // that once 1.0.6 was waiting, 1.0.7 was never fetched and the row went on offering the older build.
            // Gated on the switch as well: it promises a background download, so turning it off has to stop one,
            // and a forced check from an owner who opted out should still only tell them.
            string have = Staged ?? Program.Version;
            // While it downloads the row says so: it used to say "available" with a Download link that opened the
            // releases page, and pressing it in those few seconds sent the owner off to download it by hand (#58).
            if (rel != null && (S.UpdateOnLaunch || download) && Update.CanReplace && Update.Newer(rel.Tag, have)) {
                downloading = true; Changed();
                try {
                    if (Update.Stage(rel)) RefreshStaged();
                    else if (force) Say("Download failed. Click Download to retry or see the log.");
                }
                finally { downloading = false; Changed(); }
            }
        }
        volatile bool downloading;
        /// <summary>True while the newer build is being fetched in the background, before it is staged.</summary>
        public bool Downloading { get { return downloading; } }
        volatile string staged;
        /// <summary>The version downloaded and waiting to go in, or null. Read from the field: the UI asks on
        /// every refresh and the answer costs a file open.</summary>
        public string Staged { get { return staged; } }
        public void RefreshStaged() { staged = Update.Staged(); }
        /// <summary>Put the staged build in place and hand over to it. The window exits straight after.</summary>
        public bool StartUpdate(out string error) { return Update.Swap(out error); }

        public void Init() { Init(true); }

        /// <summary>apply=false detects the board and the keyboard and stops there. Used by the support report,
        /// which must not kill the vendor app, move the refresh rate, write a mode byte or start a fan timer --
        /// and which can run while another Ohman is already doing all four.</summary>
        public void Init(bool apply) {
            RefreshStaged();        // a build downloaded in an earlier session is still there to be offered
            if (!Scripted) { try { OnBattery = Power.OnBattery(); } catch { } }
            Board = Platforms.ReadBoard();
            Model = Platforms.ReadModel();
            Desktop = !Hw.IsDemo && Platforms.IsDesktop();
            if (Desktop) Log.Write("desktop chassis: read-only, lighting left alone");
            var prof = Platforms.Find(Board);
            Supported = prof != null || Hw.IsDemo;
            if (prof != null) P = prof;
            Log.Write("platform: model='" + Model + "' board='" + Board + "' -> " + (prof != null ? prof.Name : "no profile of its own, built from the firmware" + (Platforms.Reported(Board) ? " (verified by an owner)" : "")));
            try {
                // The fan table (0x2F) is not in every firmware's command set: a 2018 OMEN answers 0x28 happily and
                // returns rc 3 for this one. It used to be the first call in this block, so a board that simply had
                // fewer opcodes threw before BiosOk was ever set and the whole app went read-only, including the
                // mode switching that board can do perfectly well. Nothing here is allowed to decide that any more:
                // the mailbox works if 0x28 answers, and every other capability is probed on its own below.
                try { FanCount = Hw.GetFanCountPassive(); }   // never the 0x10 query here: it is the keep-alive trigger
                catch (Exception ex) { FanCount = -1; Log.Write("no fan table (" + ex.Message + "): fan readout unavailable"); }
                // Some firmware refuses 0x28 outright (rc 3). That is an answer, not a dead mailbox, so it must not
                // abort the rest of the check: a board can still have its mode bytes from a contributed readback.
                try { Info = Hw.GetSystemInfo(); }
                catch (Exception ex) { Info = new SystemInfo(); Log.Write("system data (0x28) unavailable: " + ex.Message); }


                BiosOk = true;                                 // the mailbox answers; what it will answer is decided below
                if (!Info.Valid) Log.Write("no system data: power gain and graphics cannot be offered on this board");
                if (Supported && !Hw.IsDemo && Info.Valid && Info.ThermalPolicy != P.ThermalPolicy) {
                    Supported = false;
                    Log.Write("thermal policy v" + Info.ThermalPolicy + " does not match the profile (v" + P.ThermalPolicy + "); switching to read-only");
                }
                if (prof == null && (!Hw.IsDemo || Platforms.BoardOverride != null)) {
                    // no verified profile: build one from what the firmware says about itself, the way the Linux driver does
                    var g = Platforms.Generic(Board, Info, Scripted && Hw.IsDemo ? ScriptedWindows : null);
                    if (g != null) {
                        try { Hw.GetGpuPower(); g.HasGpuPower = true; }
                        catch (BiosException ex) { Log.Write("generic: no GPU power control (" + ex.Message + ")"); }
                        // A WMI failure is not the firmware saying no: 8D2F answers 0x21 in one session and fails the call in
                        // the next (#81), and 8D40 failed it in its support run (#91), so its GPU stayed at the default limit
                        // while OGH set it to Max. Ask again from the heartbeat until it answers either way.
                        catch (Exception ex) { gpuProbePending = true; Log.Write("generic: GPU power query failed (" + ex.Message + "); asking again while the GPU is awake"); }
                        try { int top = Hw.GetFanTableMax(); if (top > g.Curve.Ceiling) g.Curve.Rescale(top); } catch { }
                        P = g;
                        Supported = true;
                        Generic = true;
                        Log.Write("generic profile: " + g.Notes + " · modes " + g.ModeEco.ToString("X2") + "/" + g.ModeBalanced.ToString("X2") + "/" + g.ModePerformance.ToString("X2") + (g.ModeUnleashed != 0 ? "/" + g.ModeUnleashed.ToString("X2") : "") + " · powerGain=" + g.HasPowerGain + " (base " + g.TdpBase + " W) · gpuPower=" + g.HasGpuPower + " · fan ceiling " + g.Curve.Ceiling);
                    } else Log.Write("generic profile not possible (" + (Desktop ? "desktop" : Info != null && Info.Valid ? "thermal policy v" + Info.ThermalPolicy : "thermal policy unknown") + "); read-only");
                }
                ApplyMeasuredCeiling();
                // Byte 7 advertises which graphics modes exist, but 8BC2 advertises them and then refuses 0x52
                // both ways: rc 3 reading, rc 6 writing. Its owner could pick a mode and nothing happened, so a
                // firmware that will not say which mode it is in does not get to be asked to change it.
                try { maxFlagOn = Hw.GetMaxFan(); if (maxFlagOn) Log.Write("max fan flag is set at start"); } catch { }
                try { GpuMode = Hw.GetGpuMode(); graphicsReadable = true; }
                catch (Exception ex) { Log.Write("graphics mode read: " + ex.Message + " - graphics switching not offered"); }
                Log.Write("BIOS ok: fans=" + FanCount + " policy=v" + Info.ThermalPolicy + " swFan=" + Info.SwFanControl + " defPL4=" + Info.DefaultPl4 + "W baseTdp=" + Info.DefaultConcurrentTdp + "W raw=" + Info.Hex + (Hw.IsDemo ? " (DEMO)" : ""));
            } catch (Exception ex) { BiosOk = false; LastError = ex.Message; Log.Write("BIOS self-test FAILED: " + ex.Message); }
            if (!P.FirmwareFansOnly && S.FanLevelsRefusedOn.Length > 0 && S.FanLevelsRefusedOn == Board && !refusedBefore) {
                refusedBefore = true;
                fanRefusals = FanWriteGiveUp - 1;
                Log.Write("fan levels: this firmware refused them in an earlier session; one more refusal and they go through the driver");
            }
            InitDriver();           // reads only; the fan route it may pick is not written until ApplyAll below
            // Everything above only looked. Everything below changes the machine, and the support report wants the
            // first half without the second: it must describe this laptop, not reconfigure it.
            if (!apply) { InitLight(false); Log.Write("probe only: nothing was applied"); return; }
            // A settings file from a laptop with Unleashed, on one without it: Performance is the nearest thing here. Only
            // once the board is known: a start the firmware did not answer knows no fourth mode, and must not forget the choice.
            if (Supported) {
                S.FirmwareFansOnly = P.FirmwareFansOnly;
                if (S.ModeIndex >= ModeCount) S.ModeIndex = ModeCount - 1;
                S.Modes[Unleashed].TdpOffset = Math.Min(MaxOffset, S.Modes[Unleashed].TdpOffset);
            }
            // take the key over only where we can also take over the fans; on an unknown board OGH stays in charge
            if (S.SuppressOgh && !Hw.IsDemo && Supported) { KillOgh(); new Thread(delegate() { SetOghTasks(true); }) { IsBackground = true }.Start(); }
            if (S.EcoOnBattery && OnBattery && ModeIndex != 0) { ecoForcedByBattery = true; modeBeforeBattery = ModeIndex; S.SavedModeOverride = modeBeforeBattery; S.ModeIndex = 0; Log.Write("on battery at start: Eco (user mode " + ModeNames[modeBeforeBattery] + " kept)"); }
            // a mode's custom curve starts as this model's own curve; before the profile is known there is nothing to copy
            foreach (var m in S.Modes) {
                if (m.CurveLevels == null) m.CurveLevels = VendorCurveAt(false);
                if (m.GpuCurveLevels == null) m.GpuCurveLevels = VendorCurveAt(true);
            }
            InitLight(true);
            ApplyRefreshRate(OnBattery);
            NoteFanMode(S.Fan);
            curveWaitUntil = NowUtc.AddSeconds(FirstReadingWaitSec);
            ApplyAll(false);
            RetryChargeRelease();
            if (Scripted) return;               // no key watcher and no timers: the script turns them by hand (ScriptedTick)
            StartKeyWatcher();
            heartbeat = new System.Threading.Timer(delegate { Heartbeat(); }, null, S.HeartbeatSec * 1000, S.HeartbeatSec * 1000);
            guard = new System.Threading.Timer(delegate { GuardTick(); }, null, 10000, 10000);
            fanTimer = new System.Threading.Timer(delegate { FanTick(); }, null, 5000, 5000);
        }

        System.Threading.Timer fanTimer;
        // ---------- max fan: a session with a length, and two ways to end by itself ----------
        DateTime maxSince = DateTime.MinValue, maxCoolSince = DateTime.MinValue;
        string maxStopReason = "";
        public int MaxMinutes { get { return maxSince == DateTime.MinValue ? 0 : (int)(NowUtc - maxSince).TotalMinutes; } }
        public TimeSpan MaxLeft {
            get {
                if (S.MaxStopAfterMin <= 0 || maxSince == DateTime.MinValue) return TimeSpan.Zero;
                var left = TimeSpan.FromMinutes(S.MaxStopAfterMin) - (NowUtc - maxSince);
                return left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
        }
        /// <summary>The max-fan session starts wherever the fans actually go to maximum: an explicit choice, a mode whose
        /// remembered setting is Max, or a restored setting at startup. Otherwise "stop after" would never fire for those.</summary>
        void NoteFanMode(FanMode mode) {
            if (mode == FanMode.Max) { if (maxSince == DateTime.MinValue) { maxSince = NowUtc; maxCoolSince = DateTime.MinValue; } }
            else { maxSince = DateTime.MinValue; maxCoolSince = DateTime.MinValue; }
        }
        /// <summary>True when the max-fan session has run its course: the chips are cool again, or the timer expired.</summary>
        bool MaxShouldStop() {
            if (maxSince == DateTime.MinValue) return false;
            if (S.MaxStopAfterMin > 0 && (NowUtc - maxSince).TotalMinutes >= S.MaxStopAfterMin) { maxStopReason = S.MaxStopAfterMin + " min elapsed"; return true; }
            if (!S.MaxBackWhenCool) { maxCoolSince = DateTime.MinValue; return false; }
            double t = double.IsNaN(CpuTemp) ? GpuTemp : double.IsNaN(GpuTemp) ? CpuTemp : Math.Max(CpuTemp, GpuTemp);
            if (double.IsNaN(t) || t >= P.Guard.MaxFanCoolBelow) { maxCoolSince = DateTime.MinValue; return false; }
            if (maxCoolSince == DateTime.MinValue) { maxCoolSince = NowUtc; return false; }
            if ((NowUtc - maxCoolSince).TotalSeconds < P.Guard.MaxFanCoolSeconds) return false;
            maxStopReason = "below " + P.Guard.MaxFanCoolBelow + "° for " + (P.Guard.MaxFanCoolSeconds / 60) + " minutes";
            return true;
        }
        void FanTick() {
            if (!BiosOk && !Hw.IsDemo) return;
            if (ReadOnly) return;   // nothing to keep alive; a Max that never started must not toast its end (#83)
            bool leaveMax = false;
            try {
                lock (applySync) {
                    // A tick queued behind the exit hand-off must not take the fans back from the firmware (Park
                    // sets stopping under this lock before its own writes).
                    if (stopping) return;
                    RetryEcVerify(true);
                    if (GuardActive) return;
                    switch (S.Fan) {
                        case FanMode.Auto: case FanMode.Custom: AutoTick(false); break;
                        case FanMode.Manual: if ((NowUtc - lastFanWrite).TotalSeconds >= 30) { WriteLevels(S.Fan1, S.Fan2, "Fan level"); lastFanWrite = NowUtc; } break;
                        case FanMode.Max:
                            if ((NowUtc - lastFanWrite).TotalSeconds >= 30) { MaxFan(true, "Max fan"); lastFanWrite = NowUtc; }
                            if (MaxShouldStop()) { Log.Write("max fan: " + maxStopReason + ", back to auto"); leaveMax = true; }
                            break;
                    }
                }
            } catch (Exception ex) { Log.Write("fan tick: " + ex.Message); }
            if (leaveMax) { Say("Max fan off · " + maxStopReason); SetFan(fanBeforeMax, S.Fan1, S.Fan2, false); }
        }

        // Work the UI hands over runs on one thread in the order it was posted. The thread pool does not promise that,
        // and applySync only serialises: two quick clicks could otherwise leave the firmware holding the first one.
        readonly Queue<Action> work = new Queue<Action>();
        readonly AutoResetEvent workReady = new AutoResetEvent(false);
        Thread worker;
        volatile bool stopping;
        public void Post(Action a) {
            if (a == null) return;
            Thread start = null;
            lock (work) {
                if (stopping) return;
                work.Enqueue(a);
                if (worker == null) { worker = new Thread(WorkLoop) { IsBackground = true, Name = "ohman-work" }; start = worker; }
            }
            if (start != null) start.Start();
            workReady.Set();
        }
        void WorkLoop() {
            while (!stopping) {
                workReady.WaitOne();                // Post, Park and Dispose all set it; a timeout here woke the CPU twice a second for nothing
                for (; ; ) {
                    Action a;
                    // #214: a queued mode change behind a slow call could re-apply 100 W after Park.
                    lock (work) { if (stopping || work.Count == 0) break; a = work.Dequeue(); }
                    try { a(); } catch (Exception ex) { Log.Write("work: " + ex); }
                }
            }
        }
        /// <summary>Put the machine back the way it was, then let the caller quit. Everything Ohman changes
        /// outside its own folder is undone here, vendor software first so the laptop has its own tools back.
        ///
        /// This exists because an owner panicked. He could not get his keyboard back, uninstalling did not help,
        /// and he had no route to the software he already knew. Anything that writes to firmware and switches off
        /// the vendor's own tools owes people a way out that does not depend on the author shipping a fix in time.
        ///
        /// The graphics mode is deliberately not reverted: changing it needs a restart and it is an explicit
        /// choice somebody made, so the dialog names it rather than silently undoing it.</summary>
        public string FactoryReset() {
            var done = new List<string>();
            try { SetOghTasks(false); done.Add("re-enabled OMEN Gaming Hub's tasks"); }
            catch (Exception ex) { Log.Write("reset ogh tasks: " + ex.Message); }
            try {
                if (!Hw.IsDemo && S.TookWinLighting) {
                    WinLighting.SetControl(true);
                    S.TookWinLighting = false;
                    done.Add("gave the keyboard back to Windows Dynamic Lighting");
                }
            } catch (Exception ex) { Log.Write("reset lighting: " + ex.Message); }
            try {
                int top = Display.HighestHz();
                if (top > 0 && (S.RefreshHz > 0 || S.LowHzOnBattery) && Display.CurrentHz() != top) {
                    Display.SetHz(top);
                    done.Add("put the refresh rate back to " + top + " Hz");
                }
            } catch (Exception ex) { Log.Write("reset refresh: " + ex.Message); }
            if (S.ChargeLimit || Host.ChargeHeld) {
                S.ChargeLimit = false;
                done.Add(AllowChargingBeforeLeaving() ? "turned the battery charge limit off"
                    : "turned the battery charge limit off; charging is not confirmed back yet, so start Ohman again with the charger in");
            }
            if (BiosOk && !Hw.IsDemo && !ReadOnly) {
                try {
                    lock (applySync) {
                        // Max off and a level written while the fans are still ours; after the mode command below
                        // hands them to the BIOS, a level write is ignored (the #57 second step would not land).
                        MaxFan(false, "Reset max fan");
                        if (Route == FanRoute.Ec) ReleaseEcFans("reset");
                        else WriteLevels(P.Curve.Fallback, P.Curve.Fallback, "Reset fan level");
                        Try(delegate { Hw.SetMode(P.ModeBalanced, true); }, "Reset mode");
                        exitMode = P.ModeBalanced;   // Park re-sends the mode on the way out; it must not undo this one
                    }
                    done.Add("set the mode back to balanced and handed the fans back");
                } catch (Exception ex) { Log.Write("reset firmware: " + ex.Message); }
            }
            try {
                // A Primax keyboard has no backlight byte to put back; releasing it below and the next restart do.
                if (Light != null && !Hw.IsDemo && !(Light is McuKeyboardLighting)) {
                    TryLight(delegate { Light.SetBacklight(true, 100); }, "Reset backlight");
                    done.Add("turned the keyboard backlight back on");
                }
            } catch (Exception ex) { Log.Write("reset backlight: " + ex.Message); }
            ReleasePerKey();                                // after the backlight step: painting takes the keyboard again
            var sb = new StringBuilder();
            foreach (string d in done) sb.AppendLine("  - " + d);
            Log.Write("factory reset: " + string.Join("; ", done.ToArray()));
            return sb.ToString();
        }

        /// <summary>Leave the fans somewhere they can survive being left. We hold them by refreshing the
        /// firmware's user-defined state; stop refreshing and the firmware keeps the last level we wrote for
        /// about 120 s before its own curve resumes (research.md §4). Quitting at an idle level and then
        /// starting a game would therefore leave the fans idle while the chips climb. Fallback is the level
        /// the curve uses when it cannot see a temperature at all, which is exactly the situation we are about
        /// to be in, so it is the right number to leave behind. Never writes lower than what is already set.</summary>
        public void Park() { Park(false); }
        /// <param name="quiet">Nothing is going to need the parting level raised: Windows is logging off or
        /// restarting, or a replacement build is starting this second. The level we leave behind is replayed by
        /// the firmware for about two minutes, which on a restart is most of the next boot: an owner who quit at
        /// idle got Fallback back at the login screen and read it as the fans maxing out.</param>
        public void Park(bool quiet) {
            // Mark shutdown before stopping the timers. A delayed resume re-apply takes the same lock, so it
            // cannot start after the handoff has begun.
            MarkStopping();
            // The timers and the work queue are still alive until Dispose, and any of them could undo what follows:
            // the Max keep-alive re-sends 0x27 {1}, the guard sends max, the heartbeat re-sends the mode without the
            // BIOS byte. Stop them first so the last word to the firmware is ours.
            try { if (fanTimer != null) fanTimer.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
            try { if (guard != null) guard.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
            try { if (heartbeat != null) heartbeat.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
            try { workReady.Set(); } catch { }
            // Give the keyboard back before anything else. To paint it at all we switch Windows Dynamic Lighting
            // off, and we were never switching it back: quitting left the keyboard frozen on the last thing we
            // wrote, with Windows told to keep out of it. One owner uninstalled Ohman, rebooted, and still had
            // our colours, because nothing left on the machine was allowed to change them.
            try {
                if (!Hw.IsDemo && S.TookWinLighting) {
                    WinLighting.SetControl(true);
                    S.TookWinLighting = false;
                    S.Save();
                    Log.Write("handed the keyboard back to Windows Dynamic Lighting");
                }
            } catch (Exception ex) { Log.Write("release lighting: " + ex.Message); }
            ReleasePerKey();
            // Nobody watches the level after this, and a block would stay. It is kept only across a logout or
            // shutdown with Ohman set to start again, so a laptop left on the charger overnight stays at 80%.
            if (!(quiet && S.ChargeLimit && Host.StartsWithSession)) AllowChargingBeforeLeaving();
            if (!BiosOk || Simulated || ReadOnly) return;
            lock (applySync) if (packageRaised) SetFixedPackage(BaseTdp);
            try {
                // Max fan is a flag the firmware holds until something clears it, and once we have exited nothing
                // will. This used to return early when Max was on or the guard was engaged - "already at maximum,
                // leave it there" - which on the way out means leaving it there for good. Two owners reported the
                // fans running flat out until they rebooted or slept the machine, one after using Max, one after
                // the guard fired. Whatever we were doing, the fans go back to the firmware before we go.
                int cur = Math.Max(curLevel1, curLevel2);     // before MaxFan(false), which may write the ceiling
                lock (applySync) MaxFan(false, "Max fan off on exit");
                // The level is still written high on purpose. The firmware replays the last pair for about two
                // minutes before its own curve resumes, and that is the handover: a hot machine keeps its cooling
                // across it rather than dropping to a middling level the moment we quit.
                // curLevel is -1 until a level has actually been written, and in Max fan mode nothing ever writes
                // one, so quiet + -1 used to come out as Math.Max(0, -1) = 0: a machine that was on max fan
                // because it was hot, restarted, and left with its fans stopped for the two minutes the EC
                // replays the last pair. Quiet only means "do not raise a level we know"; not knowing one is
                // exactly the case Fallback exists for.
                int want = quiet && cur >= 0 ? cur : Math.Max(P.Curve.Fallback, cur);
                // On the EC route the fans are handed back rather than parked: the EC resumes its own curve on
                // its own clock once manual mode is cleared, and there is no replay of the last level to survive.
                if (Route == FanRoute.Ec) { lock (applySync) ReleaseEcFans("exit"); }
                else if (!P.FirmwareFansOnly) {
                    lock (applySync) if (WriteLevels(want, want, "Fan level on exit"))
                        Log.Write("parked fans at " + want);
                }
                // Then hand the fans to the firmware outright. The mode command's third byte is "fan control by
                // BIOS": with it set the firmware runs its own curve and ignores levels. Parking alone waited for
                // the keep-alive to lapse and the firmware to take the fans back, and on the Transcend 14 it did
                // not: quitting with max fan on left 0x62 at 0x06 and both fans stopped at 101 C, and OMEN Gaming
                // Hub could not start them either. The level above stays for firmware that ignores the byte. The
                // next start clears it again in ApplyAll before the first level is written.
                // Unleashed is not left running with nobody watching it.
                byte m = exitMode >= 0 ? (byte)exitMode : ModeIndex == Unleashed ? P.ModePerformance : ModeByte;
                if (!FixedPackage && ModeIndex == Unleashed && P.HasPowerGain && !PowerRefused) lock (applySync) Try(delegate { Hw.SetConcurrentTdp(BaseTdp); }, "Power on exit", false);
                bool handed;
                lock (applySync) handed = Try(delegate { Hw.SetMode(m, true); }, "Fans to the firmware on exit");
                if (handed) Log.Write("fans handed to the firmware's own curve (mode 0x" + m.ToString("X2") + ", fan control by BIOS)");
            } catch (Exception ex) { Log.Write("park fans: " + ex.Message); }
        }

        /// <summary>Set stopping under applySync so a re-apply waiting on the lock sees it, but never wait on the lock
        /// for long: a firmware call that hangs in a fan tick must not hang quitting with it.</summary>
        void MarkStopping() {
            bool held = false;
            try { held = Monitor.TryEnter(applySync, 2000); stopping = true; }
            finally { if (held) Monitor.Exit(applySync); }
        }

        public void Dispose() {
            MarkStopping();
            try { workReady.Set(); } catch { }
            try { if (fx != null) fx.Dispose(); } catch { }
            CloseDriver();
            try { if (fanTimer != null) fanTimer.Dispose(); } catch { }
            try { if (heartbeat != null) heartbeat.Dispose(); } catch { }
            try { if (guard != null) guard.Dispose(); } catch { }
            try { if (watcher != null) watcher.Dispose(); } catch { }
            ReleasePerKey();
            try {
                var disp = Light as IDisposable;
                if (disp != null) disp.Dispose();
            } catch (Exception ex) { Log.Write("dispose light: " + ex.Message); }
            Light = null;
        }

        // ---------- apply ----------
        /// <summary>Lighting lives behind a different command id (0x20009) from everything else (0x20008), and the
        /// two are not supported together. Board 8574 answers every lighting call and returns rc 3 for every
        /// performance one, so gating the backlight on whether we understand the board's fan and mode bytes hid a
        /// keyboard that works. Nothing here writes a performance byte, so ReadOnly has no say over it.</summary>
        bool TryLight(Action a, string what) {
            try { a(); return true; }
            catch (Exception ex) { Log.Write("FAIL " + what + ": " + ex.Message); Fire(Toast, what + " failed: " + ex.Message, true); return false; }
        }

        bool Try(Action a, string what) { return Try(a, what, true); }
        /// <summary>toast false: log only. For a command re-sent by the heartbeat, one toast says it; forty-five
        /// seconds later the same toast says nothing new (8D26: "Set power failed" on every heartbeat).</summary>
        bool Try(Action a, string what, bool toast) { Exception unused; return Try(a, what, toast, out unused); }
        /// <summary>error: what the call threw, null when it ran or was skipped. A BiosException is the firmware's own no.</summary>
        /// The same command failing the same way says nothing new the second time: the first failure is toasted and
        /// logged, repeats are counted and logged every 20th, and a success or a different error starts it over. Some
        /// firmware fails every mode command as a call in iGPU-only mode, which toasted on every switch and every
        /// heartbeat (#102) and filled a report's last sixty decisions with that one line (#81).
        bool Try(Action a, string what, bool toast, out Exception error) {
            error = null;
            if (ReadOnly) { Log.Write("read-only (unsupported board '" + Board + "'): skipped " + what); return false; }
            try { a(); LastError = ""; Recovered(what); return true; }
            catch (Exception ex) {
                error = ex; LastError = ex.Message;
                int n = Repeat(what, ex.Message);
                if (n == 1) Log.Write("FAIL " + what + ": " + ex.Message + (GpuMode == 3 ? " (graphics: iGPU only)" : ""));
                else if (n % 20 == 0) Log.Write("FAIL " + what + ": " + ex.Message + " (" + n + " times running)");
                if (toast && n == 1) Fire(Toast, what + " failed: " + ex.Message, true);
                return false;
            }
        }
        readonly Dictionary<string, KeyValuePair<string, int>> failing = new Dictionary<string, KeyValuePair<string, int>>();
        int Repeat(string what, string error) {
            lock (failing) {
                KeyValuePair<string, int> f;
                int n = failing.TryGetValue(what, out f) && f.Key == error ? f.Value + 1 : 1;
                failing[what] = new KeyValuePair<string, int>(error, n);
                return n;
            }
        }
        void Recovered(string what) {
            lock (failing) {
                KeyValuePair<string, int> f;
                if (!failing.TryGetValue(what, out f)) return;
                failing.Remove(what);
                if (f.Value > 1) Log.Write(what + " works again after " + f.Value + " failures");
            }
        }
        void Fire(Action<string, bool> h, string m, bool err) { if (h != null) { try { h(m, err); } catch { } } }
        void Changed() { var h = StateChanged; if (h != null) { try { h(); } catch { } } }
        /// <summary>A line for the user. Only for things they did not just ask for: the guard, a battery switch, an
        /// update result. Echoing a change back at the person who made it is noise, so every "announce" from a
        /// button, menu item or hotkey is false, the control they used already shows the new state.</summary>
        void Say(string m) { Log.Write(m); Fire(Toast, m, false); }

        public void ApplyAll(bool announce) {
            lock (applySync) {
                if (stopping || (!BiosOk && !Hw.IsDemo)) return;
                ClearMaxFirst();
                bool applied = Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");
                ApplyFanCore(true);
                ApplyPowerCore(applied);
                ApplyGpuCore();
                if (S.SyncWinPower) SetWinPowerOverlay(ModeIndex);
                LastHeartbeat = Now;
                ApplyLightCore();
            }
            if (announce) Say("Applied " + ModeName + " · +" + S.TdpOffset + " W");
            Changed();
        }

        // Fan semantics, measured on this machine on 2026-09-08 (see docs/research.md):
        //  * The 0x10 fan-count query is the keep-alive trigger: it holds the firmware in user-defined thermal/fan state.
        //  * Fan level 0 switches a fan off. Written with the trigger repeated, the fans read 0 rpm indefinitely (the incident).
        //  * When user-defined state expires, the firmware first re-applies the last written level (it went back to 0 for
        //    minutes after max fan expired) before its own curve resumes. So "hand back to the firmware" is not safe either.
        //  * Therefore every mode drives the fans explicitly and never below the curve floor. Auto = the vendor app's own
        //    curve (P.Curve) stepped every 5 s; Manual = the slider levels; Max = the max-fan flag. All with the trigger.
        int curLevel1 = -1, curLevel2 = -1;                // last levels written (what the firmware currently holds)
        int exitMode = -1;                                 // mode byte Park leaves behind; -1 is the current mode

        // The documented place to find a board's top fan level is its own fan table on 0x2F, and on some boards
        // that table is not populated: 8A26 answers with one fan and one row out of twelve. Ohman then keeps the
        // Transcend 14's 57, the curve asks for a speed these fans cannot reach, and the readout divides a real
        // 4300 rpm by an imaginary 5700 and shows 75% at full tilt, with Max looking dead because the curve was
        // already pinned at the cap. So measure it instead. 0x2D reports the speed the fans are turning, not the
        // level asked for, which is why it has to settle: a fan still spooling up reads low and means nothing.
        /// <summary>Use what this machine was measured doing, whichever way it points.
        ///
        /// A verified profile's ceiling is no more measured than a generic one's: 8C58's 57 came out of OGH's
        /// profiles.json, and asking that machine for maximum fan gets 59 back. So this applies everywhere. What
        /// differs is the curve underneath. A generic board is running the Transcend 14's curve on loan and wants
        /// it stretched to its own range; a verified board's curve is already its own, and stretching it would
        /// walk it away from the table it was checked against, so there only the ceiling moves.</summary>
        int pristineCeiling;
        void ApplyMeasuredCeiling() {
            if (P == null || P.Curve == null) return;
            // The verified profiles are one shared static instance, so a ceiling written straight onto it
            // outlives the setting that asked for it: Reset clears FanCeilingSeen and the next Init would
            // otherwise keep the old number with nothing on disk saying so. Remember the profile's own value
            // and always derive from it, so the measurement can be taken back as well as applied.
            if (pristineCeiling == 0) pristineCeiling = P.Curve.Ceiling;
            // Once: a ceiling below the profile's that was learned before a lower one needed max fan (see
            // NoteFanLevelsCore) may be a firmware hold taken for the fans' limit, and it caps every level from
            // then on. It is dropped and learned again; a higher one stands, the fans did reach it.
            if (S.FanCeilingRule < 1) {
                if (S.FanCeilingSeen > 0 && S.FanCeilingSeen < pristineCeiling) {
                    Log.Write("fan ceiling: " + S.FanCeilingSeen + " was learned from a curve level, which the firmware may have been holding down; it is learned again from max fan");
                    S.FanCeilingSeen = 0;
                }
                S.FanCeilingRule = 1;
                S.Save();
            }
            int want = S.FanCeilingSeen > P.Curve.Floor + CeilingUsableRange ? S.FanCeilingSeen : pristineCeiling;
            int was = P.Curve.Ceiling;
            if (want == was) return;
            if (Generic) P.Curve.Rescale(want); else P.Curve.Ceiling = want;
            Log.Write("fan ceiling " + was + " -> " + P.Curve.Ceiling
                + (want == pristineCeiling ? ", back to the profile's own" : ", measured on this machine")
                + (Generic ? " (curve rescaled with it)" : ""));
        }

        int ceilingTicks, ceilingHighWater;
        int sessionFanHigh;                        // the fastest reading this run, whoever was driving the fans
        const int CeilingSettleTicks = 8;          // readings spent asking for the top before the answer is believed
        // The high-water mark is the fastest reading seen, so it is a lower bound and the two directions are not
        // the same claim. Seeing the fans go past the ceiling proves the ceiling is too low, whatever the margin.
        // Falling short of it only means they did not get there this time, which a stuck fan or a cold room also
        // explains, so that direction has to clear a gap noise cannot.
        const int CeilingOver = 2, CeilingShort = 10;
        // Rescale stretches the level tables but never moves Floor, so a ceiling close to it would leave the
        // curve, the sliders and the whole fan page with a handful of levels between them. Below this it is a
        // misread unit or a stuck fan, not a ceiling.
        const int CeilingUsableRange = 15;
        readonly object ceilingSync = new object();
        /// <summary>One fan reading, from wherever Ohman happened to take it. Applied at the next start rather
        /// than now: the sliders take their range once, before anything is wired to them, because changing a
        /// Maximum coerces the Value under it and that would read as the owner moving the slider.</summary>
        int[] recentFans;
        DateTime recentFansAt = DateTime.MinValue;
        /// <summary>The last fan levels anything read, if no older than maxAgeSec: the benchmark samples these rather than
        /// making firmware calls of its own inside the time it measures.</summary>
        public int[] RecentFanLevels(double maxAgeSec) {
            lock (ceilingSync) return recentFans != null && (NowUtc - recentFansAt).TotalSeconds <= maxAgeSec ? (int[])recentFans.Clone() : null;
        }
        public void NoteFanLevels(int[] f) {
            if (f == null || f.Length < 2) return;
            lock (ceilingSync) { recentFans = new[] { f[0], f[1] }; recentFansAt = NowUtc; }
            if (P == null || P.Curve == null) return;
            // The UI sensor poll and the guard timer both land here, and the counters below are a sequence, not
            // one value: interleaved they lose increments and reset each other mid-test.
            lock (ceilingSync) NoteFanLevelsCore(f);
        }
        void NoteFanLevelsCore(int[] f) {
            int seen = Math.Max(f[0], f[1]);
            if (seen < 0 || seen > 255) return;
            lastFanSeen = seen;
            NoteFirmwareHold(f);
            if (maxAskedAt != DateTime.MinValue && (NowUtc - maxAskedAt).TotalSeconds >= 15) {
                maxAskedAt = DateTime.MinValue;
                // Near the top counts as working too: that is where max puts the fans, and it is the only verdict
                // available when the ask came before any reading.
                if ((maxAskedFrom >= 0 && seen >= maxAskedFrom + 3) || seen >= P.Curve.Ceiling - CeilingShort) { maxProven = true; maxIgnoredVerdicts = 0; }
                else if (maxAskedFrom > 0 && CanSetFanLevels && ++maxIgnoredVerdicts >= 2) {
                    // Slow and unmoved 15 s after two separate asks.
                    S.MaxIgnored = true;
                    S.Save();
                    Log.Write("max fan: the firmware took the command twice and the fans stayed at " + seen + " (from " + maxAskedFrom
                        + "); Max and the thermal guard write the ceiling as a level from now on");
                    lastFanWrite = DateTime.MinValue;   // the Max keep-alive re-sends on its next tick; the guard re-sends every tick
                }
            }
            if (seen == 0) return;
            if (seen > sessionFanHigh && seen < 100) sessionFanHigh = seen;
            // Only while asking for everything. Any lower and a low reading says nothing about the limit. A max flag
            // not yet seen to work counts for nothing: on firmware that ignores it, these readings are the curve's.
            bool maxAsking = (GuardActive || S.Fan == FanMode.Max) && maxProven;
            // While the firmware drives the fans (on battery in Auto, or with the screen off) curLevel is the last
            // thing we asked for, not what they are following, so their speed says nothing about our ceiling.
            if (FansByBios && !maxAsking) { ceilingTicks = 0; ceilingHighWater = 0; return; }
            if (!(maxAsking || Math.Max(curLevel1, curLevel2) >= P.Curve.Ceiling)) {
                ceilingTicks = 0; ceilingHighWater = 0; return;
            }
            // A reading that is still climbing is a fan spooling up, not a limit: the settle count starts again
            // until the fastest reading stops rising. 8DCF learned 43 that way and its 0x2D read 56/57 half a minute
            // later under the same curve. The same holds above the ceiling, where the top probe in WriteLevels asks
            // for more than the learned value and the fans take a while to get there.
            if (seen > ceilingHighWater) { ceilingHighWater = seen; ceilingTicks = 0; }
            if (++ceilingTicks < CeilingSettleTicks) return;
            ceilingTicks = 0;
            int real = ceilingHighWater;
            // A ceiling is the fastest these fans go, and "never went past" has to mean never. The high-water mark only
            // covers the stretch that is asking for the top right now. An 8C40 read 49/48 at midday and seven hours
            // later, in the same run, sat at 40 under max fan: the learner
            // wrote "these fans never went past 40" and the next start capped every curve there, on a machine already
            // reaching 99 C (#142). A speed seen earlier this run is a speed they reach; it can only raise the answer.
            if (real < P.Curve.Ceiling && sessionFanHigh > real) real = Math.Min(sessionFanHigh, P.Curve.Ceiling);
            int gap = real - P.Curve.Ceiling;
            if (gap < CeilingOver && gap > -CeilingShort) {
                // The fans reach this session's ceiling. A lower one learned earlier in the same session is still
                // only pending (it applies at the next start), and this disproves it before it is ever used. Once
                // applied it could not be taken back here: every level is then clamped to it and the fans reach
                // exactly that, which is what 8DCF's owner is left with.
                if (S.FanCeilingSeen > 0 && S.FanCeilingSeen < P.Curve.Ceiling && real > S.FanCeilingSeen + CeilingOver) {
                    int back = P.Curve.Ceiling == pristineCeiling ? 0 : P.Curve.Ceiling;
                    Log.Write("fan ceiling: " + S.FanCeilingSeen + " learned earlier this run is withdrawn, the fans reached " + real
                        + "; keeping " + P.Curve.Ceiling);
                    S.FanCeilingSeen = back;
                    S.Save();
                }
                return;
            }
            if (real <= P.Curve.Floor + CeilingUsableRange || real == S.FanCeilingSeen) return;
            // Lower only from max fan. A level the curve asks for can be held down by the firmware: an 8A1A in
            // Balanced, hot, sat at 35/37 under every level, Manual and Max alike, and back where it was asked a
            // minute after it cooled (#161, 8BD5 the same in #148). The learner took 42 from that as "these fans
            // never went past" and capped every curve and Manual level at 42 from the next start, on a laptop whose
            // owner has seen 4500 rpm. The max flag is the firmware's own top speed, so a reading under it is the
            // fans' limit; a reading under a level is not. Higher is learned from either: the fans got there.
            if (real < P.Curve.Ceiling && !maxAsking) return;
            S.FanCeilingSeen = real;
            S.Save();
            Log.Write("fan ceiling learned: asked for " + P.Curve.Ceiling + " and these fans never went past " + real
                + "; using " + real + " from the next start");
        }
        public int AutoLevel1 { get { return curLevel1; } }
        public int AutoLevel2 { get { return curLevel2; } }

        /// <summary>The firmware running the fans at its own speed while every level written is accepted and
        /// ignored. #84 (8BCD): written 26/26, 0x2D reading 55/57 with the max flag clear, through a restart of
        /// Ohman and every heartbeat, while the curve dot showed the written level and looked fine. Ohman cannot
        /// undo it from here and sends nothing because of it; it only stops the window saying all is well.</summary>
        public bool FirmwareHolding;
        DateTime holdSince = DateTime.MinValue;
        const int HoldOver = 10, HoldSeconds = 60;     // about 1000 rpm over what was asked, for longer than any spin-down
        void NoteFirmwareHold(int[] f) {
            bool ours = Route == FanRoute.Mailbox && CanSetFanLevels && !maxFlagOn && !GuardActive && !FansByBios && !ScreenOff
                && S.Fan != FanMode.Max && curLevel1 > 0 && curLevel2 > 0;
            bool over = ours && f[0] >= curLevel1 + HoldOver && f[1] >= curLevel2 + HoldOver;
            if (!over) {
                holdSince = DateTime.MinValue;
                if (FirmwareHolding) { FirmwareHolding = false; Log.Write("fans back with the curve: reading " + f[0] + "/" + f[1] + ", written " + curLevel1 + "/" + curLevel2); }
                return;
            }
            if (holdSince == DateTime.MinValue) { holdSince = NowUtc; return; }
            if (FirmwareHolding || (NowUtc - holdSince).TotalSeconds < HoldSeconds) return;
            FirmwareHolding = true;
            Log.Write("fans held by the firmware: written " + curLevel1 + "/" + curLevel2 + ", reading " + f[0] + "/" + f[1]
                + " for " + HoldSeconds + " s with max fan off; level writes are accepted and ignored");
            Fire(Toast, "The firmware is holding the fans at " + Rpm(Math.Max(f[0], f[1])) + " and ignoring the curve. Switching modes usually frees them.", true);
        }
        public double GpuTemp = double.NaN, IrTemp = double.NaN;   // GpuTemp fed by the UI sensor loop; IrTemp read here
        public bool GpuAsleep;                            // the dGPU is in D3: GpuTemp is NaN on purpose, not unknown
        /// <summary>No driver, and the only CPU temperature Windows offers has proved to be a constant (Sensors,
        /// DeadZoneHint). CpuTemp is NaN then, which the curve reads as "the GPU is all there is": under a CPU-only
        /// load that is the idle level. So while this is set the curve never asks for less than its Fallback, the
        /// level it already uses when it can see no temperature at all.</summary>
        public volatile bool CpuBlind;
        /// <summary>Fed from the sensor loop with every snapshot; remembers the constant across restarts.</summary>
        public void NoteCpuSource(SensorSnapshot s) {
            if (s == null) return;
            if (s.AcpiDead && S.DeadZone != s.AcpiDeciKelvin) {
                S.DeadZone = s.AcpiDeciKelvin; S.Save();
                Log.Write("cpu temperature: the ACPI zone has read " + s.AcpiTemp.ToString("0.0", CultureInfo.InvariantCulture) + " through a minute of load without moving; it is not the CPU and is no longer used");
            } else if (s.AcpiMoved && S.DeadZone != 0) {
                S.DeadZone = 0; S.Save();
                Log.Write("cpu temperature: the ACPI zone moved after all; it is used again");
            }
            bool blind = (s.AcpiDead || s.AcpiCold) && !s.CpuFromDriver;
            if (blind == CpuBlind) return;
            CpuBlind = blind;
            Log.Write(blind ? "cpu temperature: " + (s.AcpiCold ? "the ACPI zone stayed under 40 C through two minutes of load (" + s.AcpiTemp.ToString("0", CultureInfo.InvariantCulture) + " C) and is not the CPU, so there is " : "")
                + "none without the driver; the fan curve holds at least its fallback level" : "cpu temperature: available again");
            Changed();
        }
        /// <summary>The curve target, lifted to the fallback while the CPU cannot be seen.</summary>
        int[] TargetFor(FanCurve curve, double cpu, double gpu, double ir) {
            // A GPU in D3 has no temperature on purpose: asking for one would wake it. Asleep it is cool, so an
            // unlinked GPU curve gets its own coolest point. Without this an unknown GPU made both fans follow the
            // CPU curve for as long as the dGPU slept, and the GPU curve looked ignored (reported on Discord).
            // A temperature that is merely missing, GPU awake, keeps the linked fallback.
            if (!curve.Linked && GpuAsleep && double.IsNaN(gpu) && curve.GpuTemps != null && curve.GpuTemps.Length > 0) gpu = curve.GpuTemps[0];
            int[] t = curve.Target(cpu, gpu, ir);
            if (CpuBlind) { t[0] = Math.Max(t[0], curve.Fallback); t[1] = Math.Max(t[1], curve.Fallback); }
            return t;
        }
        int fanWriteFailures;

        /// <summary>Whether this firmware still takes fan levels. Driven by what it does, not by what it says.
        ///
        /// HP's "software fan control supported" flag - system-design byte 4 bit 0 - looked like the answer for
        /// 878A, which clears it and refuses 0x2E with rc 46 once a minute forever. It is not the answer: 8A26
        /// clears the same bit and takes fan levels perfectly, on a board whose owner verified it as a full OGH
        /// replacement. Identical byte, opposite behaviour, so the claim does not predict anything and gating on
        /// it would have broken working fan control.
        ///
        /// So count the refusals instead and stop asking once the firmware has made itself clear. Max fan and the
        /// performance modes go through their own commands and are unaffected.</summary>
        public bool CanSetFanLevels { get { return !P.FirmwareFansOnly && (!fanLevelsRefused || Route == FanRoute.Ec); } }
        const int FanWriteGiveUp = 8;
        bool fanLevelsRefused;
        // Only the firmware's own error code counts towards giving up. A WMI call that fails outright says nothing about
        // fan levels: 8D2F in iGPU-only mode fails every call that way (#81), and the board's own channel works.
        int fanRefusals;
        // The firmware refused fan levels in an earlier session on this board, so one more refusal is enough this time
        // instead of eight (about six minutes at the backed-off rate, #93). One accepted level forgets it.
        bool refusedBefore;

        /// <param name="top">A higher cap than the curve's for this one write (Max as a level, see MaxFan). The
        /// mailbox only: the firmware caps a level it cannot reach, the EC has not been shown to.</param>
        bool WriteLevels(int l1, int l2, string what, int top = 0) {
            if (P.FirmwareFansOnly) return false;
            // ClampOrOff, not Clamp. Clamp floors at the profile's own Floor, which is 18 on every profile we
            // ship, so it turned every 0 back into 18 on the way out - the last step of the path, after the
            // editor, the sliders and the settings had all been taught to carry one. The whole of "let the fans
            // stop" was inert and the only place it showed was the fans not stopping.
            bool above = top > P.Curve.Ceiling && Route == FanRoute.Mailbox && !fanLevelsRefused;
            l1 = above ? Math.Max(P.Curve.Floor, Math.Min(top, l1)) : P.Curve.ClampOrOff(l1);
            l2 = above ? Math.Max(P.Curve.Floor, Math.Min(top, l2)) : P.Curve.ClampOrOff(l2);
            if (Route == FanRoute.Ec) return WriteLevelsEc(l1, l2, what);
            // A refusing board whose EC route was dropped (three failures, or a rest after timeouts) gets it back
            // the moment the controller is usable again. Without this the give-up branch below is the only other
            // caller of ChooseRoute, and it sits behind the refusal check, so a rest was permanent until restart.
            // EcFanRouteNow, not fanLevelsRefused: a board known to refuse levels (DriverFor) has not refused one this
            // session, so losing the EC route sent it back through eight refusals, one a minute, before it was asked again.
            if (EcFanRouteNow && Ec != null && ChooseRoute() == FanRoute.Ec) return WriteLevelsEc(l1, l2, what);
            if (fanLevelsRefused) return false;
            // Under a ceiling learned below the profile's, a level at the top asks for the profile's top instead. Asked
            // for exactly the learned value the fans reach exactly that, so a ceiling learned from one bad reading
            // (8DCF learned 43 from a fan still spooling up; it reaches 57) could never be beaten on the curve or
            // Manual, only by Max. More cooling at a moment that already wants all of it is safe, the firmware caps
            // what it cannot reach, and NoteFanLevelsCore learns any gain upwards for the next start. curLevel keeps
            // the level the curve asked for, so its steps and the ceiling test see the same numbers as before.
            if (!above && !topRefused && pristineCeiling > P.Curve.Ceiling && (l1 >= P.Curve.Ceiling || l2 >= P.Curve.Ceiling)) {
                int a1 = l1 >= P.Curve.Ceiling ? pristineCeiling : l1, a2 = l2 >= P.Curve.Ceiling ? pristineCeiling : l2;
                if (Try(delegate { Hw.GetFanCount(); Hw.SetFanLevels(a1, a2); }, what + " at the profile's top", false)) {
                    curLevel1 = l1; curLevel2 = l2; fanWriteFailures = 0; fanFailureShown = false; FanLevelsTaken(); return true;
                }
                topRefused = true;
                Log.Write("fan ceiling: a level above the learned " + P.Curve.Ceiling + " was refused; the top stays there");
            }
            Exception writeError;
            if (Try(delegate { Hw.GetFanCount(); Hw.SetFanLevels(l1, l2); }, what, true, out writeError)) { curLevel1 = l1; curLevel2 = l2; fanWriteFailures = 0; fanFailureShown = false; FanLevelsTaken(); return true; }
            // A level above the ceiling that is refused says nothing about levels the fans can reach; counting it
            // toward giving up would switch fan levels off, and with them Max-as-a-level and the guard's level.
            if (above) return false;
            fanWriteFailures++;
            if (writeError is BiosException) fanRefusals++;
            if (fanRefusals >= FanWriteGiveUp) {
                fanLevelsRefused = true;
                Log.Write("giving up on fan levels after " + fanRefusals + " refusals; this firmware will not take them. Max fan and the modes are unaffected.");
                if (S.FanLevelsRefusedOn != Board) { S.FanLevelsRefusedOn = Board; S.Save(); }
                // The refusal is exactly what the EC route exists for. With the driver and a map, switch and
                // carry on; without, tell the owner, and the Home page will point at the driver if a map exists.
                if (ChooseRoute() == FanRoute.Ec) { Say("Fan levels now go through the driver"); return WriteLevelsEc(l1, l2, what); }
                Fire(Toast, "This firmware will not take fan levels; its own curve stays in charge", true);
                Changed();
            } else if (fanWriteFailures >= 3 && !fanFailureShown) {
                fanFailureShown = true;
                Fire(Toast, "Fan writes failing; firmware curve will take over", true);
            }
            return false;
        }

        /// <summary>A fan level the firmware took: whatever it refused before was not this board's final word.</summary>
        void FanLevelsTaken() {
            fanRefusals = 0;
            if (!refusedBefore) return;
            refusedBefore = false;
            S.FanLevelsRefusedOn = "";
            S.Save();
            Log.Write("fan levels: the firmware took one after refusing them in an earlier session; that is forgotten");
        }

        /// <summary>Fan levels through the EC. The mailbox's max-fan flag is left alone on purpose: it works on
        /// these boards, and the guard still uses it. Three failures in a row and the route goes back to the
        /// mailbox, which on a refusing board means the firmware's own curve - never nothing.</summary>
        int ecFailures;
        bool WriteLevelsEc(int l1, int l2, string what) {
            if (Ec == null) { Route = FanRoute.Mailbox; return false; }
            if (Ec.HoldFans(l1, l2, P.Curve.Ceiling)) { curLevel1 = l1; curLevel2 = l2; ecFailures = 0; LastError = ""; return true; }
            ecFailures++;
            LastError = Ec.LastError;
            Log.Write("FAIL " + what + " via EC: " + Ec.LastError);
            if (ecFailures >= 3) {
                Route = FanRoute.Mailbox;
                Log.Write("EC fan route abandoned after " + ecFailures + " failures; back to the mailbox");
                Fire(Toast, "The driver could not hold the fans (" + Ec.LastError + "); firmware curve in charge", true);
                Changed();
            }
            return false;
        }
        void ReleaseEcFans(string why) {
            if (Ec == null) return;
            if (Ec.ReleaseFans()) Log.Write("EC fans released on " + why + "; the controller resumes its own curve");
            else Log.Write("EC fans NOT released on " + why + ": " + Ec.LastError);
            curLevel1 = curLevel2 = -1;
        }

        // ---------- the driver ----------
        /// <summary>Open what the driver offers on this machine: the CPU's registers always, the EC only where
        /// the profile carries a map. Nothing here writes. Called at Init and again after an install.</summary>
        void InitDriver() {
            CloseDriver();
            DriverWhy = "";
            EcProof = "";
            DriverVersion = Hw.IsDemo ? null : Driver.InstalledVersion();
            if (Hw.IsDemo) {
                // A simulated board that asks for the driver simulates not having it, so the preview shows the
                // row its owner would see rather than the one this machine happens to be in. Nothing here needs
                // to know how the board was chosen; the profile already says whether it wants a driver.
                if (P.DriverFor != DriverFor.None) { DriverWhy = "not installed"; return; }
                Cpu = new DemoCpu();
                if (P.FirmwareFansOnly) return;   // #226: a preview must not report an EC route the real driver skips
                Ec = new EmbeddedController(new DemoEcPorts(), EcMap.Legacy());
                ecVerified = true;
                EcProof = "simulated";
                Route = ChooseRoute();
                return;
            }
            if (!S.DriverUse) { DriverWhy = "switched off"; return; }
            if (DriverVersion == null) { DriverWhy = "not installed"; return; }
            if (DriverOutdated) { DriverWhy = Driver.Name + " " + DriverVersion + " is older than " + Driver.MinVersion + "; update it"; return; }
            string why;
            bool deviceAbsent;
            Cpu = CpuRegisters.Open(out why, out deviceAbsent);
            if (Cpu == null) {
                string svc = Driver.ServiceState();
                DriverWhy = why ?? "unavailable";
                Log.Write("driver: CPU registers unavailable: " + DriverWhy + " · service " + svc);
                // "Restart to finish" is only true while the service is registered and not yet started. Once it is
                // running the restart has happened and something else is wrong; if it is not registered at all the
                // install never took. Either way the row must offer Troubleshoot, not another restart.
                if (S.DriverRestartPending && svc != "stopped" && svc != "starting") { S.DriverRestartPending = false; S.Save(); }
                if (!S.DriverRestartPending && svc != "running") DriverWhy += " · the " + Driver.Name + " service is " + svc;
                // Only a device that cannot be opened means the driver itself is not there. A module the driver
                // rejected (a CPU it has no support for) says nothing about the EC, which is its own module and
                // on the boards that need it the whole reason the driver was installed.
                if (deviceAbsent) return;
            }
            else if (S.DriverRestartPending) { S.DriverRestartPending = false; S.Save(); }
            if (P.Ec != null) {
                IEcPorts m = Driver.OpenEc(out why);
                if (m == null) Log.Write("driver: EC module unavailable: " + why);
                else {
                    // Nothing is written until the controller has recognised its own registers here, checked
                    // against two readings of this machine we already have: the firmware's fan speeds and the
                    // CPU's own temperature.
                    var ec = new EmbeddedController(m, P.Ec);
                    // Which register pair drives the fans is only knowable by driving them, which drivertest's fan
                    // test does in its own process. It leaves the answer in a file of its own rather than in the
                    // settings, which the running instance owns and would write over on exit.
                    try {
                        string pair = System.IO.File.Exists(EcPairPath) ? System.IO.File.ReadAllText(EcPairPath).Trim() : "";
                        if (pair == "percent") { P.Ec.UsePercent = true; Log.Write("driver: fan levels go to the percent pair (measured by the fan test)"); }
                        else if (pair == "rpm") P.Ec.UsePercent = false;
                    } catch { }
                    ecVerified = VerifyEc(ec, out EcProof);
                    ecVerifyTriesLeft = ecVerified ? 0 : EcVerifyRetries;
                    ecVerifyQuickLeft = ecVerified ? 0 : EcVerifyQuickRetries;
                    Log.Write("driver: the EC map " + (ecVerified ? "fits this board: " : "does NOT fit this board: ") + EcProof);
                    Ec = ec;
                }
            }
            Route = ChooseRoute();
            Log.Write("driver: " + Driver.Name + " " + DriverVersion + " · cpu=" + (Cpu != null ? Cpu.Describe : "unavailable") + " · ec=" + (Ec == null ? "no map for this board" : ecVerified ? P.Ec.Name : "map rejected") + " · fan route " + Route);
        }
        /// <summary>Ask the controller whether it follows the map, against the two readings of this machine we already
        /// have: the firmware's fan speeds and the CPU's own temperature. Reads only.</summary>
        bool VerifyEc(EmbeddedController ec, out string proof) {
            int[] rpm = null;
            double die = double.NaN;
            try { rpm = Hw.GetFanLevels(); } catch { }
            // The coolest of three light polls. One reading caught the start-up spike on 8A4F (#93): 82 against an EC
            // reading of 49 with the ACPI zone at 50, and the map was rejected for the whole session. The floor is the
            // die's own temperature; the spikes are what reading it does to it (research.md, reading the die).
            try {
                if (Cpu != null)
                    for (int i = 0; i < 3; i++) {
                        if (i > 0) Thread.Sleep(150);
                        double t = Cpu.Poll(false).DieTemp;
                        if (!double.IsNaN(t) && (double.IsNaN(die) || t < die)) die = t;
                    }
            } catch { }
            return ec.Verify(rpm, die, out proof);
        }
        /// <summary>A map rejected at start is asked again on the next few heartbeats, where the fans depend on it.
        ///
        /// The verdict used to stand for the whole session, and it is taken at the worst moment there is: logon, with
        /// the die 30 to 40 degrees above a controller sensor that follows it slowly. The coolest of three polls was
        /// not enough on 8A4F: the die held 68 and 76 through all three while the controller read 39 and 37, the map
        /// was rejected, and on a board whose firmware refuses fan levels that is a session with no fan control at
        /// all, "restarting Ohman only helps intermittently" (#93). The same board fits on every start taken at rest,
        /// and an 8C40 fitted on two starts and read a stray control byte on the third (#142). Every question Verify
        /// asks is a read, so asking again costs nothing; only a board that needs this route is asked.</summary>
        const int EcVerifyRetries = 8;
        int ecVerifyTriesLeft;
        // The heartbeat alone was too slow. An 8A4F read 38 against a die at 90 at logon, had its map rejected, and sat at
        // 4800 rpm until its owner switched the driver off and on 30 s later, where the same check passed (#205). The burst
        // is over in seconds, so the fan tick asks too for the first two minutes, and the heartbeat keeps its own eight.
        const int EcVerifyQuickRetries = 24;
        int ecVerifyQuickLeft;
        /// <param name="quick">From the 5 s fan tick rather than the heartbeat. Caller holds applySync.</param>
        void RetryEcVerify(bool quick) {
            if ((quick ? ecVerifyQuickLeft : ecVerifyTriesLeft) <= 0 || Ec == null || ecVerified || !EcFanRouteWanted || Ec.Resting) return;
            if (quick) ecVerifyQuickLeft--; else ecVerifyTriesLeft--;
            string proof;
            if (!VerifyEc(Ec, out proof)) {
                if (!quick && ecVerifyTriesLeft == 0) Log.Write("driver: the EC map still does not fit after " + EcVerifyRetries + " more checks: " + proof);
                return;
            }
            ecVerified = true;
            ecVerifyTriesLeft = ecVerifyQuickLeft = 0;
            EcProof = proof;
            Log.Write("driver: the EC map fits this board after all (the check at start caught it mid-burst): " + proof);
            if (ChooseRoute() == FanRoute.Ec) { Say("Fan levels now go through the driver"); lastFanWrite = DateTime.MinValue; }
            Changed();
        }
        /// <summary>Where the fan test records which register pair moved the fans: "rpm" or "percent".</summary>
        public static string EcPairPath { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Log.Path), "ecpair.txt"); } }
        /// <summary>Set by the fan test in the report process: 1 = the rpm pair moved the fans, 2 = the percent pair.</summary>
        public int EcPairFound;
        void CloseDriver() {
            try { if (Cpu != null) Cpu.RestorePackageLimits(); } catch { }   // exit, removal, switched off: as we found it
            try { if (Cpu != null) Cpu.Dispose(); } catch { }
            try { if (Ec != null) Ec.Dispose(); } catch { }
            Cpu = null; Ec = null;
            ecVerified = false;
            Route = FanRoute.Mailbox;
        }
        /// <summary>Where fan levels should go: the EC only when this board's mailbox cannot take them, whether
        /// the profile said so or the firmware has just shown it, and only once the EC has proved it is the one
        /// the map describes.</summary>
        /// <summary>Would a fan level ever go through the EC on this board? False wherever the firmware's own
        /// channel works, and there nothing may write the EC's fan registers: the firmware reads them too, and
        /// two writers with no arbitration between them is the whole of the 1.1 stopped-fans bug.</summary>
        public bool EcFanRouteWanted { get { return EcFanRouteNow || refusedBefore; } }
        /// <summary>The route as of now. A refusal remembered from an earlier session is not one yet: the mailbox is
        /// asked once first, and a refusal then gives up at once (refusedBefore), so a board that changed its mind is heard.</summary>
        bool EcFanRouteNow { get { return (P.DriverFor & DriverFor.FanLevels) != 0 || fanLevelsRefused; } }

        FanRoute ChooseRoute() {
            bool need = EcFanRouteNow;
            FanRoute was = Route;
            Route = (Ec != null && ecVerified && need && !Ec.Resting) ? FanRoute.Ec : FanRoute.Mailbox;
            // A route taking over starts clean: fanWriteFailures counts mailbox refusals, and three of them back
            // AutoTick off to once a minute, which on the one board this route rescues is permanent.
            if (Route == FanRoute.Ec && was != FanRoute.Ec) { fanWriteFailures = 0; fanFailureShown = false; ecFailures = 0; Log.Write("fan route: EC"); }
            return Route;
        }

        /// <summary>The line the Home page shows, or null when there is nothing to ask for: the driver is in and
        /// working, the owner closed the note on this version, or this board has nothing to gain from it.</summary>
        public string DriverNudge {
            get {
                if (DriverReady || !S.DriverUse || DriverBusy) return null;
                if (S.DriverNudgeDismissed == Program.Version) return null;
                if (S.DriverRestartPending) return "Restart Windows to finish installing the driver";
                if (CpuBlind) return "No CPU temperature without the driver";
                bool fans = (P.DriverFor & DriverFor.FanLevels) != 0 || (EcFanRouteWanted && P.Ec != null);
                return fans ? "Fan levels on this board need a driver" : null;
            }
        }
        public void DismissDriverNudge() { S.DriverNudgeDismissed = Program.Version; S.Save(); Changed(); }

        /// <summary>Download, verify and install the driver, then open it. Runs on the caller's thread and takes
        /// as long as the download takes; the row in Settings follows DriverProgress.</summary>
        public void InstallDriver() {
            if (DriverBusy) return;
            DriverBusy = true;
            DriverProgress = "Starting…";
            if (!S.DriverUse) { S.DriverUse = true; S.Save(); }      // asking for it is switching it on
            Changed();
            try {
                string error;
                DriverInstallResult r = Driver.Install(delegate(string step) { DriverProgress = step; Changed(); }, out error);
                switch (r) {
                    case DriverInstallResult.Installed:
                        S.DriverInstalledByOhman = true;
                        S.DriverRestartPending = false;
                        S.Save();
                        lock (applySync) {
                            FanRoute before = Route;
                            InitDriver();
                            if (Route != before) ApplyFanCore();
                        }
                        Say(DriverReady ? "Driver installed" : "Driver installed, but it could not be opened: " + DriverWhy);
                        break;
                    case DriverInstallResult.RestartNeeded:
                        S.DriverInstalledByOhman = true;
                        S.DriverRestartPending = true;
                        S.Save();
                        // Under the lock, like the other callers: this closes and reopens the CPU and EC
                        // modules, and the fan tick, the guard or the heartbeat can be inside them on another
                        // thread. The registry key is there even though the device is not; the row reads that.
                        lock (applySync) InitDriver();
                        DriverWhy = "installed · restart Windows to finish";
                        Say("Driver installed · restart Windows to finish");
                        break;
                    default:
                        DriverWhy = error ?? "install failed";
                        Fire(Toast, "Driver install failed: " + DriverWhy, true);
                        break;
                }
            } finally { DriverBusy = false; DriverProgress = ""; Changed(); }
        }

        /// <summary>Remove the driver again. Ours to offer only when we put it there; another app may still be
        /// using it, which the dialog says before this is called.</summary>
        public bool RemoveDriver() { return RemoveDriver(true); }
        /// <summary>reapply false: called from a factory reset that has just handed the fans back, which must stay handed back.</summary>
        public bool RemoveDriver(bool reapply) {
            if (DriverBusy) return false;
            DriverBusy = true;
            DriverProgress = "Removing…";
            Changed();
            try {
                lock (applySync) {
                    if (Route == FanRoute.Ec) ReleaseEcFans("driver removal");
                    CloseDriver();
                }
                string error;
                bool ok = Driver.Uninstall(out error);
                if (ok) { S.DriverInstalledByOhman = false; S.DriverRestartPending = false; S.Save(); }
                // Either way, re-read the machine. InitDriver refreshes the version the row reads, and skipping it
                // on the path that succeeded left the row offering to troubleshoot a removal that had worked.
                // Under the lock, like the other two callers: a failed removal re-opens the modules and may pick
                // the EC route, and the fan tick must not see that happen halfway through a write.
                lock (applySync) InitDriver();
                if (ok) Say("Driver removed");
                else { DriverWhy = error; Fire(Toast, "Could not remove the driver: " + error, true); }
                if (reapply) lock (applySync) ApplyFanCore();
                return ok;
            } finally { DriverBusy = false; DriverProgress = ""; Changed(); }
        }

        public void SetDriverUse(bool on) {
            S.DriverUse = on;
            S.Save();
            lock (applySync) {
                if (Route == FanRoute.Ec && !on) ReleaseEcFans("driver switched off");
                InitDriver();
                ApplyFanCore();
            }
            Changed();
        }
        bool fanFailureShown;
        FanMode fanBeforeMax { get { return (FanMode)S.FanBeforeMax; } set { S.FanBeforeMax = (int)value; } }

        /// <summary>Max-fan flag with the keep-alive trigger in front of it, the pair every fan path uses.</summary>
        /// On the EC route the controller is in manual at whatever level we last wrote, and nothing shows the flag
        /// overrides that (878A's owner reported Max doing nothing), so there Max also holds the ceiling through the
        /// EC, which renews its hand-back countdown too. It only ever adds air, whichever way the flag behaves.
        ///
        /// Some firmware takes the flag, answers success and does nothing: an 8A26 sat at 2300 rpm on "Max" while its
        /// curve at 100% reached 4300, and the thermal guard, which is the same flag, said "fans to max" over it.
        /// So the first time Max is asked for, the next readings are watched (NoteFanLevelsCore); a flag that moved
        /// nothing is remembered, and from then on Max is the ceiling written as a level, with the flag still sent.
        void MaxFan(bool on, string what) {
            bool sent = Try(delegate { Hw.GetFanCount(); Hw.SetMaxFan(on); }, what);
            if (!on) {
                maxAskedAt = DateTime.MinValue;
                // Clearing the flag is not enough on these firmwares. hp-wmi's hp_wmi_fan_speed_max_reset:
                // "Disabling max fan speed on Victus s1xxx laptops needs a 2nd step", a 0x2E write straight
                // after 0x27 {0}; the OMEN v1 boards (8BCD, 8C78) take that same fan path. Auto only wrote a
                // level when its target differed from the last one written, and the flag never writes one, so
                // Max -> Auto on an unchanged temperature sent no level at all and the fans stayed at maximum
                // until Manual or Curve wrote a different pair (#57, #21). The ceiling first makes the next write
                // a change whatever it is, and it is where the fans already are, so it never costs any air.
                if (maxFlagOn && sent && Route == FanRoute.Mailbox && CanSetFanLevels)
                    WriteLevels(P.Curve.Ceiling, P.Curve.Ceiling, what + ": leaving max");
                if (sent) maxFlagOn = false;
                return;
            }
            if (sent) maxFlagOn = true;
            if (Route == FanRoute.Ec) WriteLevelsEc(P.Curve.Ceiling, P.Curve.Ceiling, what + " via EC");
            // Max as a level asks for the profile's own top even where a lower ceiling was learned. Written at the
            // learned value it could never be beaten: the fans reach exactly what they are asked for, so a ceiling
            // learned from a worn or clogged fan stayed after the fan was replaced, until a full Reset. Asked for
            // more, the firmware caps it where it can, and NoteFanLevelsCore sees any gain and learns it upwards.
            else if (S.MaxIgnored) {
                int top = topRefused ? P.Curve.Ceiling : Math.Max(P.Curve.Ceiling, pristineCeiling);
                if (!WriteLevels(top, top, what + " as a level", top) && top > P.Curve.Ceiling) {
                    // This firmware refuses a level it cannot reach rather than capping it: Max stays at the ceiling.
                    topRefused = true;
                    Log.Write("max fan: a level above the learned ceiling was refused; Max writes the ceiling from now on");
                    WriteLevels(P.Curve.Ceiling, P.Curve.Ceiling, what + " as a level");
                }
            }
            // Not from a stall: stopped fans that take a while to answer max are the firmware recovering, not ignoring
            // the flag. lastFanSeen -1 (asked before the first reading, e.g. Max restored at start) watches too, but
            // can only prove the flag, never condemn it.
            else if (!maxProven && maxAskedAt == DateTime.MinValue && !guardStalled && lastFanSeen != 0) { maxAskedAt = NowUtc; maxAskedFrom = lastFanSeen; }
        }
        bool maxFlagOn;                            // the firmware holds the max-fan flag (sent by us, or found set at start)
        bool topRefused;                           // a level above the learned ceiling was refused this session
        /// <summary>Before a mode command that may hand the fans to the BIOS (FansByBios): a max flag still set and
        /// no longer wanted is cleared first, while its second-step level write can still land. Caller holds applySync.</summary>
        void ClearMaxFirst() { if (maxFlagOn && S.Fan != FanMode.Max && !GuardActive) MaxFan(false, "Max fan off"); }
        DateTime maxAskedAt = DateTime.MinValue;   // when an unproven max flag was sent and is being watched
        int maxAskedFrom, lastFanSeen = -1;        // the fan reading before it, and the latest reading (-1 none yet)
        bool maxProven;                            // the flag has been seen raising the fans this run
        int maxIgnoredVerdicts;                    // watches that saw nothing move; two, on separate asks, before it is believed

        /// <param name="modeSent">The caller has just sent the mode with FansByBios (ApplyAll, SetFan), so with the
        /// screen off the hand-off only needs repeating if leaving max wrote a level after it.</param>
        void ApplyFanCore(bool modeSent = false) {
            if (stopping) return;
            if (GuardActive) { GuardFans(); return; }      // the guard owns the fans until it releases
            switch (S.Fan) {
                case FanMode.Max: MaxFan(true, "Max fan"); break;
                case FanMode.Manual: MaxFan(false, "Max fan off"); WriteLevels(S.Fan1, S.Fan2, "Fan level"); break;
                default:
                    bool hadMax = maxFlagOn;
                    MaxFan(false, "Max fan off");
                    if (ScreenOff) ScreenOffHandoff(!modeSent || hadMax);
                    else AutoTick(true);
                    break;
            }
        }
        /// <summary>Screen off in Auto or Curve: the curve is not ours to drive (see OnDisplay). Leaving max may just
        /// have written the ceiling as its second step, so the mode goes out again with the BIOS byte unless the
        /// caller has just sent it. The EC route holds the fans in its own manual register, which the mode byte does
        /// not touch, so a held pair is released outright. Caller holds applySync.</summary>
        void ScreenOffHandoff(bool sendMode) {
            if (Route == FanRoute.Ec && Ec != null && (curLevel1 >= 0 || curLevel2 >= 0)) ReleaseEcFans("screen off");
            if (sendMode) Try(delegate { Hw.SetMode(ModeByte, true); }, "Fans to the firmware");
        }

        // A CPU temperature at idle swings several degrees every few seconds. Feeding that straight into the curve
        // makes the fans hunt audibly and writes the firmware every tick, so the curve follows a smoothed reading and
        // ignores a target that has not moved far enough to be worth hearing.
        double smoothCpu = double.NaN, smoothGpu = double.NaN;
        int cpuGone, gpuGone;
        const double Smoothing = 0.4;       // per 5 s tick: ~4 ticks to travel 85 % of a step
        const int Deadband = 2;             // 200 rpm
        const int StopBelow = 5;            // degrees under the start point before fans that are running may stop
        /// <summary>gone counts consecutive ticks with no reading: a couple are a hiccup and the last value still stands,
        /// but a sensor that has really stopped must go back to NaN so Target falls back instead of trusting old numbers.</summary>
        static double Smooth(double now, double was, ref int gone) {
            if (double.IsNaN(now)) { gone++; return gone >= 3 ? double.NaN : was; }
            gone = 0;
            if (double.IsNaN(was)) return now;
            if (now > was) return now;                                  // rising: follow at once, cooling can wait
            return was + (now - was) * Smoothing;
        }
        /// <summary>Auto mode: one step of the software curve. Called every 5 s and on every mode change.</summary>
        void AutoTick(bool immediate) {
            if (stopping || P.FirmwareFansOnly) return;
            if ((S.Fan != FanMode.Auto && S.Fan != FanMode.Custom) || GuardActive || ReadOnly) return;
            if (ScreenOff) return;                 // the firmware's own curve has the fans until the display is back (OnDisplay)
            if (fanWriteFailures >= 3 && (NowUtc - lastFanWrite).TotalSeconds < 60) return;   // back off; retry once a minute
            // Before the first temperature is in, the curve has nothing but its blind fallback, and the sensors take
            // a few seconds longer to answer than the first apply takes to get here. So every start wrote the fallback
            // (35, 40 on a rescaled curve) and then walked the fans back down a step every five seconds: "the fans
            // ramp up to a very high speed when launching Ohman before they return to normal" (#137), "the fans shot
            // up for 10 secs and came back down" (#135), and an idle 8E41's own log, 40/40 with cpu ? and then 38, 35,
            // 32, 29, 26 (#109). The fallback is for a machine that has no temperature, not one that has not been
            // asked yet: wait for the first reading, a few seconds. No level has gone out, so the firmware's own curve
            // still has the fans (user-defined state is only armed by a level write, research.md section 4). A
            // board that turns out to have none (CpuBlind) or a reading that never comes gets the fallback as before.
            // The window is set once, at Init, and is over for good when it passes: a session that started in Max or
            // Manual and comes to the curve later, with a sensor that has just dropped out, must not find it open.
            if (!tempEverSeen) {
                if (!double.IsNaN(CpuTemp) || !double.IsNaN(GpuTemp)) tempEverSeen = true;
                else if (!CpuBlind && curLevel1 < 0 && curLevel2 < 0 && NowUtc < curveWaitUntil) { firstWritePending = true; return; }
            }
            if (firstWritePending) { firstWritePending = false; immediate = true; }   // the first write goes straight to the target, as the apply it stood in for would have
            if (immediate) { smoothCpu = CpuTemp; smoothGpu = GpuTemp; cpuGone = gpuGone = 0; }
            else { smoothCpu = Smooth(CpuTemp, smoothCpu, ref cpuGone); smoothGpu = Smooth(GpuTemp, smoothGpu, ref gpuGone); }
            FanCurve curve = S.Fan == FanMode.Custom ? CustomCurve() : P.Curve;
            // Every BIOS call runs firmware code in the ACPI driver, and this one ran every 5 s for a number the
            // curve throws away wherever UseChassis is off (every generic board). Ask only when the curve uses it;
            // otherwise show the guard's last reading of the same sensor, which costs nothing (#72).
            if (curve.UseChassis) { try { IrTemp = Hw.GetTemperature(); } catch { IrTemp = double.NaN; } }
            else IrTemp = GuardChassis >= 0 ? GuardChassis : double.NaN;
            int[] target = TargetFor(curve, smoothCpu, smoothGpu, IrTemp);
            // Running fans stop only once the chip is StopBelow degrees under where the curve starts them, and hold
            // their lowest speed until then. Starting and stopping on the same degree, a chip sitting between 74 and 76
            // switched them on and off without end (#210). It can only ever add air.
            if (!immediate && ((target[0] <= 0 && curLevel1 > 0) || (target[1] <= 0 && curLevel2 > 0))) {
                int[] near = TargetFor(curve, smoothCpu + StopBelow, smoothGpu + StopBelow, IrTemp);
                if (target[0] <= 0 && curLevel1 > 0 && near[0] > 0) target[0] = P.Curve.Floor;
                if (target[1] <= 0 && curLevel2 > 0 && near[1] > 0) target[1] = P.Curve.Floor;
            }
            int n1 = immediate ? target[0] : curve.Step(curLevel1, target[0]);
            int n2 = immediate ? target[1] : curve.Step(curLevel2, target[1]);
            // Ramp delay: fans that are off stay off until the curve has wanted them for that long. Before, the first
            // step from off went out as the floor speed on the next tick, so the setting only slowed the climb once the
            // fans were already audible, and one warm tick over a 0 point started them (#92). The guard is not
            // delayed: it returns before this runs.
            if (immediate || curLevel1 != 0 || curLevel2 != 0 || (n1 <= 0 && n2 <= 0)) spinUpSince = DateTime.MinValue;
            else {
                if (spinUpSince == DateTime.MinValue) spinUpSince = NowUtc;
                // +1: the tick is 5 s and lands a few ms either side, so 10 s means the second tick, not the third
                if ((NowUtc - spinUpSince).TotalSeconds + 1 < S.Cur.CurveRamp) n1 = n2 = 0;
            }
            bool changed = n1 != curLevel1 || n2 != curLevel2;
            bool refresh = (NowUtc - lastFanWrite).TotalSeconds >= 30;     // keep-alive even when steady
            // a change smaller than the deadband is not worth a write, unless it is on its way up or we are refreshing
            if (changed && !immediate && !refresh && curLevel1 > 0 && n1 <= curLevel1 && n2 <= curLevel2
                && Math.Abs(n1 - curLevel1) < Deadband && Math.Abs(n2 - curLevel2) < Deadband) changed = false;
            if (!changed && !refresh) return;
            bool ok = WriteLevels(n1, n2, "Fan curve");
            lastFanWrite = NowUtc;
            if (changed && ok) Log.Write("curve " + n1 + "/" + n2 + " (target " + target[0] + ", cpu " + Fmt(smoothCpu) + " gpu " + Fmt(smoothGpu) + " ir " + Fmt(IrTemp) + ")");
        }
        DateTime lastFanWrite = DateTime.MinValue;
        const int FirstReadingWaitSec = 12;         // two fan ticks: the sensors answer about three seconds after the first apply
        bool tempEverSeen, firstWritePending;       // a temperature has arrived this session; the first curve write is waiting for one
        DateTime curveWaitUntil = DateTime.MinValue;   // UTC, set at Init: how long the first curve write may wait for a reading
        DateTime spinUpSince = DateTime.MinValue;   // when the curve first asked for fans while they were off (ramp delay)
        public static readonly int[] CurveTemps = { 30, 40, 50, 60, 70, 80, 90 };
        /// <summary>The mode's own curve as a FanCurve: the same six points for CPU and GPU, the vendor's chassis table and bounds.</summary>
        FanCurve CustomCurve() {
            var lv = S.Cur.CurveLevels;
            var gl = S.Cur.CurveLinked ? lv : S.Cur.GpuCurveLevels;
            // the floor slider raises the lowest level the curve may drive; the ramp is how many levels a 5 s tick may move (5 s per step = the vendor's 3)
            int floor = Math.Max(0, Math.Min(P.Curve.Ceiling, S.Cur.CurveFloor));
            int step = Math.Max(1, Math.Min(P.Curve.Ceiling, (int)Math.Round(P.Curve.StepPerTick * 5.0 / Math.Max(1, S.Cur.CurveRamp))));
            // UseChassis has to come across too. It is false on a board nobody has measured, and leaving it to
            // the field default meant Custom mode quietly went back to letting an uncalibrated chassis sensor
            // raise the fans -- on the one board whose owner reported that exact problem, in the one mode he uses.
            return new FanCurve { CpuTemps = CurveTemps, CpuLevels = lv, GpuTemps = CurveTemps, GpuLevels = gl, IrTemps = P.Curve.IrTemps, IrLevels = P.Curve.IrLevels,
                Floor = floor, Ceiling = P.Curve.Ceiling, StepPerTick = step, Fallback = Math.Max(floor, P.Curve.Fallback),
                UseChassis = P.Curve.UseChassis, Linked = S.Cur.CurveLinked };
        }
        /// <summary>The vendor curve sampled at the editor's temperatures, for the dashed reference line.</summary>
        public int[] VendorCurveAt(bool gpu) {
            var r = new int[CurveTemps.Length];
            for (int i = 0; i < r.Length; i++) r[i] = gpu ? P.Curve.Target(double.NaN, CurveTemps[i], double.NaN)[0] : P.Curve.Target(CurveTemps[i], double.NaN, double.NaN)[0];
            return r;
        }
        /// <summary>The mode's own six points for the CPU fan, or for the GPU fan when the curves are unlinked.</summary>
        public void SetCurve(int[] levels, bool gpu) {
            if (levels == null || levels.Length != CurveTemps.Length) return;
            var lv = new int[levels.Length];
            for (int i = 0; i < lv.Length; i++) lv[i] = P.Curve.ClampOrOff(levels[i]);
            if (gpu) S.Cur.GpuCurveLevels = lv;
            else S.Cur.CurveLevels = lv;
            S.Save();
            if (S.Fan == FanMode.Custom && !GuardActive) lock (applySync) { AutoTick(true); lastFanWrite = NowUtc; }
            Changed();
        }
        public void SetCurveFloor(int level) {
            S.Cur.CurveFloor = level <= P.Curve.Floor ? 0 : P.Curve.Clamp(level);
            S.Save();
            if (S.Fan == FanMode.Custom && !GuardActive) lock (applySync) { AutoTick(true); lastFanWrite = NowUtc; }
            Changed();
        }
        public void SetCurveRamp(int seconds) { S.Cur.CurveRamp = Math.Max(1, Math.Min(10, seconds)); S.Save(); Changed(); }
        public void SetMaxBackWhenCool(bool on) { S.MaxBackWhenCool = on; if (!on) maxCoolSince = DateTime.MinValue; S.Save(); Changed(); }
        public void SetMaxStopAfter(int minutes) { S.MaxStopAfterMin = Math.Max(0, minutes); S.Save(); Changed(); }
        public void SetManualLinked(bool on) { S.ManualLinked = on; S.Save(); Changed(); }
        /// <summary>Start a custom curve from this model's own points (the "Edit as curve" link on the Auto page).</summary>
        public void SeedCurveFromVendor() {
            S.Cur.CurveLevels = VendorCurveAt(false);
            S.Cur.GpuCurveLevels = VendorCurveAt(true);
            S.Save();
            SetFan(FanMode.Custom, S.Fan1, S.Fan2, false);
        }
        public void SetCurveLinked(bool linked) {
            if (S.Cur.CurveLinked == linked) return;
            if (!linked) S.Cur.GpuCurveLevels = (int[])S.Cur.CurveLevels.Clone();     // unlinking starts the GPU curve where the shared one is
            S.Cur.CurveLinked = linked;
            S.Save();
            if (S.Fan == FanMode.Custom && !GuardActive) lock (applySync) { AutoTick(true); lastFanWrite = NowUtc; }
            Changed();
        }
        static string Fmt(double v) { return double.IsNaN(v) ? "?" : v.ToString("0"); }
        /// <summary>A fan level as the user should read it: this model's rpm, or a percentage when levels are already one.</summary>
        public string Rpm(int level) {
            if (level < 0) return "--";
            return P.RpmPerLevel > 0 ? (level * P.RpmPerLevel).ToString(CultureInfo.InvariantCulture) + " rpm" : Percent(level) + " of top speed";
        }
        public string Percent(int level) { return (int)Math.Round(100.0 * level / Math.Max(1, P.Curve.Ceiling)) + "%"; }
        // A firmware that refuses 0x29 refuses it on every heartbeat. 8D26 in iGPU-only mode answers "Generic
        // failure" (the WMI call itself fails, not a BIOS return code), and the toast came back every 45 s. Three
        // refusals in a row are an answer: stop sending it, hide the row, say so once. A new start asks again.
        int powerFailures;
        public bool PowerRefused;
        bool gainWasHeld;
        bool packageRaised;
        void SetFixedPackage(int watts) {
            // A charger event can still be waiting on the worker. Check AC and charge before a raise,
            // never before returning to the base limit. Simulations supply their own power source.
            if (watts > BaseTdp && !Scripted && !Hw.IsDemo && !Power.AllowsFixedPackage(UnleashedMinBattery)) watts = BaseTdp;
            // Remember a possible raise even if the reply was lost. Always allow a reset on exit.
            if (watts > BaseTdp) packageRaised = true;
            if (Try(delegate { Hw.SetCpuPowerLimits(watts, watts); }, "Unleashed CPU limit"))
                packageRaised = watts > BaseTdp;
        }
        void ApplyPowerCore(bool modeApplied = false) {
            if (stopping) return;
            // The charger, or the battery passing the minimum: the window shows whether the extra budget is in use.
            bool held = GainHeld;
            if (held != gainWasHeld) { gainWasHeld = held; Changed(); }
            if (ReadOnly) return;
            if (FixedPackage) {
                if (modeApplied || packageRaised) SetFixedPackage(modeApplied ? CurrentTdp : BaseTdp);
                return;
            }
            if (packageRaised) SetFixedPackage(BaseTdp);
            CpuRegisters cpu = Cpu;
            if (P.LowModePl1 > 0 && modeApplied && cpu != null) {
                string why = cpu.MatchLowMode(P.LowModePl1, P.HighModePl1, ModeIndex < 2, !OnBattery && !GainHeld);
                if (why != cpuLimitWhy) { cpuLimitWhy = why; Log.Write("CPU mode limits: " + (why ?? "matched")); }
            }
            if (P.HasPowerGain && !PowerRefused) {
                if (Try(delegate { Hw.SetConcurrentTdp(CurrentTdp); }, "Set power", powerFailures == 0 && HasPowerGain)) powerFailures = 0;
                else if (++powerFailures >= 3) {
                    PowerRefused = true;
                    Log.Write("power gain: 0x29 refused " + powerFailures + " times running (" + LastError + ")" + (GpuMode == 3 ? " in iGPU-only mode" : "") + "; not sent again this session");
                    Changed();
                }
            }
            ApplyCpuLimits();
        }
        int cpuLimitFailures;
        string cpuLimitWhy;
        /// <summary>The package limit OGH sets for this mode, where the profile has one from OGH's own log. Re-sent
        /// with the heartbeat, as OGH re-applies it: a limit some other HP component left behind does not survive.</summary>
        void ApplyCpuLimits() {
            if (P.CpuPl1 == null || P.CpuPl1.Length < 3 || ReadOnly || cpuLimitFailures >= 3) return;
            int pl1 = P.CpuPl1[Math.Min(ModeIndex, P.CpuPl1.Length - 1)], pl2 = P.CpuPl2 > 0 ? Math.Max(pl1, P.CpuPl2) : pl1;
            if (P.CpuLimitVia == CpuLimitRoute.Mailbox) {
                if (Try(delegate { Hw.SetCpuPowerLimits(pl1, pl2); }, "CPU power limit", cpuLimitFailures == 0)) cpuLimitFailures = 0;
                else if (++cpuLimitFailures >= 3) Log.Write("cpu power limit: refused three times; not sent again this session");
            } else if (P.CpuLimitVia == CpuLimitRoute.Msr && Cpu != null) {
                string why = Cpu.SetPackageLimits(pl1, pl2);
                if (why != cpuLimitWhy) { cpuLimitWhy = why; Log.Write(why == null ? "cpu limits: PL1 " + pl1 + " W, PL2 " + pl2 + " W (" + ModeName + ", OGH's values)" : "cpu limits not set: " + why); }
            }
        }
        // The failure follows the GPU, not the board: 8D2F fails 0x21 in iGPU-only mode and answers it in Hybrid (#81).
        // Five tries was under four minutes of a desktop with the dGPU asleep (#91): the game started later and nothing
        // asked again. So ask on every heartbeat while the dGPU is awake, which is when the call can answer and when the
        // setting matters, until the firmware answers. Its own no (BiosException) still ends it. 0x21 is a read.
        bool gpuProbePending;
        int gpuProbeFailures;
        // Both GPU retries (the 0x21 question and a failed 0x22) back off from one heartbeat to 15 minutes. Where the GPU's
        // sleep cannot be seen (no NVML, an AMD dGPU, iGPU-only with the device gone) nothing else would stop a call that
        // always fails as a call from going out every 45 s for the whole session.
        DateTime gpuRetryAt = DateTime.MinValue;
        int gpuRetryGap;
        bool GpuRetryDue { get { return NowUtc >= gpuRetryAt; } }
        void GpuRetryFailed() { gpuRetryGap = gpuRetryGap == 0 ? 45 : Math.Min(900, gpuRetryGap * 2); gpuRetryAt = NowUtc.AddSeconds(gpuRetryGap); }
        void GpuRetryReset() { gpuRetryGap = 0; gpuRetryAt = DateTime.MinValue; }
        /// <summary>Under applySync (the heartbeat). The first answer turns GPU power on exactly as if the start had seen it.</summary>
        void RetryGpuProbe() {
            if (!gpuProbePending || P.HasGpuPower || ReadOnly || GpuAsleep || !GpuRetryDue) return;
            try {
                Hw.GetGpuPower();
                P.HasGpuPower = true;
                gpuProbePending = false;
                GpuRetryReset();
                Log.Write("generic profile: the GPU power query answered after " + gpuProbeFailures + " more failures; gpuPower=True");
                ApplyGpuCore();
                Changed();
            } catch (BiosException ex) { gpuProbePending = false; Log.Write("generic: no GPU power control (" + ex.Message + ")"); }
            catch (Exception ex) { GpuRetryFailed(); if (++gpuProbeFailures == 5) Log.Write("generic: GPU power query still failing with the GPU awake (" + ex.Message + "); asking less and less often"); }
        }
        bool gpuWriteFailed;                // the last 0x22 failed as a call (not a firmware no): the heartbeat sends the current level again
        void ApplyGpuCore() { ApplyGpuCore(true); }
        void ApplyGpuCore(bool toast) {
            if (stopping) return;
            if (!P.HasGpuPower) { gpuWriteFailed = false; return; }
            // payloads come from the platform profile (Transcend 14: Base {0,0,1,75}, Boost {0,1,1,87}, Max {1,1,1,87} as OGH sends them)
            GpuLevel g = EffectiveGpu;
            byte[] p = g == GpuLevel.Max ? P.GpuMax : g == GpuLevel.Boost ? P.GpuBoost : P.GpuBase;
            Exception err;
            bool ok = Try(delegate { Hw.SetGpuPower(p[0] != 0, p[1] != 0, p[3]); }, "GPU power", toast, out err);
            gpuWriteFailed = !ok && err != null && !(err is BiosException);
            if (gpuWriteFailed) GpuRetryFailed(); else if (ok) GpuRetryReset();
        }

        public void SetMode(int index, bool announce) {
            if (ecoForcedByBattery) { ecoForcedByBattery = false; S.SavedModeOverride = -1; }   // an explicit choice ends the battery override
            SetModeCore(index, announce);
        }
        void SetModeCore(int index, bool announce) {
            index = Math.Max(0, Math.Min(ModeCount - 1, index));
            S.ModeIndex = index;
            S.Save();
            NoteFanMode(S.Fan);                                      // the new mode brings its own fan setting with it
            lock (applySync) {
                if (stopping) return;
                // the mode's own profile comes with it: fans, power gain and GPU power are remembered per mode
                ClearMaxFirst();
                bool applied = Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");
                if (applied && announce) Say(ModeName + " mode");
                if (!GuardActive) { ApplyFanCore(); lastFanWrite = NowUtc; }
                ApplyPowerCore(applied);
                ApplyGpuCore();
                if (S.SyncWinPower) SetWinPowerOverlay(index);
            }
            Changed();
        }

        public void SetEcoCool(bool on) {
            S.EcoCool = on;
            S.Save();
            if (ModeIndex == 0) lock (applySync) if (!stopping) Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");
            Changed();
        }
        /// <summary>"was" is the mode this replaces, for a caller that has already shown the new one (S.Fan reads as
        /// the new mode by the time this runs, and Max then forgot the curve it interrupted). Null: S.Fan.</summary>
        public void SetFan(FanMode mode, int f1, int f2, bool announce, FanMode? was = null) {
            if (P.FirmwareFansOnly && mode != FanMode.Max) mode = FanMode.Auto;
            FanMode from = was ?? S.Fan;
            // Max fan is a detour, not a destination: remember what it interrupted so leaving it puts the fans
            // back under the curve the owner drew rather than handing them to the firmware's own.
            if (mode == FanMode.Max && from != FanMode.Max) { maxSince = DateTime.MinValue; fanBeforeMax = from; }   // saved with S below
            bool leavingMax = from == FanMode.Max && mode != FanMode.Max;
            NoteFanMode(mode);
            S.Fan = mode;
            S.Fan1 = P.Curve.ClampOrOff(f1);
            S.Fan2 = P.Curve.ClampOrOff(f2);
            S.Save();
            if (GuardActive && mode != FanMode.Max) { Say("Thermal guard is holding the fans; " + Choice.Fan[Choice.Of(mode)] + " resumes when cool"); Changed(); return; }
            // On battery the mode command carries who drives the fans (FansByBios), and that follows the fan
            // mode: leaving Auto has to take control back before the first level is written.
            lock (applySync) {
                if (stopping) return;
                if (leavingMax) MaxFan(false, "Max fan off");
                // The same with the screen off, where Auto and Curve hand the fans to the firmware (OnDisplay).
                bool sent = OnBattery || ScreenOff || P.FirmwareFansOnly;
                if (sent) Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");
                ApplyFanCore(sent);
                lastFanWrite = NowUtc;
            }
            if (announce) Say(mode == FanMode.Max ? "Max fan" : mode == FanMode.Manual ? "Fans " + Rpm(S.Fan1) + " / " + Rpm(S.Fan2) : mode == FanMode.Custom ? "Fans on your curve" : "Fans auto");
            Changed();
        }
        public void ToggleMaxFan() { SetFan(S.Fan == FanMode.Max ? fanBeforeMax : FanMode.Max, S.Fan1, S.Fan2, false); }

        public void SetTdpOffset(int off, bool announce) {
            S.TdpOffset = Math.Max(0, Math.Min(MaxOffset, off));
            S.Save();
            lock (applySync) ApplyPowerCore();
            if (announce) Say("Power gain +" + S.TdpOffset + " W · " + CurrentTdp + " W budget");
            Changed();
        }

        public void SetGpu(GpuLevel lvl, bool auto, bool announce) {
            S.Gpu = lvl;
            S.GpuAuto = auto;
            S.Save();
            lock (applySync) ApplyGpuCore();
            if (announce) Say("GPU " + (auto ? "auto" : lvl.ToString()));
            Changed();
        }

        public void SetKey(KeyAction a) { S.Key = a; S.Save(); Changed(); }
        public void SetLang(string lang) { S.Lang = lang; L.Mode = lang; S.Save(); Changed(); }
        public void SetKeyCommand(string cmd) { S.KeyCommand = (cmd ?? "").Trim(); S.Save(); Changed(); }
        public void SetHotkeys(bool on) { S.Hotkeys = on; S.Save(); Changed(); }

        // ---------- which keys ----------
        public Hotkey GetHotkey(HotkeyAction a) {
            string t = S.HotkeyText[(int)a];
            Hotkey h;
            if (!HotkeyTable.Exists(a, HasUnleashed)) return Hotkey.None;
            if (t != null) return Hotkey.TryParse(t, out h) ? h : HotkeyTable.Defaults[(int)a];
            // A default the owner already gave to another action stays with that action: a new action's default
            // (Benchmark, in 1.3) must not take a key somebody bound by hand before it existed.
            h = HotkeyTable.Defaults[(int)a];
            for (int i = 0; i < HotkeyTable.Count; i++) {
                Hotkey o;
                if (i != (int)a && S.HotkeyText[i] != null && Hotkey.TryParse(S.HotkeyText[i], out o) && o.Same(h)) return Hotkey.None;
            }
            return h;
        }
        public Hotkey[] GetHotkeys() { var r = new Hotkey[HotkeyTable.Count]; for (int i = 0; i < r.Length; i++) r[i] = GetHotkey((HotkeyAction)i); return r; }
        public bool HotkeysCustomised { get { foreach (string t in S.HotkeyText) if (t != null) return true; return false; } }
        /// <summary>Bind one action. A key already bound to another action is taken from it, since both are on
        /// screen at the time and a shortcut cannot do two things. Back to default is stored as default.</summary>
        public void SetHotkey(HotkeyAction a, Hotkey h) {
            for (int i = 0; i < HotkeyTable.Count; i++)
                if (i != (int)a && !h.IsEmpty && GetHotkey((HotkeyAction)i).Same(h)) S.HotkeyText[i] = HotkeyTable.Defaults[i].Same(Hotkey.None) ? null : "";
            S.HotkeyText[(int)a] = h.Same(HotkeyTable.Defaults[(int)a]) ? null : h.ToString();
            S.Save();
            Changed();
        }
        public void ResetHotkeys() { for (int i = 0; i < HotkeyTable.Count; i++) S.HotkeyText[i] = null; S.Save(); Changed(); }
        /// <summary>Put every binding back as it was, for a rebind Windows refused: SetHotkey may have taken the
        /// key from another action on the way, and that one has to come back too.</summary>
        public string[] SnapshotHotkeys() { return (string[])S.HotkeyText.Clone(); }
        public void RestoreHotkeys(string[] snapshot) { Array.Copy(snapshot, S.HotkeyText, HotkeyTable.Count); S.Save(); Changed(); }
        public void SetEcoOnBattery(bool on) { S.EcoOnBattery = on; S.Save(); Changed(); }
        public void SetSyncWinPower(bool on) { S.SyncWinPower = on; S.Save(); if (on) SetWinPowerOverlay(ModeIndex); Changed(); }
        public void SetLowHzOnBattery(bool on) { S.LowHzOnBattery = on; S.Save(); Changed(); }
        public void SetTrayTemp(bool on) { S.TrayTemp = on; S.Save(); Changed(); }
        public void SetTrayDigits(bool on) { S.TrayDigits = on; S.Save(); Changed(); }

        // ---------- battery charge limit ----------
        // The firmware has a switch, not a percentage, so Ohman watches the level and works the switch.
        // The gap below 80 keeps a short spell unplugged from being topped straight back up, over and over.
        public const int ChargeStopAt = 80, ChargeStartBelow = 75;
        bool? chargeBlocked;                        // as last read on the charger or sent; null = not known
        public bool CanChargeLimit { get { return Host.HasChargeLimit && !ReadOnly && Platforms.ChargeLimit(Board); } }

        public void SetChargeLimit(bool on) {
            S.ChargeLimit = on;
            S.Save();
            lock (applySync) { if (on) ChargeTick(); else AllowCharging(); }
            Changed();
        }

        /// <summary>Block at 80, allow below 75, leave it as it is in between. Caller holds applySync.
        /// Runs on battery too: a block left behind would keep a drained laptop from charging. With the limit off
        /// it goes on allowing charging for as long as a block of Ohman's is not confirmed gone.</summary>
        void ChargeTick() {
            if (stopping || Scripted || !CanChargeLimit) return;
            if (!S.ChargeLimit) { AllowCharging(); return; }
            int level = BatteryPercent;
            if (level < 0 || level > 100) return;
            Try(delegate {
                bool? read = ReadChargeBlocked();
                bool blocked = read ?? chargeBlocked ?? Host.ChargeHeld;
                if (level >= ChargeStopAt || (level >= ChargeStartBelow && blocked)) {
                    Host.ChargeHeld = true;         // on record before it is sent; if that fails, nothing is sent
                    if (read == true || (read == null && chargeBlocked == true)) return;
                    Hw.SetChargeBlock(true);
                    chargeBlocked = true;
                    Log.Write("charge limit: charging blocked at " + level + "%");
                } else if (blocked || Host.ChargeHeld) {
                    Host.ChargeHeld = true;
                    AllowCharging();
                }
            }, "Charge limit", false);
        }

        /// <summary>True blocked, false charging normally, null when the firmware cannot say: on battery it
        /// reports that and nothing about the block.</summary>
        bool? ReadChargeBlocked() {
            if (OnBattery) return null;
            int mode = Hw.GetChargeMode();
            if (mode >= 4 && mode <= 6) return true;
            if (mode == 0 || mode == 1) return false;
            return null;
        }

        /// <summary>Lift a block of Ohman's own. It stays on record until the firmware says charging is back, so
        /// that a write that failed or could not be checked is sent again by the next check, exit or start.
        /// True when nothing of Ohman's is left to lift. Caller holds applySync.</summary>
        bool AllowCharging() {
            if (!CanChargeLimit || !Host.ChargeHeld) return true;
            bool back = false;
            Try(delegate {
                Hw.SetChargeBlock(false);
                chargeBlocked = false;
                if (ReadChargeBlocked() != false) return;
                Host.ChargeHeld = false;
                back = true;
                Log.Write("charge limit: charging allowed");
            }, "Allow charging");
            return back;
        }

        /// <summary>For the last chances to lift it: exit and Reset.</summary>
        bool AllowChargingBeforeLeaving() {
            lock (applySync) {
                for (int i = 0; i < 3; i++) if (AllowCharging()) return true;
                Log.Write("charge limit: charging is not confirmed back; the next start tries again");
                return false;
            }
        }

        /// <summary>At start, with the limit switched off: a block an earlier run could not lift.</summary>
        public void RetryChargeRelease() { if (!S.ChargeLimit) lock (applySync) AllowCharging(); }
        public void SetBenchPill(bool on) { S.BenchPill = on; S.Save(); Changed(); }
        public void SetOverlay(OverlayLook look) { S.Overlay = look; S.Save(); Changed(); }
        /// <summary>Hiding takes effect now: the effect timer stops, Windows gets back a keyboard we took from it,
        /// and Light goes null so nothing reaches the keyboard again. Showing it again needs a restart, because
        /// the window builds the keyboard page once, from the keyboard it found at start.</summary>
        public void SetHideLight(bool hide) {
            S.HideLight = hide;
            S.Save();
            if (hide) {
                lock (applySync) {
                    StopEffect();
                    ReleasePerKey();
                    if (!Hw.IsDemo && S.TookWinLighting) {
                        try { WinLighting.SetControl(true); S.TookWinLighting = false; S.Save(); } catch (Exception ex) { Log.Write("release lighting: " + ex.Message); }
                    }
                    if (Light != null) LightHidden = Light.Describe;   // the report said "none detected" after a hide in the session (#103)
                    Light = null;
                }
            }
            Log.Write("keyboard lighting " + (hide ? "hidden in Settings" : "shown again from the next start"));
            Changed();
        }
        public void SetUpdateOnLaunch(bool on) { S.UpdateOnLaunch = on; S.Save(); Changed(); }

        // ---------- heartbeat ----------
        void Heartbeat() {
            try {
                if (refreshTriesLeft > 0) ApplyRefreshRate(OnBattery, true);   // display work, not BIOS work: before the BIOS check
                else FollowOutsideRefresh();
                if (!BiosOk && !Hw.IsDemo) return;
                bool followedKey = false;
                lock (applySync) {
                    if (stopping) return;               // after the exit hand-off: a mode without the BIOS byte would undo it
                    followedKey = FollowBacklightKey(false);
                    if (GuardActive) GuardFans();
                    // Read-only: no mode to pin, and Try would log the skip on every heartbeat forever (8574, #97).
                    bool applied = !ReadOnly && Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");
                    ApplyPowerCore(applied);
                    RetryEcVerify(false);
                    RetryGpuProbe();
                    ChargeTick();
                    if (gpuWriteFailed && !GpuAsleep && GpuRetryDue) ApplyGpuCore(false);   // the current level, once the GPU can take it
                    LastHeartbeat = Now;
                }
                if (followedKey) Changed();
                if (S.SuppressOgh && !Hw.IsDemo && Supported) KillOgh();
            } catch (Exception ex) { Log.Write("heartbeat: " + ex.Message); }
        }

        /// <summary>The backlight key, where nothing tells Ohman it was pressed (Host.BacklightKeyIsSilent): the firmware
        /// has already toggled the light, so the on/off bit it holds is the truth. Once two heartbeats in a row read the
        /// same bit and it is not the one Ohman has saved, Ohman takes the firmware's as the owner's choice. Without
        /// this the Keyboard page shows the old state, and the next start or wake from sleep applies it over the key.
        /// Only the on/off bit is compared; the level bits are the Fn key's (see FirmwareLevel). Returns true when the
        /// saved state changed, so the caller can raise Changed once applySync is released. Caller holds applySync.
        /// On waking from sleep (atWake) the bit is the key's only if the last look before sleep already saw it: then it is
        /// taken, or the re-apply that follows would put Ohman's older state back over the key. A bit that only differs
        /// after waking is the firmware's own doing (it loses state across sleep, see OnResume), and taking that would
        /// save a light nobody switched off as off. That caller applies the lighting itself, so nothing is written here.</summary>
        bool FollowBacklightKey(bool atWake) {
            try {
                if (!Host.BacklightKeyIsSilent || Scripted || (waking && !atWake)) return false;
                var bios = Light as BiosLighting;
                if (bios == null || bios.Inert || S.Light < 0 || S.Light == 2 || !backlightEchoes) { keyLightSeen = -1; return false; }
                int b = bios.GetBacklight();
                if (b < 0) return false;
                int on = (b & BiosLighting.ON_FLAG) != 0 ? 1 : 0;
                if (on == S.Light) { keyLightSeen = -1; return false; }
                if (on != keyLightSeen) { if (!atWake) keyLightSeen = on; return false; }   // seen once: a write of ours half-way through is not a choice
                keyLightSeen = -1;
                S.Light = on;
                S.Save();
                Log.Write("keyboard lighting: the backlight key turned it " + (on == 1 ? "on" : "off") + "; keeping that");
                if (!atWake) ApplyLightCore();                                       // starts or stops a running effect to match
                return true;
            } catch (Exception ex) { Log.Write("backlight key: " + ex.Message); return false; }
        }
        int keyLightSeen = -1;
        volatile bool waking;               // between waking from sleep and the re-apply: what the firmware holds is not a choice yet
        bool backlightEchoes, echoNoted;

        /// <summary>Whether the firmware's backlight bit follows what Ohman last wrote to it. Not every board's does
        /// (88F8's byte did not move the light), and on one that always reads off, "the key turned it off" would switch a
        /// lit keyboard off. So the key is followed only on a board that has just shown it echoes our own write. Read
        /// back after each write in ApplyLightCore. Caller holds applySync.</summary>
        void NoteBacklightEcho() {
            try {
                var bios = Light as BiosLighting;
                if (!Host.BacklightKeyIsSilent || bios == null) return;
                int b = bios.GetBacklight();
                bool now = b >= 0 && ((b & BiosLighting.ON_FLAG) != 0) == (S.Light == 1);
                if (now != backlightEchoes || !echoNoted) {
                    echoNoted = true;
                    Log.Write(now ? "keyboard lighting: the backlight bit echoes what is written, so the backlight key is followed"
                                  : "keyboard lighting: the backlight bit did not echo what was written (read 0x" + (b < 0 ? "??" : b.ToString("X2")) + "), so the backlight key is not followed");
                }
                backlightEchoes = now;
            } catch (Exception ex) { backlightEchoes = false; Log.Write("backlight echo: " + ex.Message); }
        }

        /// <summary>The same check as the heartbeat's, for a window that is open and refreshing: the Keyboard page then
        /// follows the backlight key within a couple of refreshes instead of waiting for the next heartbeat. It rides
        /// on the refresh that already reads the fans, and does nothing on a platform that hears the key itself.</summary>
        public void CheckBacklightKey() {
            bool followed;
            lock (applySync) {
                if (stopping || !BiosOk) return;
                followed = FollowBacklightKey(false);
            }
            if (followed) Changed();
        }

        // ---------- thermal guard ----------
        // Independent of everything above: every 10 s read the fans and the chassis sensor; with the CPU temperature the UI
        // feeds in, force max fan when the CPU is >= 90 C, the chassis sensor >= 56 C, or the fans read stalled while warm.
        // Release only after 60 s of cool readings. Would have caught the 2026-09-08 incident within a minute.
        /// <summary>A reading the firmware may refuse. Some boards never answer 0x2D (8787 rc 45, 8603 and 84DB rc 3), and asking
        /// cost them a firmware call and a log line every 2 to 10 s for the whole session (#190, #191, #207). Five refusals
        /// with not one answer is this firmware's word on it and the asking stops. Only its own no counts: a call that
        /// fails as a call may work later, and a reading that has ever answered is always asked again.</summary>
        sealed class Reading { public string What; public int Refusals; public bool Answered, GivenUp; }
        readonly Reading fanReading = new Reading { What = "Read fans" }, chassisReading = new Reading { What = "Read chassis sensor" };
        T Ask<T>(Reading r, Func<T> read, T unknown) {
            if (r.GivenUp) return unknown;
            try { T v = read(); r.Answered = true; r.Refusals = 0; Recovered(r.What); return v; }
            catch (Exception ex) {
                int n = Repeat(r.What, ex.Message);
                if (n == 1 || n % 100 == 0) Log.Write(r.What.ToLowerInvariant() + ": " + ex.Message + (n > 1 ? " (" + n + " times running)" : ""));
                if (!(ex is BiosException)) r.Refusals = 0;
                else if (!r.Answered && ++r.Refusals >= 5) { r.GivenUp = true; Log.Write(r.What.ToLowerInvariant() + ": this firmware does not report it; not asked again this session"); }
                return unknown;
            }
        }
        /// <summary>The fan levels the firmware reports, or null when it will not say. Never throws.</summary>
        public int[] ReadFans() { return Ask<int[]>(fanReading, Hw.GetFanLevels, null); }
        /// <summary>The 0x23 sensor, or -1 when the firmware will not say. Never throws.</summary>
        public int ReadChassis() { return Ask(chassisReading, Hw.GetTemperature, -1); }

        public volatile bool GuardActive;
        public double CpuTemp = double.NaN;               // set by the UI sensor loop; the median of three readings
        public double CpuTempNow = double.NaN;            // the single reading behind it, for the report when somebody says it jumps
        public int GuardChassis = -1;
        DateTime guardSafeSince = DateTime.MinValue;
        int guardCpuHotTicks;              // consecutive ten-second ticks with the CPU over its limit and the fans not near max
        int guardHotTicks;                 // consecutive ten-second ticks that have judged the machine hot
        int guardWarmTicks;
        int guardIgnoredTicks;             // and, once engaged, consecutive ticks where max fan plainly did not arrive                // and, once engaged, consecutive ticks that are not yet cool
        bool chassisScaleKnown;            // the 0x23 sensor has read below the release threshold at least once, so it is on the scale the profile assumes
        System.Threading.Timer guard;

        /// <summary>Turning the guard off releases it at once; turning it on lets the next tick judge the machine.</summary>
        // ---------- the guard's limits: the owner's where set, the profile's otherwise ----------
        public int GuardCpuHot { get { return S.GuardCpu > 0 ? S.GuardCpu : GuardCpuDefault; } }
        /// <summary>The profile's limit, or two under the CPU's own throttle point when the driver reports a lower
        /// one: a part that throttles at 95 never reaches 98, and the guard would never engage on it at all. Asked
        /// at most once a minute while unknown (AMD reports none, and the driver may not be there yet).</summary>
        public int GuardCpuDefault {
            get {
                if (tjMaxSeen == 0 && Cpu != null && (DateTime.UtcNow - tjMaxAsked).TotalSeconds >= 60) {
                    tjMaxAsked = DateTime.UtcNow;
                    try { int tj = Cpu.Poll(false).TjMax; if (tj > 0) tjMaxSeen = tj; } catch { }
                }
                return tjMaxSeen > 0 && tjMaxSeen - 2 < P.Guard.CpuHot ? Math.Max(P.Guard.CpuSafe + 5, tjMaxSeen - 2) : P.Guard.CpuHot;
            }
        }
        int tjMaxSeen;
        DateTime tjMaxAsked;
        public int GuardChassisHot { get { return S.GuardChassis > 0 ? S.GuardChassis : P.Guard.ChassisHot; } }
        // Release sits the same distance under the limit that the profile's does, so moving a limit moves both.
        public int GuardCpuSafe { get { return GuardCpuHot - (P.Guard.CpuHot - P.Guard.CpuSafe); } }
        public int GuardChassisSafe { get { return GuardChassisHot - (P.Guard.ChassisHot - P.Guard.ChassisSafe); } }
        public int GuardHoldSeconds { get { return S.GuardHold > 0 ? S.GuardHold : P.Guard.SafeSeconds; } }
        /// <summary>Whether the chassis limit counts yet. On a board nobody has verified, the sensor has to read cool once
        /// before its scale is trusted; until then the CPU and the stall test carry the guard alone.</summary>
        public bool GuardChassisArmed { get { return P.Verified || chassisScaleKnown; } }
        public int GuardLevel { get { return S.GuardLevel; } }
        /// <summary>chassis is accepted and ignored: the chassis sensor stopped being a trigger in 1.4.3.</summary>
        public void SetGuardLimits(int cpu, int chassis, int level, int hold) {
            S.GuardCpu = cpu == GuardCpuDefault ? 0 : cpu;
            S.GuardLevel = Math.Max(0, level);
            S.GuardHold = hold == P.Guard.SafeSeconds ? 0 : hold;
            S.Save();
            if (GuardActive) lock (applySync) GuardFans();
            Changed();
        }
        bool guardStalled;
        /// <summary>What the guard holds the fans at. A stalled fan gets max whatever the setting says: a level
        /// the fan is not taking is not a level, and max is the one command with its own path.</summary>
        void GuardFans() {
            // Max when: no level is set; the fans are not answering; this board cannot take a level at all
            // (turning max off and then failing to write one is less cooling than before the guard fired); or
            // the owner is already on Max, which the guard must never undercut.
            // FansByBios: on battery in Auto the firmware owns the levels and drops ours, so only max reaches the fans.
            if (GuardLevel <= 0 || guardStalled || !CanSetFanLevels || FansByBios || S.Fan == FanMode.Max) { MaxFan(true, "Guard max fan"); return; }
            // Never below what the owner's fan setting asks for right now. Not what was last written: the curve does not
            // tick while the guard holds, so that froze at the moment it engaged. Engaged from a curve near the top it
            // stayed near max whatever the guard level said (#102); engaged from a low curve it stayed low while the CPU
            // kept climbing, which is less air than no guard at all.
            int[] want = ModeWants();
            int level = Math.Max(GuardLevel, Math.Max(want[0], want[1]));
            MaxFan(false, "Guard level");
            WriteLevels(level, level, "Guard level");
        }
        /// <summary>The pair the current fan setting would write at today's temperatures, unstepped: Manual's levels or
        /// the curve's target (its fallback when no temperature is known). The caller holds applySync.</summary>
        int[] ModeWants() {
            if (S.Fan == FanMode.Manual) return new[] { S.Fan1, S.Fan2 };
            FanCurve curve = S.Fan == FanMode.Custom ? CustomCurve() : P.Curve;
            double ir = curve.UseChassis && GuardChassis >= 0 ? GuardChassis : double.NaN;
            return TargetFor(curve, CpuTemp, GpuTemp, ir);
        }
        public void SetGuard(bool on) {
            S.Guard = on;
            S.Save();
            if (!on && GuardActive) { GuardActive = false; guardSafeSince = DateTime.MinValue; guardStalled = false; guardIgnoredTicks = guardHotTicks = guardWarmTicks = guardCpuHotTicks = 0; curLevel1 = curLevel2 = -1; lock (applySync) { ApplyFanCore(); lastFanWrite = NowUtc; } Log.Write("thermal guard switched off while engaged; fans back to " + S.Fan); }
            Changed();
        }
        void GuardTick() {
            if (!BiosOk || Simulated || ReadOnly || stopping) return;      // read-only boards: nothing to force, the firmware's own limits apply
            if (!S.Guard) {
                if (GuardActive) { GuardActive = false; guardSafeSince = DateTime.MinValue; guardStalled = false; guardIgnoredTicks = guardHotTicks = guardWarmTicks = guardCpuHotTicks = 0; curLevel1 = curLevel2 = -1; lock (applySync) { if (!stopping) { ApplyFanCore(); lastFanWrite = NowUtc; } } Changed(); }
                // Still read the fans. This is the only tick that runs with the window closed, and somebody
                // running Ohman in the tray with the guard switched off has to be able to learn a ceiling too.
                try { int[] idle; lock (applySync) idle = ReadFans(); NoteFanLevels(idle); } catch { }
                return;
            }
            try {
                int[] f;
                int c;
                // Neither reading may end the tick. Both used to throw out of it, so on a board that refuses 0x2D (8787, 8603)
                // the CPU was never looked at and the guard said "on" while it could not engage. Unknown is -1 below: it
                // rules out the stall test, which needs a speed, and leaves the heat test standing.
                lock (applySync) { f = ReadFans(); c = ReadChassis(); }
                NoteFanLevels(f);
                if (f == null) f = new[] { -1, -1 };
                GuardChassis = c;
                double t = CpuTemp;
                bool cpuKnown = !double.IsNaN(t);
                // On a board nobody has verified, the chassis sensor may not mean what the profile's thresholds assume.
                // Wait until it has read cool once; until then the CPU and the stall test carry the guard on their own.
                if (c >= 0 && c < GuardChassisSafe) chassisScaleKnown = true;
                bool chassisUsable = GuardChassisArmed;
                // The CPU alone, and only when Ohman is the reason the fans are quiet: not while they are already at or
                // near the top (Max, or a curve or Manual level within ~600 rpm of the ceiling), and not while the
                // firmware drives them (FansByBios), whose own curve is what the laptop runs without Ohman at all.
                bool nearMax = S.Fan == FanMode.Max || Math.Max(curLevel1, curLevel2) >= P.Curve.Ceiling - 6;
                bool hot = cpuKnown && t >= GuardCpuHot && !nearMax && !FansByBios;
                // Stalled means fans that are ours to drive and are not turning. While the firmware has them (FansByBios:
                // the display is off, or Auto on battery) a zero is its own decision, the same one it makes with Ohman
                // closed, and several firmwares idle at 0 rpm well past StallCpu. Owner of an 8E41, display off, CPU at
                // 87 and 89 with the firmware still holding 0/0: the guard called it a stall and went to max fan, the
                // second time for two hours and fourteen minutes (#109). The CPU and chassis limits still stand there.
                bool stalled = !FansByBios && cpuKnown && t >= P.Guard.StallCpu && f[0] >= 0 && f[1] >= 0 && (f[0] + f[1]) < P.Guard.StallLevelSum;
                // Two ticks, not one: a single sample landing inside a spike used to force maximum fan on an idle
                // laptop, three times in one evening. Sensors hands over a median now, so this is the second
                // layer rather than the only one. Twenty seconds costs nothing, since the chips throttle
                // themselves long before they come to harm and the chassis this guards does not heat up in ten.
                // Stalled fans: two ticks, twenty seconds. Heat: held for CpuHotSeconds, since a CPU at its limit for a
                // few seconds is a CPU doing its job and the firmware throttles it long before it comes to harm.
                if (stalled) guardHotTicks++; else guardHotTicks = 0;
                if (hot) guardCpuHotTicks++; else guardCpuHotTicks = 0;
                bool engage = (stalled && guardHotTicks >= 2) || (hot && guardCpuHotTicks * 10 >= P.Guard.CpuHotSeconds);
                if (engage && !GuardActive) {
                    GuardActive = true;
                    guardStalled = stalled;
                    guardSafeSince = DateTime.MinValue;
                    Log.Write("THERMAL GUARD engaged: cpu=" + (cpuKnown ? t.ToString("0") : "?") + " ambient=" + c + " fans=" + f[0] + "/" + f[1] + (stalled ? " (stalled)" : ""));
                    // "ambient", matching the Home page. Same 0x23 index 1 either way; HP's own device library calls it
                    // Ambient and Ohman called it chassis for a year, so the two lines disagreed on screen.
                    Fire(Toast, stalled ? "Thermal guard: the fans are not turning, fans to max" : "Thermal guard: CPU at " + t.ToString("0") + "° for a minute, fans to max", true);
                    lock (applySync) { if (!stopping) GuardFans(); }
                    Changed();
                } else if (GuardActive) {
                    // Max fan has been commanded on every tick since this engaged, so the firmware's own level
                    // readback should be nowhere near zero. When it is, the command is not arriving, and a guard
                    // that keeps reporting "fans to max" while the machine sits at 98 C is worse than no guard.
                    // 1.1 did exactly that for minutes. It cannot fix this from here, but it must not be quiet.
                    if (f[0] >= 0 && f[1] >= 0 && (f[0] + f[1]) < P.Guard.StallLevelSum) guardIgnoredTicks++; else guardIgnoredTicks = 0;
                    if (guardIgnoredTicks == 3) {
                        Log.Write("THERMAL GUARD is being ignored: commanded every tick and the firmware still reports "
                            + f[0] + "/" + f[1] + ". Fan commands are not reaching the fans.");
                        Fire(Toast, "The fans are not answering the thermal guard. Save your work and restart the machine.", true);
                        // A level the fans are not taking is not a level. Max has its own command path; try it.
                        guardStalled = true;
                        lock (applySync) { if (!stopping) GuardFans(); }
                    }
                    bool safe = !cpuKnown || t < GuardCpuSafe;
                    // One warm sample no longer restarts the minute. A sensor sitting a degree under its own
                    // threshold crosses it now and then, and requiring sixty unbroken seconds meant the guard
                    // could hold maximum fan on a machine that had already cooled, indefinitely.
                    if (safe) guardWarmTicks = 0; else guardWarmTicks++;
                    if (guardWarmTicks >= 2) { guardSafeSince = DateTime.MinValue; lock (applySync) { if (!stopping) GuardFans(); } }
                    else if (!safe) { lock (applySync) { if (!stopping) GuardFans(); } }
                    else if (guardSafeSince == DateTime.MinValue) guardSafeSince = NowUtc;
                    else if ((NowUtc - guardSafeSince).TotalSeconds >= GuardHoldSeconds) {
                        GuardActive = false;
                        guardStalled = false;
                        guardIgnoredTicks = 0;
                        Log.Write("thermal guard released; fan mode back to " + S.Fan);
                        Fire(Toast, "Thermal guard released", false);
                        curLevel1 = curLevel2 = -1;         // unknown after max fan; the curve starts again from its floor
                        lock (applySync) { if (!stopping) { ApplyFanCore(); lastFanWrite = NowUtc; } }   // the current mode's own fan setting, nothing saved
                        Changed();
                    }
                }
            } catch (Exception ex) { Log.Write("guard: " + ex.Message); }
        }

        public void OnResume() {
            // firmware state is lost across sleep; re-apply after the WMI provider is back
            waking = true;
            new Thread(delegate() {
                Thread.Sleep(4000);
                lock (applySync) {
                    if (stopping) return;
                    FollowBacklightKey(true);           // before the re-apply, which would put an older state over the key
                    Log.Write("resume: re-applying");
                    try { ApplyAll(false); } finally { waking = false; }
                }
            }) { IsBackground = true }.Start();
        }

        /// <summary>The third byte of the mode command, "fan control by BIOS". OGH sends 1 on battery, and so did
        /// Ohman, copied from it. But OGH has no software curve to lose and Ohman does: with the byte set the
        /// firmware ignores every level written, and on a 2025 Transcend 14 its own curve keeps the fans off
        /// until 74 C, which one owner reported as "the fans only work plugged in". So the hand-off happens only
        /// in Auto, where the quiet firmware curve is a fair reading of what the owner asked for; Manual, Curve
        /// and Max are explicit choices and stay Ohman's on either power source.</summary>
        bool FansByBios { get { return P.FirmwareFansOnly || (OnBattery && S.Fan == FanMode.Auto) || (ScreenOff && (S.Fan == FanMode.Auto || S.Fan == FanMode.Custom)); } }

        /// <summary>The console display went off or came back (GUID_CONSOLE_DISPLAY_STATE, from the window).
        ///
        /// Closing the lid on a modern-standby laptop does not suspend this process. Auto and Curve are both
        /// Ohman's own software curve, not the firmware's, so with the screen off the curve went on chasing the
        /// CPU every 5 s: any background burst (maintenance, updates, indexing) stepped the fans up at once and
        /// let them down slowly, which is the "spins up and down while it is closed" report (#68), in Auto as
        /// much as in Curve. With the display off nobody is listening for the curve they chose, so the firmware
        /// gets the fans back through the same "fan control by BIOS" byte exit uses, and the heartbeat keeps
        /// sending that byte (FansByBios) until the display returns.
        ///
        /// Display, not lid: a lid shut on an external monitor keeps the console display on, and that is a
        /// machine running a game, which keeps its curve. Manual and Max are explicit and are left alone. The
        /// thermal guard is untouched: it still ticks, still sees the CPU, and still takes the fans when hot.</summary>
        public void OnDisplay(bool on) {
            if (ScreenOff == !on) return;
            ScreenOff = !on;
            // An effect is a firmware call or more every 120 ms. Nobody is watching the keyboard of a laptop whose display
            // is off, and on battery with the lid shut those calls keep the machine from idling; the last frame stays lit.
            lock (applySync) { if (fxOn && !stopping) { if (on) StartEffect(); else fx.Change(Timeout.Infinite, Timeout.Infinite); } }
            if (!BiosOk || Simulated || ReadOnly) return;
            if (S.Fan != FanMode.Auto && S.Fan != FanMode.Custom) { Log.Write("display " + (on ? "on" : "off") + ": fans stay on " + S.Fan); return; }
            lock (applySync) {
                if (stopping) return;          // a display event queued behind the exit hand-off must not take the fans back
                ClearMaxFirst();
                Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");
                if (GuardActive) GuardFans();
                else if (on) { curLevel1 = curLevel2 = -1; AutoTick(true); lastFanWrite = NowUtc; }   // -1: write even if the target matches the last pair
                else ScreenOffHandoff(false);  // the mode just went out; an EC-held pair still has to be let go
            }
            Log.Write(on ? "display on: " + S.Fan + " curve back in charge of the fans" : "display off: fans handed to the firmware's own curve until it is back");
            Changed();
        }
        public void OnPowerSource(bool onBattery) {
            if (stopping) return;
            bool changed = OnBattery != onBattery;
            OnBattery = onBattery;
            lock (applySync) ChargeTick();
            ApplyRefreshRate(onBattery);
            if (S.EcoOnBattery) {
                // forced Eco is temporary: the file keeps the user's own mode (SavedModeOverride) and it comes back when plugged in
                if (onBattery && !ecoForcedByBattery && ModeIndex != 0) { ecoForcedByBattery = true; modeBeforeBattery = ModeIndex; S.SavedModeOverride = modeBeforeBattery; Say("On battery → Eco"); SetModeCore(0, false); return; }
                if (!onBattery && ecoForcedByBattery) { ecoForcedByBattery = false; S.SavedModeOverride = -1; SetModeCore(modeBeforeBattery, false); Say("Plugged in → " + ModeName); return; }
            }
            if (changed) lock (applySync) {
                if (stopping) return;
                bool applied = Try(delegate { Hw.SetMode(ModeByte, FansByBios); }, "Set mode");   // re-send with the DC flag like OGH
                if (ModeIndex == Unleashed || P.LowModePl1 > 0) ApplyPowerCore(applied);                      // its budget goes with the charger
            }
        }

        // ---------- OGH suppression ----------
        // The vendor's app fights for the OMEN key and the fans where it exists. What stopping it takes is the
        // operating system's business: Host (src\win\Host.cs; on Linux there is no such app and these do nothing).
        public void KillOgh() { Host.StopVendorApp(); }

        public void SetOghTasks(bool disable) {
            if (Hw.IsDemo) return;
            Host.SetVendorTasks(disable);
        }

        public void SetOghSuppression(bool on) {
            S.SuppressOgh = on;
            S.Save();
            if (Hw.IsDemo) { Say("Simulated hardware: OMEN Gaming Hub is left alone"); Changed(); return; }
            if (ReadOnly) { Say("Unsupported board: OMEN Gaming Hub keeps the key"); Changed(); return; }
            if (on) { KillOgh(); SetOghTasks(true); Say("The OMEN key now belongs to " + Program.DisplayName); }
            else { SetOghTasks(false); Say("OMEN Gaming Hub's launcher restored at next logon"); }
        }

        // ---------- OMEN key ----------
        void StartKeyWatcher() {
            try {
                watcher = BiosEvents.Start(OnBiosEvent);
                Log.Write(BiosEvents.Name + " watcher started");
            } catch (Exception ex) { Log.Write(BiosEvents.Name + " watcher failed: " + ex.Message); }
        }

        void OnBiosEvent(uint id, uint data) {
            LastEventId = id;
            LastEventData = data;
            LastEventTime = Now;
            Log.Write("hpqBEvnt id=" + id + " data=" + data);
            var any = AnyKeyEvent; if (any != null) { try { any(id, data); } catch { } }
            if (Learning) {
                if (id == 131073) return;               // power/AC notification, not a key
                Learning = false;
                S.KeyId = id;
                S.KeyData = data;
                S.Save();
                Say("OMEN key bound to event " + id + "/" + data);
                Changed();
                return;
            }
            if (id == 13 && Light != null && S.Light != 2) {      // Fn backlight key: the firmware already toggled, mirror it (OGH: EventID 13)
                S.Light = data == 0 ? 0 : 1;
                S.Save();
                Changed();
                return;
            }
            if (id != KeyId || data != KeyData) return;
            if ((NowUtc - lastKey).TotalMilliseconds < 400) return;   // the key fires twice per press
            lastKey = NowUtc;
            if (S.SuppressOgh && !Hw.IsDemo && Supported) KillOgh();
            if (S.Key == KeyAction.Off) return;
            var h = KeyPressed; if (h != null) { try { h(S.Key); } catch { } }
        }

        // ---------- graphics mode ----------
        /// <summary>Writes the graphics mode the way OGH does on this generation; the firmware applies it at the next restart.</summary>
        public bool SetGpuMode(int mode) {
            if (mode < 0 || mode > 3 || !GpuModeOffered(mode)) return false;
            bool ok; lock (applySync) ok = Try(delegate { Hw.SetGpuMode(mode); }, "Graphics mode");
            if (ok) { GpuModePending = mode; Log.Write("graphics mode " + GpuModeNames[mode] + " written; live after a restart"); }
            Changed();
            return ok;
        }

        // ---------- display refresh rate ----------
        // A switch the display driver refuses at the moment of a power change (rc -5 on unplug, while the same call from
        // the button a minute later worked, #103) is asked again on the next few heartbeats instead of never.
        int refreshTriesLeft;
        void ApplyRefreshRate(bool onBattery, bool retry = false) {
            if (Scripted) return;                       // the display is the machine's, not the simulated laptop's
            try {
                int[] rates = Display.Rates();
                if (rates.Length < 2) { refreshTriesLeft = 0; return; }
                // 1.3.1 offered 48 Hz next to 60, and on 8D2F (#81) that mode reads 48 while the panel stays at 144.
                // The button is gone; a rate saved from it moves to 60 once, rather than being reapplied unseen.
                if (S.RefreshHz > 0 && S.RefreshHz < 60 && Array.IndexOf(rates, 60) >= 0) {
                    Log.Write("refresh rate: saved " + S.RefreshHz + " Hz is below 60 on a panel that has 60; now 60");
                    S.RefreshHz = 60;
                    S.Save();
                }
                int want = S.LowHzOnBattery && onBattery ? Display.BatteryHz()
                         : S.RefreshHz > 0 ? S.RefreshHz
                         : S.LowHzOnBattery ? Display.HighestHz()   // we lowered it, so we put it back
                         : 0;
                if (want <= 0 || Display.CurrentHz() == want) { refreshTriesLeft = 0; return; }
                if (Display.SetHz(want)) refreshTriesLeft = 0;
                else refreshTriesLeft = retry ? refreshTriesLeft - 1 : 4;   // four more goes, one a heartbeat (about three minutes)
            } catch (Exception ex) { Log.Write("refresh rate: " + ex.Message); }
        }
        /// <summary>A rate the owner picked outside Ohman (Windows Settings, the GPU's panel) becomes the one Ohman
        /// keeps. The buttons offer only 60 and the panel's top rate, so an owner who wanted 120 on a 144 Hz panel set
        /// it in Windows, and every start put Ohman's saved 144 back over it (#192). Only while Ohman has a rate of
        /// its own to keep and is not holding the battery rate, and only once the same rate reads two heartbeats in
        /// a row, so a mode change half-way through is not taken for a choice.</summary>
        void FollowOutsideRefresh() {
            if (Scripted || S.RefreshHz <= 0 || (S.LowHzOnBattery && OnBattery)) { outsideHz = 0; return; }
            try {
                int now = Display.CurrentHz();
                if (now <= 0 || now == S.RefreshHz) { outsideHz = 0; return; }
                if (now != outsideHz) { outsideHz = now; return; }
                if (Array.IndexOf(Display.Rates(), now) < 0) return;
                Log.Write("refresh rate: set to " + now + " Hz outside " + Program.AppName + " (it kept " + S.RefreshHz + "); keeping " + now + " from now on");
                S.RefreshHz = now;
                S.Save();
                outsideHz = 0;
                Changed();
            } catch (Exception ex) { Log.Write("refresh rate: " + ex.Message); }
        }
        int outsideHz;
        public void SetRefreshRate(int hz) {
            refreshTriesLeft = 0;                       // the owner's own pick wins over a pending retry
            S.RefreshHz = hz;
            S.Save();
            if (Display.SetHz(hz)) Say(hz + " Hz");
            else Fire(Toast, "Could not switch to " + hz + " Hz", true);
            Changed();
        }

        // ---------- keyboard lighting ----------
        /// <summary>What was detected when the owner had hidden the keyboard page, else null: a hidden keyboard and no keyboard
        /// read the same from Light alone.</summary>
        public string LightHidden;
        void InitLight(bool apply = true) {
            try {
                // Not !ReadOnly (see TryLight), but not a desktop either: there is no built-in keyboard for 0x20009 to light,
                // and on 89B5 (#83) 1.3.0 rewrote its backlight byte at start on a machine it showed as read-only.
                Light = Hw.IsDemo ? (ILighting)new DemoLighting() : (BiosOk && !Desktop ? BiosLighting.Detect() : null);
                { var bios = Light as BiosLighting; if (bios != null) { bios.Stored = Platforms.StoresColours(Board); bios.Slots = Platforms.ZoneSlots(Board); if (bios.Slots != null) Log.Write("keyboard lighting: this board's colour table lists the zones in its own order (zones 0-3 are slots " + string.Join(",", Array.ConvertAll(bios.Slots, x => x.ToString())) + "); the colours above are in table order"); } }
                // A keyboard the firmware describes as white-only (BiosLighting.WhiteOnly) starts hidden, once. It
                // goes through the owner's own switch rather than around it, so Settings > Keyboard lighting
                // controls still brings the page back and that choice then stands.
                var bl = Light as BiosLighting;
                if (apply && bl != null && bl.WhiteOnly && !S.WhiteLightSeen) {
                    S.WhiteLightSeen = true;
                    S.HideLight = true;
                    S.Save();
                    Log.Write("keyboard lighting: the firmware describes a white-only backlight; keyboard page hidden (Settings brings it back)");
                }
                // The owner said there is nothing here worth a page. The two white-only shapes above are caught for
                // them; any other white keyboard still looks like a four-zone one from here, so this is their call.
                // Detect has only read; from here on nothing is written, and
                // the Fn key keeps working because the firmware handles it without us. Not on the probe-only path:
                // the support report should still say what keyboard this is.
                if (apply && Light != null && S.HideLight) { Log.Write("keyboard lighting: hidden in Settings (" + Light.Describe + " detected); the keyboard is left alone"); LightHidden = Light.Describe; Light = null; return; }
                // A per-key board answers the firmware calls and lights nothing by them. Its colours live on the
                // keyboard's own HID lighting interface, so look for that before giving up on it.
                // The Primax keyboards of the 2021-2024 OMEN 16/17 (0461:4E9A / 4E9B) come first: they have no
                // LampArray at all, and on the machine that proved it the only LampArray present was a Logitech
                // driver's. HP's own MCU protocol on their mi_02 interface is what OGH uses (McuKeyboard.cs).
                // Detecting it only asks (two GETs), so it is safe on a probe-only start too.
                if (!Hw.IsDemo && Light != null && Light.Inert) {
                    var mcu = McuKeyboardLighting.Detect();
                    // An untested Primax table gives way to a keyboard LampArray that is actually there: a board that
                    // lit through Windows' per-key interface before keeps that (8C76 is verified and its keyboard may
                    // be on one of the PIDs that share Ralph's map). The tested Cybug path is unchanged.
                    LampArray la = mcu == null || !mcu.Tested ? LampArray.FindKeyboard() : null;
                    if (la != null) {
                        if (mcu != null) { Log.Write("mcu keyboard: untested table, a keyboard LampArray is present and drives it instead"); mcu.Dispose(); }
                        Light = new PerKeyLighting(la);
                    }
                    else if (mcu != null) Light = mcu;
                    else Log.Write("per-key board with no HID lighting interface we can drive; colours left to Windows");
                    if (apply) WinLighting.Warm();
                }
                if (Light == null) return;
                if ((WhiteBacklight || StillOnly) && apply) S.LightEffect = 0;
                // Until its owner picks a mode, a Primax keyboard keeps showing whatever its own firmware shows: we
                // cannot read its map back, and a saved mode from the years it was inert ("off", mostly) would
                // otherwise blank it the first time this build starts. The colours start black, not invented.
                if (apply && Light is McuKeyboardLighting && !S.McuLightChosen) S.LightColors = "";
                // One-time repair. Before this build a per-key keyboard was initialised to white for every lamp,
                // and InitLight then saved that array as the owner's own colours. It is the right length, so it
                // parses cleanly and would be painted straight back. Drop it once and let the new default stand.
                if (apply && Light is PerKeyLighting && !S.PerKeyReset) {
                    S.LightColors = "";
                    S.PerKeyReset = true;
                    S.Save();
                    Log.Write("cleared the saved per-key colours once; they were the old all-white default");
                }
                var fw = Light.GetColors();
                LightColors = ParseColors(S.LightColors, Light.Zones);
                // 1.2.2 drew a Primax keyboard without P1-P6, Menu, the Ins..PgDn block and a few more; those keys
                // copied a drawn neighbour and their own stored colour was never set. Now that each is drawn and lit
                // by itself, give each the colour it was showing, once, so an owner's keyboard looks the same after
                // the update instead of those keys turning white.
                var mk = Light as McuKeyboardLighting;
                if (apply && mk != null && S.McuLightChosen && !S.McuLayoutMigrated && LightColors != null) {
                    int[] from = mk.OldLeaders();
                    for (int i = 0; i < from.Length && i < LightColors.Length; i++) if (from[i] >= 0 && from[i] < LightColors.Length) LightColors[i] = LightColors[from[i]];
                    S.LightColors = JoinColors(LightColors);
                    S.McuLayoutMigrated = true;
                    S.Save();
                    Log.Write("mcu keyboard: keys drawn for the first time take the colour they showed before");
                }
                if (LightColors == null) {
                    LightColors = fw;
                    // Nothing is written until the owner picks a mode, and the map cannot be read back, so a white
                    // start is only what the first pick of Static shows, instead of blanking the keyboard.
                    if (Light is McuKeyboardLighting) for (int i = 0; i < LightColors.Length; i++) LightColors[i] = new Rgb(255, 255, 255);
                    if (apply) S.LightColors = JoinColors(LightColors);    // first run: keep what the keyboard shows now
                }
                // A white keyboard has no RGB state. Show a lit keycap without saving invented colours.
                if (WhiteBacklight) for (int i = 0; i < LightColors.Length; i++) LightColors[i] = new Rgb(255, 255, 255);
                int lightMode = S.Light;
                if (lightMode < 0) {
                    // A Primax keyboard has no Dynamic Lighting entry of its own; HasControl would report whatever
                    // other device is listed (a Logitech driver on 8BAD), so it starts as "ours, lit".
                    lightMode = Light is McuKeyboardLighting ? 1 : !WhiteBacklight && WinLighting.HasControl ? 2 : ((Light.GetBacklight() & BiosLighting.ON_FLAG) != 0 ? 1 : 0);
                    if (apply) S.Light = lightMode;
                }
                Log.Write("lighting: " + Light.Describe + ", mode " + (apply ? S.Light : lightMode) + ", effect " + S.LightEffect + ", level " + S.LightLevel + (WinLighting.Present ? ", Windows Dynamic Lighting present" + (WinLighting.HasControl ? " (in control)" : "") : ""));
            } catch (Exception ex) { Log.Write("lighting init: " + ex.Message); Light = null; }
        }
        static Rgb[] ParseColors(string s, int n) {
            if (string.IsNullOrEmpty(s)) return null;
            var parts = s.Split(',');
            var r = new Rgb[n];
            for (int i = 0; i < n; i++) { Rgb c; if (i < parts.Length && Rgb.TryParse(parts[i].Trim(), out c)) r[i] = c; else return null; }
            return r;
        }
        static string JoinColors(Rgb[] c) { var s = new List<string>(); foreach (var x in c) s.Add(x.Hex); return string.Join(",", s.ToArray()); }
        Rgb[] Scaled(Rgb[] c) { var r = new Rgb[c.Length]; double f = Math.Max(0.05, S.LightLevel / 100.0); for (int i = 0; i < c.Length; i++) r[i] = c[i].Scale(f); return r; }

        /// <summary>Push the chosen lighting state to the keyboard. Caller holds applySync.</summary>
        void ReleasePerKey() {
            try { var pk = Light as PerKeyLighting; if (pk != null) pk.Release(); } catch (Exception ex) { Log.Write("release per-key: " + ex.Message); }
            try { var mk = Light as McuKeyboardLighting; if (mk != null) mk.Release(); } catch (Exception ex) { Log.Write("release mcu keyboard: " + ex.Message); }
        }
        public bool WhiteBacklight { get { var b = Light as BiosLighting; return b != null && b.WhiteOnly; } }
        /// <summary>The keyboard shows only colours written to its memory, so nothing on it moves (BiosLighting.Store).</summary>
        public bool StillOnly { get { return Light != null && Light.Kind == LightKind.Zones && Platforms.StoresColours(Board); } }
        /// <summary>What such a keyboard shows cannot be read: after a restart its table holds HP's defaults while the keys
        /// show what is stored (#176). So nothing goes to its memory until the owner has picked a colour here, or the first
        /// start would replace theirs with those defaults, in Hub and on the other system too.</summary>
        bool ColoursTheirs { get { return StillOnly && !S.StoredChosen; } }
        public bool BlackZones {
            get {
                if (S.Light != 1 || S.LightEffect > 1 || WhiteBacklight || Light == null || Light.Inert || Light.Zones != 4 || LightColors.Length != 4) return false;
                foreach (var c in LightColors) if (c.R != 0 || c.G != 0 || c.B != 0) return false;
                return true;
            }
        }
        /// <summary>A Primax keyboard its owner has not asked us to light yet: nothing is written to it.</summary>
        public bool LightUntouched { get { return Light is McuKeyboardLighting && !S.McuLightChosen; } }
        void ApplyLightCore() {
            if (Light == null) return;
            StopEffect();
            // A keyboard nothing here can light is left entirely alone, Windows' switch included: taking Dynamic
            // Lighting "for" it took whatever else was listed, a Logitech driver on one OMEN 17.
            if (Light.Inert) return;
            // White-only firmware (#198) can reject the RGB table. Keep the switch independent
            // of colour writes, effect timers and unrelated Windows lighting devices.
            if (WhiteBacklight) {
                if (S.Light != 2) TryLight(delegate { Light.SetBacklight(S.Light == 1, FirmwareLevel()); }, "Keyboard backlight");
                return;
            }
            bool mcu = Light is McuKeyboardLighting;
            // Windows cannot drive a Primax keyboard (it has no LampArray), so "Windows" there means hands off, and
            // Dynamic Lighting is never switched either way on its behalf.
            if (mcu && (LightUntouched || S.Light == 2)) return;
            { var b = Light as BiosLighting; if (b != null && S.Light != 1) b.ForgetStored(); }
            if (S.Light == 2) { ReleasePerKey(); WinLighting.SetControl(true); return; }      // Windows paints; we stay out of it
            // Record that we took it. Plenty of people switch Dynamic Lighting off themselves because it fights
            // vendor software, and handing it back on exit to someone who never had it on would be us turning a
            // Windows feature on behind their back.
            // HasControl, not Present: Present only counts HP's virtual device, and a Darfon per-key keyboard can be
            // listed with no virtual device beside it, which left Windows repainting over us.
            if (!mcu && !Scripted && WinLighting.HasControl) { S.TookWinLighting = true; S.Save(); WinLighting.SetControl(false); }   // take the keyboard first or Windows overwrites us
            { var pk = Light as PerKeyLighting; if (pk != null) pk.Retake(); }                                 // the keyboard may have gone back to its own lighting since (#109)
            TryLight(delegate {
                if (S.Light == 1 && !ColoursTheirs) Light.SetColors(Scaled(LightColors));
                Light.SetBacklight(S.Light == 1, FirmwareLevel());                                  // brightness is in the colours; the level byte is the Fn key's
            }, "Keyboard lighting");
            NoteBacklightEcho();
            if (S.Light == 1 && S.LightEffect != 0) StartEffect();
        }
        /// <summary>The level bits of the backlight byte as the firmware holds them now, so a mode change or a
        /// re-apply does not undo the Fn backlight key. OGH only ever writes 100 (0xE4 / 0x64), but board 8EDE's Fn
        /// key moves the byte from 0xE4 to 0xB2 (on, level 50), and writing 100 back on every ApplyAll put the
        /// keyboard back to full whatever the owner had picked. Anything outside 1..100 (0x00 while Windows drives
        /// the Transcend 14, an unreadable byte) is 100, which is what was written before.</summary>
        int FirmwareLevel() {
            if (!(Light is BiosLighting)) return 100;
            try { int lv = Light.GetBacklight() & 0x7F; return lv >= 1 && lv <= 100 ? lv : 100; }
            catch { return 100; }
        }
        public void SetLight(int mode, int effect, bool announce) {
            S.Light = Math.Max(0, Math.Min(2, mode));
            S.LightEffect = WhiteBacklight || StillOnly ? 0 : Math.Max(0, Math.Min(3, effect));
            if (Light is McuKeyboardLighting) S.McuLightChosen = true;
            S.Save();
            lock (applySync) ApplyLightCore();
            if (announce) Say(S.Light == 2 ? "Keyboard: Windows Dynamic Lighting" : S.Light == 0 ? "Keyboard off" : new[] { "Keyboard static", "Keyboard breathe", "Keyboard cycle", "Keyboard wave" }[S.LightEffect]);
            Changed();
        }
        /// <summary>zones = null: every zone.</summary>
        public void SetLightColor(int[] zones, Rgb c) {
            if (Light == null || WhiteBacklight) return;
            for (int i = 0; i < LightColors.Length; i++) if (zones == null || Array.IndexOf(zones, i) >= 0) LightColors[i] = c;
            S.LightColors = JoinColors(LightColors);
            if (S.Light != 1) S.Light = 1;
            if (Light is McuKeyboardLighting) S.McuLightChosen = true;
            if (StillOnly) S.StoredChosen = true;
            S.Save();
            lock (applySync) ApplyLightCore();
            Changed();
        }
        public static double SpeedFactor(int speed) { return new[] { 0.35, 0.6, 1.0, 1.6, 2.4 }[Math.Max(0, Math.Min(4, speed - 1))]; }
        public void SetLightSpeed(int speed) { S.LightSpeed = Math.Max(1, Math.Min(5, speed)); S.Save(); Changed(); }
        public void SetLightLevel(int level) {
            S.LightLevel = Math.Max(0, Math.Min(100, level));
            S.Save();
            lock (applySync) {
                if (S.Light == 1 && Light != null && S.LightEffect == 0 && !LightUntouched && !WhiteBacklight && !ColoursTheirs) {
                    { var pk = Light as PerKeyLighting; if (pk != null) pk.Retake(); }   // as in ApplyLightCore (#109)
                    TryLight(delegate { Light.SetColors(Scaled(LightColors)); }, "Keyboard brightness");
                }
            }
            Changed();
        }

        /// <summary>Where a zone sits in the wave. The wave used to step through the colour-table numbering, which says
        /// nothing about where a zone is, so on a four-zone board the colour jumped instead of flowing across (#87).
        /// It goes by position now: left, middle, right, and WASD with the left block it sits in. A step of its own
        /// made WASD a different colour from the keys around it on the keyboard (#87).</summary>
        static double WaveOffset(int zones, int i) {
            if (zones == 4) {
                double pos = i == KeyboardLayouts.ZoneLeft || i == KeyboardLayouts.ZoneWasd ? 0 : i == KeyboardLayouts.ZoneMiddle ? 1 : 2;
                return -pos * 70;                   // about 70 degrees of hue per zone, travelling left to right
            }
            return i * (360.0 / Math.Max(1, zones));
        }
        /// <summary>Colour of zone i at a given phase for an effect. Shared with the editor's preview.</summary>
        public static Rgb EffectFrame(int effect, double phase, Rgb[] baseColors, int i) {
            switch (effect) {
                case 1: return baseColors[i].Scale(0.15 + 0.85 * (0.5 + 0.5 * Math.Sin(phase * 1.6)));                 // breathe
                case 2: return Rgb.FromHue(phase * 25);                                                                  // cycle: every zone through the spectrum
                case 3: return Rgb.FromHue(phase * 25 + WaveOffset(baseColors.Length, i));                               // wave: zones offset
                default: return baseColors[i];
            }
        }
        // software effects: a frame every 120 ms through the same colour-table write (OGH animates the same way, ~15 fps)
        System.Threading.Timer fx;
        double fxPhase;
        int fxFailures;
        // The effect moves by the time that has really passed, not by one fixed step a frame. A frame is two
        // firmware calls, and on a busy or throttling machine they take longer than the 120 ms between frames, so
        // frames are dropped; with a fixed step each dropped frame slowed the effect down and the colours moved in
        // fits and starts. Now a late frame lands where the effect has got to. A gap longer than half a second
        // (sleep, a stalled firmware) is not caught up in one jump.
        readonly System.Diagnostics.Stopwatch fxClock = new System.Diagnostics.Stopwatch();
        volatile bool fxOn;                                  // an effect is wanted, whether or not its timer runs (the display may be off)
        void StartEffect() { fxFailures = 0; fxOn = true; fxClock.Restart(); if (fx == null) fx = new System.Threading.Timer(delegate { EffectTick(); }, null, 120, 120); else fx.Change(120, 120); if (ScreenOff) fx.Change(Timeout.Infinite, Timeout.Infinite); }
        /// <summary>A keyboard effect is on: frames keep coming, so one that nobody is looking at can be dropped.</summary>
        public bool EffectOn { get { return fxOn; } }
        void StopEffect() { fxOn = false; if (fx != null) fx.Change(Timeout.Infinite, Timeout.Infinite); }
        void EffectTick() {
            if (Light == null || S.Light != 1 || S.LightEffect == 0) return;
            if (!Monitor.TryEnter(applySync, 50)) return;
            try {
                // Asked again now that the lock is held: a frame that was waiting here while Static or Off was being
                // applied used to go out after it, and left the keyboard on a frame of the effect just switched off.
                if (Light == null || S.Light != 1 || S.LightEffect == 0) return;
                double dt = Scripted ? 0.12 : Math.Min(0.5, fxClock.Elapsed.TotalSeconds);
                fxClock.Restart();
                fxPhase += dt * SpeedFactor(S.LightSpeed);
                var frame = new Rgb[LightColors.Length];
                for (int i = 0; i < frame.Length; i++) frame[i] = EffectFrame(S.LightEffect, fxPhase, LightColors, i);
                try { var scaled = Scaled(frame); Light.SetColors(scaled); fxFailures = 0; var fh = FrameChanged; if (fh != null) fh(scaled); }
                catch (Exception ex) { if (++fxFailures >= 5) { Log.Write("effect stopped: " + ex.Message); StopEffect(); } }
            } finally { Monitor.Exit(applySync); }
        }

                // ---------- Windows power-mode overlay ----------
        /// <summary>The operating system's own power mode, made to follow ours: the Windows power-mode overlay,
        /// or power-profiles-daemon on Linux.</summary>
        public void SetWinPowerOverlay(int modeIndex) { if (!Scripted && !Hw.IsDemo) Host.SetPowerMode(modeIndex); }

        // ---------- diagnostics ----------
        public string Diagnostics() {
            var sb = new StringBuilder();
            sb.AppendLine(Program.AppName + " diagnostics " + Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("hardware: " + (Hw.IsDemo ? "DEMO (simulated)" : "BIOS via " + Mailbox.Describe));
            sb.AppendLine("platform: " + Model + " board " + Board + " -> " + (Supported ? P.Name + (Generic ? (Platforms.Reported(Board) ? " [generic, verified by its owner]" : " [generic, unverified]") : "") : "UNSUPPORTED (read-only)"));
            sb.AppendLine("bios ok: " + BiosOk + (LastError.Length > 0 ? "  last error: " + LastError : ""));
            sb.AppendLine("fans: " + FanCount + "   system data: " + Info.Hex + "   policy v" + Info.ThermalPolicy + "  swFan=" + Info.SwFanControl + "  PL4=" + Info.DefaultPl4 + "W  baseTdp=" + Info.DefaultConcurrentTdp + "W");
            try { var f = Hw.GetFanLevels(); sb.AppendLine("fan levels: " + f[0] + " / " + f[1] + "  (x100 RPM)"); } catch (Exception ex) { sb.AppendLine("fan levels: " + ex.Message); }
            try { sb.AppendLine("bios temp sensor: " + Hw.GetTemperature() + " C"); } catch (Exception ex) { sb.AppendLine("temp: " + ex.Message); }
            try { sb.AppendLine("max fan: " + Hw.GetMaxFan()); } catch (Exception ex) { sb.AppendLine("max fan: " + ex.Message); }
            try { sb.AppendLine("gpu power: " + Hw.GetGpuPower()); } catch (Exception ex) { sb.AppendLine("gpu power: " + ex.Message); }
            sb.AppendLine("settings: mode=" + ModeName + " (BIOS 0x" + ModeByte.ToString("X2") + (OnBattery ? ", DC" : ", AC") + ") fan=" + S.Fan + " " + S.Fan1 + "/" + S.Fan2 + " tdp=" + CurrentTdp + "W gpu=" + EffectiveGpu + (S.GpuAuto ? "(auto)" : "") + " key=" + KeyId + "/" + KeyData + "→" + S.Key + " ecoCool=" + S.EcoCool);
            // Fans remembered per mode: a Max picked once in Performance comes back with Performance (#98).
            sb.AppendLine("per mode: eco " + S.Modes[0].Fan + " · balanced " + S.Modes[1].Fan + " · performance " + S.Modes[2].Fan + (HasUnleashed ? " · unleashed " + S.Modes[Unleashed].Fan : ""));
            // The limits the owner set, not only the profile's: three reports of the guard holding long after a game
            // (#101, #115, #127) could not say whether a lowered limit was the reason.
            // "chassis" as the Settings panel says it; the same 0x23 reading the Home page and the engage line call ambient.
            sb.AppendLine("guard: " + (S.Guard ? "on" : "off") + "  engages at cpu " + GuardCpuHot + " held " + P.Guard.CpuHotSeconds + " s with the fans below near-max, or stalled fans"
                + (S.GuardCpu > 0 ? " (cpu limit set by the owner)" : "") + ", lets go under cpu " + GuardCpuSafe
                + " for " + GuardHoldSeconds + " s, holds " + (GuardLevel > 0 ? "level " + GuardLevel : "max") + (GuardActive ? "  ENGAGED" : ""));
            sb.AppendLine("graphics: " + (GpuMode >= 0 && GpuMode < 4 ? GpuModeNames[GpuMode] : "unknown") + " (offered mask 0x" + Info.GpuModes.ToString("X2") + ")" + (GpuModePending >= 0 ? " -> " + GpuModeNames[GpuModePending] + " after restart" : ""));
            sb.AppendLine("lighting: " + (Light == null ? (LightHidden != null ? "hidden in Settings (" + LightHidden + ")" : "none") : Light.Describe + " mode=" + S.Light + " level=" + S.LightLevel + " colours=" + S.LightColors + " windowsControl=" + WinLighting.HasControl));
            // Which top the fan page divides by and where it came from. Two identical boards showing different
            // ceilings cannot be told apart without this: the profile/table value, then what was measured here.
            sb.AppendLine("fan ceiling: " + (P.Curve != null ? P.Curve.Ceiling : -1) + "  (profile/table " + pristineCeiling + ", learned " + (S.FanCeilingSeen > 0 ? "" + S.FanCeilingSeen : "none")
                + ", max flag " + (S.MaxIgnored ? "ignored" : maxProven ? "proven" : "not tested this run") + ", fastest seen " + ceilingHighWater + ")");
            sb.AppendLine("fan drive: written " + curLevel1 + "/" + curLevel2 + "  cpu " + Fmt(CpuTemp) + " (last single reading " + Fmt(CpuTempNow) + ")  gpu " + Fmt(GpuTemp) + "  ir " + Fmt(IrTemp) + "  guard=" + GuardActive + "  writeFailures=" + fanWriteFailures + " refusals=" + fanRefusals + (refusedBefore ? " (refused in an earlier session)" : "") + "  route=" + Route + (ScreenOff ? "  screen off: firmware curve" : "") + (FirmwareHolding ? "  HELD BY FIRMWARE" : ""));
            sb.AppendLine("driver: " + (DriverReady ? Driver.Name + " " + (Hw.IsDemo ? "simulated" : "" + DriverVersion) + " · cpu " + (Cpu != null ? Cpu.Describe : "none")
                + " · ec " + (Ec == null ? "none" : (ecVerified ? Ec.Map.Name : "map rejected") + (Ec.Resting ? " (resting)" : "") + " · " + EcProof) : "none (" + DriverWhy + ")"));
            sb.AppendLine("last heartbeat: " + (LastHeartbeat == DateTime.MinValue ? "never" : LastHeartbeat.ToString("HH:mm:ss")) + "   last key event: " + (LastEventTime == DateTime.MinValue ? "none" : LastEventId + "/" + LastEventData + " at " + LastEventTime.ToString("HH:mm:ss")));
            return sb.ToString();
        }
    }
}
