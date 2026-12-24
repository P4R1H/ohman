// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman, Linux only: counting a game's frames for the overlay, from the outside. src\win\Frames.cs is the same class
// for Windows, where the graphics kernel says when a frame was handed over. Here the X server does: a game hands it
// each finished frame through the Present extension, and the server tells anyone who asks when that frame is done. So
// this asks. No launch option, nothing loaded into the game, no hook.
//
// What this is built on, read from the source:
//   * PresentSelectInput takes any window, not only the caller's own, and any number of programs may listen to one
//     (xorg-server 21.1, present/present_request.c and present_event.c: the window is looked up for DixGetAttrAccess).
//   * PresentCompleteNotify is a generic event: extension at byte 1, event type 1 at byte 8, kind at byte 10 (0 = a
//     frame, 1 = somebody only asked for the time), window at byte 16 (xorgproto, presentproto.h). Everything read
//     here is in the first 32 bytes, before the place where libxcb puts its own counter into longer events.
//
// Windows games under Wine and Proton, and most native ones, are X11 programs, on a Wayland desktop too (XWayland).
// What this cannot see: a game drawing straight to Wayland, and a driver that puts frames on the screen without
// telling the X server. For those MangoHud is asked, if the owner has it in the game with its control socket.
//
// UNTESTED with a real game. Tried against a real X server with a window that hands over frames at a known rate
// (ohman-probe frames-test).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ohman {

    /// <summary>Frames of one window at a time. Follow says which; no window and no pid stops the counting.</summary>
    sealed class FrameMeter : IDisposable {
        readonly object sync = new object();
        readonly FrameWindow frames = new FrameWindow(Stopwatch.Frequency);
        IntPtr window;
        int pid;
        bool on, disposed;
        long since;                                               // when this window was first followed
        PresentWatch watch;
        MangoHudSource hud;
        volatile int hudPid;                                      // whose rows are counted; 0 until the first one
        long hudRow;                                              // when the last one came

        /// <summary>Count this window's frames from here on. A window of zero is a game that is not an X11 window: only
        /// MangoHud can count that one. The counting exists only while there is something to count.</summary>
        public void Follow(IntPtr w, int process) {
            lock (sync) {
                if (disposed || (on && w == window && process == pid)) return;
                End();
                window = w; pid = process; on = true;
                since = Stopwatch.GetTimestamp();
                if (w != IntPtr.Zero) watch = new PresentWatch(w, frames);
            }
        }
        public void Leave() { lock (sync) { End(); on = false; window = IntPtr.Zero; pid = 0; } }
        void End() {
            if (watch != null) { watch.Stop(); watch = null; }
            if (hud != null) { hud.Row -= OnRow; hud.Dispose(); hud = null; }
            hudPid = 0;
            frames.Clear();
        }
        /// <summary>The X server cannot be asked, and MangoHud is not there either: there will be no frames.</summary>
        public bool Failed { get { lock (sync) return on && hud == null && (watch == null || watch.Failed); } }
        /// <summary>Asked for a good while and not told of one frame: this driver does not say. Not the same as a game
        /// that has stopped drawing for a moment.</summary>
        public bool Silent { get { lock (sync) return on && Waited(6) && (watch == null || watch.Seen == 0) && hudPid == 0; } }
        /// <summary>Where the frames come from, for the log and ohman-probe.</summary>
        public string Source { get { lock (sync) return !on ? "nothing" : hudPid != 0 ? "MangoHud" : watch != null && watch.Seen > 0 ? "the X server" : "nothing yet"; } }
        public string Why { get { lock (sync) return watch == null ? "" : watch.Why; } }
        bool Waited(int seconds) { return Stopwatch.GetTimestamp() - since > seconds * Stopwatch.Frequency; }

        public FrameWindow.Reading Read(bool low, int slices) {
            lock (sync) {
                // MangoHud writes a log while it is read, so it is the second choice, and only where the owner gave the
                // game its control socket. The X server gets a moment first.
                if (on && !disposed && hud == null && (watch == null || watch.Failed || (watch.Seen == 0 && Waited(3))) && MangoHud.Sockets().Count > 0) {
                    hud = new MangoHudSource(pid);                 // this game's, or with no window to go by the one that draws
                    hud.Row += OnRow;
                }
                if (hudPid != 0 && Stopwatch.GetTimestamp() - Interlocked.Read(ref hudRow) > 3 * Stopwatch.Frequency) hudPid = 0;    // closed: the next one to draw may take its place
            }
            return frames.Read(Stopwatch.GetTimestamp(), low, slices);
        }
        void OnRow(FrameRow r) {
            if (hudPid != r.Pid) { if (hudPid != 0) return; frames.Clear(); hudPid = r.Pid; }
            Interlocked.Exchange(ref hudRow, Stopwatch.GetTimestamp());
            frames.Add(r.Qpc);
        }
        public void Dispose() { lock (sync) { if (disposed) return; End(); on = false; disposed = true; } }
    }

    /// <summary>One window, and the windows inside it, watched on a connection and a thread of their own until Stop.
    /// The server forgets the whole thing when the connection closes.</summary>
    sealed class PresentWatch {
        const string Xcb = "libxcb.so.1", XcbPresent = "libxcb-present.so.0";
        [DllImport(Xcb)] static extern IntPtr xcb_connect(IntPtr display, IntPtr screen);
        [DllImport(Xcb)] static extern int xcb_connection_has_error(IntPtr c);
        [DllImport(Xcb)] static extern void xcb_disconnect(IntPtr c);
        [DllImport(Xcb)] static extern int xcb_get_file_descriptor(IntPtr c);
        [DllImport(Xcb)] static extern int xcb_flush(IntPtr c);
        [DllImport(Xcb)] static extern uint xcb_generate_id(IntPtr c);
        [DllImport(Xcb)] static extern IntPtr xcb_poll_for_event(IntPtr c);
        [DllImport(Xcb)] static extern IntPtr xcb_get_extension_data(IntPtr c, IntPtr ext);
        [DllImport(XcbPresent)] static extern uint xcb_present_query_version(IntPtr c, uint major, uint minor);
        [DllImport(XcbPresent)] static extern IntPtr xcb_present_query_version_reply(IntPtr c, uint cookie, IntPtr error);
        [DllImport(XcbPresent)] static extern uint xcb_present_select_input(IntPtr c, uint eid, uint window, uint mask);
        [DllImport("libc")] static extern void free(IntPtr p);

        readonly IntPtr top;
        readonly FrameWindow frames;
        readonly Dictionary<uint, uint> eids = new Dictionary<uint, uint>();      // window -> the id its events come under
        readonly Dictionary<uint, int> drew = new Dictionary<uint, int>();        // frames of each since the last look
        uint leader;                                                              // the window whose frames are the game's
        volatile bool stop, failed;
        volatile int seen;
        volatile string why = "";
        public bool Failed { get { return failed; } }
        public int Seen { get { return seen; } }
        public string Why { get { return why; } }

        public PresentWatch(IntPtr window, FrameWindow into) {
            top = window; frames = into;
            new Thread(Run) { IsBackground = true, Name = "overlay frames" }.Start();
        }
        public void Stop() { stop = true; }
        void Fail(string reason) { why = reason; failed = true; Log.Write("overlay: frames cannot be counted: " + reason); }

        void Run() {
            IntPtr c = IntPtr.Zero;
            try {
                c = xcb_connect(IntPtr.Zero, IntPtr.Zero);
                if (xcb_connection_has_error(c) != 0) { Fail("no X server"); return; }
                // xcb_query_extension_reply_t: present at 8, major_opcode at 9
                IntPtr ext = xcb_get_extension_data(c, NativeLibrary.GetExport(NativeLibrary.Load(XcbPresent), "xcb_present_id"));
                if (ext == IntPtr.Zero || Marshal.ReadByte(ext, 8) == 0) { Fail("the X server has no Present extension"); return; }
                byte major = Marshal.ReadByte(ext, 9);
                IntPtr version = xcb_present_query_version_reply(c, xcb_present_query_version(c, 1, 0), IntPtr.Zero);
                if (version == IntPtr.Zero) { Fail("the X server did not answer for Present"); return; }
                free(version);

                var pfd = new byte[8];                                            // struct pollfd: fd, events, revents
                Native.Put32(pfd, 0, (uint)xcb_get_file_descriptor(c));
                pfd[4] = 1;                                                       // POLLIN
                long next = 0;
                while (!stop) {
                    long now = Stopwatch.GetTimestamp();
                    if (now >= next) { next = now + 2 * Stopwatch.Frequency; Look(c); }
                    IntPtr ev;
                    while (!stop && (ev = xcb_poll_for_event(c)) != IntPtr.Zero) {
                        try { Take(ev, major); } finally { free(ev); }
                    }
                    if (xcb_connection_has_error(c) != 0) { Fail("the X server closed the connection"); return; }
                    if (!stop) Native.poll(pfd, new UIntPtr(1), 200);
                }
            } catch (Exception ex) { if (!stop) Fail(ex.Message); }              // a library that is not there, above all
            finally { if (c != IntPtr.Zero) xcb_disconnect(c); }
        }

        /// <summary>Listen to the window and to every window inside it: Wine draws a game into one of its own. New ones
        /// appear while a game starts, so this is asked again now and then. When more than one of them is handed frames
        /// (a launcher's page inside the game's window), the busiest is the game.</summary>
        void Look(IntPtr c) {
            uint best = leader; int most = 0;
            foreach (var kv in drew) if (kv.Value > most) { most = kv.Value; best = kv.Key; }
            drew.Clear();
            if (best != leader) { leader = best; frames.Clear(); }
            var now = new HashSet<uint>();
            foreach (IntPtr w in X11.Tree(top)) now.Add((uint)w.ToInt64());
            foreach (uint old in new List<uint>(eids.Keys)) if (!now.Contains(old)) eids.Remove(old);      // gone, and its listener with it
            foreach (uint w in now) {
                if (eids.ContainsKey(w)) continue;
                uint eid = xcb_generate_id(c);
                eids[w] = eid;
                xcb_present_select_input(c, eid, w, 2);                           // PresentCompleteNotifyMask. A window gone by now is an error event, and those are skipped
            }
            xcb_flush(c);
        }

        void Take(IntPtr ev, byte major) {
            if ((Marshal.ReadByte(ev, 0) & 0x7F) != 35 || Marshal.ReadByte(ev, 1) != major || Marshal.ReadInt16(ev, 8) != 1 || Marshal.ReadByte(ev, 10) != 0) return;
            uint w = (uint)Marshal.ReadInt32(ev, 16);
            int n;
            drew.TryGetValue(w, out n);
            drew[w] = n + 1;
            if (leader == 0) leader = w;
            if (w != leader || stop) return;
            seen++;
            // The time it arrived. The event has one of its own, but that is the refresh the frame was shown at: every
            // frame time would come out as a whole number of refreshes.
            frames.Add(Stopwatch.GetTimestamp());
        }
    }

    /// <summary>What is in front, as the overlay needs to know it.</summary>
    sealed class InFront {
        public IntPtr Window;
        public int Pid;
        public string Name = "", Class = "";                      // the program, and what its window calls itself
        public bool Full;                                         // the window says it is full screen, or it covers the whole of the X screen
        /// <summary>Nothing X11 is in front, on a desktop where that can still be a game (Wayland), and a game with MangoHud's
        /// control socket is running: that is the nearest thing to an answer there is.</summary>
        public bool Unseen;
        /// <summary>Something that may be a game. Inside a Flatpak the pid a window gives is not one of ours, so its class has a say too.</summary>
        public bool Could;

        public static InFront Look(Dictionary<int, string> stems) {
            var f = new InFront();
            if (!X11.Active(out f.Window, out f.Pid) || f.Window == IntPtr.Zero) {
                f.Window = IntPtr.Zero; f.Pid = 0;
                f.Unseen = f.Could = X11.Wayland && MangoHud.Sockets().Count > 0;
                return f;
            }
            f.Class = X11.Class(f.Window);
            f.Name = f.Pid > 0 ? Games.Stem(f.Pid, stems) : "";
            if (f.Name.Length == 0) f.Name = f.Class;
            string last = f.Class.Substring(f.Class.LastIndexOf('.') + 1);        // org.mozilla.firefox
            // gamescope is never the game to the benchmark, which looks for the one inside. Here its window is where the game is drawn.
            f.Could = f.Name.StartsWith("gamescope", StringComparison.OrdinalIgnoreCase) || (!Games.Denied(f.Name) && (last.Length == 0 || !Games.Denied(last)));
            f.Full = X11.HasState(f.Window, "_NET_WM_STATE_FULLSCREEN");
            if (!f.Full) {
                int x, y, w, h, sw, sh;
                f.Full = X11.Rect(f.Window, out x, out y, out w, out h) && X11.Screen(out sw, out sh) && w >= sw && h >= sh;
            }
            return f;
        }
        /// <summary>Started as a game: by Steam, or a Windows program under Wine. What is asked when frames cannot be counted
        /// and being full screen would not tell a game from a film.</summary>
        public bool Launched {
            get {
                if (Class.StartsWith("steam_app_", StringComparison.Ordinal) || Name.StartsWith("gamescope", StringComparison.OrdinalIgnoreCase)) return true;
                return Games.Known(Name) || (Pid > 0 && Games.Launched(Pid));
            }
        }
    }
}
