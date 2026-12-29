// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Windows only: counting a game's frames for the overlay, from the outside. Windows' graphics kernel writes
// one trace event for every frame any program hands it, and this listens to those: no download, nothing loaded into
// the game, no hook, so there is nothing for an anti-cheat to object to.
//
// Which event to listen for, and the kernel-side filter that keeps every other one away, were worked out by G-Helper
// (github.com/seerge/g-helper, app/Overlay/EtwFpsMonitor.cs, GPL-3.0). Thank you. The benchmark stays with
// PresentMon, which can tell a shown frame from a dropped one; the overlay needs a number a second and to cost nothing.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ohman {

    /// <summary>Frames of one process at a time. Follow(pid) says which, 0 stops the counting. Needs administrator.</summary>
    sealed class FrameMeter : IDisposable {
        public const string Session = "OhmanFrames";

        // Windows 11: DxgKrnl's Present_Info, once a frame for DirectX, Vulkan and OpenGL alike. Windows 10 does not have
        // it: there DXGI's own Present counts, and the kernel's flip for the games that never go through DXGI.
        static readonly bool Eleven = Environment.OSVersion.Version.Build >= 22000;
        static Guid DxgKrnl = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D"), Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        const ushort PresentInfo = 184, DxgiPresent = 42;
        const ulong PresentKeyword = 0x0000000008000000, FlipKeyword = 0x0000040000000000;
        const int FlipTask = 14;

        [StructLayout(LayoutKind.Sequential)]
        struct EventHeader {
            public ushort Size, HeaderType, Flags, Property;
            public uint ThreadId, ProcessId;
            public long TimeStamp;
            public Guid Provider;
            public ushort Id;
            public byte Version, Channel, Level, Opcode;
            public ushort Task;
            public ulong Keyword;
        }
        delegate void RecordCallback(ref EventHeader e);          // the record starts with its header, and the header is all this reads
        // EVENT_TRACE_LOGFILEW at its x64 offsets
        [StructLayout(LayoutKind.Explicit, Size = 448)]
        struct LogFile {
            [FieldOffset(8)] public IntPtr LoggerName;
            [FieldOffset(28)] public uint Mode;
            [FieldOffset(424)] public IntPtr Callback;
        }
        [StructLayout(LayoutKind.Sequential)] struct Filter { public ulong Ptr; public uint Size, Type; }
        [StructLayout(LayoutKind.Sequential)] struct EnableParams { public uint Version, Property, Flags; public Guid Source; public IntPtr Filters; public uint Count; }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong session, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong session, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong session, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTraceW(ref LogFile log);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong handle);

        readonly object sync = new object();
        readonly FrameWindow frames = new FrameWindow(Stopwatch.Frequency);
        readonly RecordCallback callback;                         // held for as long as the trace can call it
        ulong session;
        int generation, flushError, empty, events;
        int? readerExit;
        bool hadRate, gapLogged, retried;
        volatile int pid;
        volatile bool sawDxgi;
        volatile bool failed;
        bool disposed;
        public FrameMeter() { callback = OnRecord; }

        /// <summary>Count this process's frames from here on; 0 for none. The session exists only while there is a process
        /// to count: with no game in front nothing is traced at all.</summary>
        public void Follow(int target) {
            lock (sync) {
                if (disposed || target == pid) return;
                pid = target;
                sawDxgi = false;
                if (retried) failed = false;          // an interrupted reader gets a fresh start with another game
                hadRate = gapLogged = retried = false;
                empty = events = flushError = 0;
                frames.Clear();
                if (target == 0) End();
                else if (session == 0 && !failed) Begin();
            }
        }
        public int Pid { get { return pid; } }
        /// <summary>Windows would not start the counting: there will be no frames, whatever is in front.</summary>
        public bool Failed { get { return failed; } }

        void Begin() {
            Etw.Stop(Session, true);                              // left behind by an Ohman that was killed
            IntPtr props = Props();
            try {
                int rc = StartTraceW(out session, Session, props);
                if (rc != 0) { session = 0; failed = true; Log.Write("overlay: frame counting is not available, StartTrace returned " + rc); return; }
            } finally { Marshal.FreeHGlobal(props); }
            int en;
            if (Eleven) {
                en = Enable(ref DxgKrnl, PresentKeyword, PresentInfo);
            } else {
                en = Enable(ref Dxgi, 0, DxgiPresent);
                EnableTraceEx2(session, ref DxgKrnl, 1, 4, FlipKeyword, 0, 0, IntPtr.Zero);
            }
            if (en != 0) { failed = true; Log.Write("overlay: frame counting is not available, EnableTrace returned " + en); End(); return; }
            var log = new LogFile { Mode = 0x100 | 0x10000000 | 0x1000, Callback = Marshal.GetFunctionPointerForDelegate(callback) };   // REAL_TIME | EVENT_RECORD | RAW_TIMESTAMP
            log.LoggerName = Marshal.StringToHGlobalUni(Session);
            ulong trace;
            try { trace = OpenTraceW(ref log); } finally { Marshal.FreeHGlobal(log.LoggerName); }
            if (trace == ulong.MaxValue) { failed = true; Log.Write("overlay: OpenTrace error " + Marshal.GetLastWin32Error()); End(); return; }
            // A reader can end while its session is still alive. A previous reader closing
            // after a switch must never tear down its replacement.
            int run = ++generation;
            readerExit = null;
            new Thread(delegate() {
                int rc;
                try { rc = ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero); }
                finally { CloseTrace(trace); }
                lock (sync) if (run == generation && session != 0) readerExit = rc;
            }) { IsBackground = true, Name = "overlay frames" }.Start();
        }
        void End() {
            if (session == 0) return;
            Control(1);
            session = 0;
        }
        /// <summary>Turn a provider on for one event id, filtered inside the kernel so nothing else is ever written.</summary>
        int Enable(ref Guid provider, ulong keyword, ushort id) {
            IntPtr ids = Marshal.AllocHGlobal(8), filter = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Filter))), pars = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(EnableParams)));
            try {
                Marshal.WriteByte(ids, 0, 1); Marshal.WriteByte(ids, 1, 0); Marshal.WriteInt16(ids, 2, 1); Marshal.WriteInt16(ids, 4, (short)id);   // EVENT_FILTER_EVENT_ID: in, reserved, one id
                Marshal.StructureToPtr(new Filter { Ptr = (ulong)ids.ToInt64(), Size = 6, Type = 0x80000200 }, filter, false);                      // EVENT_FILTER_TYPE_EVENT_ID
                Marshal.StructureToPtr(new EnableParams { Version = 2, Filters = filter, Count = 1 }, pars, false);
                int rc = EnableTraceEx2(session, ref provider, 1, 4, keyword, 0, 0, pars);
                return rc == 0 ? 0 : EnableTraceEx2(session, ref provider, 1, 4, keyword, 0, 0, IntPtr.Zero);      // no filter: more events, same count
            } finally { Marshal.FreeHGlobal(pars); Marshal.FreeHGlobal(filter); Marshal.FreeHGlobal(ids); }
        }
        const int PropsSize = 120, NameBytes = 2048;              // sizeof(EVENT_TRACE_PROPERTIES) on x64, then room for the name
        static IntPtr Props() {
            int size = PropsSize + NameBytes;
            IntPtr p = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt32(p, 0, size);                       // Wnode.BufferSize
            Marshal.WriteInt32(p, 40, 1);                         // Wnode.ClientContext: stamp with the performance counter
            Marshal.WriteInt32(p, 44, 0x00020000);                // Wnode.Flags: WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 16);                        // BufferSize, KB
            Marshal.WriteInt32(p, 52, 16);                        // MinimumBuffers
            Marshal.WriteInt32(p, 56, 64);                        // MaximumBuffers
            Marshal.WriteInt32(p, 64, 0x100);                     // LogFileMode: EVENT_TRACE_REAL_TIME_MODE
            Marshal.WriteInt32(p, 116, PropsSize);                // LoggerNameOffset
            return p;
        }
        int Control(uint code) {
            IntPtr p = Props();
            try { return ControlTraceW(0, Session, p, code); } finally { Marshal.FreeHGlobal(p); }      // by name: once a session has ended, Windows may give its handle to somebody else's
        }

        void OnRecord(ref EventHeader e) {
            if ((int)e.ProcessId != pid || pid == 0) return;
            if (Eleven) { if (e.Id != PresentInfo) return; }
            else if (e.Provider == Dxgi) { if (e.Id != DxgiPresent) return; sawDxgi = true; }
            else if (sawDxgi || e.Task != FlipTask || e.Opcode != 1) return;
            frames.Add(e.TimeStamp);
            Interlocked.Increment(ref events);
        }

        /// <summary>The numbers now. Blocks for a few hundredths of a second, so never on the UI thread: Windows hands
        /// trace events over when a buffer fills, so the newest are asked for first.</summary>
        public FrameWindow.Reading Read(bool low, int slices) {
            int target, run;
            bool checkAgain;
            lock (sync) {
                if (session == 0) return new FrameWindow.Reading();
                target = pid;
                run = generation;
                checkAgain = hadRate && empty == 0;
                int rc = Control(3);                              // flush
                // Somebody else ended the session (a tool that clears them up, another Ohman): start it again.
                if (rc == 4201 || readerExit.HasValue) {
                    Log.Write("overlay: frames stopped, flush " + rc + ", reader " + (readerExit.HasValue ? readerExit.Value.ToString() : "running"));
                    if (rc == 4201) session = 0; else End();
                    frames.Clear();
                    if (retried) failed = true;
                    else if (pid != 0 && !failed) { retried = true; Begin(); }
                    return new FrameWindow.Reading();
                }
                if (rc != 0 && rc != flushError) Log.Write("overlay: frames flush returned " + rc);
                flushError = rc;
            }
            Thread.Sleep(30);
            var r = frames.Read(Stopwatch.GetTimestamp(), low, slices);
            // #229: ETW delivers flushed events asynchronously. Give a late buffer one more
            // chance on the first gap, without ever displaying an old rate in its place.
            if (checkAgain && r.Fps == 0) {
                Thread.Sleep(90);
                r = frames.Read(Stopwatch.GetTimestamp(), low, slices);
            }
            lock (sync) {
                if (run != generation || target != pid || disposed) return new FrameWindow.Reading();
                if (r.Fps > 0) { empty = 0; hadRate = true; retried = false; }
                else if (++empty >= 3 && !gapLogged) {
                    gapLogged = true;
                    Log.Write("overlay: frames " + (hadRate ? "lost" : "unavailable") + ", source " +
                        (Eleven ? "Present_Info" : sawDxgi ? "DXGI" : "Flip") + ", game events " + events + ", flush " + flushError);
                }
            }
            return r;
        }
        public void Dispose() { lock (sync) { disposed = true; pid = 0; End(); } }
    }
}
