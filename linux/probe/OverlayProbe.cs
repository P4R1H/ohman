// SPDX-License-Identifier: GPL-3.0-or-later
// ohman-probe, the overlay's part: what can be tried of it from a terminal.
//
//   ohman-probe overlay-watch [SECONDS]   what the overlay goes by, once a second: what is in front, whether it could
//                                         be a game, and how many frames a second are counted and by whom. Start
//                                         it, switch to the game, come back. Prints no window titles and no paths.
//   ohman-probe frames-test [SECONDS] [--game]
//                                         a window that hands the X server 60 frames a second, and the overlay's own
//                                         frame counter pointed at it from another connection. Fails if the two do
//                                         not agree. --game: only the window, full screen, to put the overlay over.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Ohman {
    public static partial class Program {
        static int OverlayWatch(List<string> a) {
            int seconds = a.Count > 1 ? int.Parse(a[1], CultureInfo.InvariantCulture) : 30;
            Console.WriteLine("Ohman probe " + Version + ": the overlay · " + (X11.Wayland ? "Wayland" : "X11") + " · desktop " + (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "?")
                + " · NVIDIA driver " + (Host.ReadText("/sys/module/nvidia/version") is string v && v.Length > 0 ? v : "none"));
            var stems = new Dictionary<int, string>();
            using (var meter = new FrameMeter()) {
                for (int i = 0; i < seconds; i++) {
                    InFront f = InFront.Look(stems);
                    if (f.Could) meter.Follow(f.Window, f.Pid); else meter.Leave();
                    Thread.Sleep(1000);
                    FrameWindow.Reading r = meter.Read(true, 0);
                    Console.WriteLine("  " + (i + 1) + " s: " + (f.Window == IntPtr.Zero ? (f.Unseen ? "no X11 window in front, a game with MangoHud is running" : "no X11 window in front")
                            : (f.Name.Length > 0 ? f.Name : "?") + " [" + f.Class + "]" + (f.Full ? " full screen" : "") + (f.Could ? "" : " · not a game")
                            + (f.Could && f.Launched ? " · started as one" : ""))
                        + (f.Could ? " · " + r.Fps.ToString("0.0", CultureInfo.InvariantCulture) + " fps from " + meter.Source + (meter.Failed ? " · cannot count: " + meter.Why : meter.Silent ? " · silent" : "") : ""));
                }
            }
            return 0;
        }

        // ---------- a window with a known frame rate ----------
        [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport("libX11.so.6")] static extern IntPtr XDefaultRootWindow(IntPtr dpy);
        [DllImport("libX11.so.6")] static extern int XDefaultDepth(IntPtr dpy, int screen);
        [DllImport("libX11.so.6")] static extern int XDefaultScreen(IntPtr dpy);
        [DllImport("libX11.so.6")] static extern IntPtr XCreateSimpleWindow(IntPtr dpy, IntPtr parent, int x, int y, uint w, uint h, uint border, UIntPtr borderColor, UIntPtr background);
        [DllImport("libX11.so.6")] static extern IntPtr XCreatePixmap(IntPtr dpy, IntPtr d, uint w, uint h, uint depth);
        [DllImport("libX11.so.6")] static extern IntPtr XDefaultGC(IntPtr dpy, int screen);
        [DllImport("libX11.so.6")] static extern int XSetForeground(IntPtr dpy, IntPtr gc, UIntPtr color);
        [DllImport("libX11.so.6")] static extern int XFillRectangle(IntPtr dpy, IntPtr d, IntPtr gc, int x, int y, uint w, uint h);
        [DllImport("libX11.so.6")] static extern int XMapWindow(IntPtr dpy, IntPtr w);
        [DllImport("libX11.so.6")] static extern int XSync(IntPtr dpy, int discard);
        [DllImport("libX11.so.6")] static extern int XCloseDisplay(IntPtr dpy);
        [DllImport("libX11.so.6")] static extern IntPtr XInternAtom(IntPtr dpy, [MarshalAs(UnmanagedType.LPStr)] string name, int onlyIfExists);
        [DllImport("libX11.so.6")] static extern int XChangeProperty(IntPtr dpy, IntPtr w, IntPtr prop, IntPtr type, int format, int mode, IntPtr[] data, int count);
        [DllImport("libxcb.so.1")] static extern IntPtr xcb_connect(IntPtr display, IntPtr screen);
        [DllImport("libxcb.so.1")] static extern int xcb_connection_has_error(IntPtr c);
        [DllImport("libxcb.so.1")] static extern int xcb_flush(IntPtr c);
        [DllImport("libxcb.so.1")] static extern void xcb_disconnect(IntPtr c);
        [DllImport("libxcb-present.so.0")] static extern uint xcb_present_pixmap(IntPtr c, uint window, uint pixmap, uint serial, uint valid, uint update, short xOff, short yOff,
            uint crtc, uint waitFence, uint idleFence, uint options, ulong msc, ulong divisor, ulong remainder, uint notifies, IntPtr list);

        static int FramesTest(List<string> a) {
            bool game = a.Contains("--game");
            a.Remove("--game");
            int seconds = a.Count > 1 ? int.Parse(a[1], CultureInfo.InvariantCulture) : 6;
            const double want = 60;
            IntPtr dpy = XOpenDisplay(IntPtr.Zero);
            if (dpy == IntPtr.Zero) { Console.Error.WriteLine("no X server to try this on"); return 2; }
            int screen = XDefaultScreen(dpy), sw, sh;
            uint w = 640, h = 360;
            if (game && X11.Screen(out sw, out sh)) { w = (uint)sw; h = (uint)sh; }
            // The frames go into a window inside the window, where Wine puts a game's.
            IntPtr top = XCreateSimpleWindow(dpy, XDefaultRootWindow(dpy), 0, 0, w, h, 0, UIntPtr.Zero, UIntPtr.Zero);
            IntPtr win = XCreateSimpleWindow(dpy, top, 0, 0, w, h, 0, UIntPtr.Zero, UIntPtr.Zero);
            XChangeProperty(dpy, top, XInternAtom(dpy, "_NET_WM_PID", 0), new IntPtr(6) /* CARDINAL */, 32, 0, new[] { new IntPtr(Environment.ProcessId) }, 1);
            if (game) XChangeProperty(dpy, top, XInternAtom(dpy, "_NET_WM_STATE", 0), new IntPtr(4) /* ATOM */, 32, 0, new[] { XInternAtom(dpy, "_NET_WM_STATE_FULLSCREEN", 0) }, 1);
            IntPtr gc = XDefaultGC(dpy, screen);
            var frame = new IntPtr[3];
            uint[] colors = { 0x24303C, 0x26333F, 0x283642 };
            for (int i = 0; i < 3; i++) {
                frame[i] = XCreatePixmap(dpy, win, w, h, (uint)XDefaultDepth(dpy, screen));
                XSetForeground(dpy, gc, new UIntPtr(colors[i]));
                XFillRectangle(dpy, frame[i], gc, 0, 0, w, h);
            }
            XMapWindow(dpy, win); XMapWindow(dpy, top);
            XSync(dpy, 0);
            IntPtr c = xcb_connect(IntPtr.Zero, IntPtr.Zero);
            if (xcb_connection_has_error(c) != 0) { Console.Error.WriteLine("no X server for xcb"); return 2; }
            Thread.Sleep(300);
            var meter = game ? null : new FrameMeter();
            if (meter != null) meter.Follow(top, Environment.ProcessId);
            var clock = Stopwatch.StartNew();
            uint sent = 0;
            while (clock.Elapsed.TotalSeconds < seconds) {
                xcb_present_pixmap(c, (uint)win.ToInt64(), (uint)frame[sent % 3].ToInt64(), sent, 0, 0, 0, 0, 0, 0, 0, 1 /* PresentOptionAsync */, 0, 0, 0, 0, IntPtr.Zero);
                xcb_flush(c);
                sent++;
                double due = sent / want - clock.Elapsed.TotalSeconds;
                if (due > 0) Thread.Sleep((int)Math.Ceiling(due * 1000));
            }
            int rc = 0;
            if (meter != null) {
                failures = 0;
                FrameWindow.Reading r = meter.Read(false, 0);
                double made = sent / clock.Elapsed.TotalSeconds;
                string detail = r.Fps.ToString("0.0", CultureInfo.InvariantCulture) + " fps counted, " + made.ToString("0.0", CultureInfo.InvariantCulture) + " handed over, from " + meter.Source + (meter.Why.Length > 0 ? " (" + meter.Why + ")" : "");
                Check("overlay: another program's frames are counted as they are made", Math.Abs(r.Fps - made) < made * 0.15, detail);
                meter.Follow(XDefaultRootWindow(dpy), 0);
                meter.Leave();
                Check("overlay: no numbers once nothing is followed", meter.Read(false, 0).Fps == 0 && meter.Source == "nothing", "");
                meter.Dispose();
                rc = failures == 0 ? 0 : 1;
            }
            xcb_disconnect(c);
            XCloseDisplay(dpy);
            return rc;
        }
    }
}
