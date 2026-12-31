// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: platform profiles. Everything model-specific lives here so that adding a laptop means adding a profile,
// not touching the engine or the UI. A board that is not listed still runs: Platforms.Generic builds a profile
// from what the firmware reports about itself.
using System;
using System.Collections.Generic;

namespace Ohman {

    /// <summary>What the app knows about one laptop model. Values come from the vendor app's own behaviour and logs.</summary>
    public sealed class PlatformProfile {
        public string Name;                 // human name
        public string[] Boards;             // DMI baseboard product ids this profile applies to (Win32_BaseBoard.Product)
        public int ThermalPolicy = 1;       // expected byte 3 of system-design data (1 = modes 0x30/0x31/0x50)
        public byte ModeEco = 0x30, ModeBalanced = 0x30, ModePerformance = 0x31, ModeCool = 0x50;
        /// <summary>HP's fourth mode (Unleashed, L8 in OGH's log), or 0 on a board without one. The firmware does not
        /// say whether it has it: OGH reads that from its own per-platform file. So a board gets the mode only from a
        /// log of OGH switching to it there (Platforms.Unleashed).</summary>
        public byte ModeUnleashed;
        public int UnleashedPackageWatts; // fixed package limit instead of a concurrent gain in this mode
        public int LowModePl1, HighModePl1; // correction only when PL2 already matches the higher limit
        /// <summary>The power gain is Unleashed's alone: in the other modes OGH sends this board its plain budget.</summary>
        public bool GainOnlyUnleashed;
        public int TdpBase = 30, TdpGainMax = 15;   // concurrent CPU+GPU budget: base and the "Smart Performance Gain" range
        public byte[] GpuBase = { 0, 0, 1, 75 }, GpuBoost = { 0, 1, 1, 87 }, GpuMax = { 1, 1, 1, 87 };
        public uint KeyEventId = 29, KeyEventData = 8613;   // hpqBEvnt of the OMEN key
        // Features that not every OMEN has. A model without one keeps the row hidden and never sends the command.
        public bool HasPowerGain = true;    // 0x29 concurrent CPU+GPU budget ("Smart Performance Gain")
        public bool HasGpuPower = true;     // 0x22 cTGP / PPAB (discrete NVIDIA GPU with Dynamic Boost)
        /// <summary>The CPU package limit OGH's AdaptivePowerControl sets on entering each mode (Eco, Balanced,
        /// Performance), in watts, read from OGH's own log on that board ("SetPL1DefaultValue"). Null = Ohman
        /// never writes one. Only the default is copied, not OGH's adaptive walk below it.</summary>
        public int[] CpuPl1;
        public int CpuPl2;                  // 0 = the same as PL1, which is what OGH's 0x29 payload carries on AMD
        public CpuLimitRoute CpuLimitVia = CpuLimitRoute.None;
        public FanCurve Curve = FanCurve.Transcend14();
        public int RpmPerLevel = 100;       // what one fan level is worth on screen; 0 = the levels are already a percentage
        public GuardLimits Guard = new GuardLimits();
        public bool Verified = true;        // false = built at run time from the firmware's answers (generic mode)
        /// <summary>What the mailbox cannot do on this board and the driver can. This is the reason the Home
        /// page asks the owner to install it; nothing here changes what the mailbox is asked for.</summary>
        public DriverFor DriverFor = DriverFor.None;
        /// <summary>This generation's EC layout, or null: no map, no EC access, ever (see Ec.cs for why).</summary>
        public EcMap Ec;
        public bool FirmwareFansOnly; // no direct fan levels, Auto belongs to the BIOS
        public string Notes;
    }

    /// <summary>How OGH itself sets the CPU package limit on a board: 0x29 {PL1, PL2, FF, FF} through the mailbox
    /// (AMD boards, e.g. 8BCD), or MSR_PKG_POWER_LIMIT through its driver ("Algorithm goes with MSR for Intel
    /// platform", 8E41). Ohman's MSR route needs PawnIO; without it nothing is written.</summary>
    public enum CpuLimitRoute { None, Mailbox, Msr }

    /// <summary>The controls a board's firmware refuses through the mailbox. Set from evidence, one board at a time.</summary>
    [Flags]
    public enum DriverFor { None = 0, FanLevels = 1, MaxFan = 2 }

