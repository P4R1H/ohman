// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Microsoft.Win32.SafeHandles;

namespace Ohman {
    // xwayland-satellite turns override-redirect windows into popups of another X window.
    // Give the panel a layer of its own instead. Only presentation changes: the game and
    // its frames are still found through X11. The connection lives only while visible.
    sealed class WaylandOverlay : IDisposable {
        public static bool OnNiri {
            get {
                if (IntPtr.Size != 8 || !BitConverter.IsLittleEndian ||
                    string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) return false;
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NIRI_SOCKET"))) return true;
                foreach (string desktop in (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':'))
                    if (desktop.Equals("niri", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        readonly OverlayPanel panel = new OverlayPanel();
        readonly List<nint> proxies = new List<nint>();
        readonly Dispatch dispatch;
        nint display, registry, compositor, shm, shell, surface, layer;
        bool configured, closed, painted, fullscreen;
        int spot = -1, size = -1, margin;
        public PixelRect ScreenBounds { get; private set; }

        public WaylandOverlay() { dispatch = Event; }

        void Open() {
            display = wl_display_connect(0);
            if (display == 0) throw new IOException("Cannot connect to Wayland");
            registry = Create(display, 1, Protocol.Registry, 0);
            Listen(registry);
            if (wl_display_roundtrip(display) < 0 || compositor == 0 || shm == 0 || shell == 0)
                throw new IOException("Wayland layer shell unavailable");

            surface = Create(compositor, 0, Protocol.Surface, 0);
            // Null output asks the compositor for the active monitor. Overlay layer (3)
            // is above fullscreen windows. Keyboard interactivity defaults to none.
            layer = Create(shell, 0, Protocol.Layer, 0, surface, 0, 3, Protocol.Name);
            Listen(layer);
            var empty = Create(compositor, 1, Protocol.Region, 0);
            Send(surface, 5, empty); // set_input_region
        }

        // wl_registry.global and zwlr_layer_surface_v1.configure / closed.
        int Event(nint implementation, nint target, uint opcode, nint message, nint args) {
            try {
                if (target == registry && opcode == 0) {
                    nint name = Marshal.ReadIntPtr(args, IntPtr.Size);
                    string type = Marshal.PtrToStringUTF8(name);
                    nint Bind(nint iface) => Create(registry, 0, iface, Marshal.ReadInt32(args), name, 1, 0);
                    if (type == "wl_compositor" && compositor == 0) compositor = Bind(Protocol.Compositor);
                    if (type == "wl_shm" && shm == 0) shm = Bind(Protocol.Shm);
                    if (type == "zwlr_layer_shell_v1" && shell == 0) shell = Bind(Protocol.Shell);
                } else if (target == layer) {
                    if (opcode == 0) {
                        Send(layer, 6, Marshal.ReadInt32(args)); // ack_configure
                        configured = true;
                    } else closed = true;
                }
            } catch { closed = true; } // never unwind through libwayland
            return 0;
        }

        public void Display(OverlayLook look, OverlayData data, Screen screen, bool game) {
            bool first = display == 0;
            if (first) { ScreenBounds = screen.Bounds; Open(); }
            else {
                var fd = new PollFd { fd = wl_display_get_fd(display), events = 1 };
                if (poll(ref fd, 1, 0) > 0 && wl_display_dispatch(display) < 0)
                    throw new IOException("Wayland disconnected");
                if (closed) throw new IOException("Layer surface closed");
            }

            bool changed = panel.Set(look, data);
            int m = Math.Max(8, (int)Math.Round(screen.Bounds.Height / screen.Scaling / 72));
            if (!changed && painted && look.Size == size && look.Spot == spot && m == margin && fullscreen == game) return;
            fullscreen = game;
            size = look.Size;
            spot = look.Spot;
            margin = m;
            double zoom = OverlayPanel.Scales[Math.Clamp(size, 0, 2)];
            // Detached from Avalonia's layout manager: invalidation of the child
            // alone won't resize the border when the preview adds the FPS graph.
            if (changed) panel.InvalidateMeasure();
            panel.Measure(Size.Infinity);
            panel.Arrange(new Rect(panel.DesiredSize));
            var pixels = new PixelSize((int)Math.Ceiling(panel.DesiredSize.Width * zoom),
                                       (int)Math.Ceiling(panel.DesiredSize.Height * zoom));
            int anchor = (spot < 3 ? 1 : 2) | (spot % 3 == 0 ? 4 : spot % 3 == 2 ? 8 : 0);
            Send(layer, 0, pixels.Width, pixels.Height);
            Send(layer, 1, anchor);
            Send(layer, 2, fullscreen ? -1 : 0); // ignore reserved desktop space over a game
            Send(layer, 3, m, m, m, m);
            if (first) {
                Send(surface, 6); // empty commit; no buffer until the first configure
                if (wl_display_roundtrip(display) < 0 || closed) throw new IOException("Layer setup failed");
            }
            if (!configured) return; // a delayed configure will be picked up next tick
            using var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * zoom, 96 * zoom));
            bitmap.Render(panel);
            Attach(bitmap);
            if (wl_display_flush(display) < 0) throw new IOException("Wayland commit failed");
            painted = true;
        }

        // One immutable shared-memory buffer per changed reading. After the commit the
        // compositor keeps its own reference, so we need neither a buffer queue nor a release timer.
        void Attach(RenderTargetBitmap bitmap) {
            var px = bitmap.PixelSize;
            int stride = checked(px.Width * 4), bytes = checked(stride * px.Height);
            using var file = new SafeFileHandle(memfd_create("ohman", 1), true);
            if (file.IsInvalid) throw new IOException("Cannot allocate overlay buffer");
            RandomAccess.SetLength(file, bytes);
            nint fd = file.DangerousGetHandle();
            nint address = mmap(0, bytes, 3, 1, fd.ToInt32(), 0);
            if (address == -1) throw new IOException("Cannot map overlay buffer");
            try {
                using var frame = new LockedFramebuffer(address, px, stride, bitmap.Dpi, PixelFormat.Bgra8888, null);
                bitmap.CopyPixels(frame, AlphaFormat.Premul);
            } finally { munmap(address, bytes); }
            nint pool = Create(shm, 0, Protocol.Pool, 0, fd, bytes);
            nint buffer = Create(pool, 0, Protocol.Buffer, 0, 0, px.Width, px.Height, stride, 0);
            Send(surface, 1, buffer, 0, 0);
            Send(surface, 2, 0, 0, px.Width, px.Height); // damage
            Send(surface, 6);
            Destroy(buffer, 0);
            Destroy(pool, 1);
            GC.KeepAlive(file);
        }

        public void Dispose() {
            foreach (var proxy in proxies) wl_proxy_destroy(proxy);
            proxies.Clear();
            if (display != 0) wl_display_disconnect(display);
            display = 0;
            GC.KeepAlive(dispatch);
        }

        nint Create(nint parent, uint opcode, nint iface, params nint[] args) {
            nint proxy = wl_proxy_marshal_array_flags(parent, opcode, iface, 1, 0, args);
            if (proxy == 0) throw new IOException("Wayland object creation failed");
            proxies.Add(proxy);
            return proxy;
        }
        void Listen(nint proxy) {
            if (wl_proxy_add_dispatcher(proxy, dispatch, 0, 0) != 0) throw new IOException("Wayland listener failed");
        }
        static void Send(nint proxy, uint opcode, params nint[] args) =>
            wl_proxy_marshal_array_flags(proxy, opcode, 0, 1, 0, args);
        void Destroy(nint proxy, uint opcode) {
            wl_proxy_marshal_array_flags(proxy, opcode, 0, 1, 1, null);
            proxies.Remove(proxy);
        }

        // Core interfaces come from libwayland. Only two extension interfaces are needed.
        // wl_argument is an eight-byte union on 64-bit Linux. All interfaces are bound at v1.
        static class Protocol {
            static readonly nint lib = NativeLibrary.Load(Client);
            static nint Core(string name) => NativeLibrary.GetExport(lib, "wl_" + name + "_interface");
            public static readonly nint Registry = Core("registry"), Compositor = Core("compositor"), Surface = Core("surface"),
                Region = Core("region"), Shm = Core("shm"), Pool = Core("shm_pool"), Buffer = Core("buffer");
            public static readonly nint Name = Marshal.StringToCoTaskMemUTF8("ohman-overlay");
            [StructLayout(LayoutKind.Sequential)]
            struct Message { public nint name, signature, types; }
            [StructLayout(LayoutKind.Sequential)]
            struct Interface { public nint name; public int version, methods; public nint requests; public int events; public nint replies; }
            static nint ArrayOf<T>(params T[] values) where T : struct {
                int stride = Marshal.SizeOf<T>();
                nint p = Marshal.AllocHGlobal(stride * values.Length);
                for (int i = 0; i < values.Length; ++i) Marshal.StructureToPtr(values[i], p + i * stride, false);
                return p;
            }
            static Message Msg(string name, string signature, params nint[] types) =>
                new Message { name = Marshal.StringToCoTaskMemUTF8(name), signature = Marshal.StringToCoTaskMemUTF8(signature),
                    types = ArrayOf(types.Length == 0 ? new nint[signature.Length] : types) };
            public static readonly nint Layer = ArrayOf(new Interface {
                name = Marshal.StringToCoTaskMemUTF8("zwlr_layer_surface_v1"), version = 1, methods = 8,
                requests = ArrayOf(Msg("set_size","uu"), Msg("set_anchor","u"), Msg("set_exclusive_zone","i"),
                    Msg("set_margin","iiii"), Msg("set_keyboard_interactivity","u"), Msg("get_popup","o"),
                    Msg("ack_configure","u"), Msg("destroy","")),
                events = 2, replies = ArrayOf(Msg("configure","uuu"), Msg("closed",""))
            });
            public static readonly nint Shell = ArrayOf(new Interface {
                name = Marshal.StringToCoTaskMemUTF8("zwlr_layer_shell_v1"), version = 1, methods = 1,
                requests = ArrayOf(Msg("get_layer_surface","no?ous",Layer,Surface,Core("output"),0,0))
            });
        }
        const string Client = "libwayland-client.so.0";
        delegate int Dispatch(nint implementation, nint target, uint opcode, nint message, nint args);
        [StructLayout(LayoutKind.Sequential)] struct PollFd { public int fd; public short events, revents; }
        [DllImport(Client)] static extern nint wl_display_connect(nint name);
        [DllImport(Client)] static extern void wl_display_disconnect(nint display);
        [DllImport(Client)] static extern int wl_display_get_fd(nint display);
        [DllImport(Client)] static extern int wl_display_roundtrip(nint display);
        [DllImport(Client)] static extern int wl_display_dispatch(nint display);
        [DllImport(Client)] static extern int wl_display_flush(nint display);
        [DllImport(Client)] static extern void wl_proxy_destroy(nint proxy);
        [DllImport(Client)] static extern int wl_proxy_add_dispatcher(nint proxy, Dispatch dispatch, nint implementation, nint data);
        [DllImport(Client)] static extern nint wl_proxy_marshal_array_flags(nint proxy, uint opcode, nint iface, uint version, uint flags, [In] nint[] args);
        [DllImport("libc")] static extern int poll(ref PollFd fd, nuint count, int timeout);
        [DllImport("libc")] static extern int memfd_create(string name, uint flags);
        [DllImport("libc")] static extern nint mmap(nint address, nint length, int prot, int flags, int fd, long offset);
        [DllImport("libc")] static extern int munmap(nint address, nint length);
    }
}
