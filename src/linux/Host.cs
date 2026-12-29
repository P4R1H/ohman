// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Linux only: what this operating system can do for Ohman, and the few things the shared engine asks
// of it that have nothing to do with the laptop's firmware. src\win\Host.cs is the same class for Windows.
// The UI reads the flags to decide which rows exist; the engine calls the methods and never asks which system
// it is on.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Ohman {
    static class Host {
        public const bool IsWindows = false, IsLinux = true;
        public const string OsName = "Linux";

        /// <summary>The vendor's own app. HP ships none for Linux, so there is nothing to take the key from.</summary>
        public static bool HasVendorApp { get { return false; } }
        /// <summary>Windows Dynamic Lighting has no counterpart here.</summary>
        public static bool HasDynamicLighting { get { return false; } }
        /// <summary>The driver is a kernel module (DKMS) and a root service; only the installer can put those in.</summary>
        public static bool CanInstallDriver { get { return false; } }
        /// <summary>The binaries live in /opt/ohman, which a user process cannot write. A newer release is
        /// reported; the installer command puts it in.</summary>
        public static bool CanSelfUpdate { get { return false; } }
        /// <summary>The display's refresh rate can be listed and set: an X11 session with xrandr.</summary>
        public static bool HasRefreshRate { get { return Display.Available; } }
        /// <summary>tuned or power-profiles-daemon is there to follow Ohman's mode.</summary>
        public static bool HasPowerModeSync { get { return TunedAdm != null || Find("powerprofilesctl") != null; } }
        /// <summary>The benchmark's frame capture: MangoHud, which the owner loads into the game. True when it is
        /// installed, or a game with its control socket is already running. When it is false the Benchmark page
        /// still opens, and says what is missing.</summary>
        public static bool HasFrameCapture { get { return FrameCapture.Ready; } }
        /// <summary>The keyboard's backlight key is not reported to Ohman: the kernel's hp-wmi driver consumes it (see
        /// BiosEvents.cs), so the firmware's own on/off bit is the only way to learn that it was pressed.</summary>
        public static bool BacklightKeyIsSilent { get { return true; } }
        /// <summary>Ohman can draw its numbers over a game itself (src\linux\Frames.cs, linux\app\OverlayUi.cs).</summary>
        public const bool HasOverlay = true;
        /// <summary>Ohman can hold the battery at 80% on the boards it was tested on.</summary>
        public static bool HasChargeLimit { get { return true; } }
        /// <summary>Ohman is set to start again with the next session.</summary>
        public static bool StartsWithSession { get { return Autostart.IsOn(); } }
        /// <summary>Ohman has blocked charging and has not yet seen it come back. Kept on disk: the block outlives
        /// the process. Setting it throws when it cannot be written, and then nothing is blocked.</summary>
        public static bool ChargeHeld {
            get { return File.Exists(AppPaths.ChargeHeldFile); }
            set {
                string file = AppPaths.ChargeHeldFile;
                if (value) { if (!File.Exists(file)) File.WriteAllText(file, "Ohman blocked battery charging.\n"); }
                else File.Delete(file);
            }
        }
        /// <summary>What the optional driver is called on this system, for the UI's wording.</summary>
        public const string DriverName = "ohman-wmi";
        /// <summary>What to tell somebody whose module or helper is not there. The installer leaves a copy of
        /// itself in /opt/ohman that only reports: with --check it says what is missing (headers, a signing key
        /// that was never enrolled, the group) and how to put it right, and changes nothing.</summary>
        public const string InstallHint = "sudo /opt/ohman/install.sh --check";

        // ---------- the vendor app: there is none ----------
        public static void StopVendorApp() { }
        public static void SetVendorTasks(bool disable) { }

        // ---------- the system's own power mode ----------
        /// <summary>tuned's own names for the three modes, tried in this order. Which of them a release ships, and
        /// which of those an admin kept, differs, so the first one `tuned-adm list` offers is used. The set is the
        /// one Victus Hub asks for; its author picked it on a Victus 16-s running Fedora.</summary>
        static readonly string[][] TunedModes = new string[][] {
            new string[] { "powersave", "balanced-battery" },                                    // eco
            new string[] { "balanced", "desktop" },                                             // balanced
            new string[] { "throughput-performance", "accelerator-performance", "latency-performance" },   // performance
        };
        static readonly object TunedListSync = new object();
        static string tunedList;

        /// <summary>tuned-adm's full path, or null. It lives in /usr/sbin, which is not on every desktop
        /// session's PATH, so the two places it is packaged into are looked at before PATH is.</summary>
        public static string TunedAdm {
            get {
                try {
                    if (File.Exists("/usr/sbin/tuned-adm")) return "/usr/sbin/tuned-adm";
                    if (File.Exists("/usr/bin/tuned-adm")) return "/usr/bin/tuned-adm";
                } catch { }
                return Find("tuned-adm");
            }
        }

        /// <summary>What follows the mode on this machine, as the support report says it.</summary>
        public static string PowerModeSync {
            get {
                bool tuned = TunedAdm != null, ppd = Find("powerprofilesctl") != null;
                return tuned && ppd ? "tuned and power-profiles-daemon" : tuned ? "tuned" : ppd ? "power-profiles-daemon" : "none (no tuned-adm, no powerprofilesctl)";
            }
        }

        /// <summary>0 eco, 1 balanced, 2 performance. The power-profiles service is asked first where there is
        /// one: it is the desktop's own slider, and behind it is either power-profiles-daemon or tuned-ppd, which
        /// turns the three names into the tuned profiles this distribution chose (/etc/tuned/ppd.conf). Going past
        /// tuned-ppd to a profile it has no name for left KDE's slider at "Not available" on CachyOS, and its CPU
        /// on the generic profile (#201). tuned by itself is next: Fedora can have it with no service in front
        /// (#145). A machine with neither (TLP, nothing) is left alone.</summary>
        public static void SetPowerMode(int modeIndex) {
            if (!HasPowerModeSync) return;
            if (SetSystemProfile(modeIndex)) return;
            string tuned = TunedAdm;
            if (tuned != null) SetTunedProfile(tuned, modeIndex);
        }

        /// <summary>Whether asking may start the service. power-profiles-daemon's unit conflicts with tuned, TLP and
        /// auto-cpufreq, so starting it stops whichever of them is managing this machine; there only a service that is
        /// already running is asked. Where it is the only one, some distributions start it on the first call.</summary>
        static bool MayStartProfiles() {
            foreach (string other in new[] { "tlp", "auto-cpufreq" })
                if (Find(other) != null || File.Exists("/usr/sbin/" + other) || File.Exists("/usr/bin/" + other)) return false;
            return TunedAdm == null;
        }
        static string lastProfileError;

        /// <summary>One switch through the power-profiles service (net.hadess.PowerProfiles, the name every
        /// version of it answers to). False when nothing answers there or it refused, which is logged once per
        /// reason. busctl comes with systemd, where powerprofilesctl is a separate package next to tuned-ppd. It
        /// never asks for a password: a mode change is not the moment for a dialog.</summary>
        static bool SetSystemProfile(int modeIndex) {
            string name = modeIndex == 0 ? "power-saver" : modeIndex >= 2 ? "performance" : "balanced";
            try {
                string bus = Find("busctl"), ctl = bus == null ? Find("powerprofilesctl") : null;
                if (bus == null && ctl == null) return false;
                string err;
                int rc = bus != null
                    ? Run(bus, // "call", because "set-property" ignores --auto-start
                          "--system --allow-interactive-authorization=no --auto-start=" + (MayStartProfiles() ? "yes" : "no")
                          + " call net.hadess.PowerProfiles /net/hadess/PowerProfiles org.freedesktop.DBus.Properties Set ssv net.hadess.PowerProfiles ActiveProfile s " + name, 4000, out err)
                    : Run(ctl, "set " + name, 4000, out err);
                if (rc == 0) { lastProfileError = null; return true; }
                string why = "power profile " + name + ": rc " + rc + (err.Length > 0 ? " (" + err.Trim() + ")" : "");
                if (why != lastProfileError) Log.Write(why);
                lastProfileError = why;
            } catch (Exception ex) { Log.Write("power profile: " + ex.Message); }
            return false;
        }

        /// <summary>One tuned switch. A profile that was picked and then refused by the daemon is logged and left:
        /// the mode is the owner's choice, not something to retry.</summary>
        static void SetTunedProfile(string tuned, int modeIndex) {
            try {
                string list = TunedProfiles(tuned);
                if (list == null) return;
                string[] want = TunedModes[Math.Max(0, Math.Min(2, modeIndex))];
                string name = TunedOffered(list, want);
                if (name == null) { Log.Write("tuned offers none of " + string.Join("/", want) + "; the mode is left to it"); return; }
                string err;
                int rc = Run(tuned, "profile " + name, 4000, out err);
                if (rc != 0) Log.Write("tuned-adm profile " + name + ": rc " + rc + (err.Length > 0 ? " (" + err.Trim() + ")" : ""));
            } catch (Exception ex) { Log.Write("tuned profile: " + ex.Message); }
        }

        /// <summary>The profiles offered by tuned. A successful answer is kept for the rest of this run: the
        /// installed profiles do not change while Ohman runs, and asking for the list on every mode switch holds
        /// the engine's apply lock for a command whose answer is the same. A failure is not cached.</summary>
        static string TunedProfiles(string tuned) {
            lock (TunedListSync) {
                if (tunedList != null) return tunedList;
                string list;
                int rc = Run(tuned, "list", 4000, out list);
                if (rc != 0) { Log.Write("tuned-adm list: rc " + rc); return null; }
                tunedList = list;
                return list;
            }
        }

        /// <summary>The first of Ohman's candidates that this tuned offers. `tuned-adm list` prints one profile
        /// per line as "- name   - what it is", under a header and a "Current active profile" line of its own,
        /// so a line names a profile when it starts with the dash.</summary>
        static string TunedOffered(string list, string[] candidates) {
            var offered = new List<string>();
            foreach (string line in list.Split('\n')) {
                string t = line.TrimStart();
                if (t.Length > 1 && t[0] == '-') {
                    t = t.Substring(1).TrimStart();
                    int e = 0;
                    while (e < t.Length && !char.IsWhiteSpace(t[e])) e++;
                    if (e > 0) offered.Add(t.Substring(0, e));
                }
            }
            foreach (string c in candidates) if (offered.Contains(c)) return c;
            return null;
        }

        [System.Runtime.InteropServices.DllImport("libc")] static extern int malloc_trim(UIntPtr pad);
        /// <summary>Give back what the window used, now that it is only a tray icon. The collector frees its own part;
        /// glibc keeps what Skia and the fonts released until it is told to trim. Together 129 MB went to 111 (measured,
        /// WSL, hidden). musl has no malloc_trim and needs none.</summary>
        public static void ReturnMemory() {
            try { GC.Collect(2, GCCollectionMode.Aggressive, true, true); } catch { }
            try { malloc_trim(UIntPtr.Zero); } catch { }
        }

        // ---------- small things the other Linux classes share ----------
        /// <summary>The full path of a program on PATH, or null. Looked up each time: PATH is short and this is
        /// asked a few times a session.</summary>
        public static string Find(string program) {
            try {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin";
                foreach (string dir in path.Split(':')) {
                    if (dir.Length == 0) continue;
                    string p = Path.Combine(dir, program);
                    if (File.Exists(p)) return p;
                }
            } catch { }
            return null;
        }

        /// <summary>Run a program and wait for it, bounded. Returns its exit code, -1 when it had to be killed.
        /// Standard output is returned through <paramref name="output"/> (standard error when it failed).</summary>
        public static int Run(string exe, string args, int timeoutMs, out string output) {
            output = "";
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            using (var p = new Process()) {
                p.StartInfo = psi;
                var so = new System.Text.StringBuilder();
                var se = new System.Text.StringBuilder();
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (so) so.Append(e.Data).Append('\n'); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (se) se.Append(e.Data).Append('\n'); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                p.WaitForExit();
                output = p.ExitCode == 0 ? so.ToString() : se.ToString();
                return p.ExitCode;
            }
        }

        /// <summary>The first line of a small text file, trimmed. Empty when it cannot be read.</summary>
        public static string ReadText(string path) {
            try { return File.ReadAllText(path).Trim(); } catch { return ""; }
        }

        /// <summary>Everything a stream has, read until it says there is no more. For files under /sys, whose
        /// stated length is the size of the kernel's buffer and not of what is in it.</summary>
        public static byte[] ReadToEnd(Stream s) {
            var all = new MemoryStream();
            var buf = new byte[4096];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) all.Write(buf, 0, n);
            return all.ToArray();
        }

        /// <summary>A path as its owner would type it, the home directory as "~": for a line that is printed
        /// to a terminal and then pasted somewhere public.</summary>
        public static string Tilde(string path) {
            try {
                string home = Environment.GetEnvironmentVariable("HOME");
                if (!string.IsNullOrEmpty(home) && home.Length > 1 && path.StartsWith(home + "/", StringComparison.Ordinal)) return "~" + path.Substring(home.Length);
            } catch { }
            return path;
        }
    }
}