    /// <summary>
    /// The software fan curve the vendor app runs on this model (OGH stores it in profiles.json). Fan level = RPM/100.
    /// Auto mode drives the fans with this because the firmware's own fallback is not reliable after software control:
    /// measured 2026-09-08, after max fan expired the firmware first reapplied the last written level (0) for minutes.
    /// </summary>
    /// <summary>When to stop trusting the curve and force the fans, and when it is safe to stop forcing them. The
    /// chassis numbers belong to this board's 0x23 sensor, so they are model data like the curve itself.</summary>
    public sealed class GuardLimits {
        // Raised from 90/56 engage and 78/48 release after owners reported it firing on machines that were
        // merely working. These are a backstop for a fan that has stopped or a chassis with nowhere to put its
        // heat, not a second opinion on the firmware's own curve, which already holds the silicon well below
        // anything dangerous.
        // Raised again from 95, and held for a minute, with the chassis sensor no longer a trigger at all (1.4.3).
        // HX parts run at 95 to 100 C under a game by design and throttle themselves there, so a guard at 95 put the
        // fans to max on machines doing exactly what they were built to; and the 0x23 "ambient" reading means a
        // different thing on different boards, which owners reported as the fans ramping for no reason. What is
        // left is what Ohman itself can cause: a quiet curve under real heat, and fans that are not turning. On a
        // part whose TjMax is under 100, the limit drops to two under it (Engine.GuardCpuDefault).
        public int CpuHot = 98, ChassisHot = 62;        // engage: the CPU at or above CpuHot for CpuHotSeconds (ChassisHot: display only)
        public int CpuHotSeconds = 60;
        public int CpuSafe = 85, ChassisSafe = 54;      // release after SafeSeconds with the CPU below CpuSafe (ChassisSafe: display only)
        public int SafeSeconds = 60;
        public int StallCpu = 75, StallLevelSum = 10;   // warm, but both fans reading under ~500 rpm
        public int MaxFanCoolBelow = 60, MaxFanCoolSeconds = 120;   // when a max-fan session hands itself back
        public int WarnAt = 80;                         // the amber temperature on the Home page
    }

    public sealed class FanCurve {
        public int[] CpuTemps = { 50, 55, 60, 65, 70, 75, 80, 85, 90 };
        public int[] CpuLevels = { 23, 23, 25, 32, 39, 46, 46, 46, 49 };
        public int[] GpuTemps = { 50, 55, 60, 65, 70, 75, 80, 85, 90 };
        public int[] GpuLevels = { 23, 25, 31, 35, 46, 46, 46, 46, 46 };
        public int[] IrTemps = { 40, 52 };           // BIOS chassis/IR sensor (0x23)
        public int[] IrLevels = { 0, 46 };
        public int Floor = 18, Ceiling = 57;         // OGH's bounds; the firmware's own table never goes below 19
        /// <summary>Whether the chassis sensor is allowed to raise the fans. Its reading is not on a scale we
        /// know on a board nobody has measured: one owner's 8BCD sits at 54 C idle, which against these
        /// thresholds pins the fans near the ceiling while the CPU is at 45. The thermal guard already refuses
        /// to trust this sensor until it has read cool once; the curve had no such caution.</summary>
        public bool UseChassis = true;
        /// <summary>False when the two fans follow their own curves. The profile curves are always linked: they
        /// describe one machine's cooling, not two independent fans. Only the user's custom curve unlinks.</summary>
        public bool Linked = true;
        public int StepPerTick = 3;                  // OGH moves ~3 levels per update
        public int Fallback = 35;                    // level used when no temperature is available at all

        static int Interp(int[] xs, int[] ys, double x) {
            if (xs.Length == 0) return 0;
            if (x <= xs[0]) return ys[0];
            for (int i = 1; i < xs.Length; i++)
                if (x <= xs[i]) { double t = (x - xs[i - 1]) / (double)(xs[i] - xs[i - 1]); return (int)Math.Round(ys[i - 1] + t * (ys[i] - ys[i - 1])); }
            return ys[ys.Length - 1];
        }

        /// <summary>Target level pair for the given temperatures (NaN = sensor unavailable).</summary>
        public int[] Target(double cpu, double gpu, double ir) {
            // without a CPU or GPU reading (first seconds after start, or sensors broken) use the conservative fallback;
            // the chassis sensor alone is not enough to judge how hot the silicon is
            bool silicon = !double.IsNaN(cpu) || !double.IsNaN(gpu);
            int c = double.IsNaN(cpu) ? 0 : Interp(CpuTemps, CpuLevels, cpu);
            int g = double.IsNaN(gpu) ? 0 : Interp(GpuTemps, GpuLevels, gpu);
            int r = (double.IsNaN(ir) || !UseChassis) ? 0 : Interp(IrTemps, IrLevels, ir);
            // Unlinked: fan 1 follows the CPU curve and fan 2 the GPU curve (0x2C reports them in that order).
            // Both were previously given the maximum of the two, so drawing a separate GPU curve changed nothing
            // and the switch appeared to do nothing at all.
            //
            // It takes both readings to honour. With one sensor missing there is no second curve to follow, and
            // leaving that fan on the chassis level alone would idle it while the other chip climbs, so the
            // linked behaviour is the safe answer there.
            if (!Linked && !double.IsNaN(cpu) && !double.IsNaN(gpu))
                return new int[] { Clamp(Math.Max(c, r)), Clamp(Math.Max(g, r)) };
            int lvl = silicon ? Math.Max(c, Math.Max(g, r)) : Math.Max(Fallback, r);
            return new int[] { Clamp(lvl), Clamp(lvl) };
        }

