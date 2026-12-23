// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: extra sensors that do not need the BIOS: ACPI thermal zone + CPU utilisation (perf counters)
// and NVIDIA GPU stats via nvidia-smi. All reads are best-effort and never throw.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ohman {

    public sealed class Sensors : IDisposable {
        PerformanceCounter[] thermals = new PerformanceCounter[0];
        PerformanceCounter cpuUtil, cpuTime, cpuFreq, cpuPerf, cpuPower;
        double cpuWork = double.NaN;                      // "% Processor Utility", 0 to 100: for the checks below, never shown
        string nvsmi;
        int nvFail;
        // Asking nvidia-smi anything wakes the discrete GPU. On a hybrid laptop, asking every few seconds stops it
        // ever reaching its deepest idle state, which costs several watts and shows up as a warmer chassis and busier
        // fans. So: ask at the normal rate while the GPU is doing something, and back off hard once it goes quiet.
        int gpuQuiet;
        DateTime lastNv = DateTime.MinValue;
        public volatile bool SkipGpu;                 // set by the UI when the machine is running on the iGPU alone
        public volatile bool Bench;                   // a benchmark is running: the GPU is read on every tick, while NVML makes that cheap
        const int GpuIdleMs = 30000, GpuStaleMs = 45000;
        const int GpuTrayMs = 15000;   // a busy GPU with the window shut: the curve still reads it, a third as often as GpuStaleMs allows
        readonly object sync = new object();
        SensorSnapshot last = new SensorSnapshot();
        Thread worker;
        volatile bool stop;
        bool disposed;
        volatile int intervalMs = 2000;
        // Sleeping in 100 ms steps to stay responsive to Stop() costs ten timer interrupts a second for the life of
        // the process, which is enough to keep the package out of its deeper idle states. One wait for the whole
        // interval costs one, and the event still ends it immediately.
        readonly ManualResetEvent wake = new ManualResetEvent(false);
        public event Action<SensorSnapshot> Updated;
        /// <summary>Where the CPU's own registers are, when there is a driver. Asked on every tick rather than
        /// held, because the engine opens and closes them as the driver is installed and removed.</summary>
        public Func<CpuRegisters> CpuSource;
        int cpuPollFailures;
        bool disagreementLogged;
        // An ACPI zone that is not the CPU. On 8C99 and 8BAA the only zone in range reads 27.9 C whatever the
        // machine is doing (#115, #117: 28 beside a die at 50 and 62), and without the driver that number was the
        // CPU temperature: shown on Home, fed to the curve, which then idled the fans under any load that was not
        // also the GPU's (#113, "the fans don't work properly and the system gets very hot"). A zone is called
        // dead only on its own evidence: it has not changed by a tenth of a degree since this process started,
        // through a minute's worth of ticks with the CPU at 40 % or more, and the number it sits on is under 40 C,
        // which no laptop CPU is after a minute of that. The last part matters: a chip held at its throttle point
        // also reads one number for minutes, and calling that zone dead would take the fans off a CPU at 95.
        // One change, ever, and it is alive again.
        // DeadZoneHint is the constant an earlier session proved, so the next start does not spend its first
        // busy minute believing it again.
        public int DeadZoneHint;
        const double ZoneBusyLoad = 40, ZoneBusySeconds = 60;
        const int ZoneColdBelow = 3132;                   // 40 C in tenths of a kelvin
        int zoneFirst;
        bool zoneMoved;
        double zoneBusy;
        // Seconds of CPU load spent with the zone under 40 C. A zone that never moves is caught by zoneBusy; one that
        // drifts a degree is not, and an 8C78 without the driver read 28 C from a zone like that while HWiNFO had the
        // cores at 84 (#174), so its fans followed the curve's idle end through a full load. No laptop CPU is under
        // 40 C after two minutes of real work. Once proven, it stays out until Ohman restarts.
        double zoneColdBusy;
        const double ZoneColdSeconds = 120;
        DateTime zoneTick = DateTime.MinValue;

        public Sensors() { }

        /// <summary>Counter setup takes seconds the first time; it runs on the worker so the window is not held back.</summary>
        void InitCounters() {
            try {
                // Machines expose several ACPI thermal zones and the order means nothing: one is as likely to be
                // a skin sensor, or a constant, as the processor. Keep every zone that reads like a temperature
                // and take the hottest on each poll; a wrong choice blinds the curve and the thermal guard alike.
                //
                // This did NOT fix "CPU stuck at 28 degrees". Choosing a zone once was a real bug, but the owners
                // still reporting it have exactly one zone and it reads a constant, so there is nothing here to
                // choose between. That needs a temperature source other than the ACPI zones.
                var cat = new PerformanceCounterCategory("Thermal Zone Information");
                string[] inst = cat.GetInstanceNames();
                Array.Sort(inst);
                var live = new List<PerformanceCounter>();
                foreach (string name in inst) {
                    PerformanceCounter c = null;
                    try {
                        c = new PerformanceCounter("Thermal Zone Information", "Temperature", name, true);
                        double k = c.NextValue();
                        if (k < 283 || k > 398) { c.Dispose(); continue; }     // 10 C to 125 C; anything else is not a temperature
                        live.Add(c);
                    } catch { if (c != null) try { c.Dispose(); } catch { } }
                }
                thermals = live.ToArray();
                if (thermals.Length > 0) Log.Write("thermal zones: " + thermals.Length + " usable of " + inst.Length + ", hottest wins each poll");
                else Log.Write("no usable thermal zone among " + inst.Length + "; CPU temperature unavailable");
            } catch (Exception ex) { Log.Write("no thermal zone counter: " + ex.Message); }
            // Two loads. Shown: the share of time the cores are busy, what HWiNFO, RTSS and Task Manager call CPU usage.
            // "% Processor Utility" multiplies that by how far the chip boosts over its base clock, so a busy 38 % at
            // 1.7 times base read 66 here, and an Ultra 5 225H showed 80 to 90 against HWiNFO's 30 to 40 (#217). It is
            // the better measure of work done, so the checks whose limits were set on it keep it.
            try { cpuTime = new PerformanceCounter("Processor Information", "% Processor Time", "_Total", true); cpuTime.NextValue(); } catch (Exception ex) { Log.Write("no cpu time counter: " + ex.Message); }
            try { cpuUtil = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", true); cpuUtil.NextValue(); } catch (Exception ex) { Log.Write("no cpu util counter: " + ex.Message); }
            // "Processor Frequency" is the *base* clock on most machines and never moves, which is what a Ryzen
            // AI 7 350 owner saw: the number sat at base while the chip boosted. "% Processor Performance" is the
            // one that tracks the real clock, as a percentage of base, so the two together give the actual MHz.
            try { cpuFreq = new PerformanceCounter("Processor Information", "Processor Frequency", "_Total", true); cpuFreq.NextValue(); } catch { }
            try { cpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true); cpuPerf.NextValue(); } catch (Exception ex) { Log.Write("no cpu performance counter: " + ex.Message); }
            // CPU package power: the Energy Meter counters (Intel RAPL through Windows' energy metering interface, no driver needed)
            try {
                var cat = new PerformanceCounterCategory("Energy Meter");
                foreach (string inst in cat.GetInstanceNames())
                    if (inst.IndexOf("PKG", StringComparison.OrdinalIgnoreCase) >= 0) { cpuPower = new PerformanceCounter("Energy Meter", "Power", inst, true); cpuPower.NextValue(); Log.Write("cpu power counter: " + inst); break; }
            } catch (Exception ex) { Log.Write("no cpu power counter: " + ex.Message); }
            foreach (string p in new string[] { Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"), @"C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe" })
                if (File.Exists(p)) { nvsmi = p; break; }
            if (nvsmi == null) Log.Write("nvidia-smi not found; GPU stats disabled");
            else {
                try {
                    using (var q = new System.Management.ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_VideoController"))
                        foreach (System.Management.ManagementObject o in q.Get()) {
                            string id = "" + o["PNPDeviceID"];
                            if (id.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) >= 0) { nvDevice = id; break; }
                        }
                } catch (Exception ex) { Log.Write("nvidia adapter lookup: " + ex.Message); }
            }
        }

        public void SetInterval(int ms) {
            int now = Math.Max(500, ms);
            if (now == intervalMs) return;
            intervalMs = now;
            if (now < 3000) wake.Set();        // going faster: take the next reading now rather than after the old wait
        }

        public void Start() {
            if (worker != null) return;
            worker = new Thread(Loop) { IsBackground = true, Name = "sensors" };
            worker.Start();
        }

        void Loop() {
            InitCounters();
            // The first read of a delta counter has no window to divide by, so it is thrown away and the panel shows
            // "--" until the second one. Run the first few passes fast whatever rate is configured, so a window that
            // opens straight into the tray-rate or battery-rate schedule still has real numbers in it.
            int warm = 3;
            while (!stop) {
                wake.Reset();
                var s = new SensorSnapshot();
                // The die is read first, a whole interval after this thread last did anything. It answers in under
                // a millisecond and takes a few hundred to settle, so read after the performance counters below,
                // which are a perflib round trip and not free, it reports the transient our own measurement just
                // caused: measured, a median of 68 that way against a floor of 55 free-running.
                double driverWatts = double.NaN, die = double.NaN, driverMhz = double.NaN;
                CpuRegisters cpu = CpuSource == null ? null : CpuSource();
                if (cpu != null) {
                    try {
                        CpuTelemetry ct = cpu.Poll();
                        die = ct.DieTemp;
                        if (ct.Pl1On) s.Pl1 = ct.Pl1;
                        if (ct.Pl2On) s.Pl2 = ct.Pl2;
                        s.Throttle = ct.Throttle ?? "";
                        driverWatts = ct.Watts;
                        driverMhz = ct.Mhz;
                    } catch (Exception ex) { if (cpuPollFailures++ == 0) Log.Write("driver cpu poll: " + ex.Message); }
                }
                // The same 283..398 K window InitCounters uses, applied on every read and not only the first.
                // Taking the maximum across zones means one zone reporting nonsense decides the answer for all of
                // them, and a high enough number would hold the thermal guard on and the fans at maximum.
                double hot = double.NaN;
                for (int i = 0; i < thermals.Length; i++) {
                    try {
                        double k = thermals[i].NextValue();
                        if (k >= 283 && k <= 398 && (double.IsNaN(hot) || k > hot)) hot = k;
                    } catch { }
                }
                if (!double.IsNaN(hot)) {
                    s.AcpiTemp = Math.Round(hot - 273.15, 1);
                    s.AcpiDeciKelvin = (int)Math.Round(hot * 10);
                    if (zoneFirst == 0) zoneFirst = s.AcpiDeciKelvin;
                    else if (s.AcpiDeciKelvin != zoneFirst) zoneMoved = true;
                    s.AcpiMoved = zoneMoved;
                    s.AcpiDead = !zoneMoved && s.AcpiDeciKelvin < ZoneColdBelow && (zoneBusy >= ZoneBusySeconds || s.AcpiDeciKelvin == DeadZoneHint);
                    // Before it is proven, a warm reading starts the count again. After, it stays out for the session: a
                    // board sensor warms past 40 over a long game while the CPU is at 90, and that is not the CPU either.
                    if (s.AcpiDeciKelvin >= ZoneColdBelow && zoneColdBusy < ZoneColdSeconds) zoneColdBusy = 0;
                    s.AcpiCold = !s.AcpiDead && zoneColdBusy >= ZoneColdSeconds;
                }
                // The driver's number wins where there is one: it is the package sensor itself, not whichever
                // zone the firmware chose to expose. The zone stays in the snapshot for the report to compare.
                // A dead zone is no reading at all: "--" on the panel and the curve's own answer to having none.
                s.CpuFromDriver = !double.IsNaN(die);
                s.CpuTempNow = s.CpuFromDriver ? die : s.AcpiDead || s.AcpiCold ? double.NaN : s.AcpiTemp;
                // Same rule as the wattage: the die and the ACPI zone are not the same numbers, and a median that
                // ranks one against the other after a source change reports a temperature neither produced.
                if (s.CpuFromDriver != tempFromDriver) { tempFromDriver = s.CpuFromDriver; recentCount = 0; }
                s.CpuTemp = Steady(s.CpuTempNow);
                if (!disagreementLogged && s.CpuFromDriver && !double.IsNaN(s.AcpiTemp) && Math.Abs(s.CpuTemp - s.AcpiTemp) > 15) {
                    disagreementLogged = true;
                    Log.Write("cpu temperature: the driver reads " + s.CpuTemp.ToString("0") + ", the ACPI zone " + s.AcpiTemp.ToString("0") + "; the driver's number is used");
                }
                try { if (cpuTime != null) s.CpuLoad = Math.Max(0, Math.Min(100, cpuTime.NextValue())); } catch { }
                try { if (cpuUtil != null) cpuWork = Math.Min(100, cpuUtil.NextValue()); } catch { }
                // The load just read covers the time since the last tick; count it against the zone while the zone
                // has still never moved. Capped, so one long tray-rate gap is not most of the minute by itself.
                DateTime tickAt = DateTime.UtcNow;
                if (!zoneMoved && zoneFirst != 0 && zoneTick != DateTime.MinValue && cpuWork >= ZoneBusyLoad)
                    zoneBusy += Math.Min(10, (tickAt - zoneTick).TotalSeconds);
                if (zoneFirst != 0 && zoneTick != DateTime.MinValue && cpuWork >= ZoneBusyLoad && s.AcpiDeciKelvin > 0 && s.AcpiDeciKelvin < ZoneColdBelow)
                    zoneColdBusy += Math.Min(10, (tickAt - zoneTick).TotalSeconds);
                zoneTick = tickAt;
                try {
                    if (cpuFreq != null) {
                        double base_ = cpuFreq.NextValue();
                        double pct = double.NaN;
                        try { if (cpuPerf != null) pct = cpuPerf.NextValue(); } catch { }
                        // A boosting chip reads over 100 %; a parked one reads well under. Ignore obvious nonsense.
                        // Without the percentage there is no way to know the real clock, and the base one dressed
                        // up as the current one is exactly the thing that got reported, so show nothing instead.
                        s.CpuMhz = (!double.IsNaN(pct) && pct > 1 && pct < 500) ? base_ * pct / 100.0 : double.NaN;
                    }
                    // The CPU's own answer wins. The counter above is a sampled estimate of the same ratio and
                    // was the number owners kept reporting as wrong.
                    if (!double.IsNaN(driverMhz)) s.CpuMhz = driverMhz;
                } catch { }
                // Package power from the energy counter the driver reads, when there is one: the same RAPL
                // figure the Energy Meter counter reports, without the counter's missed-window spikes.
                // Which source is feeding the median matters: RAPL through the driver and the Energy Meter
                // counter are the same quantity but not the same numbers, and ranking one against the other
                // after a switch reports a figure neither of them produced.
                try {
                    bool fromDriver = !double.IsNaN(driverWatts);
                    if (fromDriver != wattsFromDriver) { wattsFromDriver = fromDriver; recentWattsCount = 0; }
                    if (fromDriver) s.CpuWatts = Watts(driverWatts);
                    else if (cpuPower != null) s.CpuWatts = Watts(cpuPower.NextValue() / 1000.0);
                } catch { }
                try {
                    var ps = System.Windows.Forms.SystemInformation.PowerStatus;
                    s.OnBattery = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;
                    s.BatteryPercent = (int)Math.Round(ps.BatteryLifePercent * 100);
                } catch { }
                // nvidia-smi wakes the discrete GPU; ask it every other tick and keep the previous numbers in between
                if (nvsmi != null && nvFail < 5 && !SkipGpu && DueForGpu(s)) {
                    lastNv = DateTime.UtcNow; ReadGpu(s); NoteGpuActivity(s);
                    if (gpuQuiet >= 3) CloseNvml();             // quiet: let it sleep, nothing of ours held open
                    if (!double.IsNaN(s.GpuTemp)) s.GpuRead = DateTime.UtcNow;
                }
                else lock (sync) { s.GpuTemp = last.GpuTemp; s.GpuLoad = last.GpuLoad; s.GpuWatts = last.GpuWatts; s.GpuMhz = last.GpuMhz; s.GpuLimits = last.GpuLimits; s.GpuMemUsed = last.GpuMemUsed; s.GpuMemTotal = last.GpuMemTotal; s.GpuRead = last.GpuRead; s.GpuAsleep = last.GpuAsleep; }
                // carrying the last number forward is fine for a display; it is not fine for the fan curve, which would
                // believe an idle GPU while a job heats it up between two backed-off reads
                if (s.GpuRead != DateTime.MinValue && (DateTime.UtcNow - s.GpuRead).TotalMilliseconds > GpuStaleMs) { s.GpuTemp = double.NaN; s.GpuLoad = double.NaN; s.GpuWatts = double.NaN; s.GpuMhz = double.NaN; s.GpuMemUsed = double.NaN; s.GpuLimits = ulong.MaxValue; }
                if (Ram) ReadRam(s);
                // Serialize publication with shutdown.  This makes the stop flag and the
                // callback a single lifecycle decision: Dispose cannot begin shutdown
                // between the check and invoking a subscriber.
                lock (sync) {
                    if (!stop) {
                        last = s;
                        var h = Updated; if (h != null) { try { h(s); } catch { } }
                    }
                }
                if (stop) break;               // Dispose may have set wake before the Reset above; do not sleep through it
                wake.WaitOne(warm > 0 ? Math.Min(1000, intervalMs) : intervalMs);
                if (warm > 0) warm--;
            }
        }

        // ---- memory, asked for only while the overlay shows it
        public volatile bool Ram;
        [StructLayout(LayoutKind.Sequential)] struct MemoryStatus { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);
        static void ReadRam(SensorSnapshot s) {
            var m = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (!GlobalMemoryStatusEx(ref m) || m.TotalPhys == 0) return;
            s.RamTotal = m.TotalPhys / 1073741824.0;
            s.RamUsed = (m.TotalPhys - m.AvailPhys) / 1073741824.0;
        }

        /// <summary>Three readings, middle one wins. A temperature is worth acting on only if it is still there a
        /// moment later: about one reading a minute lands inside somebody else's burst of work (measured: 3 of 64
        /// samples at or above 90 while the floor was 55), and one of those was enough to drive the fans up and
        /// latch the thermal guard. Costs no extra reads and no extra wakeups, and a real climb is in all three
        /// within two ticks. Applied to the ACPI zone too, where it changes nothing.</summary>
        readonly double[] recent = new double[3];
        int recentCount;
        bool tempFromDriver;
        double Steady(double now) {
            if (double.IsNaN(now)) { recentCount = 0; return now; }
            recent[2] = recent[1];
            recent[1] = recent[0];
            recent[0] = now;
            if (recentCount < 3) { recentCount++; if (recentCount < 3) return now; }
            double a = recent[0], b = recent[1], c = recent[2];
            return Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
        }

        /// <summary>The hottest ACPI zone right now, in degrees C, or NaN: the same 283..398 K window the sensor
        /// loop applies, for the reports, so that the number they print is the number the panel would show.</summary>
        public static double AcpiZoneOnce() {
            double hot = double.NaN;
            try {
                var cat = new PerformanceCounterCategory("Thermal Zone Information");
                foreach (string n in cat.GetInstanceNames())
                    using (var pc = new PerformanceCounter("Thermal Zone Information", "Temperature", n, true)) { double k = pc.NextValue(); if (k >= 283 && k <= 398 && (double.IsNaN(hot) || k > hot)) hot = k; }
            } catch { }
            return double.IsNaN(hot) ? hot : Math.Round(hot - 273.15);
        }

        /// <summary>Every other tick while the GPU is busy; every 30 s once it has been idle three times running. Work
        /// that could be heating the GPU almost always shows on the CPU first, so a busy CPU brings the rate back at once.</summary>
        bool DueForGpu(SensorSnapshot s) {
            bool cpuBusy = cpuWork > 25;
            // With the window shut (the tray rates are 5 s and slower) nobody is watching the GPU numbers; only the
            // fan curve reads them, so a busy GPU is asked every 15 s at the most often (slower tray rates keep twice their
            // interval), well inside GpuStaleMs (45 s). A lag spike every 10 s while gaming was reported (#72); see
            // ReadNvml for what each read used to cost. The thermal guard never used the GPU, so it is unaffected.
            double want = gpuQuiet >= 3 && !cpuBusy ? GpuIdleMs : Math.Max(intervalMs >= 5000 ? GpuTrayMs : 4000, intervalMs * 2);
            // A benchmark wants a GPU reading a second. Only through NVML in process (about 10 ms a read on a held
            // session); nvidia-smi costs a process and an NVML init each time, which is the stutter #72 was about.
            // Not a quiet GPU: its session is closed after every quiet read, so each read would pay NVML's start-up again.
            // And not through nvidia-smi at all: a run on a machine without NVML keeps the tray's pace, or the run
            // would measure its own hitches.
            if (Bench) {
                if (nvmlLoaded && !nvmlGone) { if (gpuQuiet < 3) want = Math.Min(want, intervalMs - 100); }
                else want = Math.Max(want, GpuTrayMs);
            }
            // Asleep, the check below reads Windows' device record and does not wake it, so look often: a GPU that
            // wakes for a load is read within seconds instead of after the idle interval (#95).
            if (last != null && last.GpuAsleep) want = Math.Min(want, 4000);
            if ((DateTime.UtcNow - lastNv).TotalMilliseconds < want) return false;
            // Asking nvidia-smi anything wakes the GPU to answer, and a hybrid laptop's dGPU spends most of its day
            // asleep. One owner saw it pinned awake at 60-100 W idle. Asleep is also the answer: it is cool.
            // It cannot heat up while it sleeps, so its last reading stays good; without this it went stale and the
            // Home page showed an unknown GPU temperature on every hybrid laptop idling on the iGPU.
            // Its temperature stays good while it sleeps; its load, power, clock and limits do not: a GPU in D3 does nothing.
            // Good for the display only: it is the temperature it went to sleep at, not what it is now, and it cools from
            // there. Flagged so the fan curve does not hold the fans on it for hours after a game (#95).
            if (GpuAsleep()) { CloseNvml(); lastNv = DateTime.UtcNow; lock (sync) { if (last != null) { last.GpuAsleep = true; if (last.GpuRead != DateTime.MinValue) { last.GpuRead = DateTime.UtcNow; last.GpuLoad = 0; last.GpuWatts = 0; last.GpuMhz = double.NaN; last.GpuLimits = ulong.MaxValue; } } } return false; }
            return true;
        }

        // ---- the dGPU's power state, read from Windows' device record, which does not wake it
        string nvDevice;
        [StructLayout(LayoutKind.Sequential)] struct DevPropKey { public Guid Fmtid; public uint Pid; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint inst, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint inst, ref DevPropKey key, out uint type, byte[] buf, ref uint size, uint flags);
        /// <summary>True only when Windows says the NVIDIA adapter is in D3. Anything unreadable is "awake", so
        /// the worst this does is what it did before.</summary>
        bool GpuAsleep() {
            if (nvDevice == null) return false;
            try {
                uint inst;
                if (CM_Locate_DevNodeW(out inst, nvDevice, 0) != 0) return false;
                var key = new DevPropKey { Fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 32 };   // DEVPKEY_Device_PowerData
                var buf = new byte[64];
                uint type, size = (uint)buf.Length;
                if (CM_Get_DevNode_PropertyW(inst, ref key, out type, buf, ref size, 0) != 0 || size < 8) return false;
                return BitConverter.ToInt32(buf, 4) == 4;                                                             // PD_MostRecentPowerState: 4 = D3
            } catch { return false; }
        }
        void NoteGpuActivity(SensorSnapshot s) {
            bool busy = (!double.IsNaN(s.GpuLoad) && s.GpuLoad > 1) || (!double.IsNaN(s.GpuWatts) && s.GpuWatts >= 12);
            if (busy) gpuQuiet = 0;
            else if (gpuQuiet < 100) gpuQuiet++;
        }
        // The Energy Meter counter is an energy delta divided by the sampling window, so a short or missed window
        // reports a number the package cannot physically draw. Drop those, then average a few readings: a watt figure
        // that jumps 40 W between two glances reads as broken even when each sample is honest.
        double wattsAvg = double.NaN;
        static readonly double WattsCeiling = 200;
        readonly double[] recentWatts = new double[3];
        int recentWattsCount;
        bool wattsFromDriver;
        // Median of three, the same thing the die temperature does, instead of the running average this used to
        // keep. The average only rejected spikes above 60 W, so at idle a 25 W burst went straight in and then
        // decayed slowly, and the figure on screen sat well above what the machine was really drawing. A median
        // drops the burst outright and carries no lag from it.
        double Watts(double w) {
            if (w <= 0 || w > WattsCeiling) return wattsAvg;                       // nothing believable this time; keep what we had
            recentWatts[2] = recentWatts[1]; recentWatts[1] = recentWatts[0]; recentWatts[0] = w;
            if (recentWattsCount < 3) { recentWattsCount++; if (recentWattsCount < 3) { wattsAvg = w; return w; } }
            double x = recentWatts[0], y = recentWatts[1], z = recentWatts[2];
            wattsAvg = Math.Max(Math.Min(x, y), Math.Min(Math.Max(x, y), z));
            return wattsAvg;
        }
        // ---- NVML in process: the numbers nvidia-smi prints, without starting a process and an NVML init for each.
        // Measured on 8C58 (RTX, driver 58x): nvidia-smi takes ~650 ms a call, nearly all of it the NVML init it runs
        // every time, and a held NVML session answers the same four questions in ~10 ms. While a game runs that init
        // was happening every 10 s (#72). The session is held only while the GPU is busy, when it is awake anyway, and
        // shut as soon as it goes quiet or to sleep, so it never keeps an idle dGPU out of D3. nvml.dll is loaded by
        // full path first, so the DllImports below bind to that module: by name alone they would also take an
        // nvml.dll dropped beside Ohman.exe, in a process running as administrator. nvidia-smi stays the fallback.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
        [StructLayout(LayoutKind.Sequential)] struct NvmlUtil { public uint Gpu, Memory; }
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtil util);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr device, int type, out uint mhz);
        [StructLayout(LayoutKind.Sequential)] struct NvmlMemory { public ulong Total, Free, Used; }
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);
        // What is holding the clock back. The current name exists from NVML 12.2; older drivers only have the old one.
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCurrentClocksEventReasons")] static extern int nvmlClocksEventReasons(IntPtr device, out ulong reasons);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCurrentClocksThrottleReasons")] static extern int nvmlClocksThrottleReasons(IntPtr device, out ulong reasons);
        int reasonsCall;                              // 0 = try the new name, 1 = the old one, 2 = neither exists
        double lastGoodWatts = double.NaN;
        bool nvmlLoaded, nvmlGone;
        volatile bool nvmlOpen;
        int nvmlFail;
        IntPtr nvmlDev;

        void ReadGpu(SensorSnapshot s) {
            if (!nvmlGone && ReadNvml(s)) return;
            ReadNvidia(s);
        }
        bool ReadNvml(SensorSnapshot s) {
            try {
                if (!nvmlLoaded) {
                    string dll = null;
                    foreach (string p in new string[] { Path.Combine(Environment.SystemDirectory, "nvml.dll"), @"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll" })
                        if (File.Exists(p)) { dll = p; break; }
                    if (dll == null || LoadLibraryW(dll) == IntPtr.Zero) { nvmlGone = true; Log.Write("nvml not found; GPU stats through nvidia-smi"); return false; }
                    nvmlLoaded = true;
                    Log.Write("gpu stats: NVML in process (" + dll + ")");
                }
                if (!nvmlOpen) {
                    int rc = nvmlInit_v2();
                    if (rc != 0) throw new Exception("init rc " + rc);
                    nvmlOpen = true;
                    rc = nvmlDeviceGetHandleByIndex_v2(0, out nvmlDev);
                    if (rc != 0) throw new Exception("device rc " + rc);
                }
                uint t;
                int r = nvmlDeviceGetTemperature(nvmlDev, 0, out t);          // 0 = NVML_TEMPERATURE_GPU
                if (r != 0) throw new Exception("temperature rc " + r);
                if (t > 0 && t < 130) s.GpuTemp = t;
                NvmlUtil u; if (nvmlDeviceGetUtilizationRates(nvmlDev, out u) == 0 && u.Gpu <= 100) s.GpuLoad = u.Gpu;
                // The driver hands back the odd impossible figure (365.89 W, or 1.2 W under full load, about a third of
                // fast reads on one RTX 4070 Laptop; nvidia-smi prints the same). Those keep the last good number.
                uint mw;
                if (nvmlDeviceGetPowerUsage(nvmlDev, out mw) == 0) {
                    bool busy = !double.IsNaN(s.GpuLoad) && s.GpuLoad > 30;
                    if (mw < 250000 && !(busy && mw < 3000)) { s.GpuWatts = mw / 1000.0; lastGoodWatts = s.GpuWatts; }
                    else s.GpuWatts = lastGoodWatts;
                }
                if (reasonsCall < 2) {
                    ulong why = 0; int rr = -1;
                    try { rr = reasonsCall == 0 ? nvmlClocksEventReasons(nvmlDev, out why) : nvmlClocksThrottleReasons(nvmlDev, out why); }
                    catch (EntryPointNotFoundException) { reasonsCall++; }
                    if (rr == 0) s.GpuLimits = why;
                }
                uint mhz; if (nvmlDeviceGetClockInfo(nvmlDev, 0, out mhz) == 0 && mhz >= 100) s.GpuMhz = mhz;   // 0 = graphics clock
                NvmlMemory m; if (nvmlDeviceGetMemoryInfo(nvmlDev, out m) == 0 && m.Total > 0) { s.GpuMemUsed = m.Used / 1073741824.0; s.GpuMemTotal = m.Total / 1073741824.0; }
                nvmlFail = 0;
                return true;
            } catch (Exception ex) {
                CloseNvml();
                if (++nvmlFail >= 3) { nvmlGone = true; Log.Write("nvml off after " + nvmlFail + " failures (" + ex.Message + "); GPU stats through nvidia-smi"); }
                return false;
            }
        }
        void CloseNvml() {
            lastGoodWatts = double.NaN;                   // a figure from before the GPU went quiet is no stand-in for one after
            if (!nvmlOpen) return;
            nvmlOpen = false;
            try { nvmlShutdown(); } catch { }
        }

        void ReadNvidia(SensorSnapshot s) {
            try {
                var psi = new ProcessStartInfo(nvsmi, "--query-gpu=temperature.gpu,utilization.gpu,power.draw,clocks.gr --format=csv,noheader,nounits") {
                    CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(psi)) {
                    string line = null;
                    p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (line == null && e.Data != null) line = e.Data; };
                    p.ErrorDataReceived += delegate { };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(2500)) {
                        try { p.Kill(); } catch { }
                        p.WaitForExit(2000);
                        if (nvFail == 0) Log.Write("nvidia-smi query timed out");
                        nvFail++;
                        return;
                    }
                    p.WaitForExit();
                    if (string.IsNullOrEmpty(line)) { nvFail++; return; }
                    string[] parts = line.Split(',');
                    if (parts.Length != 4) { nvFail++; return; }             // a dropped field would shift the columns
                    double v;
                    if (double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && v < 130) s.GpuTemp = v;
                    if (double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 100) s.GpuLoad = v;
                    if (double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v < 250) s.GpuWatts = v;
                    if (double.TryParse(parts[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 100) s.GpuMhz = v;
                    nvFail = 0;
                }
            } catch (Exception ex) { nvFail++; if (nvFail == 5) Log.Write("nvidia-smi disabled: " + ex.Message); }
        }

        public void Dispose() {
            lock (sync) {
                if (disposed) return;
                disposed = true;
                stop = true;
                wake.Set();
            }
            // The worker owns all sensor reads.  Do not release its counters until it
            // has left Loop, otherwise a read already in progress can use a disposed
            // PerformanceCounter.  Updated callbacks run on this worker; a callback
            // that disposes Sensors is re-entrant on sync, so avoid joining ourselves.
            // Bounded: a read that hangs (a stuck WMI query, nvidia-smi taking its 4.5 s) must not hold up quitting.
            // Past the cap the thread is a background one and goes with the process.
            if (worker != null && worker != Thread.CurrentThread) worker.Join(3000);
            CloseNvml();
            try { for (int i = 0; i < thermals.Length; i++) { try { thermals[i].Dispose(); } catch { } } if (cpuTime != null) cpuTime.Dispose(); if (cpuUtil != null) cpuUtil.Dispose(); if (cpuFreq != null) cpuFreq.Dispose(); if (cpuPower != null) cpuPower.Dispose(); } catch { }
        }
    }
}