        /// <summary>Move one step from the current level towards the target, like OGH's smoothing.</summary>
        public int Step(int current, int target) {
            if (target <= 0) return 0;                          // off is a destination, not a level to ramp towards
            if (current < Floor) return Math.Max(Floor, Math.Min(target, Floor + StepPerTick * 2));   // coming from off/unknown: get to the floor quickly
            int d = target - current;
            if (Math.Abs(d) <= StepPerTick) return target;
            return current + Math.Sign(d) * StepPerTick;
        }

        public int Clamp(int level) { return Math.Max(Floor, Math.Min(Ceiling, level)); }
        /// <summary>False where a level of 0 does not stop the fans. On the mailbox 0 is a level HP's own tables use
        /// and the firmware stops the fans on it. On a board whose EC was measured (EcMap.MinLevel) 0 in the speed
        /// registers is "no level": the controller takes the fans back and runs its own curve, which is louder than
        /// anything asked for (8A50: both fans climb to 2200 rpm within six seconds). There the lowest speed is the
        /// floor and nothing below it is offered, so the slider cannot walk onto a number that does the opposite.
        /// Set by Engine.ApplyRouteFloor from the route actually in use, never by a profile.</summary>
        public bool CanStop = true;
        /// <summary>Clamp, except that off stays off. The floor is the lowest speed a fan will hold, so 1..17
        /// still comes up to it, but 0 is a level the owner is allowed to ask for and HP's own tables use.</summary>
        /// Exactly 0, not "0 or less". -1 is this engine's "we have not written a level yet" sentinel and it
        /// travels: treating it as off would stop the fans on the strength of a value that means nothing is known.
        /// Where the fans cannot be stopped (CanStop false) 0 is the floor like any other level under it.
        public int ClampOrOff(int level) { return level == 0 && CanStop ? 0 : Clamp(level); }
        /// <summary>OGH's own curve for the Transcend 14, read out of its profiles.json. Every unverified OMEN
        /// inherits it and rescales it to whatever its own fan table tops out at, which is the best guess available.</summary>
        public static FanCurve Transcend14() { return new FanCurve(); }
        /// <summary>Stretch the level tables to a different ceiling (models whose levels are percent rather than rpm/100).</summary>
        public void Rescale(int newCeiling) {
            if (newCeiling == Ceiling || newCeiling <= 0) return;
            double f = newCeiling / (double)Ceiling;
            for (int i = 0; i < CpuLevels.Length; i++) CpuLevels[i] = (int)Math.Round(CpuLevels[i] * f);
            for (int i = 0; i < GpuLevels.Length; i++) GpuLevels[i] = (int)Math.Round(GpuLevels[i] * f);
            for (int i = 0; i < IrLevels.Length; i++) IrLevels[i] = (int)Math.Round(IrLevels[i] * f);
            Fallback = (int)Math.Round(Fallback * f);
            Ceiling = newCeiling;
        }
    }

    /// <summary>Board families the Linux hp-wmi driver drives through the same 0x1A mode command. Used to build a
    /// generic profile for a board that has no verified entry yet; the firmware's system-design data decides the rest.</summary>
    public static class Families {
        // Boards the Linux hp-wmi driver recognises as OMEN, from BOTH of its tables: omen_thermal_profile_boards[]
        // and the later hp_wmi_feature_boards[] DMI table, whose omen_v1 entries use the same profile set
        // (HP_OMEN_V1_THERMAL_PROFILE_COOL = 0x50). Checked against drivers/platform/x86/hp/hp-wmi.c on 2026-09-13.
        public static readonly string[] Omen = { "84DA", "84DB", "84DC", "8572", "8573", "8574", "8575", "8600", "8601", "8602", "8603", "8604", "8605", "8606", "8607", "860A",
            "8746", "8747", "8748", "8749", "874A", "8786", "8787", "8788", "878A", "878B", "878C", "87B5", "886B", "886C", "88C8", "88CB", "88D1", "88D2", "88F4", "88F5",
            "88F6", "88F7", "88FD", "88FE", "88FF", "8900", "8901", "8902", "8912", "8917", "8918", "8949", "894A", "89EB", "8A15", "8A42", "8A43", "8BAD", "8C58", "8E41",
            // hp_wmi_feature_boards[]: driven with omen_v1 / omen_v1_legacy / omen_v1_no_ec params
            "8A44", "8A4D", "8BA9", "8BAA", "8BAB", "8BB3", "8BC2", "8BCA", "8BCD", "8C76", "8C77", "8C78", "8D26", "8D41", "8D87", "8D88", "8DD6", "8E35" };
        public static readonly string[] OmenForceV0 = { "8607", "8746", "8747", "8748", "8749", "874A" };   // report v1 but want v0 bytes
        public static readonly string[] Victus = { "88F8", "8A25" };                                       // 0x00 default, 0x01 performance, 0x03 quiet
        public static readonly string[] VictusS = { "8A3D", "8B2F", "8BBE", "8BD4", "8BD5", "8C99", "8C9C" };   // 0x00 default, 0x01 performance
        public static bool In(string[] list, string board) { foreach (var b in list) if (string.Equals(b, board, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        /// <summary>The 2025 OMEN MAX. Its EC is laid out differently from every generation before it, and the
        /// classic addresses written there corrupt its state (OmenCore issue #60: Caps Lock panic blink).</summary>
        public static readonly string[] OmenMax = { "8D41", "8D42", "8D87", "8D88" };

        /// <summary>Whether the legacy EC map is worth *trying* on this board.
        ///
        /// Being a candidate earns a board nothing on its own. EmbeddedController.Verify has to recognise its own
        /// registers on the actual machine - the control register holding a fan-control state and nothing else,
        /// the temperature register agreeing with the CPU's own sensor, the tachometers agreeing with the
        /// firmware - before a single byte is written anywhere. That proof is worth more than any list we could
        /// keep: it is taken on the laptop in front of us rather than inferred from a board id, and it is the
        /// reason this can be generous where an earlier version guessed from the first two hex digits of the id
        /// and handed the map to ninety boards nobody had touched.
        ///
        /// The 2025 OMEN MAX is excluded because the registers are somewhere else entirely and
        /// writing these addresses corrupts EC state until the Caps Lock light blinks (OmenCore issue #60).
        /// There is nothing to prove there and no reason to go looking.</summary>
        public static bool EcCandidate(string board) {
            // HyperX OMEN MAX 16 (#199) also has a different layout (GPU 224 C, invalid tachometers).
            return !string.IsNullOrEmpty(board) && !In(OmenMax, board) && !string.Equals(board, "8E9A", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static class Platforms {
        /// <summary>A profile for a board without a verified entry. Null when the firmware generation is unknown (stay read-only).</summary>
        /// <summary>Thermal-policy version for boards whose firmware refuses the system-data query. Some older
        /// firmware answers 0x1A perfectly well and returns rc 3 for 0x28, which leaves nothing to say whether the
        /// mode bytes are the v0 set or the v1 set, the Linux driver gives up in the same place and returns
        /// -EOPNOTSUPP. Anything in here came from a readback on the machine itself: an OMEN Gaming Hub log, or
        /// `omenprobe call 1A 4 FF 30 00 00` against `... FF 00 ...`. Never from a guess about the model's age.</summary>
        static readonly Dictionary<string, int> PolicyWhenFirmwareWontSay = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
            // { "8574", 0 },   // OMEN 15-dc1xxx: 0x28 returns rc 3. Waiting on a readback, see issue tracker.
        };

        /// <summary>The thermal-policy version, from the best source available: the kernel's own force-v0 list,
        /// then the firmware's answer, then a readback somebody contributed. -1 when nothing can say.</summary>
        static int PolicyVersion(string board, SystemInfo info) {
            if (Families.In(Families.OmenForceV0, board)) return 0;      // the kernel decides these without asking either
            if (info != null && info.Valid) return info.ThermalPolicy;
            int v;
            if (PolicyWhenFirmwareWontSay.TryGetValue(board ?? "", out v)) return v;
            return -1;
        }

        public static PlatformProfile Generic(string board, SystemInfo info) {
            return Generic(board, info, null);
        }

        // The parity scenario runs the same simulated laptop with both drivers on each build.
        // A real laptop always uses this host's chassis, model and driver.
        internal static PlatformProfile Generic(string board, SystemInfo info, bool? simulatedWindows) {
            // Desktops answer the same mailbox but are not laptops: their fans hang off the motherboard, and the curve,
            // floor and guard thresholds below are a laptop's. Victus 15L 89B5 (#83) answers 0x28 with zeros and refuses
            // every fan and sensor query. Nobody has measured a 15L/25L/30L/40L/45L, so none is driven.
            if (!simulatedWindows.HasValue && IsDesktop()) return null;
            bool haveInfo = info != null && info.Valid;
            int policy = PolicyVersion(board, info);
            if (policy < 0) return null;                                 // no source for the mode bytes: stay read-only
            // "Generic" read to owners as "your laptop is not supported", when it means the opposite: the profile
            // was built from what this firmware itself reported. An owner whose board is on the verified list was
            // shown those same words, which is worse again, so the name says which of the two it is.
            bool known = Reported(board);
            var p = new PlatformProfile {
                Name = "OMEN/Victus " + board + (known ? " (verified by its owner)" : " (from its own firmware)"),
                Boards = new[] { board }, Verified = known, ThermalPolicy = policy
            };
            p.Curve = FanCurve.Transcend14();
            p.Curve.UseChassis = false;     // thresholds measured on one chassis; see FanCurve.UseChassis
            if (Families.In(Families.Victus, board)) { p.ModeEco = 0x03; p.ModeBalanced = 0x00; p.ModePerformance = 0x01; p.ModeCool = 0x03; p.Notes = "Victus family (hp-wmi victus_thermal_profile_boards)"; }
            else if (Families.In(Families.VictusS, board)) { p.ModeEco = 0x00; p.ModeBalanced = 0x00; p.ModePerformance = 0x01; p.ModeCool = 0x00; p.Notes = "Victus S family"; }
            // A Victus the kernel has not listed still speaks Victus. 0x03 is HP_VICTUS_THERMAL_PROFILE_QUIET in
            // hp-wmi.c, and OGH sends 255,3,0,0 on a Victus 15 (8DCD) that is in no kernel table. Without this a
            // generic v0 Victus gets Eco 0x00, the same byte as Balanced, so its quiet mode does nothing at all.
            else if (policy == 0 && !simulatedWindows.HasValue && ReadModel().IndexOf("Victus", StringComparison.OrdinalIgnoreCase) >= 0) {
                p.ModeEco = 0x03; p.ModeBalanced = 0x00; p.ModePerformance = 0x01; p.ModeCool = 0x03;
                p.Notes = "thermal policy v0, Victus quiet byte";
            }
            else if (policy == 0) { p.ModeEco = 0x00; p.ModeBalanced = 0x00; p.ModePerformance = 0x01; p.ModeCool = 0x02; p.Notes = "thermal policy v0"; }
            else if (policy == 1) {
                // 0x50 (Cool) is documented only for the boards the kernel lists. Anywhere else, leave the
                // quieter-Eco switch writing the ordinary Eco byte rather than one we cannot source.
                bool listed = Families.In(Families.Omen, board);
                if (!listed) p.ModeCool = p.ModeEco;
                p.Notes = "thermal policy v1" + (listed ? ", listed in hp-wmi" : ", not in hp-wmi: no Cool profile");
            }
            else return null;
            if (!haveInfo) p.Notes += ", from a contributed readback (0x28 unavailable)";
            // Everything below is read from the machine. Without the system-data reply there is nothing to read,
            // so the features it would have described are not offered rather than guessed at.
            p.TdpBase = haveInfo ? info.DefaultConcurrentTdp : 0;
            p.HasPowerGain = p.TdpBase > 0;
            p.HasGpuPower = false;                                        // the engine probes 0x21 and turns this on when the firmware answers
            // Victus 15-fa0 F.34 (#93) rejects levels on Windows and Linux even though Max works.
            // Do not override a newer BIOS advertising software fan control. ChooseRoute still requires a verified map.
            if (haveInfo && policy == 0 && !info.SwFanControl && string.Equals(board, "8A4F", StringComparison.OrdinalIgnoreCase))
                p.DriverFor = DriverFor.FanLevels;
            return Equip(p, board, simulatedWindows ?? Host.IsWindows);
        }

        /// <summary>The two facts that are about the driver rather than about the firmware, applied to every
        /// profile however it was built. They used to be set only on generic profiles, so the moment a board was
        /// verified by its owner and promoted into Known it silently lost its EC map and its nudge.</summary>
        static PlatformProfile Equip(PlatformProfile p, string board, bool windows = Host.IsWindows) {
            if (p == null) return null;
            // #226: timeouts and spurious critical battery events with PawnIO. Linux uses a different driver.
            p.FirmwareFansOnly = windows && string.Equals(board, "878A", StringComparison.OrdinalIgnoreCase);
            if (p.FirmwareFansOnly) {
                p.Ec = null;
                p.Notes += ", BIOS fan control (EC timeouts on Windows, #226)";
            } else if (p.Ec == null && Families.EcCandidate(board)) p.Ec = EcMap.Legacy();
            DriverFor need;
            if (!p.FirmwareFansOnly && p.DriverFor == DriverFor.None && DriverNeeds.TryGetValue(board ?? "", out need)) p.DriverFor = need;
            CpuLimitSpec cl;
            if (p.CpuPl1 == null && CpuLimits.TryGetValue(board ?? "", out cl)) {
                p.CpuPl1 = cl.Pl1; p.CpuPl2 = cl.Pl2; p.CpuLimitVia = cl.Via;
                if (cl.NoConcurrent) p.HasPowerGain = false;
            }
            // #214: 8D87 F.07 uses 0x29 {100,100,FF,FF} in L8 and {60,60,FF,FF} on return.
            // Restrict both power changes to the firmware budgets observed in the Windows reports.
            if (windows && p.ThermalPolicy == 1) {
                if (p.TdpBase == 60 && string.Equals(board, "8D87", StringComparison.OrdinalIgnoreCase)) {
                    p.ModeUnleashed = 0x04;
                    p.UnleashedPackageWatts = 100;
                }
                // #212: the concurrent slider is independent of the 45/77 and 77/77 package limits.
                if (p.TdpBase == 45 && string.Equals(board, "8D2F", StringComparison.OrdinalIgnoreCase)) {
                    p.LowModePl1 = 45;
                    p.HighModePl1 = 77;
                }
            }
            UnleashedSpec u;
            if (p.ModeUnleashed == 0 && Unleashed.TryGetValue(board ?? "", out u)) {
                p.ModeUnleashed = 0x04;
                if (u.Gain > 0) p.TdpGainMax = u.Gain;
                p.GainOnlyUnleashed = u.GainOnlyHere;
            }
            int ecMin;
            if (p.Ec != null && board != null && EcMinLevels.TryGetValue(board, out ecMin)) p.Ec.MinLevel = ecMin;
            return p;
        }

        /// <summary>The lowest fan level (rpm/100) the EC's speed registers were measured holding on a board, and the
        /// reason it is not 18 there: 18 is the bottom of OGH's curve editor, not of the fans (see EcMap.MinLevel). Only
        /// from a sweep on the machine itself - levels 20 down to 0, six seconds or more each, tachometer against the
        /// level asked - and never copied to a neighbour: the fans, not the board id, decide how low they hold.
        /// Applies on the EC route only; the mailbox keeps its own floor.</summary>
        static readonly Dictionary<string, int> EcMinLevels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
            // Victus 15-fa0xxx, board 8A50. Levels 17 down to 6 read back within 5 % of the level asked (900 rpm: 896-939,
            // 700: 656-749 and 600: 562-638, each over 25 s). Level 5 hunted (1426, 812, 0, 1177 rpm in 8 s), 3 and 1 the same,
            // and 0 handed the fans back to the firmware (907/1937 -> 2198/2003 rpm in 8 s). 8 is two levels clear of 6, the
            // lowest that held, so fans that differ a little from this one still hold.
            { "8A50", 8 },
        };

        sealed class UnleashedSpec { public int Gain; public bool GainOnlyHere; }
        /// <summary>Boards whose own OGH log shows Unleashed being switched on: 0x1A {FF, 04, 0, 0}, the GPU at its
        /// maximum (0x22 {1, 1, 1, 87}) and the shared budget at its top. Gain is OGH's TppMaxValue less TppMinValue,
        /// 0 where the log did not show it. Never copied to a neighbour.</summary>
        static readonly Dictionary<string, UnleashedSpec> Unleashed = new Dictionary<string, UnleashedSpec>(StringComparer.OrdinalIgnoreCase) {
            // OMEN MAX 16-ak0 (#10): budget 95 to 125 W, and PerformanceModeTppOffset = 30 too, so Performance has the range as well.
            { "8D88", new UnleashedSpec { Gain = 30 } },
            // OMEN 16-ap0 (#203): budget 45 to 65 W, 65 sent in Unleashed and 45 in Performance. That 20 W is the whole
            // difference its owner measured (145 W together against 165). Outside Unleashed the slider did nothing (#137).
            { "8D26", new UnleashedSpec { Gain = 20, GainOnlyHere = true } },
            // OMEN 16-am0 (#212): budget 45 to 75 W, UnleashedModeTppOffset = 30, 75 sent in Unleashed. OGH keeps an offset for
            // Performance too (PerformanceModeTppOffset, at 0 in that log), so the slider stays there, as on 8D88.
            { "8D2F", new UnleashedSpec { Gain = 30 } },
            // OMEN Transcend 14 (2025): found and first run by 1autcA (#62).
            { "8E41", new UnleashedSpec() },
        };

        sealed class CpuLimitSpec { public CpuLimitRoute Via; public int[] Pl1; public int Pl2; public bool NoConcurrent; }
        /// <summary>Per-mode CPU limits, each from OGH's own log on that board. Never copied to a neighbour.</summary>
        static readonly Dictionary<string, CpuLimitSpec> CpuLimits = new Dictionary<string, CpuLimitSpec>(StringComparer.OrdinalIgnoreCase) {
            // OMEN 16-xd0 (Ryzen 7 7840HS). OGH: IsTppSupport = False, so it never sends the concurrent byte, and
            // sends 0x29 {PL, PL, FF, FF} with PL 55 in Eco and L2, 60 in L7; three owners' logs agree (#21, #30, #39).
            { "8BCD", new CpuLimitSpec { Via = CpuLimitRoute.Mailbox, Pl1 = new[] { 55, 55, 60 }, NoConcurrent = true } },
            // OMEN Transcend 14 (2025) is a candidate: OGH sets PL1 45 in L2 and 65 in L7/L8 (PL2 77) by MSR, and
            // unmanaged 0x610 reads 65 / 77, so Balanced runs about 20 W over OGH's. Not enabled: lowering every
            // owner's Balanced is a product decision, and Eco has a single source (PR #62's log).
        };

        /// <summary>Boards whose mailbox is known to refuse a control the EC can do. Each entry is a field report.</summary>
        static readonly Dictionary<string, DriverFor> DriverNeeds = new Dictionary<string, DriverFor>(StringComparer.OrdinalIgnoreCase) {
            { "878A", DriverFor.FanLevels },     // OMEN 15 (2020): 0x2E answers rc 46 on every write, once a minute, forever; mode and max fan work
            { "8786", DriverFor.FanLevels },     // OMEN 15-en0 (2020): the same rc 46 on 0x2E, reported on Discord
        };

        // A verified laptop is one entry here. Everything a profile does not say has a default on PlatformProfile,
        // and anything the firmware can answer for itself (zone count, graphics modes, base TDP) is read at run time.
        public static readonly PlatformProfile[] Known = {
            new PlatformProfile {
                Name = "HP OMEN Transcend 14 (2024, 14-fb0xxx)",
                Boards = new[] { "8C58" },
                ThermalPolicy = 1,
                ModeEco = 0x30, ModeBalanced = 0x30, ModePerformance = 0x31, ModeCool = 0x50,
                TdpBase = 30, TdpGainMax = 15,
                GpuBase = new byte[] { 0, 0, 1, 75 }, GpuBoost = new byte[] { 0, 1, 1, 87 }, GpuMax = new byte[] { 1, 1, 1, 87 },
                KeyEventId = 29, KeyEventData = 8613,
                RpmPerLevel = 100,
                Notes = "Core Ultra 9 185H + RTX 4070. Modes, fans, power and GPU verified 2026-09-08 against OMEN Gaming Hub 1101.2608 logs and code; four-zone keyboard lighting verified on the device 2026-09-12."
            }
        };

        /// <summary>Boards an owner has run and reported working. The profile stays the one built from the
        /// firmware's own answers, which is the right one for them; this only records that a human confirmed it,
        /// which marks it Verified and stops asking the next owner to be the first to try it. Verified only ever
        /// widens the thermal guard: it lets the chassis sensor arm a trigger before the sensor has read cool
        /// once, and makes release stricter, so an unexpected sensor scale costs a noisy fan, never less cooling.</summary>
        static readonly string[] OwnerReported = { "8748", "8EEC", "8DCF", "88D2", "88EE", "8BAB", "8A26",
                                                   "8BCD", "8BAD", "8787", "8E10", "8BBE", "8A4C", "8BB3", "8BCA", "8BD5", "8BC2", "8E35", "8C76", "8A25", "8D87", "8E5C", "8C9C", "8D2F", "8912", "8BB1", "8BA9", "8DD0", "8A3F", "8C99", "8600", "8DD2",
                                                   "8DCD", "8E41", "8A17", "88D1", "88EB", "8603", "8BD4", "88FE",   // #108 #109 #110 #120 #118 #82 #116 #119
                                                   "88F4", "8EDD",   // #123 #122
                                                   "8E71", "8A3D", "8D41",   // #130 #126 #125
                                                   "8C40",   // #142
                                                   "8D3F", "8D24",   // #136 #149
                                                   "8E5F",   // #139
                                                   "8C2F", "88F9", "8C9D", "8BAC",   // #131 #177 #175 #172 (8BAC on Linux)
                                                   "8BC8", "8C30", "88F7",   // #178 #183 #179 #170
                                                   "8CC0", "8D26",   // #202 #203 (both on Linux)
                                                   "8F21", "8DD6" };   // #196 #219
        public static bool Reported(string board) { return Families.In(OwnerReported, board); }

        /// <summary>Boards whose colour table lists the four zones in another order, as their owners measured it:
        /// for each of Ohman's zones (right, middle, left, WASD, KeyboardLayouts.Zone*), the table slot that lights
        /// it. Everywhere else slot i is zone i, which owners on many boards have confirmed. Null: that default.</summary>
        static readonly Dictionary<string, int[]> ZoneSlotOrder = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase) {
            // OMEN 16-ap1 (Microdia keyboard, type 1). Slots 0..3 light middle, WASD, left, right, each confirmed
            // by eye with a distinct colour per slot (#176).
            { "8F21", new[] { 3, 0, 2, 1 } },
            // HyperX OMEN 15-gb0 (type 1). Slots 0..3 light WASD, left, middle, right, one at a time by
            // tools/check-zoneorder.ps1 (#171); a second owner saw WASD light the right side (Discord, 2026-12-01).
            { "8EEC", new[] { 3, 2, 1, 0 } },
            // HyperX OMEN 15-ga0 (type 1). Slots 0..3 light WASD, left, middle, right, confirmed by eye with
            // four colours through 0x20009/0x0B (#44, 2026-12-26).
            { "8EDE", new[] { 3, 2, 1, 0 } },
        };
        /// <summary>Boards that show only the colours the keyboard has stored (0x20009/0x0B, BiosLighting.Store). They take
        /// the ordinary table, read it back correctly and leave the keys as they were.</summary>
        static readonly string[] StoredColours = {
            "8F21",     // #176: only writes that carried 0x0B were seen on the keys; #196 and #206 the same, keys black with the table red
            "8F1E",     // #208: tools/check-keycolour.ps1, red in the table left the keys alone, red through 0x0B lit them
            "8EDE",     // #44: the table takes writes and is ignored; 0x0B lit all four zones and survived an app restart
        };
        // #196 and #208: the fourth zone covers two rows of four keys.
        public static bool WideGamingZone(string board) {
            return string.Equals(board, "8F21", StringComparison.OrdinalIgnoreCase) || string.Equals(board, "8F1E", StringComparison.OrdinalIgnoreCase);
        }
        public static bool StoresColours(string board) { return Families.In(StoredColours, board); }
        public static int[] ZoneSlots(string board) { int[] o; return board != null && ZoneSlotOrder.TryGetValue(board, out o) ? o : null; }

        public static string BoardOverride;         // --board: test aid
        /// <summary>DMI baseboard product id, e.g. "8C58". Empty when unavailable.</summary>
        public static string ReadBoard() {
            if (!string.IsNullOrEmpty(BoardOverride)) return BoardOverride;
            return Dmi.Board();
        }

        static readonly int[] DesktopChassis = { 3, 4, 5, 6, 7, 13, 15, 16, 24, 35, 36 };   // SMBIOS chassis types: desktop, tower, mini PC, all in one...
        static int desktop = -1;
        /// <summary>SMBIOS says desktop, tower, mini PC or all-in-one, or HP's own model name says "Desktop"
        /// ("Victus by HP 15L Gaming Desktop TG02-0xxx"). HP laptops report 9 or 10.</summary>
        public static bool IsDesktop() {
            if (desktop >= 0) return desktop == 1;
            bool d = ReadModel().IndexOf("Desktop", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (int c in Dmi.ChassisTypes()) if (Array.IndexOf(DesktopChassis, c) >= 0) d = true;
            desktop = d ? 1 : 0;
            return d;
        }

        public static string ReadModel() { return Dmi.Model(); }

        public static PlatformProfile Find(string board) {
            foreach (var p in Known) foreach (var b in p.Boards) if (string.Equals(b, board, StringComparison.OrdinalIgnoreCase)) { Floor(p); return Equip(p, board); }
            return null;
        }
        /// <summary>Keep a profile's own curve off the 1..17 band, which is a speed no fan holds. 0 is left alone: it
        /// is off, which is a thing HP's own tables ask for.</summary>
        public static PlatformProfile Floor(PlatformProfile p) {
            if (p != null && p.Curve != null && p.Curve.Floor > 0 && p.Curve.Floor < Bios.AbsoluteFloor) p.Curve.Floor = Bios.AbsoluteFloor;
            return p;
        }
    }
}
