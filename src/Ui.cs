// SPDX-License-Identifier: GPL-3.0-or-later
// Ohman: WPF main window (layout in the embedded Ui.xaml): a rail on the left with Home, Fans, Keyboard, Benchmark
// (built in code, BenchUi.cs) and Settings, one page visible at a time; the window morphs to each page's size. Also the tray icon, hotkeys and the
// live readouts. Every size and colour here comes from the panel design.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WPath = System.Windows.Shapes.Path;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace Ohman {


    public sealed class MainWindow : Window {
        enum Page { Home = 0, Fans = 1, Keyboard = 2, Settings = 3, Bench = 4, Overlay = 5, Battery = 6 }
        const double RailW = 62, PageW = 398, KbdPageW = 638, SettingsH = 640;

        Osd osd;
        public void Flash(string title, string detail, int modeIndex) {
            if (osd == null) osd = new Osd();
            string[] paths = { LEAF, SCALE, BOLT, FLAME };
            osd.Flash(title, detail, modeIndex >= 0 ? Ui.ModeColor(modeIndex) : Ui.Accent.Color, modeIndex >= 0 ? paths[modeIndex] : FAN);
        }
        const string FAN = "M12 12 C9.6 8.4 8.4 5 10.3 2 C14.6 2.4 15.9 6.6 12 9 M12 12 C15.3 13.2 17.6 16.2 16.6 19.6 C12.5 20.6 9.4 17.6 12 15 M12 12 C11.1 15.4 8 17.8 4.6 16.4 C4 12.2 7.2 9.8 12 9";
        const string LEAF = "M4 20 C4 11 10 4 20 4 C20 13 14 20 4 20 Z M4 20 L13 11";
        const string SCALE = "M12 3 L12 21 M8 21 L16 21 M4 7 L20 7 M4 7 L1.5 13 A2.5 2 0 0 0 6.5 13 Z M20 7 L17.5 13 A2.5 2 0 0 0 22.5 13 Z";
        const string BOLT = "M13 2 L4 14 L11 14 L10 22 L20 9 L13 9 Z";
        const string FLAME = "M12 21 C8 21 5.5 18.2 5.5 14.6 C5.5 10.6 9.4 8.8 9.8 3 C13.4 4.8 14.6 7.6 14.4 10.2 C15.3 9.7 15.9 8.9 16.1 7.8 C17.8 9.6 18.5 12 18.5 14.4 C18.5 18.2 16 21 12 21 Z";
        const string ICO_HOME_RING = "M12 3.5 A8.5 8.5 0 1 0 12 20.5 A8.5 8.5 0 1 0 12 3.5 Z";
        const string ICO_HOME_DOT = "M12 8.6 A3.4 3.4 0 1 0 12 15.4 A3.4 3.4 0 1 0 12 8.6 Z";
        const string ICO_UPDATE = "M12 4 V14.2 M7.6 10.2 L12 14.8 L16.4 10.2 M4.6 19 H19.4";
        const string ICO_FANS = "M11.00 8.90 C8.00 7.20 7.60 3.20 11.20 2.30 C15.40 1.60 18.60 4.20 18.40 8.00 C16.40 6.90 13.60 7.20 12.60 8.80 C12.10 8.70 11.50 8.70 11.00 8.90 Z M15.18 12.68 C18.16 10.94 21.82 12.59 20.80 16.16 C19.31 20.14 15.45 21.62 12.26 19.54 C14.22 18.36 15.36 15.79 14.47 14.12 C14.81 13.74 15.11 13.22 15.18 12.68 Z M9.82 14.42 C9.84 17.86 6.58 20.21 4.00 17.54 C1.29 14.26 1.95 10.18 5.34 8.46 C5.38 10.74 7.04 13.01 8.93 13.08 C9.09 13.56 9.39 14.08 9.82 14.42 Z", ICO_FANS_DOT = "M12 10 A2 2 0 1 0 12 14 A2 2 0 1 0 12 10 Z";
        const string ICO_BENCH = "M4.2 17.5 A8.5 8.5 0 1 1 19.8 17.5 M12 13.5 L16.2 9.3", ICO_BENCH_DOT = "M12 12 A1.5 1.5 0 1 0 12 15 A1.5 1.5 0 1 0 12 12 Z";
        const string ICO_OVERLAY_TOP = "M12 2.6 L21.8 8.6 L12 14.6 L2.2 8.6 Z", ICO_OVERLAY_UNDER = "M3.2 14.4 L12 19.5 L20.8 14.4";
        static readonly Geometry OverlaySolid = MakeOverlaySolid();      // the rail's icon as one filled shape, for the flash
        static Geometry MakeOverlaySolid() {
            var g = new GeometryGroup { FillRule = FillRule.Nonzero };
            g.Children.Add(Geometry.Parse(ICO_OVERLAY_TOP));
            g.Children.Add(Geometry.Parse(ICO_OVERLAY_UNDER).GetWidenedPathGeometry(new Pen(Brushes.Black, 2.13) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }));
            g.Freeze();
            return g;
        }
        const string ICO_KBD = "M2.5 8 A2.5 2.5 0 0 1 5 5.5 H19 A2.5 2.5 0 0 1 21.5 8 V16 A2.5 2.5 0 0 1 19 18.5 H5 A2.5 2.5 0 0 1 2.5 16 Z M6.8 9.9 H6.81 M10.3 9.9 H10.31 M13.7 9.9 H13.71 M17.2 9.9 H17.21 M6.8 14.1 H6.81 M10.3 14.1 H13.7 M17.2 14.1 H17.21";
        const string ICO_BATTERY = "M3 8.5 A2 2 0 0 1 5 6.5 H17 A2 2 0 0 1 19 8.5 V15.5 A2 2 0 0 1 17 17.5 H5 A2 2 0 0 1 3 15.5 Z M21 10.2 V13.8";
        const string ICO_BATTERY_FILL = "M6 9.5 H13 V14.5 H6 Z";

        readonly Engine E;
        readonly Sensors sensors;
        readonly string screenshotPath;
        readonly bool openSettings;
        FrameworkElement root;
        Grid pageHost;
        ScrollViewer scroll;
        readonly FrameworkElement[] pages = new FrameworkElement[7];
        Page cur = Page.Home;
        bool pageShown;
        readonly NavBtn[] nav = new NavBtn[7];
        // battery (lazy read-only BIOS telemetry)
        BatteryPage batteryPage;
        DateTime batteryReadAt = DateTime.MinValue;
        bool batteryReading, batteryOnBattery;
        // benchmark
        Bench bench;
        BenchPage benchPage;
        BenchPill pill;
        // in-game overlay
        OverlayHost overlay;
        OverlayPage overlayPage;
        DispatcherTimer overlaySave;
        SensorSnapshot lastSensors = new SensorSnapshot();
        Border railPill;
        TranslateTransform railPillT;
        Canvas railCanvas;
        FrameworkElement rail, logoHost;
        StackPanel navBottom;
        ColorSource accentSrc;
        SolidColorBrush accent;
        // home
        TextBlock txtHomeTitle, txtHomeStatus, subCpu, subGpu, txtPower, txtFoot, txtFootRight, txtLightSub, txtErr, txtInfo, btnSupport, btnReset;
        Run bigCpu, bigGpu, bigFan1, bigFan2;
        FrameworkElement demoBadge, errBanner, infoBanner, powerRow, lightRow;
        Border miniHost, infoClose;
        Ellipse dotHb;
        Seg modeSeg;
        LinkSeg fanLinks;
        Slider slPower;
        // fans
        Seg fanSeg, stopAfterSeg;
        TextBlock txtFansStatus, txtCurveTitle, txtCurveHint, txtFan1, txtFan2, txtFanApplied, txtFanRight, btnFanAction, txtFloor, txtRamp, txtGuardNote;
        TextBlock maxFan1Sub, maxFan2Sub, maxTempSub, maxMinsSub, manSub1, manSub2;
        Run maxFan1, maxFan2, maxTemp, maxMins, maxMinsUnit, manPct1, manPct2;
        FrameworkElement curveBlock, maxBlock, manualBlock, optsAuto, optsCurve, optsMax, optsManual;
        Border curveWhichHost;
        LinkSeg curveWhich;
        CurveView curveView;
        Slider slFan1, slFan2, slFloor, slRamp;
        ToggleButton tgLink, tgEcoCool2, tgMaxCool, tgManualLink;
        bool curveGpu;
        // keyboard
        LinkSeg kbdModes;
        Seg granSeg;
        Border kbdHost, hexChip;
        TextBlock txtKbdStatus, txtKeySel, txtSpeed, txtLevel, txtLevel2, txtKbdInfo, btnWinLighting;
        FrameworkElement selectRow, colorEditor, effectEditor, kbdInfo, levelInline;
        Slider slSpeed, slLevel, slLevel2;
        TextBox txtHex;
        StripPicker hueBar, shadeBar;
        KeyboardView kbdMini, kbdBig;
        DispatcherTimer colorDebounce, levelDebounce, speedDebounce, floorDebounce;
        bool miniNeedsFrame;
        string gran = "Zone";
        Rgb curColor;
        bool hexTyping;
        // settings
        Seg keySeg, gfxSeg, hzSeg, gpuSeg, pollSeg, langSeg, trayStyle;
        FrameworkElement btnStar;
        readonly Dictionary<object, string[]> xamlOrig = new Dictionary<object, string[]>();
        readonly Dictionary<object, string[]> xamlTips = new Dictionary<object, string[]>();
        TextBlock txtMachine, txtKeyInfo, txtGfxSub, txtGpuSub, txtDiag, txtUpdate, txtUpdateTitle, btnLearn, btnUpdate, btnDiag, btnLog, btnExit;
        // driver
        TextBlock txtDriverTitle, txtDriverSub, btnDriver, txtDriverNudge, txtDriverNudgeSub, btnDriverNudge;
        ToggleButton tgDriver;
        FrameworkElement driverBanner, driverClose, driverRow;
        Run runCpuHead, runCpuWatts, runCpuTail;    // the CPU caption in three pieces, so the limits can hang off the wattage alone
        string cpuLimitsTip = "?";
        bool cpuTipFromDriver;
        enum DriverState { Busy, NotInstalled, RestartPending, Off, Outdated, Ready, Broken }
        DriverState driverState = DriverState.NotInstalled;   // what the row is showing, so the click knows what it means
        Brush subCpuBrush;
        string driverRowFor = "?";          // the state the row was last built for, so Refresh does not rebuild it every tick
        Border updateRow;
        string updateTitleFor = "?";        // staged version the title was last built for ("" = none); "?" = not built yet
        StackPanel updateText;
        NavBtn navUpdate;
        FrameworkElement keyCmdRow, gfxRow, hzRow, lowHzRow, gpuRow;
        TextBox txtKeyCmd;
        Ellipse keyDot;
        ToggleButton tgSuppress, tgHotkeys, tgAutostart, tgEcoBattery, tgSyncPower, tgLowHzBattery, tgTrayTemp, tgGuard, tgUpdateAuto, tgLightPage, tgBenchPill;
        Border lightPageRow;
        TextBlock txtLightPageSub;
        // hotkeys
        Button btnHotkeys;
        TextBlock txtHotkeysSub;
        StackPanel hotkeyPanel;
        bool hotkeysOpen;
        int listening = -1;                                     // the action waiting for a key press, or -1
        readonly bool[] hotkeyBusy = new bool[HotkeyTable.Count];   // Windows refused this one: another program has it
        string hotkeySubFor = "?";
        TextBlock listeningCap;                                 // the "Press keys" cap while listening, so held modifiers can show in it
        // thermal guard: the rule as a sentence with the numbers in it
        WrapPanel guardLine;
        Button btnGuard;
        bool guardOpen;
        ValueLink chipCpu, chipChassis, chipFans, chipHold;
        int cpuLo = 70, chassisLo = 40;                             // the first entry of each temperature list
        static readonly int[] HoldChoices = { 30, 60, 120, 180, 300 };
        int[] holdChoices = HoldChoices;                        // plus the stored value when it is not one of these
        int[] guardLevels = new int[0];                         // what each entry of the fans dropdown means, 0 = max
        DispatcherTimer guardDebounce;
        int lastChassis = -1, cpuTipFor = -1, chassisTipFor = -1;
        TextBlock txtGuardSub, txtGuardRelease, txtMaxCoolSub, txtKeyCmdHint;
        Button btnClose;
        Border toast;
        TextBlock txtToast;
        readonly List<WF.ToolStripMenuItem> trayHz = new List<WF.ToolStripMenuItem>();
        WF.NotifyIcon tray;
        readonly WF.ToolStripMenuItem[] trayModes = new WF.ToolStripMenuItem[4];
        readonly SD.Icon[] icons = new SD.Icon[4];
        readonly BitmapSource[] appIcons = new BitmapSource[4];
        bool syncing, exiting, reading, autostart;
        int shownMode = -1, lastBiosTemp = -1;
        int[] lastFans;
        readonly List<double> tempTrail = new List<double>();
        DispatcherTimer uiTimer, fanDebounce, powerDebounce, curveDebounce, learnTimer, toastTimer;
        int curvePending;                          // curve saves posted to the worker and not yet applied
        bool curveEditGpu;                         // the curve the last drag edited
        HwndSource src;
        IntPtr hwnd;
        bool hotkeysRegistered;
        bool onBattery;                                    // last known power source; PollRate uses it

        /// <summary>The modes this laptop has: three, and Unleashed on the few boards it is proven on.</summary>
        string[] ModeNames { get { var r = new string[E.ModeCount]; Array.Copy(Engine.ModeNames, r, r.Length); return r; } }
        static readonly string[] ModeSubs = {
            L.T("Windows efficiency mode · GPU base power"),
            L.T("Default thermal policy · GPU boost"),
            L.T("Performance thermal policy · GPU max"),
            L.T("Unleashed thermal policy · GPU max · on the charger")
        };

        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, VK_F11 = 0x7A;   // not F12: Windows reserves it for the debugger
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        const uint MOD_NOREPEAT = 0x4000;
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [StructLayout(LayoutKind.Sequential)] struct WinRect {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public WinRect Monitor, Work; public uint Flags; }
        const uint MONITOR_DEFAULTTONEAREST = 2;
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WinRect r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        // The console display going off is the one signal a modern-standby laptop gives a desktop app when the lid
        // shuts: PowerModeChanged only reports a real S3 suspend. Windows sends the current state on registration.
        const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013;
        static Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");   // DWORD: 0 off, 1 on, 2 dimmed
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid setting, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr handle);
        IntPtr displayNotify;

        public MainWindow(Engine engine, Sensors s, string screenshot, bool settingsOpen) {
            E = engine;
            sensors = s;
            screenshotPath = screenshot;
            openSettings = settingsOpen;
            Ui.LoadFonts();
            Title = Program.DisplayName;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanMinimize;
            Background = Ui.Card;
            Width = RailW + PageW;
            Height = 600;
            SizeToContent = SizeToContent.Manual;
            ShowInTaskbar = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            root = LoadXaml();
            Content = root;
            root.Resources["UiFont"] = Ui.UiFont;
            root.Resources["MonoFont"] = Ui.MonoFont;
            // the live accent: a bound brush (unfreezable) behind the XAML's DynamicResource references and the code-built controls
            accentSrc = new ColorSource { Color = Ui.ModeColor(E.ModeIndex) }; accent = accentSrc.MakeBrush();
            root.Resources["Accent"] = accent;
            Ui.Accent = accent;
            FindAll();
            Bounds();
            BuildRail();
            BuildHome();
            BuildFans();
            BuildKeyboard();
            BuildSettings();
            BuildBench();
            BuildOverlay();
            BuildBattery();
            BuildIcons();
            BuildTray();
            Wire();
            Position();
            GuardText();
            SetAccent(E.ModeIndex, false);
            Navigate(Page.Home, false);
            root.Measure(new Size(Width, double.PositiveInfinity));
            if (pageHost.DesiredSize.Height > 100) Height = Math.Ceiling(pageHost.DesiredSize.Height);    // first frame already at the right size
            // This catches a page getting shorter. It cannot catch one getting taller: pageHost is aligned to the top
            // inside a clipping grid, so its ActualHeight is min(what the page wants, what the window has) and a page
            // that wants more than the window already is reports no change at all. Content that grows calls Remeasure.
            pageHost.SizeChanged += delegate { Morph(true); };

            E.StateChanged += delegate { Dispatcher.BeginInvoke((Action)Refresh); };
            E.Toast += delegate(string m, bool err) { Dispatcher.BeginInvoke((Action)delegate { ShowToast(m, err); }); };
            E.KeyPressed += delegate(KeyAction a) { Dispatcher.BeginInvoke((Action)delegate { OnKey(a); }); };
            E.AnyKeyEvent += delegate(uint id, uint data) { Dispatcher.BeginInvoke((Action)delegate { if (!E.Learning) UpdateKeyStatus(); }); };
            sensors.Updated += delegate(SensorSnapshot snap) { Dispatcher.BeginInvoke((Action)delegate { OnSensors(snap); }); };
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerMode;

            SourceInitialized += OnSourceInit;
            Loaded += OnLoaded;
            Closing += delegate(object o, System.ComponentModel.CancelEventArgs ce) { if (!exiting) { ce.Cancel = true; HideToTray(); } };
            Application.Current.SessionEnding += delegate { quietExit = true; ExitApp(); };   // logoff/shutdown: leave cleanly, and quietly
            StateChanged += delegate { if (WindowState == WindowState.Minimized) { WindowState = WindowState.Normal; HideToTray(); } };
            IsVisibleChanged += delegate { PollRate(); if (IsVisible) { ReadHardwareAsync(); if (cur == Page.Battery) ReadBatteryAsync(false); } };
            LocationChanged += delegate { if (IsVisible && WindowState == WindowState.Normal && Left > -30000 && !morphing) { E.S.WinX = (int)Left; E.S.WinY = (int)Top; } };
            KeyDown += delegate(object o, KeyEventArgs ke) {
                if (Keyboard.FocusedElement is TextBox) return;
                if (ke.Key == Key.Escape) HideToTray();
                else if ((ke.Key == Key.Left || ke.Key == Key.Right) && cur == Page.Bench) { benchPage.Flip(ke.Key == Key.Left ? -1 : 1); ke.Handled = true; }
            };
            MouseEnter += delegate { Ui.Fade(btnClose, 1, 140); };
            MouseLeave += delegate { Ui.Fade(btnClose, 0, 200); };

            // Only drives things you can see, so it runs only while you can see them (PollRate starts and stops it).
            uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            uiTimer.Tick += delegate { ReadHardwareAsync(); UpdateFooter(); if (cur == Page.Fans && E.S.Fan == FanMode.Max) UpdateMaxBlock(); if (cur == Page.Battery && (onBattery != batteryOnBattery || (DateTime.Now - batteryReadAt).TotalSeconds >= 30)) ReadBatteryAsync(onBattery != batteryOnBattery); };
            PollRate();
            Refresh();
            if (!E.BiosOk && !E.Hw.IsDemo) ShowToast(L.T("BIOS interface unavailable: ") + E.LastError, true);
            else if (E.LastError.Length > 0) ShowToast(E.LastError, true);      // a write already failed during Init, before this handler existed
            QueryAutostartAsync();
            if (!E.Hw.IsDemo && E.S.UpdateOnLaunch) Slow(delegate { E.CheckForUpdate(false); });
            StartShowListener();
            // Build the window handle now rather than on first Show. Started from the logon task this window
            // may never be shown at all, and without a handle there is nowhere to register a hotkey or to hook
            // WM_HOTKEY: every hotkey was silently dead after a reboot.
            new WindowInteropHelper(this).EnsureHandle();
            UseOverlay(E.S.Overlay);                             // from here on it may come up by itself, window or no window
        }

        // ---------- construction ----------
        static FrameworkElement LoadXaml() {
            using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ohman.Ui.xaml")) {
                if (st == null) throw new InvalidOperationException("embedded Ui.xaml missing");
                return (FrameworkElement)XamlReader.Load(st);
            }
        }
        T F<T>(string name) where T : class {
            var o = root.FindName(name) as T;
            if (o == null) throw new InvalidOperationException("XAML element missing: " + name);
            return o;
        }
        void FindAll() {
            rail = F<FrameworkElement>("Rail");
            railCanvas = F<Canvas>("RailCanvas");
            railPill = F<Border>("RailPill");
            railPillT = (TranslateTransform)railPill.RenderTransform;
            logoHost = F<FrameworkElement>("LogoHost");
            F<Border>("Mark").Background = accentSrc.MakeGradient();
            scroll = F<ScrollViewer>("Scroll");
            pageHost = F<Grid>("PageHost");
            pages[0] = F<FrameworkElement>("PageHome");
            pages[1] = F<FrameworkElement>("PageFans");
            pages[2] = F<FrameworkElement>("PageKbd");
            pages[3] = F<FrameworkElement>("PageSettings");
            txtHomeTitle = F<TextBlock>("TxtHomeTitle");
            txtHomeStatus = F<TextBlock>("TxtHomeStatus");
            demoBadge = F<FrameworkElement>("DemoBadge");
            errBanner = F<FrameworkElement>("ErrBanner");
            txtErr = F<TextBlock>("TxtErr");
            infoBanner = F<FrameworkElement>("InfoBanner");
            txtInfo = F<TextBlock>("TxtInfo");
            infoClose = F<Border>("InfoClose");
            infoClose.MouseLeftButtonUp += delegate {
                E.S.InfoDismissed = true; try { E.S.Save(); } catch { }
                infoBanner.Visibility = Visibility.Collapsed;
                Remeasure(cur);   // the page just got shorter
            };
            bigCpu = F<Run>("BigCpu");
            bigGpu = F<Run>("BigGpu");
            subCpu = F<TextBlock>("SubCpu");
            subGpu = F<TextBlock>("SubGpu");
            bigFan1 = F<Run>("BigFan1");
            bigFan2 = F<Run>("BigFan2");
            powerRow = F<FrameworkElement>("PowerRow");
            slPower = F<Slider>("SlPower");
            txtPower = F<TextBlock>("TxtPower");
            lightRow = F<FrameworkElement>("LightRow");
            txtLightSub = F<TextBlock>("TxtLightSub");
            miniHost = F<Border>("MiniHost");
            dotHb = F<Ellipse>("DotHb");
            txtFoot = F<TextBlock>("TxtFoot");
            txtFootRight = F<TextBlock>("TxtFootRight");
            txtFansStatus = F<TextBlock>("TxtFansStatus");
            curveBlock = F<FrameworkElement>("CurveBlock");
            txtCurveTitle = F<TextBlock>("TxtCurveTitle");
            curveWhichHost = F<Border>("CurveWhichHost");
            txtCurveHint = F<TextBlock>("TxtCurveHint");
            maxBlock = F<FrameworkElement>("MaxBlock");
            maxFan1 = F<Run>("MaxFan1");
            maxFan1Sub = F<TextBlock>("MaxFan1Sub");
            maxFan2 = F<Run>("MaxFan2");
            maxFan2Sub = F<TextBlock>("MaxFan2Sub");
            maxTemp = F<Run>("MaxTemp");
            maxTempSub = F<TextBlock>("MaxTempSub");
            maxMins = F<Run>("MaxMins");
            maxMinsUnit = F<Run>("MaxMinsUnit");
            maxMinsSub = F<TextBlock>("MaxMinsSub");
            manualBlock = F<FrameworkElement>("ManualBlock");
            manPct1 = F<Run>("ManPct1");
            manSub1 = F<TextBlock>("ManSub1");
            manPct2 = F<Run>("ManPct2");
            manSub2 = F<TextBlock>("ManSub2");
            optsAuto = F<FrameworkElement>("OptsAuto");
            tgEcoCool2 = F<ToggleButton>("TgEcoCool2");
            optsCurve = F<FrameworkElement>("OptsCurve");
            tgLink = F<ToggleButton>("TgLink");
            slFloor = F<Slider>("SlFloor");
            txtFloor = F<TextBlock>("TxtFloor");
            slRamp = F<Slider>("SlRamp");
            txtRamp = F<TextBlock>("TxtRamp");
            optsMax = F<FrameworkElement>("OptsMax");
            tgMaxCool = F<ToggleButton>("TgMaxCool");
            optsManual = F<FrameworkElement>("OptsManual");
            slFan1 = F<Slider>("SlFan1");
            slFan2 = F<Slider>("SlFan2");
            txtFan1 = F<TextBlock>("TxtFan1");
            txtFan2 = F<TextBlock>("TxtFan2");
            tgManualLink = F<ToggleButton>("TgManualLink");
            txtGuardNote = F<TextBlock>("TxtGuardNote");
            txtFanApplied = F<TextBlock>("TxtFanApplied");
            txtFanRight = F<TextBlock>("TxtFanRight");
            btnFanAction = F<TextBlock>("BtnFanAction");
            txtKbdStatus = F<TextBlock>("TxtKbdStatus");
            selectRow = F<FrameworkElement>("SelectRow");
            txtKeySel = F<TextBlock>("TxtKeySel");
            kbdHost = F<Border>("KbdHost");
            colorEditor = F<FrameworkElement>("ColorEditor");
            effectEditor = F<FrameworkElement>("EffectEditor");
            kbdInfo = F<FrameworkElement>("KbdInfo");
            hexChip = F<Border>("HexChip");
            txtHex = F<TextBox>("TxtHex");
            slLevel = F<Slider>("SlLevel");
            txtLevel = F<TextBlock>("TxtLevel");
            levelInline = F<FrameworkElement>("LevelInline");
            slSpeed = F<Slider>("SlSpeed");
            txtSpeed = F<TextBlock>("TxtSpeed");
            slLevel2 = F<Slider>("SlLevel2");
            txtLevel2 = F<TextBlock>("TxtLevel2");
            txtKbdInfo = F<TextBlock>("TxtKbdInfo");
            btnWinLighting = F<TextBlock>("BtnWinLighting");
            txtMachine = F<TextBlock>("TxtMachine");
            txtKeyInfo = F<TextBlock>("TxtKeyInfo");
            keyDot = F<Ellipse>("KeyDot");
            btnLearn = F<TextBlock>("BtnLearn");
            keyCmdRow = F<FrameworkElement>("KeyCmdRow");
            txtKeyCmd = F<TextBox>("TxtKeyCmd");
            gfxRow = F<FrameworkElement>("GfxRow");
            txtGfxSub = F<TextBlock>("TxtGfxSub");
            hzRow = F<FrameworkElement>("HzRow");
            lowHzRow = F<FrameworkElement>("LowHzRow");
            gpuRow = F<FrameworkElement>("GpuRow");
            txtGpuSub = F<TextBlock>("TxtGpuSub");
            tgSuppress = F<ToggleButton>("TgSuppress");
            tgHotkeys = F<ToggleButton>("TgHotkeys");
            btnHotkeys = F<Button>("BtnHotkeys");
            txtHotkeysSub = F<TextBlock>("TxtHotkeysSub");
            hotkeyPanel = F<StackPanel>("HotkeyPanel");
            guardLine = F<WrapPanel>("GuardLine");
            btnGuard = F<Button>("BtnGuard");
            tgEcoBattery = F<ToggleButton>("TgEcoBattery");
            tgLowHzBattery = F<ToggleButton>("TgLowHzBattery");
            tgSyncPower = F<ToggleButton>("TgSyncPower");
            tgTrayTemp = F<ToggleButton>("TgTrayTemp");
            tgBenchPill = F<ToggleButton>("TgBenchPill");
            tgLightPage = F<ToggleButton>("TgLightPage");
            lightPageRow = F<Border>("LightPageRow");
            txtLightPageSub = F<TextBlock>("TxtLightPageSub");
            tgAutostart = F<ToggleButton>("TgAutostart");
            tgGuard = F<ToggleButton>("TgGuard");
            tgUpdateAuto = F<ToggleButton>("TgUpdateAuto");
            txtGuardSub = F<TextBlock>("TxtGuardSub");
            txtGuardRelease = F<TextBlock>("TxtGuardRelease");
            txtMaxCoolSub = F<TextBlock>("TxtMaxCoolSub");
            txtKeyCmdHint = F<TextBlock>("TxtKeyCmdHint");
            txtUpdate = F<TextBlock>("TxtUpdate");
            btnUpdate = F<TextBlock>("BtnUpdate");

            txtUpdateTitle = F<TextBlock>("TxtUpdateTitle");
            updateRow = F<Border>("UpdateRow");
            updateText = F<StackPanel>("UpdateText");
            btnDiag = F<TextBlock>("BtnDiag");
            btnSupport = F<TextBlock>("BtnSupport");
            btnReset = F<TextBlock>("BtnReset");
            btnLog = F<TextBlock>("BtnLog");
            btnExit = F<TextBlock>("BtnExit");
            btnStar = F<FrameworkElement>("BtnStar");
            txtDiag = F<TextBlock>("TxtDiag");
            txtDriverTitle = F<TextBlock>("TxtDriverTitle");
            txtDriverSub = F<TextBlock>("TxtDriverSub");
            btnDriver = F<TextBlock>("BtnDriver");
            tgDriver = F<ToggleButton>("TgDriver");
            driverBanner = F<FrameworkElement>("DriverBanner");
            txtDriverNudge = F<TextBlock>("TxtDriverNudge");
            txtDriverNudgeSub = F<TextBlock>("TxtDriverNudgeSub");
            btnDriverNudge = F<TextBlock>("BtnDriverNudge");
            driverClose = F<FrameworkElement>("DriverClose");
            driverRow = F<FrameworkElement>("DriverRow");
            subCpuBrush = subCpu.Foreground;
            btnClose = F<Button>("BtnClose");
            toast = F<Border>("Toast");
            txtToast = F<TextBlock>("TxtToast");
            btnExit.Text = L.T("Exit ") + Program.DisplayName;
            foreach (string n in new[] { "SecKey", "SecPower", "SecDisplay", "SecDriver", "SecApp" }) Track(n);
        }
        /// <summary>Swap a placeholder TextBlock for the letter-spaced section label the design uses.</summary>
        void Track(string name) {
            var tb = F<TextBlock>(name);
            var parent = tb.Parent as Panel;
            if (parent == null) return;
            int i = parent.Children.IndexOf(tb);
            var t = new Tracked { Text = tb.Text, Margin = tb.Margin, HorizontalAlignment = HorizontalAlignment.Left };
            parent.Children.RemoveAt(i);
            parent.Children.Insert(i, t);
        }

        /// <summary>Every slider's range comes from the profile, and must be set before anything is wired to it:
        /// changing Maximum coerces Value, which raises ValueChanged, which would look like the user moving it.</summary>
        void Bounds() {
            slFan1.Minimum = slFan2.Minimum = 0;
            slFan1.Maximum = slFan2.Maximum = E.P.Curve.Ceiling;
            slFloor.Minimum = E.P.Curve.Floor;
            slFloor.Maximum = E.P.Curve.Floor + (E.P.Curve.Ceiling - E.P.Curve.Floor) * 2 / 3;
            slPower.Maximum = E.MaxOffset;
        }
        /// <summary>DragMove runs its own modal move loop; a morph started inside it would fight USER for the position,
        /// so content changes during a drag just resize at the end.</summary>
        bool dragging;
        void Drag() {
            dragging = true;
            try { DragMove(); } catch { } finally { dragging = false; }
        }
        void BuildRail() {
            var host = F<StackPanel>("NavHost");
            var bottom = F<StackPanel>("NavBottom");
            navBottom = bottom;
            nav[0] = new NavBtn(0, L.T("Home"), new[] { ICO_HOME_RING }, new[] { ICO_HOME_DOT });
            nav[1] = new NavBtn(1, L.T("Fans"), new string[0], new[] { ICO_FANS, ICO_FANS_DOT });
            nav[2] = new NavBtn(2, L.T("Keyboard"), new[] { ICO_KBD }, new string[0]);
            nav[3] = new NavBtn(3, L.T("Settings"), new string[0], new[] { GearPath(12, 12, 10, 7.6, 8, 3.4) });
            nav[4] = new NavBtn(4, L.T("Benchmark"), new[] { ICO_BENCH }, new[] { ICO_BENCH_DOT });
            nav[5] = new NavBtn(5, L.T("Overlay"), new[] { ICO_OVERLAY_UNDER }, new[] { ICO_OVERLAY_TOP });
            nav[6] = new NavBtn(6, L.T("Battery"), new[] { ICO_BATTERY }, new[] { ICO_BATTERY_FILL });
            for (int i = 0; i < nav.Length; i++) { nav[i].HorizontalAlignment = HorizontalAlignment.Center; nav[i].Clicked += delegate(int idx) { Navigate((Page)idx, true); }; }
            host.Children.Add(nav[0]);
            host.Children.Add(nav[1]);
            host.Children.Add(nav[2]);
            host.Children.Add(nav[4]);
            host.Children.Add(nav[5]);
            host.Children.Add(nav[6]);
            // Above Settings, and only while there is something to install. It is a signpost rather than a page:
            // it goes where the update lives instead of doing anything itself, so nothing is one stray click from
            // restarting the app. It stays out of nav[] deliberately -- the rail pill tracks the current page, and
            // this button never is one.
            navUpdate = new NavBtn(-1, L.T("Update available"), new[] { ICO_UPDATE }, new string[0]);
            navUpdate.HorizontalAlignment = HorizontalAlignment.Center;
            navUpdate.Accent = true;
            navUpdate.Visibility = Visibility.Collapsed;
            navUpdate.Clicked += delegate { ShowUpdateRow(); };
            bottom.Children.Add(navUpdate);
            bottom.Children.Add(nav[3]);
            if (E.Light == null) nav[2].Visibility = Visibility.Collapsed;
            logoHost.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Navigate(Page.Home, true); };
            rail.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) Drag(); };
            rail.SizeChanged += delegate { if (!morphing) PlaceRailPill(false); };   // the morph moves the rail every frame; the pill is aimed at the end position instead
        }
        /// <summary>An 8-tooth gear as path data (even-odd fill with the hole).</summary>
        static string GearPath(double cx, double cy, double rOut, double rIn, int teeth, double hole) {
            var sb = new System.Text.StringBuilder();
            double step = 2 * Math.PI / teeth;
            for (int i = 0; i < teeth; i++) {
                double a0 = i * step;
                double[] angs = { a0 + 0.06 * step, a0 + 0.44 * step, a0 + 0.56 * step, a0 + 0.94 * step }; double[] rads = { rOut, rOut, rIn, rIn };
                for (int k = 0; k < 4; k++) {
                    double x = cx + rads[k] * Math.Cos(angs[k]), y = cy + rads[k] * Math.Sin(angs[k]);
                    sb.Append(i == 0 && k == 0 ? "M" : "L").Append(F2(x)).Append(' ').Append(F2(y)).Append(' ');
                }
            }
            sb.Append("Z ");
            string h = F2(hole), cys = F2(cy);
            sb.Append("M" + F2(cx - hole) + " " + cys + " A" + h + " " + h + " 0 1 0 " + F2(cx + hole) + " " + cys + " A" + h + " " + h + " 0 1 0 " + F2(cx - hole) + " " + cys + " Z");
            return "F0 " + sb.ToString();
        }
        static string F2(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        void PlaceRailPill(bool animate) {
            var b = nav[(int)cur];
            if (b.ActualWidth <= 0 || railCanvas.ActualWidth <= 0) return;
            Point p = b.TranslatePoint(new Point(0, 0), railCanvas);
            if (morphing && b.Parent == navBottom) p.Y += morphTargetH - rail.ActualHeight;   // bottom group: where it will be when the morph lands
            if (railPill.Opacity == 0 || !animate) { railPillT.BeginAnimation(TranslateTransform.XProperty, null); railPillT.BeginAnimation(TranslateTransform.YProperty, null); railPillT.X = p.X; railPillT.Y = p.Y; railPill.Opacity = 1; return; }
            Ui.Glide(railPillT, TranslateTransform.XProperty, p.X, 360, true);
            Ui.Glide(railPillT, TranslateTransform.YProperty, p.Y, 360, true);
        }

        void BuildHome() {
            modeSeg = new Seg(L.All(ModeNames), ModeSubs, null, Seg.Kind.Page);
            F<Border>("ModeHost").Child = modeSeg;
            modeSeg.Picked += ApplyModeAsync;
            fanLinks = E.P.FirmwareFansOnly ? new LinkSeg(new[] { L.T("Auto"), L.T("Max") }, 18, 13, 3, new[] { L.T("This model's own curve"), L.T("Both fans at full speed") }) : new LinkSeg(new[] { L.T("Auto"), L.T("Max"), L.T("Manual") }, 18, 13, 3, new[] { L.T("This model's own curve"), L.T("Both fans at full speed"), L.T("Your own levels or curve, on the Fans page") });
            F<Border>("FanLinksHost").Child = fanLinks;
            fanLinks.Picked += delegate(int i) {
                if (i == 0) Bg(delegate { E.SetFan(FanMode.Auto, E.S.Fan1, E.S.Fan2, false); });
                else if (i == 1) Bg(delegate { E.SetFan(FanMode.Max, E.S.Fan1, E.S.Fan2, false); });
                else {
                    if (E.S.Fan == FanMode.Auto || E.S.Fan == FanMode.Max) { int f1 = E.S.Fan1, f2 = E.S.Fan2; FanMode was = E.S.Fan; E.S.Fan = FanMode.Manual; Bg(delegate { E.SetFan(FanMode.Manual, f1, f2, false, was); }); }
                    Navigate(Page.Fans, true);
                }
            };
            // The CPU caption is three runs rather than one string: the power limits belong to the wattage and
            // nothing else on the page, so they hang off that piece of it and stay out of everybody's way.
            runCpuHead = new Run("CPU");
            runCpuWatts = new Run();
            runCpuTail = new Run();
            subCpu.Inlines.Clear();
            subCpu.Inlines.Add(runCpuHead);
            subCpu.Inlines.Add(runCpuWatts);
            subCpu.Inlines.Add(runCpuTail);
            if (E.Light == null) lightRow.Visibility = Visibility.Collapsed;
            else {
                var layout = BuildLayout();
                kbdMini = new KeyboardView { Interactive = false, Gap = 1.5, RowPitch = 9.5 }; kbdMini.SetLayout(layout); miniHost.Child = kbdMini;
                lightRow.MouseLeftButtonUp += delegate { Navigate(Page.Keyboard, true); };
                lightRow.MouseEnter += delegate { miniNeedsFrame = true; };
            }
        }

        void BuildFans() {
            fanSeg = E.P.FirmwareFansOnly ? new Seg(new[] { L.T("Auto"), L.T("Max") }, new[] { L.T("This model's own curve"), L.T("Both fans at full speed") }, null, Seg.Kind.Page) : new Seg(L.All(Choice.Fan), new[] { L.T("This model's own curve"), L.T("Both fans at full speed"), L.T("Your own curve, remembered per mode"), L.T("Fixed levels, held") }, null, Seg.Kind.Page);
            F<Border>("FanSegHost").Child = fanSeg;
            fanSeg.Picked += delegate(int i) {
                FanMode m = Choice.FanModes[i];
                int f1 = (int)slFan1.Value, f2 = (int)slFan2.Value;
                FanMode was = E.S.Fan;
                Bg(delegate { E.SetFan(m, f1, f2, false, was); });
                E.S.Fan = m;
                RefreshFans(true);            // the page follows at once; the engine's own Changed arrives after the write
            };
            curveWhich = new LinkSeg(new[] { "CPU", "GPU" }, 12, 13, 3, null); curveWhichHost.Child = curveWhich;
            curveWhich.Picked += delegate(int i) { curveGpu = i == 1; RefreshFans(true); };
            curveView = new CurveView { Floor = E.P.Curve.Floor, Ceiling = E.P.Curve.Ceiling, Temps = Engine.CurveTemps, Levels = (int[])E.S.Cur.CurveLevels.Clone() };
            var graph = F<Border>("CurveHost");
            if (E.P.FirmwareFansOnly) {
                graph.Child = new TextBlock {
                    Text = L.T("Manual speeds and custom curves are disabled on this model to protect battery readings."),
                    FontFamily = Ui.UiFont, FontSize = 13, Foreground = Ui.Desc, TextWrapping = TextWrapping.Wrap
                };
            } else graph.Child = curveView;
            curveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            // Pending from the moment the debounce fires until the worker has saved it: a refresh in between used to
            // repaint the curve from settings that did not have the drag in them yet, and points snapped back (#65).
            curveDebounce.Tick += delegate {
                curveDebounce.Stop();
                int[] lv = (int[])curveView.Levels.Clone(); bool gpu = curveEditGpu;
                Interlocked.Increment(ref curvePending);
                Bg(delegate {
                    try { E.SetCurve(lv, gpu); }
                    finally { Interlocked.Decrement(ref curvePending); Dispatcher.BeginInvoke((Action)delegate { RefreshFans(false); }); }
                });
            };
            // Which curve was edited is taken when the drag ends, not when the debounce fires: switching CPU/GPU
            // inside those 250 ms saved the CPU drawing into the GPU curve.
            curveView.Changed += delegate { curveEditGpu = curveGpu; curveDebounce.Stop(); curveDebounce.Start(); };
            btnFanAction.MouseLeftButtonUp += delegate {
                if (E.S.Fan == FanMode.Auto) { Bg(delegate { E.SeedCurveFromVendor(); }); E.S.Fan = FanMode.Custom; RefreshFans(true); return; }
                int[] v = E.VendorCurveAt(curveGpu);
                bool gpu = curveGpu;
                curveView.Levels = (int[])v.Clone();
                curveView.Repaint();
                Bg(delegate { E.SetCurve(v, gpu); });
            };
            OnSwitch(tgLink, delegate(bool on) { Bg(delegate { E.SetCurveLinked(on); }); });
            OnSwitch(tgEcoCool2, delegate(bool on) { Bg(delegate { E.SetEcoCool(on); }); });
            OnSwitch(tgMaxCool, delegate(bool on) { Bg(delegate { E.SetMaxBackWhenCool(on); }); });
            OnSwitch(tgManualLink, delegate(bool on) { Bg(delegate { E.SetManualLinked(on); }); });
            stopAfterSeg = new Seg(new[] { L.T("15m"), L.T("30m"), L.T("60m"), L.T("Never") }, null, new object[] { 15, 30, 60, 0 }, Seg.Kind.Row); stopAfterSeg.SetMono(11.5);
            F<Border>("StopAfterHost").Child = stopAfterSeg;
            stopAfterSeg.Picked += delegate(int i) { int m = (int)stopAfterSeg.Tags[i]; Bg(delegate { E.SetMaxStopAfter(m); }); };
            floorDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            floorDebounce.Tick += delegate { floorDebounce.Stop(); int f = (int)slFloor.Value; Bg(delegate { E.SetCurveFloor(f); }); };
            slFloor.ValueChanged += delegate {
                int f = (int)slFloor.Value;
                txtFloor.Text = f <= E.P.Curve.Floor ? L.T("off") : Pct(f);
                curveView.UserFloor = f <= E.P.Curve.Floor ? 0 : f;
                curveView.Repaint();
                if (!syncing) { floorDebounce.Stop(); floorDebounce.Start(); }
            };
            slRamp.ValueChanged += delegate { int r = (int)slRamp.Value; txtRamp.Text = r + L.T(" s"); if (!syncing) Bg(delegate { E.SetCurveRamp(r); }); };
            fanDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            fanDebounce.Tick += delegate { fanDebounce.Stop(); int f1 = (int)slFan1.Value, f2 = (int)slFan2.Value; Bg(delegate { E.SetFan(FanMode.Manual, f1, f2, false); }); };
            RoutedPropertyChangedEventHandler<double> fanSlid = delegate(object o, RoutedPropertyChangedEventArgs<double> ev) {
                bool was = syncing;
                if (!was && E.S.ManualLinked) {
                    syncing = true;
                    try { if (ReferenceEquals(o, slFan1)) slFan2.Value = slFan1.Value; else slFan1.Value = slFan2.Value; } finally { syncing = false; }
                }
                int f1 = (int)slFan1.Value, f2 = (int)slFan2.Value;
                txtFan1.Text = Pct(f1);
                txtFan2.Text = Pct(f2);
                manPct1.Text = Pct(f1).TrimEnd('%');
                manPct2.Text = Pct(f2).TrimEnd('%');
                manSub1.Text = E.Rpm(f1) + L.T(" · CPU fan");
                manSub2.Text = E.Rpm(f2) + L.T(" · GPU fan");
                if (!was && E.S.Fan == FanMode.Manual) { fanDebounce.Stop(); fanDebounce.Start(); }
            };
            slFan1.ValueChanged += fanSlid;
            slFan2.ValueChanged += fanSlid;
        }

        void BuildSettings() {
            keySeg = new Seg(L.Pick(Choice.Key, L.KeyLabelsZh), new[] { L.T("Next mode"), L.T("Open this window"), L.T("Toggle max fan"), L.T("Start a command of your choice"), null }, null, Seg.Kind.Compact);
            F<Border>("KeySegHost").Child = keySeg;
            keySeg.Picked += delegate(int i) {
                KeyAction a = Choice.KeyActions[i];
                E.SetKey(a);
                keyCmdRow.Visibility = a == KeyAction.Run ? Visibility.Visible : Visibility.Collapsed;
            };
            gpuSeg = new Seg(new[] { L.T("Base"), L.T("Boost"), L.IsZh ? "满血" : "Max", L.T("Auto") },
                new[] { L.T("The GPU's standard power limit"),
                        L.T("Lets the GPU borrow power from the CPU when it needs it"),
                        L.T("A raised power limit as well as the borrowing"),
                        L.T("Base in Eco, Boost in Balanced, Max in Performance") }, null, Seg.Kind.Row);
            F<Border>("GpuSegHost").Child = gpuSeg;
            // Somebody watching clocks under load wants them to move; somebody on battery does not want the cost.
            // Only affects the open window: hidden, the rate is still decided by what is actually waiting on it.
            var pollMs = new[] { 500, 1000, 2000 };
            pollSeg = new Seg(new[] { L.T("0.5s"), L.T("1s"), L.T("2s") },
                new[] { L.T("Updates twice a second"), L.T("Updates every second"), L.T("The default") }, null, Seg.Kind.Row);
            F<Border>("PollSegHost").Child = pollSeg;
            pollSeg.Picked += delegate(int i) {
                if (i < 0 || i >= pollMs.Length) return;
                E.S.PollMs = pollMs[i];
                E.S.Save();
                PollRate();
            };
            langSeg = new Seg(L.LangLabels, null, null, Seg.Kind.Row);
            F<Border>("LangSegHost").Child = langSeg;
            langSeg.Picked += delegate(int i) {
                if (i < 0 || i >= L.LangCodes.Length) return;
                E.SetLang(L.LangCodes[i]);
                ApplyLang(true);
                ShowToast(L.T("Restart Ohman to finish changing the language"), false);
            };
            TranslateTree(this);
            gpuSeg.Picked += delegate(int i) {
                if (i == 3) Bg(delegate { E.SetGpu(E.S.Gpu, true, false); });
                else { GpuLevel g = (GpuLevel)i; Bg(delegate { E.SetGpu(g, false, false); }); }
            };
            if (!E.P.HasGpuPower) gpuRow.Visibility = Visibility.Collapsed;
            txtKeyCmd.LostFocus += delegate { E.SetKeyCommand(txtKeyCmd.Text); };
            txtKeyCmd.TextChanged += delegate { txtKeyCmdHint.Visibility = txtKeyCmd.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            txtKeyCmd.KeyDown += delegate(object o, KeyEventArgs ke) { if (ke.Key == Key.Enter) { E.SetKeyCommand(txtKeyCmd.Text); ShowToast(L.T("OMEN key runs: ") + (E.S.KeyCommand.Length > 0 ? E.S.KeyCommand : L.T("(nothing)")), false); } };
            BuildRefreshRates();
            BuildGraphicsModes();
            learnTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            learnTimer.Tick += delegate { learnTimer.Stop(); E.Learning = false; UpdateKeyStatus(); };
            btnLearn.MouseLeftButtonUp += delegate { E.Learning = true; keyDot.Fill = Ui.Brush(Ui.Warn); txtKeyInfo.Text = L.T("press the OMEN key now… (10 s)"); learnTimer.Stop(); learnTimer.Start(); };

            OnSwitch(tgHotkeys, delegate(bool on) { StopListening(); Bg(delegate { E.SetHotkeys(on); }); if (on) RegisterHotkeys(); else UnregisterHotkeys(); });   // a capture in progress ends first, or its bindings would be registered under it
            btnHotkeys.Click += delegate { ToggleHotkeyPanel(); };
            btnHotkeys.Content = PencilGlyph(false);
            PreviewKeyUp += delegate { ShowHeldModifiers(); };
            BuildGuardLine();
            // The sentence is the row. Its values are grey words until the pencil, then the accent and a list on
            // click; the tick greys them again. Same pencil and tick as the hotkeys row.
            txtGuardSub.Visibility = Visibility.Collapsed;
            guardLine.Visibility = Visibility.Visible;
            btnGuard.Content = PencilGlyph(false);
            btnGuard.ToolTip = L.T("Change the rule");
            btnGuard.Click += delegate {
                guardOpen = !guardOpen;
                btnGuard.Content = PencilGlyph(guardOpen);
                btnGuard.ToolTip = guardOpen ? L.T("Done") : L.T("Change the rule");
                foreach (ValueLink v in new[] { chipCpu, chipChassis, chipFans, chipHold }) v.Editable = guardOpen;
            };
            guardDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            guardDebounce.Tick += delegate {
                guardDebounce.Stop();
                int cpu = cpuLo + chipCpu.Index, ch = chassisLo + chipChassis.Index, lvl = guardLevels[chipFans.Index], hold = holdChoices[chipHold.Index];
                Bg(delegate { E.SetGuardLimits(cpu, ch, lvl, hold); });
            };
            PreviewKeyDown += OnHotkeyCapture;
            Deactivated += delegate { StopListening(); };     // another window took the keyboard; the keys are not coming here
            OnSwitch(tgEcoBattery, delegate(bool on) { Bg(delegate { E.SetEcoOnBattery(on); }); });
            OnSwitch(tgSyncPower, delegate(bool on) { Bg(delegate { E.SetSyncWinPower(on); }); });
            OnSwitch(tgLowHzBattery, delegate(bool on) { Bg(delegate { E.SetLowHzOnBattery(on); }); });
            OnSwitch(tgBenchPill, delegate(bool on) {
                Bg(delegate { E.SetBenchPill(on); });
                if (!on && pill != null) pill.Off();
            });
            OnSwitch(tgTrayTemp, delegate(bool on) { Bg(delegate { E.SetTrayTemp(on); }); });
            trayStyle = new Seg(new[] { L.T("Diamond"), L.T("Digits") }, null, null, Seg.Kind.Row) { Margin = new Thickness(0, 10, 0, 0) };
            F<Border>("TrayStyleHost").Child = trayStyle;
            trayStyle.Picked += delegate(int i) { Bg(delegate { E.SetTrayDigits(i == 1); }); };
            // Only where there is a keyboard to hide, or one already hidden to bring back.
            if (E.Light == null && !E.S.HideLight) lightPageRow.Visibility = Visibility.Collapsed;
            OnSwitch(tgLightPage, delegate(bool on) {
                if (!on) {
                    nav[2].Visibility = Visibility.Collapsed;
                    lightRow.Visibility = Visibility.Collapsed;
                    if (trayLight != null) trayLight.Visible = false;
                    Bg(delegate { E.SetHideLight(true); });
                } else {
                    Bg(delegate { E.SetHideLight(false); });
                    if (E.Light == null) ShowToast(L.T("The keyboard page comes back when Ohman next starts"), false);
                }
            });
            OnSwitch(tgSuppress, delegate(bool on) { Bg(delegate { E.SetOghSuppression(on); }); });
            OnSwitch(tgAutostart, delegate(bool on) { Slow(delegate { SetAutostart(on); }); });
            OnSwitch(tgGuard, delegate(bool on) {
                if (!on && !ConfirmGuardOff()) { Synced(delegate { tgGuard.IsChecked = true; }); return; }
                Bg(delegate { E.SetGuard(on); });
            });
            OnSwitch(tgUpdateAuto, delegate(bool on) { Bg(delegate { E.SetUpdateOnLaunch(on); }); });
            OnSwitch(tgDriver, delegate(bool on) { Bg(delegate { E.SetDriverUse(on); }); });
            // One link, whose meaning is the row's state: install, update, restart, troubleshoot, remove.
            btnDriver.MouseLeftButtonUp += delegate { DriverAction(); };
            btnDriverNudge.MouseLeftButtonUp += delegate { InstallDriver(); };
            driverClose.MouseLeftButtonUp += delegate { E.DismissDriverNudge(); driverBanner.Visibility = Visibility.Collapsed; Remeasure(cur); };

            // Only Changelog and the explicit development-build link open a browser.
            btnUpdate.MouseLeftButtonUp += delegate {
                if (E.Downloading) return;
                if (E.Staged != null) { OpenReleases(); return; }
                if (E.UpdateAvailable) {
                    if (!Update.CanReplace) { OpenReleases(); return; }
                    Slow(delegate { E.CheckForUpdate(true, true); });
                    return;
                }
                txtUpdate.Text = L.T("checking…"); Slow(delegate { E.CheckForUpdate(true); });
            };
            updateText.MouseLeftButtonUp += delegate { if (E.Staged != null) DoUpdate(); };
            btnDiag.MouseLeftButtonUp += delegate {
                if (txtDiag.Visibility == Visibility.Visible) { txtDiag.Visibility = Visibility.Collapsed; return; }
                txtDiag.Text = L.T("running…");
                txtDiag.Visibility = Visibility.Visible;
                Slow(delegate { string d = E.Diagnostics(); Log.Write(d); Dispatcher.BeginInvoke((Action)delegate { txtDiag.Text = d.TrimEnd(); }); });
            };
            // One button instead of "download the zip, find tools\, run it as administrator". Ohman is already
            // elevated, so it can ask the firmware the same questions directly, and the answer goes straight to
            // the clipboard because the next thing anyone does with it is paste it into an issue.
            btnStar.MouseLeftButtonUp += delegate { OpenPage(Update.RepoUrl, "the project page"); };
            btnSupport.MouseLeftButtonUp += delegate {
                btnSupport.Text = L.T("collecting…");
                Slow(delegate {
                    string r;
                    try { r = Support.Report(E); } catch (Exception ex) { r = "support report failed: " + ex.Message; }
                    string path = "";
                    try {
                        path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Log.Path), "support-info.txt");
                        System.IO.File.WriteAllText(path, r);
                    } catch { path = ""; }
                    Dispatcher.BeginInvoke((Action)delegate {
                        btnSupport.Text = L.T("Report Issue");
                        bool copied = false;
                        try { Clipboard.SetText(r); copied = true; } catch { }      // the clipboard is shared; it can be busy
                        txtDiag.Text = r.TrimEnd();
                        txtDiag.Visibility = Visibility.Visible;
                        Remeasure(cur);
                        ShowToast(copied ? L.T("Copied. Paste it into the issue, or drag support-info.txt in")
                                         : L.T("Saved as support-info.txt, drag it into the issue"), !copied);
                        // Explorer first, browser second, so the issue form is the window left in front. The
                        // report is too big for a URL, so it travels as a paste or as the revealed file.
                        if (path.Length > 0)
                            try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true }); }
                            catch (Exception ex) { Log.Write("could not reveal the report: " + ex.Message); }
                        try { Process.Start(new ProcessStartInfo(Support.IssueUrl(E, r)) { UseShellExecute = true }); }
                        catch (Exception ex) { Log.Write("could not open the issue form: " + ex.Message); }
                    });
                });
            };
            btnLog.MouseLeftButtonUp += delegate { try { Process.Start(new ProcessStartInfo(Log.Path) { UseShellExecute = true }); } catch (Exception ex) { ShowToast(L.T("Cannot open log: ") + ex.Message, true); } };
            btnExit.MouseLeftButtonUp += delegate { ExitApp(); };
            // Somebody has to be able to leave. A tool that writes to firmware and switches off the vendor's own
            // software owes the owner a way back that does not depend on waiting for the author to ship a fix.
            btnReset.MouseLeftButtonUp += delegate {
                string ask = L.T("Undo everything ") + Program.DisplayName + L.T(" changed, then quit?\n\n")
                    + L.T("It re-enables OMEN Gaming Hub's tasks, gives the keyboard back to Windows, puts the refresh rate back, ")
                    + L.T("sets the mode to balanced, hands the fans back to the firmware, turns the backlight on, and deletes its ")
                    + L.T("own settings and log.\n\n")
                    + "The graphics mode is left as you set it, because changing that needs a restart.\n\n"
                    + "Afterwards you can delete " + Program.AppName + ".exe and nothing of it is left behind.";
                if (MessageBox.Show(IsVisible ? (Window)this : null, ask, Program.DisplayName,
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                // The driver is the one thing Ohman may have put on the machine outside its own folder. Only when
                // it was us, and only with a yes: FanControl or LibreHardwareMonitor may be using the same one.
                // Asked here, beside the other question, so that both answers are in before any work starts -
                // running somebody's uninstaller takes as long as it takes, and the thread that has to paint the
                // window is not the thread to wait for it on.
                bool alsoDriver = E.S.DriverInstalledByOhman && !E.Hw.IsDemo && E.DriverInstalled
                    && MessageBox.Show(IsVisible ? (Window)this : null,
                        L.T("Also remove the driver ") + Program.DisplayName + L.T(" installed?\n\nSay No if another program (FanControl, LibreHardwareMonitor) uses it."),
                        Program.DisplayName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
                btnReset.Text = L.T("resetting...");
                Slow(delegate {
                    string what = "";
                    try { what = L.TranslateMessage(E.FactoryReset()); } catch (Exception ex) { Log.Write("factory reset: " + ex.Message); }
                    if (alsoDriver) {
                        try { if (E.RemoveDriver(false)) what += L.T("  - removed the driver\n"); } catch (Exception ex) { Log.Write("reset driver: " + ex.Message); }
                    }
                    Dispatcher.BeginInvoke((Action)delegate {
                        try { SetAutostart(false); } catch (Exception ex) { Log.Write("reset autostart: " + ex.Message); }
                        resetting = true;                    // ExitApp must delete the settings, not save them
                        string folder = "";
                        try { folder = System.IO.Path.GetDirectoryName(Log.Path); } catch { }
                        // The reset takes a moment and the window can be sent to the tray inside it. An
                        // unowned dialog can then open behind whatever is in front, and this one is the last
                        // thing the app says before it exits, so make sure there is a window to own it.
                        if (!IsVisible) { try { Show(); WindowState = WindowState.Normal; Activate(); } catch { } }
                        MessageBox.Show(IsVisible ? (Window)this : null,
                            (what.Length > 0 ? L.T("Done:\n\n") + what + "\n" : L.T("Done.\n\n"))
                                + Program.DisplayName + L.T(" closes now. Delete ") + Program.AppName + L.T(".exe when it does."),
                            Program.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
                        if (folder.Length > 0)
                            try { Process.Start(new ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true }); } catch { }
                        ExitApp();
                    });
                });
            };

            // the wheel moves a fixed, small distance and eases there; the default jumps three "lines" of a very tall panel
            scroll.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) {
                e.Handled = true;
                scrollTo = Math.Max(0, Math.Min(scroll.ScrollableHeight, scrollTo - e.Delta / 120.0 * 54));
                StartScroll();
            };
            scroll.ScrollChanged += delegate { if (!scrolling) scrollTo = scroll.VerticalOffset; };
        }
        double scrollTo;
        bool scrolling;
        TimeSpan? lastScroll;
        void StartScroll() {
            if (!IsVisible || !SystemParameters.ClientAreaAnimation) {
                StopScroll();
                scroll.ScrollToVerticalOffset(scrollTo);
            } else if (!scrolling) {
                scrolling = true;
                CompositionTarget.Rendering += ScrollTick;
            }
        }
        void StopScroll() {
            if (!scrolling) return;
            scrolling = false;
            lastScroll = null;
            CompositionTarget.Rendering -= ScrollTick;
        }
        void ScrollTick(object o, EventArgs e) {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastScroll) return;
            double dt = lastScroll.HasValue ? (now - lastScroll.Value).TotalSeconds : 1.0 / 60;
            lastScroll = now;
            // A collapsing section can put the old target beyond the end of the page.
            scrollTo = Math.Min(scrollTo, scroll.ScrollableHeight);
            double at = scroll.VerticalOffset, d = scrollTo - at;
            double step = d * (1 - Math.Pow(0.72, 60 * Math.Max(0, dt)));
            if (Math.Abs(d) <= 1) { StopScroll(); scroll.ScrollToVerticalOffset(scrollTo); return; }
            scroll.ScrollToVerticalOffset(at + Math.Sign(d) * Math.Max(1, Math.Abs(step)));
        }

        /// <summary>Every sentence that quotes a guard temperature reads it from the profile, so a new model only
        /// has to change GuardLimits and the words follow.</summary>
        void GuardText() {
            var g = E.P.Guard;
            SyncGuardLine();
            txtMaxCoolSub.Text = L.T("Below ") + g.MaxFanCoolBelow + L.T("° for ") + (g.MaxFanCoolSeconds / 60) + L.T(" minutes");
            txtGuardNote.Text = L.F("{0} forces {1} when the CPU stays above {2}° for a minute", Program.DisplayName, E.GuardLevel > 0 ? L.F("at least {0}", E.Rpm(E.GuardLevel)) : L.T("max fan"), E.GuardCpuHot);
        }
        /// <summary>Switching the safety net off is the one thing in here that asks twice, wherever it is switched off from.</summary>
        bool ConfirmGuardOff() {
            return MessageBox.Show(IsVisible ? (Window)this : null,
                L.F("Turn the thermal guard off?\n\nThe guard forces both fans to maximum when the CPU stays above {0}° for a minute while the fans are quiet, or the fans read stalled while the machine is warm. With it off, nothing in {1} will step in.\n\nTurn it off?", E.GuardCpuHot, Program.DisplayName),
                Program.DisplayName, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }
        void BuildIcons() {
            for (int i = 0; i < E.ModeCount; i++) icons[i] = MakeIcon(Ui.ModeColor(i), 32);     // tray: 32 px, the mark fills the box
        }
        void SetAppIcon(int mode) {
            try {
                if (appIcons[mode] == null)
                    using (var big = MakeIcon(Ui.ModeColor(mode), 256))
                        appIcons[mode] = Imaging.CreateBitmapSourceFromHIcon(big.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                Icon = appIcons[mode];
            } catch { }
        }

        /// <summary>The mark as an icon: a rounded square rotated 45°, filled, exactly like the one on the rail.</summary>
        public static SD.Icon MakeIcon(Color c, int size) {
            using (var bmp = DrawMark(SD.Color.FromArgb(c.R, c.G, c.B), size)) return SD.Icon.FromHandle(bmp.GetHicon());
        }
        public static SD.Bitmap DrawMark(SD.Color c, int size) { return DrawMark(c, size, null); }
        /// <summary>#227: with Digits the label gets the whole icon and takes the mode colour itself.</summary>
        public static SD.Bitmap DrawMark(SD.Color c, int size, string label, bool digits = false) {
            var bmp = new SD.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = SD.Graphics.FromImage(bmp)) {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(SD.Color.Transparent);
                float mid = size / 2f;
                if (!digits || label == null) {
                    float side = size * 0.74f;
                    float radius = side * (label == null ? 0.15f : 0.11f);
                    // Same light-to-dark ramp as the mark on the rail and on the website. The path is already rotated,
                    // so the gradient is simply vertical in device space: top point light, bottom point dark. The end
                    // points are pushed a little past the shape so GDI+ does not band at the extremes.
                    float half = side * 0.71f;
                    using (var path = RoundSquare(mid, side, radius, mid))
                    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(
                            new SD.PointF(0, mid - half - 1), new SD.PointF(0, mid + half + 1),
                            Shade(c, 0.24f), Shade(c, -0.28f)))
                        g.FillPath(b, path);
                }
                if (label == null) return bmp;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                float em = size * (label.Length >= 3 ? 0.46f : 0.68f);
                using (var path = new System.Drawing.Drawing2D.GraphicsPath())
                using (var family = new SD.FontFamily("Segoe UI")) {
                    path.AddString(label, family, (int)SD.FontStyle.Bold, em, new SD.PointF(0, 0), SD.StringFormat.GenericTypographic);
                    var bounds = path.GetBounds();
                    // Fit the ink, not the font box. Three digits need narrowing to keep 100 readable at 16 px.
                    float sy = digits ? size * (label.Length >= 3 ? 0.65f : 0.80f) / bounds.Height : 1;
                    float sx = digits ? Math.Min(sy, size * 0.92f / bounds.Width) : 1;
                    using (var m = new System.Drawing.Drawing2D.Matrix(sx, 0, 0, sy,
                            mid - (bounds.X + bounds.Width / 2) * sx, mid - (bounds.Y + bounds.Height / 2) * sy)) path.Transform(m);
                    // A dark edge keeps the mode colour legible on light taskbars.
                    if (digits) using (var pen = new SD.Pen(SD.Color.FromArgb(175, 12, 12, 16), size * 0.075f)) {
                        pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                        g.DrawPath(pen, path);
                    }
                    using (var fill = new SD.SolidBrush(digits ? c : SD.Color.White)) g.FillPath(fill, path);
                }
            }
            return bmp;
        }
        /// <summary>Writes a multi-size .ico (PNG-compressed entries) of the mark; used by build.cmd via "--make-ico app.ico".</summary>
        public static void WriteIco(string path, Color c) {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            var blobs = new List<byte[]>();
            foreach (int s in sizes) {
                using (var bmp = DrawMark(SD.Color.FromArgb(c.R, c.G, c.B), s)) {
                    if (s >= 256) { using (var ms = new System.IO.MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); blobs.Add(ms.ToArray()); } }
                    else blobs.Add(Dib32(bmp));     // classic DIB frames for the small sizes: what Explorer and GDI expect
                }
            }
            using (var fs = System.IO.File.Create(path))
            using (var w = new System.IO.BinaryWriter(fs)) {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++) {
                    int s = sizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(blobs[i].Length);
                    w.Write(offset);
                    offset += blobs[i].Length;
                }
                foreach (var b in blobs) w.Write(b);
            }
        }
        /// <summary>32-bpp bottom-up DIB with an empty AND mask, the classic .ico frame format.</summary>
        static byte[] Dib32(SD.Bitmap bmp) {
            int w = bmp.Width, h = bmp.Height, maskRow = ((w + 31) / 32) * 4;
            using (var ms = new System.IO.MemoryStream())
            using (var bw = new System.IO.BinaryWriter(ms)) {
                bw.Write(40);
                bw.Write(w);
                bw.Write(h * 2);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(0);
                bw.Write(w * h * 4 + maskRow * h);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                for (int y = h - 1; y >= 0; y--)
                    for (int x = 0; x < w; x++) { var p = bmp.GetPixel(x, y); bw.Write(p.B); bw.Write(p.G); bw.Write(p.R); bw.Write(p.A); }
                bw.Write(new byte[maskRow * h]);
                bw.Flush();
                return ms.ToArray();
            }
        }
        /// <summary>Toward white for a positive amount, toward black for a negative one.</summary>
        static SD.Color Shade(SD.Color c, float t) {
            int to = t > 0 ? 255 : 0;
            float k = Math.Abs(t);
            return SD.Color.FromArgb(c.A,
                (int)Math.Round(c.R + (to - c.R) * k),
                (int)Math.Round(c.G + (to - c.G) * k),
                (int)Math.Round(c.B + (to - c.B) * k));
        }
        static System.Drawing.Drawing2D.GraphicsPath RoundSquare(float center, float side, float radius, float rotateAbout) {
            var p = new System.Drawing.Drawing2D.GraphicsPath();
            float x = center - side / 2, y = center - side / 2, d = radius * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + side - d, y, d, d, 270, 90);
            p.AddArc(x + side - d, y + side - d, d, d, 0, 90);
            p.AddArc(x, y + side - d, d, d, 90, 90);
            p.CloseFigure();
            using (var m = new System.Drawing.Drawing2D.Matrix()) { m.RotateAt(45f, new SD.PointF(rotateAbout, rotateAbout)); p.Transform(m); }
            return p;
        }

        // ---------- the tray menu: everything the panel can do, without opening it ----------
        readonly List<WF.ToolStripMenuItem> trayFan = new List<WF.ToolStripMenuItem>(), trayGfx = new List<WF.ToolStripMenuItem>();
        WF.ToolStripMenuItem trayLight;
        WF.ToolStripMenuItem Item(string text, Action click) {
            var it = new WF.ToolStripMenuItem(text);
            if (click != null) it.Click += delegate { click(); };
            return it;
        }
        void BuildTray() {
            var menu = new WF.ContextMenuStrip { ShowCheckMargin = true, ShowImageMargin = false };
            var head = new WF.ToolStripMenuItem(Program.DisplayName + "   " + Program.Version) { Enabled = false };
            menu.Items.Add(head);
            menu.Items.Add(new WF.ToolStripSeparator());
            for (int i = 0; i < E.ModeCount; i++) {
                int idx = i;
                var it = Item(L.T(Engine.ModeNames[i]), delegate { ApplyModeAsync(idx); });
                trayModes[i] = it;
                menu.Items.Add(it);
            }
            menu.Items.Add(new WF.ToolStripSeparator());

            // Fan
            var fanMenu = new WF.ToolStripMenuItem(L.T("Fan"));
            for (int i = 0; i < (E.P.FirmwareFansOnly ? 2 : Choice.Fan.Length); i++) {
                FanMode m = Choice.FanModes[i];
                var it = Item(L.T(Choice.Fan[i]), delegate { Bg(delegate { E.SetFan(m, E.S.Fan1, E.S.Fan2, false); }); });
                trayFan.Add(it);
                fanMenu.DropDownItems.Add(it);
            }
            menu.Items.Add(fanMenu);

            // Screen: the refresh rate, and the graphics mode for anyone who switches between hybrid and the MUX
            var gfxMenu = new WF.ToolStripMenuItem(L.T("Screen"));
            foreach (int hz in Display.Choices()) {
                int h = hz; var it = Item(hz + L.T(" Hz refresh rate"), delegate { Bg(delegate { E.SetRefreshRate(h); }); }); it.Tag = hz;
                trayHz.Add(it);
                gfxMenu.DropDownItems.Add(it);
            }
            var gfxModes = new List<int>();
            foreach (int mode in Engine.GpuModeOrder) if (E.GpuModeOffered(mode)) gfxModes.Add(mode);
            if (gfxModes.Count >= 2) {
                gfxMenu.DropDownItems.Add(new WF.ToolStripSeparator());
                foreach (int mode in gfxModes) {
                    int m = mode;
                    var it = Item(L.T(Engine.GpuModeNames[m]) + L.T(" graphics"), delegate { SwitchGraphics(m); }); it.Tag = m;
                    trayGfx.Add(it);
                    gfxMenu.DropDownItems.Add(it);
                }
            }
            if (gfxMenu.DropDownItems.Count > 0) menu.Items.Add(gfxMenu);

            // Keyboard: on or off. Which effect and what colour is a decision you make once, looking at it.
            if (E.Light != null) {
                trayLight = Item(L.T("Keyboard lighting"), delegate {
                    int fx = E.S.LightEffect;
                    int m = E.S.Light == 0 ? 1 : 0;          // back on in whatever mode it was last in
                    Bg(delegate { E.SetLight(m, fx, false); });
                });
                menu.Items.Add(trayLight);
            }

            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(Item(L.T("Show ") + Program.DisplayName, delegate { ShowPanel(); }));
            menu.Items.Add(Item(L.T("Exit"), delegate { ExitApp(); }));
            menu.Opening += delegate { RefreshTray(); };
            // Explorer tells everyone when it has a new taskbar, and Windows keeps that message from an elevated
            // window unless it is let through: without it the icon was gone for good after Explorer restarted.
            try { ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), 1); } catch (Exception ex) { Log.Write("tray: " + ex.Message); }
            tray = new WF.NotifyIcon { Icon = icons[1], Text = Program.DisplayName, Visible = true, ContextMenuStrip = menu };
            tray.MouseClick += delegate(object o, WF.MouseEventArgs me) { if (me.Button == WF.MouseButtons.Left) TogglePanel(); };
            tray.MouseMove += delegate { TrayHovered(); };
            tray.BalloonTipClicked += delegate { ShowPanel(); Navigate(Page.Bench, true); };          // the only balloon is the benchmark's
        }
        /// <summary>Tick what is currently true. Called when the menu opens and after every state change.</summary>
        void RefreshTray() {
            if (tray == null) return;
            var S = E.S;
            for (int i = 0; i < E.ModeCount; i++) trayModes[i].Checked = i == E.ModeIndex;
            for (int i = 0; i < trayFan.Count; i++) trayFan[i].Checked = S.Fan == Choice.FanModes[i];
            int hzNow = Display.CurrentHz();
            foreach (var it in trayHz) it.Checked = (int)it.Tag == hzNow;
            int gfx = E.GpuModePending >= 0 ? E.GpuModePending : E.GpuMode;
            foreach (var it in trayGfx) it.Checked = (int)it.Tag == gfx;
            if (trayLight != null) trayLight.Checked = S.Light != 0;
        }
        /// <summary>Write a graphics mode and offer the restart it needs; shared by the Settings page and the tray.</summary>
        void SwitchGraphics(int m) {
            int current = E.GpuModePending >= 0 ? E.GpuModePending : E.GpuMode;
            if (m == current) return;
            var answer = MessageBox.Show(L.T("Switch graphics to ") + L.T(Engine.GpuModeNames[m]) + L.T("?\n\nThe change is written now and takes effect after a restart, the same way OMEN Gaming Hub does it.\n\nRestart now?"),
                Program.DisplayName, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) { Refresh(); return; }
            Bg(delegate {                            // the write waits for the firmware, and the window must not
                bool ok = E.SetGpuMode(m);
                Dispatcher.BeginInvoke((Action)delegate {
                    if (!ok) { Refresh(); return; }
                    if (answer == MessageBoxResult.Yes) { try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5 /c \"" + Program.DisplayName + L.T(": graphics mode change\"")) { CreateNoWindow = true, UseShellExecute = false }); } catch (Exception ex) { ShowToast(L.T("Restart failed: ") + ex.Message, true); } }
                    else ShowToast(L.T(Engine.GpuModeNames[m]) + L.T(" after the next restart"), false);
                    Refresh();
                });
            });
        }

        // ---------- benchmark ----------
        void BuildBench() {
            bench = new Bench(E, E.Hw.IsDemo);
            benchPage = new BenchPage(E, bench);
            pageHost.Children.Add(benchPage);
            pages[(int)Page.Bench] = benchPage;
            benchPage.StartClicked += StartBench;
            benchPage.Toast += delegate(string m, bool err) { ShowToast(m, err); };
            benchPage.Resized += delegate { Remeasure(Page.Bench); };
            benchPage.StopKey = BenchKey;
            bench.Changed += delegate { Dispatcher.BeginInvoke((Action)OnBenchChanged); };
            bench.Finished += delegate(BenchRun r) { Dispatcher.BeginInvoke((Action)delegate { OnBenchFinished(r); }); };
            bench.EndedEarly += delegate(string why) { Dispatcher.BeginInvoke((Action)delegate { OnBenchEnded(why); }); };
        }
        /// <summary>Start a run: the page's Start, Run again, or the hotkey. Ohman steps out of the way and says once
        /// what to do; the pill takes over when the game is found.</summary>
        void StartBench() {
            if (!bench.ToolReady || !bench.Start()) {
                if (!IsVisible) ShowPanel();
                Navigate(Page.Bench, true);
                benchPage.Render();
                return;
            }
            PollRate();
            if (pill != null) pill.Off();                 // the last run's result pill, if it is still up
            benchPage.RunStarted();
            Hotkey hk = BenchKey();
            if (osd == null) osd = new Osd();
            osd.Flash(L.T("Benchmark"), L.T("Switch to your game") + (!hk.IsEmpty ? " · " + hk + L.T(" stops it") : ""), Ui.Accent.Color, ICO_BENCH);
            if (IsVisible) HideToTray();
        }
        /// <summary>The key that stops a run from inside the game, or none: shortcuts off, unset, or refused by Windows
        /// because another program has it. A hint must not name a key that does nothing.</summary>
        Hotkey BenchKey() { return KeyFor(HotkeyAction.Benchmark); }
        Hotkey KeyFor(HotkeyAction a) {
            Hotkey hk = E.GetHotkey(a);
            return E.S.Hotkeys && !hk.IsEmpty && !hotkeyBusy[(int)a] ? hk : Hotkey.None;
        }
        void ToggleBench() { if (bench.Running) bench.Stop(); else StartBench(); }
        /// <summary>--bench-selftest, simulated build only: the whole state machine once, on simulated frames, and out.</summary>
        void BenchSelfTest() {
            int w = bench.WarmChoice, m = bench.MeasureChoice;
            bench.SetChoices(2, 0, false);   // this run only: the owner's choices stay as they are
            bench.Finished += delegate(BenchRun r) { Log.Write("selftest: finished " + r.Id + " frames=" + r.Frames + " avg=" + r.AvgFps.ToString("0.0") + " low1=" + r.Low1.ToString("0.0") + " stutter=" + r.StutterPct.ToString("0.00") + " samples=" + r.Samples.Count); Dispatcher.BeginInvoke((Action)delegate { bench.SetChoices(w, m, false); ExitApp(); }); };
            bench.EndedEarly += delegate(string why) { Log.Write("selftest: ended early: " + why); Dispatcher.BeginInvoke((Action)delegate { bench.SetChoices(w, m, false); ExitApp(); }); };
            Log.Write("selftest: starting");
            StartBench();
        }

        BenchPhase lastPhase = BenchPhase.Idle;
        void OnBenchChanged() {
            var v = bench.Snapshot();
            if (v.Phase != lastPhase) { lastPhase = v.Phase; PollRate(); overlay.Hold(displayOff || bench.Running); }
            if (cur == Page.Bench && IsVisible) benchPage.Render();
            UpdatePill(v);
            TrayTip();
        }
        /// <summary>The pill follows the run while the game is in front, and is gone two seconds before measuring
        /// starts so the game is back on its own when the frames count.</summary>
        void UpdatePill(BenchView v) {
            if (!E.S.BenchPill) { if (pill != null) pill.Off(); return; }   // switched off in Settings
            if (pill == null) pill = new BenchPill();
            Color acc = Ui.Accent.Color;
            if (v.Phase == BenchPhase.Warming && !v.Paused) {
                double cap = v.WarmChoice == 1 ? 120 : 300;
                pill.Display(v.Window, acc, L.T("warm"), Ui.Col("#A8A3A0"), Ink.Clock(v.WarmSec), v.WarmChoice == 1 ? L.T("of 2:00") : L.T("settling"), v.WarmSec / cap, Ink.Ref, 0);
            } else if (v.Phase == BenchPhase.Countdown && !v.Paused && v.CountLeft > 2) {
                pill.Display(v.Window, acc, L.T("measuring in"), Ui.Col("#A8A3A0"), Math.Ceiling(v.CountLeft).ToString("0", CultureInfo.InvariantCulture), "", -1, acc, 0);
            } else if (!pill.Timed) pill.Off();
        }
        void OnBenchFinished(BenchRun r) {
            benchPage.Finished(r);
            if (pill == null) pill = new BenchPill();
            var v = bench.Snapshot();
            if (E.S.BenchPill) pill.Display(v.Window, Ui.ModeColor(r.ModeIndex), Ink.F0(r.AvgFps), Ui.Col("#EDEAE8"), "", L.T("avg · ") + (double.IsNaN(r.Low1) ? "—" : Ink.F0(r.Low1)) + L.T(" low"), -1, Ink.Ref, 8);
            string line = r.Game + " · " + Ink.F0(r.AvgFps) + L.T(" fps avg") + (double.IsNaN(r.Low1) ? "" : " · " + Ink.F0(r.Low1) + " 1% low");
            if (r.SaveError.Length > 0) {
                // the result is on screen, but nowhere else: say so now rather than let it vanish at the next start
                string why = L.T("Benchmark done, but it could not be saved: ") + r.SaveError;
                if (IsVisible) ShowToast(why, true);
                else try { tray.ShowBalloonTip(8000, L.T("Benchmark not saved"), line + "\n" + r.SaveError, WF.ToolTipIcon.Warning); } catch { }
            }
            else if (IsVisible) { if (cur != Page.Bench) ShowToast(L.T("Benchmark done: ") + line, false); }
            else try { tray.ShowBalloonTip(5000, L.T("Benchmark done"), line + L.T("\nClick for the full result and the card."), WF.ToolTipIcon.None); } catch { }
            PollRate();
            TrayTip();
        }
        void OnBenchEnded(string why) {
            benchPage.EndedEarly(why);
            if (pill == null) pill = new BenchPill();
            var v = bench.Snapshot();
            bool asked = why == "stopped";
            if (asked) { pill.Off(); if (IsVisible) ShowToast(L.T("Benchmark stopped"), false); }
            else {
                if (E.S.BenchPill) pill.Display(v.Window, Ink.Warn, L.T("ended"), Ink.WarnText, "", why, -1, Ink.Warn, 6);
                if (IsVisible) ShowToast(L.T("Benchmark ended: ") + why, true);
                else try { tray.ShowBalloonTip(5000, L.T("Benchmark ended"), why, WF.ToolTipIcon.None); } catch { }
            }
            PollRate();
            TrayTip();
        }
        DispatcherTimer trayHover;                    // running while the mouse is on the icon, and a little after
        /// <summary>The mouse on the icon is somebody reading the numbers, so they are read as they are for an open
        /// window: on battery the GPU is otherwise not read at all, and the CPU only now and then.</summary>
        void TrayHovered() {
            if (exiting) return;
            if (trayHover == null) {
                trayHover = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                trayHover.Tick += delegate { trayHover.Stop(); PollRate(); };
            }
            bool was = trayHover.IsEnabled;
            trayHover.Stop(); trayHover.Start();
            if (!was) PollRate();
        }
        /// <summary>The second line of the tip. What is not known is left out, and a GPU nobody reads is not called asleep.</summary>
        string TrayTemps() {
            string cpu = double.IsNaN(E.CpuTemp) ? "" : "CPU " + Ink.F0(E.CpuTemp) + "°";
            string gpu = sensors == null || sensors.SkipGpu ? "" : E.GpuAsleep ? L.T("GPU asleep") : double.IsNaN(E.GpuTemp) ? "" : "GPU " + Ink.F0(E.GpuTemp) + "°";
            return cpu + (cpu.Length > 0 && gpu.Length > 0 ? " · " : "") + gpu;
        }
        void TrayTip() {
            if (tray == null || exiting) return;
            string tip, brief;                        // brief: the same without its least useful word, for when the temperatures need the room
            var v = bench == null ? null : bench.Snapshot();
            if (v != null && v.Phase != BenchPhase.Idle && v.Phase != BenchPhase.Fetching)
                tip = Program.DisplayName + L.T(" · benchmark · ") + (v.Phase == BenchPhase.Waiting ? L.T("waiting for a game") : v.Paused ? L.T("paused") : v.Phase == BenchPhase.Warming ? L.T("warming up ") + Ink.Clock(v.WarmSec)
                    : v.Phase == BenchPhase.Countdown ? L.T("starting") : L.T("measuring ") + Ink.Clock(v.MeasuredSec) + L.T(" of ") + Ink.Clock(v.MeasureTarget));
            else tip = Program.DisplayName + " · " + L.T(E.ModeName) + " · " + E.CurrentTdp + L.T(" W budget") + (E.GuardActive ? L.T(" · thermal guard") : E.S.Fan == FanMode.Max ? L.T(" · max fan") : "");
            brief = tip.Replace(L.T(" · benchmark"), "").Replace(" · " + E.CurrentTdp + L.T(" W budget"), "");
            string temps = TrayTemps();
            if (temps.Length > 0) tip = (tip.Length + 1 + temps.Length > 63 ? brief : tip) + "\n" + temps;
            if (tip.Length > 63) tip = tip.Substring(0, 63);          // all NotifyIcon takes
            if (tray.Text != tip) try { tray.Text = tip; } catch (Exception ex) { Log.Write("tray tip: " + ex.Message); }
        }

        // ---------- in-game overlay ----------
        void BuildOverlay() {
            overlayPage = new OverlayPage(E.S.Overlay, OverlayNow) { Key = delegate { return KeyFor(HotkeyAction.Overlay); },
                NoKey = delegate {
                    Hotkey k = E.GetHotkey(HotkeyAction.Overlay);
                    return k.IsEmpty ? L.T("No shortcut set") : !E.S.Hotkeys ? L.T("Shortcuts are switched off") : L.F("Another program uses {0}", k);
                } };
            pageHost.Children.Add(overlayPage);
            pages[(int)Page.Overlay] = overlayPage;
            overlay = new OverlayHost(E.S.Overlay, Dispatcher, OverlayNow);
            overlay.ShowingChanged += PollRate;
            // Seen at once, saved once the hand is off the slider.
            OverlayLook unsaved = null;
            overlaySave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            overlaySave.Tick += delegate { overlaySave.Stop(); OverlayLook l = unsaved; Bg(delegate { E.SetOverlay(l); }); };
            overlayPage.Changed += delegate(OverlayLook l) {
                StopListening();                    // the hand went elsewhere: the keys are not coming
                bool taller = l.Layout != overlayLook.Layout;
                UseOverlay(l); unsaved = l; overlaySave.Stop(); overlaySave.Start();
                if (taller && IsVisible && cur == Page.Overlay && screenshotPath == null) Morph(true);      // now, not later: the rows on the page set off this frame
            };
            overlayPage.IsVisibleChanged += delegate { if (screenshotPath == null) overlay.Preview(overlayPage.IsVisible ? new WindowInteropHelper(this).Handle : IntPtr.Zero); };
            // Set right there, unless the shortcuts are switched off as a whole: then the row with that switch is the answer.
            overlayPage.KeysClicked += delegate {
                if (!HotkeysOn) { if (!hotkeysOpen) ToggleHotkeyPanel(); ShowRow(hotkeyPanel); }
                else if (listening < 0) StartListening((int)HotkeyAction.Overlay);
            };
        }
        DateTime overlayFansAt = DateTime.MinValue;   // when the overlay last had the fans read for it
        OverlayLook overlayLook;                      // what the page and the game show now; the settings follow a moment later
        void UseOverlay(OverlayLook l) {
            overlayLook = l;
            sensors.Ram = l.Has(OverlayItem.Ram) && (l.On || cur == Page.Overlay);
            if (screenshotPath == null) overlay.Set(l);
            PollRate();
        }
        /// <summary>The numbers as they stand, for the overlay and for its page.</summary>
        OverlayData OverlayNow() {
            return new OverlayData { S = lastSensors, Fans = E.RecentFanLevels(30), RpmPerLevel = E.P.RpmPerLevel, FanCeiling = E.P.Curve == null ? 0 : E.P.Curve.Ceiling,
                Accent = Ui.ModeColor(E.ModeIndex), WarnAt = E.P.Guard.WarnAt, HotAt = E.GuardCpuHot };
        }
        /// <summary>The hotkey: the overlay comes or goes, and the flash says which.</summary>
        void ToggleOverlay() {
            var l = overlayLook.Clone();
            // What is on the screen decides, not the tab: not to be seen means show it, right here.
            bool was = overlay.Showing, here = !(l.On && was) && overlay.ShowHere();
            if (!(l.On && here)) l.On = !l.On;
            overlaySave.Stop();
            UseOverlay(l);
            overlayPage.Sync(l, true);
            Bg(delegate { E.SetOverlay(l); });
            if (osd == null) osd = new Osd();
            osd.Switch(L.T("Overlay"), L.T(!l.On ? "Off" : overlay.Held ? "After the benchmark" : l.WantsAny ? "On" : "Nothing picked to show"), l.On, Ui.Accent.Color, OverlaySolid);
        }

        // ---------- battery ----------
        void BuildBattery() {
            batteryPage = new BatteryPage();
            batteryPage.RefreshClicked += delegate { ReadBatteryAsync(true); };
            pageHost.Children.Add(batteryPage);
            pages[(int)Page.Battery] = batteryPage;
        }
        void ReadBatteryAsync(bool force) {
            if (batteryReading) return;
            if (!force && batteryReadAt != DateTime.MinValue && (DateTime.Now - batteryReadAt).TotalSeconds < 10) return;
            batteryReading = true;
            if (force || batteryReadAt == DateTime.MinValue) batteryPage.SetLoading();
            bool demo = E.Hw.IsDemo;
            ThreadPool.QueueUserWorkItem(delegate {
                BatteryHealth h = null;
                try { h = BatteryReader.Read(demo); }
                catch (Exception ex) { Log.Write("battery read: " + ex.Message); h = new BatteryHealth { ReadAt = DateTime.Now }; }
                Dispatcher.BeginInvoke((Action)delegate {
                    batteryReading = false;
                    batteryReadAt = DateTime.Now;
                    if (h != null && h.HasPowerStatus) batteryOnBattery = h.OnBattery;
                    if (batteryPage.Show(h)) Remeasure(Page.Battery);
                });
            });
        }

        void Wire() {
            foreach (string n in new[] { "HeadHome", "HeadFans", "HeadKbd", "HeadSettings", "DragStrip" })
                F<FrameworkElement>(n).MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs me) { if (me.LeftButton == MouseButtonState.Pressed) Drag(); };
            foreach (var h in new[] { benchPage.Head, benchPage.RunsHead, benchPage.ShareHead, overlayPage.Head, batteryPage.Head })
                h.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs me) { if (me.LeftButton == MouseButtonState.Pressed) Drag(); };
            btnClose.Click += delegate { HideToTray(); };
            powerDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            powerDebounce.Tick += delegate { powerDebounce.Stop(); int off = (int)slPower.Value; Bg(delegate { E.SetTdpOffset(off, false); }); };
            slPower.ValueChanged += delegate {
                txtPower.Text = "+" + (int)slPower.Value + " W";
                if (!syncing) { powerDebounce.Stop(); powerDebounce.Start(); }
            };
        }

        // ---------- pages ----------
        void Navigate(Page p, bool animate) {
            if (p != Page.Settings || cur != Page.Settings) StopListening();
            if (p == cur && pageShown) return;
            StopScroll();
            bool wasKbd = cur == Page.Keyboard;
            var old = pageShown ? pages[(int)cur] : null;
            cur = p;
            pageShown = true;
            var page = pages[(int)p];
            bool live = animate && screenshotPath == null && IsVisible && old != null && old != page;
            for (int i = 0; i < pages.Length; i++) if (pages[i] != page && !(live && pages[i] == old)) ShowPage(pages[i], false);
            pageHost.Width = p == Page.Keyboard ? KbdPageW : PageW;
            for (int i = 0; i < nav.Length; i++) nav[i].SetSelected(i == (int)p);
            if (p == Page.Keyboard) ApplyEditorState();
            else if (wasKbd) RefreshLighting();
            if (p == Page.Settings) {
                scroll.ScrollToTop();
                scrollTo = 0;
                UpdateKeyStatus();
                UpdateUpdateRow();
                txtMachine.Text = E.Hw.IsDemo && screenshotPath == null ? L.T("simulated hardware") : (E.BiosOk ? L.T("board ") + E.Board : L.T("firmware unavailable"));
            }
            if (p == Page.Fans) RefreshFans(false);
            if (p == Page.Battery) ReadBatteryAsync(false);
            if (overlayLook != null) sensors.Ram = overlayLook.Has(OverlayItem.Ram) && (overlayLook.On || p == Page.Overlay);
            // the page has to be Visible before Morph measures it: a Collapsed element reports no desired size at all
            if (!live) ShowPage(page, true);
            else { page.BeginAnimation(UIElement.OpacityProperty, null); page.Opacity = 0; page.IsHitTestVisible = true; page.RenderTransform = null; page.Visibility = Visibility.Visible; }
            double was = ActualWidth * ActualHeight;
            Morph(animate);
            if (live) CrossFade(old, page, (RailW + pageHost.Width) * Math.Ceiling(NaturalHeight()) > was);
            // Render, not Loaded: Loaded sits below Render and Input, so every sensor tick, toast and Refresh that
            // lands first pushes the pill back another pass. Render is still after layout, which is all it needs.
            Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate { PlaceRailPill(animate); });
            Log.Write("page " + p);
        }

        /// <summary>Something changed how tall page p wants to be. Re-aim the window once layout has caught up; see the
        /// note on pageHost.SizeChanged for why the layout pass cannot be relied on to do this by itself.</summary>
        void Remeasure(Page p) {
            if (cur != p || !IsVisible || screenshotPath != null) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)delegate { if (cur == p) Morph(true); });
        }

        /// <summary>Park a page in a known state, visible and opaque or collapsed; any running fade is dropped.</summary>
        static void ShowPage(FrameworkElement page, bool on) {
            page.BeginAnimation(UIElement.OpacityProperty, null);
            page.Opacity = 1;
            page.IsHitTestVisible = true;
            page.RenderTransform = null;
            page.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>The Dynamic-Island order: the old page drops out fast; the new one arrives once the frame has mostly got there
        /// when growing (it would otherwise be revealed by the moving edge), almost at once when shrinking (it fits inside the old frame).</summary>
        // the two fades overlap rather than meeting: with the frame now moving from the first frame, the incoming page
        // can start while the outgoing one is still going, and the panel is never briefly empty
        const int FadeOutMs = 110, FadeInMs = 170, GrowDelayMs = 70, ShrinkDelayMs = 25;
        void CrossFade(FrameworkElement old, FrameworkElement page, bool grow) {
            old.IsHitTestVisible = false;                                                 // it overlaps the new page in the host grid
            var outAn = new DoubleAnimation(old.Opacity, 0, TimeSpan.FromMilliseconds(FadeOutMs)) { FillBehavior = FillBehavior.HoldEnd, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            outAn.Completed += delegate { if (pages[(int)cur] != old) ShowPage(old, false); };
            old.BeginAnimation(UIElement.OpacityProperty, outAn);
            var tt = new TranslateTransform(0, 0);
            page.RenderTransform = tt;
            var delay = TimeSpan.FromMilliseconds(grow ? GrowDelayMs : ShrinkDelayMs);
            var inAn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(FadeInMs)) { BeginTime = delay, FillBehavior = FillBehavior.HoldEnd, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            inAn.Completed += delegate { if (pages[(int)cur] == page) { page.Opacity = 1; page.BeginAnimation(UIElement.OpacityProperty, null); } };
            page.BeginAnimation(UIElement.OpacityProperty, inAn);
            var slide = new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(360)) { BeginTime = delay, FillBehavior = FillBehavior.Stop, EasingFunction = new SpringEase() };
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        // ---------- the morph: four edge springs, one SetWindowPos per rendered frame, no WPF animation on the window itself ----------
        // Why it is built this way (see anim-report.md):
        //  * CompositionTarget.Rendering + RenderingTime: WPF snaps that time to the next vsync, so every step is one display frame.
        //  * WM_ENTERSIZEMOVE/WM_EXITSIZEMOVE around the morph: WPF then presents each resized frame synchronously inside WM_SIZE
        //    (HwndTarget.OnResize only waits for the present during user resizes), so the DWM never composes the new frame with old content.
        //  * SWP_NOCOPYBITS: nothing of the old surface is worth copying, WPF repaints everything. No SWP_NOSENDCHANGING: WPF uses
        //    WM_WINDOWPOSCHANGING to park its render thread while USER swaps the surface.
        //  * Edges, not left+width: each edge is rounded to device pixels on its own, so a right-anchored move never wobbles the right edge.
        const int WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;
        const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_NOCOPYBITS = 0x0100, SWP_NOOWNERZORDER = 0x0200;
        // springs in Apple's (duration, bounce) form: w0 = 2π/duration, zeta = 1 - bounce. Grow: 1.5 px of overshoot on 240 px, 90 % there
        // at 208 ms. Shrink: critically damped, 90 % at 200 ms; a window that shrinks and comes back reads as a glitch.
        internal const double GrowDur = 0.40, GrowBounce = 0.15, ShrinkDur = 0.32, ShrinkBounce = 0.0, MorphMaxSec = 1.2;
        bool morphing, morphGrow, morphTicking, morphSizeMove;
        TimeSpan morphLast;
        long morphWall;
        double morphAge;
        readonly double[] mx = new double[4], mv = new double[4], mt = new double[4];   // edges l, t, r, b in physical pixels: position, velocity, target
        double morphTargetW, morphTargetH;                                               // target logical size in DIPs (for rail pill and final Width/Height)
        readonly int[] mpx = new int[4];                                                // last device rect sent, so an unchanged frame costs nothing

        Vector DpiScale() {
            var ps = PresentationSource.FromVisual(this);
            if (ps == null || ps.CompositionTarget == null) return new Vector(1.0, 1.0);
            var m = ps.CompositionTarget.TransformToDevice;
            return new Vector(m.M11 > 0 ? m.M11 : 1.0, m.M22 > 0 ? m.M22 : 1.0);
        }
        /// <summary>Working area of the monitor holding this window, in physical pixels.</summary>
        WinRect CurrentWorkAreaPx(Vector dpi) {
            if (hwnd != IntPtr.Zero) {
                IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (mon != IntPtr.Zero) {
                    var mi = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                    if (GetMonitorInfo(mon, ref mi) && mi.Work.Width > 0 && mi.Work.Height > 0) return mi.Work;
                }
            }
            var wa = SystemParameters.WorkArea;
            return new WinRect {
                Left = (int)Math.Round(wa.Left * dpi.X), Top = (int)Math.Round(wa.Top * dpi.Y),
                Right = (int)Math.Round(wa.Right * dpi.X), Bottom = (int)Math.Round(wa.Bottom * dpi.Y)
            };
        }
        double CurrentWorkHeightDip() {
            Vector dpi = DpiScale();
            return CurrentWorkAreaPx(dpi).Height / dpi.Y;
        }
        static WinRect ClampToWorkArea(WinRect current, WinRect workArea, int width, int height, int padX, int padY) {
            int left = current.Left, top = current.Top;
            // a monitor to the left or above that is gone leaves the window out there
            if (left < workArea.Left) left = workArea.Left + padX;
            if (top < workArea.Top) top = workArea.Top + padY;
            if (left + width > workArea.Right - padX) left = Math.Max(workArea.Left + padX, workArea.Right - padX - width);
            if (top + height > workArea.Bottom - padY) top = Math.Max(workArea.Top + padY, workArea.Bottom - padY - height);
            return new WinRect { Left = left, Top = top, Right = left + width, Bottom = top + height };
        }
        static bool WithinPx(WinRect a, WinRect b, int tolerance) {
            return Math.Abs(a.Left - b.Left) <= tolerance && Math.Abs(a.Top - b.Top) <= tolerance
                && Math.Abs(a.Width - b.Width) <= tolerance && Math.Abs(a.Height - b.Height) <= tolerance;
        }
        static bool SameMorphTarget(double[] target, WinRect next) {
            return Math.Abs(target[0] - next.Left) < 0.5 && Math.Abs(target[1] - next.Top) < 0.5
                && Math.Abs(target[2] - next.Right) < 0.5 && Math.Abs(target[3] - next.Bottom) < 0.5;
        }

        void Morph(bool animate) {
            if (pageHost == null || dragging) return;
            double widthDip = RailW + pageHost.Width, natural = NaturalHeight();
            if (natural < 100) return;

            Vector dpi = DpiScale();
            WinRect workArea = CurrentWorkAreaPx(dpi);
            double heightDip = Math.Min(Math.Ceiling(natural), Math.Max(360, workArea.Height / dpi.Y - 24));
            int widthPx = (int)Math.Round(widthDip * dpi.X), heightPx = (int)Math.Round(heightDip * dpi.Y);

            WinRect current = new WinRect();
            bool hasRect = hwnd != IntPtr.Zero && GetWindowRect(hwnd, out current);
            bool canMove = IsVisible && screenshotPath == null && hasRect && current.Left > -30000 && current.Top > -30000;
            WinRect target = canMove
                ? ClampToWorkArea(current, workArea, widthPx, heightPx, (int)Math.Round(6 * dpi.X), (int)Math.Round(6 * dpi.Y))
                : new WinRect { Left = current.Left, Top = current.Top, Right = current.Left + widthPx, Bottom = current.Top + heightPx };

            if (!animate || !IsVisible || screenshotPath != null || !hasRect) {
                SnapBounds(widthDip, heightDip, current, target, canMove);
                return;
            }
            StartMorph(current, target, widthDip, heightDip);
        }
        void SnapBounds(double widthDip, double heightDip, WinRect current, WinRect target, bool canMove) {
            StopMorph();
            Width = widthDip;
            Height = heightDip;
            if (canMove && (target.Left != current.Left || target.Top != current.Top))
                SetWindowPos(hwnd, IntPtr.Zero, target.Left, target.Top, target.Width, target.Height,
                    SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_NOCOPYBITS);
        }
        void StartMorph(WinRect current, WinRect target, double widthDip, double heightDip) {
            if (!morphing) {
                if (WithinPx(current, target, 1)) return;
                mx[0] = current.Left; mx[1] = current.Top; mx[2] = current.Right; mx[3] = current.Bottom;
                for (int i = 0; i < 4; i++) mv[i] = 0;
                mpx[0] = int.MinValue;
                morphAge = 0;
            } else if (SameMorphTarget(mt, target)) return;
            morphGrow = (double)target.Width * target.Height > (mx[2] - mx[0]) * (mx[3] - mx[1]);   // retargets keep velocity
            mt[0] = target.Left; mt[1] = target.Top; mt[2] = target.Right; mt[3] = target.Bottom;
            morphTargetW = widthDip;
            morphTargetH = heightDip;
            morphLast = TimeSpan.Zero;
            morphWall = Stopwatch.GetTimestamp();
            if (!morphing) {
                morphing = true;
                SendMessage(hwnd, WM_ENTERSIZEMOVE, IntPtr.Zero, IntPtr.Zero);
                morphSizeMove = true;
                CompositionTarget.Rendering += MorphTick;
            }
        }
        /// <summary>What the visible page wants to be, measured with no height limit (Settings is a fixed, scrolling page). Only the
        /// current page counts: the outgoing one is still in the host while it fades.</summary>
        double NaturalHeight() {
            if (cur == Page.Settings) return SettingsH;
            if (cur == Page.Bench) return benchPage.Fit(CurrentWorkHeightDip() - 24);
            if (cur == Page.Overlay) return overlayPage.Fit(CurrentWorkHeightDip() - 24);
            if (cur == Page.Battery) return batteryPage.Fit(CurrentWorkHeightDip() - 24);
            var page = pages[(int)cur];
            if (page == null || pageHost.Width <= 0) return 0;
            page.Measure(new Size(pageHost.Width, double.PositiveInfinity));
            // #226: without the fan graph the page can be shorter than its navigation buttons.
            rail.Measure(new Size(RailW, double.PositiveInfinity));
            return Math.Max(page.DesiredSize.Height, rail.DesiredSize.Height);
        }
        void StopMorph() {
            if (!morphing) return;
            morphing = false;
            CompositionTarget.Rendering -= MorphTick;
            if (morphSizeMove) { morphSizeMove = false; SendMessage(hwnd, WM_EXITSIZEMOVE, IntPtr.Zero, IntPtr.Zero); }
        }
        void MorphTick(object o, EventArgs e) {
            var re = e as RenderingEventArgs;
            if (re == null || morphTicking || !morphing) return;
            if (re.RenderingTime == morphLast) return;          // WPF re-raises Rendering (same locked tick time) inside the synchronous render our own SetWindowPos causes
            double dt;
            if (morphLast == TimeSpan.Zero) dt = Math.Max(1.0 / 120, Math.Min(1.0 / 30, (Stopwatch.GetTimestamp() - morphWall) / (double)Stopwatch.Frequency));   // first frame moves too
            else dt = Math.Min(0.05, (re.RenderingTime - morphLast).TotalSeconds);      // a stall is not a leap
            morphLast = re.RenderingTime;
            morphAge += dt;
            double w0 = 2 * Math.PI / (morphGrow ? GrowDur : ShrinkDur), zeta = 1 - (morphGrow ? GrowBounce : ShrinkBounce);
            bool settled = morphAge >= MorphMaxSec;
            if (!settled) {
                settled = true;
                for (int i = 0; i < 4; i++) {
                    Ui.SpringStep(ref mx[i], ref mv[i], mt[i], dt, w0, zeta);
                    if (Math.Abs(mx[i] - mt[i]) > 0.25 || Math.Abs(mv[i]) > 6) settled = false;
                }
            }
            if (settled) for (int i = 0; i < 4; i++) { mx[i] = mt[i]; mv[i] = 0; }
            morphTicking = true;
            try { ApplyBounds(mx[0], mx[1], mx[2], mx[3]); } finally { morphTicking = false; }
            if (settled) {
                StopMorph();
                Width = morphTargetW;
                Height = morphTargetH;
                E.S.WinX = (int)Math.Round(Left);
                E.S.WinY = (int)Math.Round(Top);
                Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate { PlaceRailPill(true); });   // residual is sub-pixel; Glide snaps it
            }
        }
        void ApplyBounds(double l, double t, double r, double b) {
            int x0 = (int)Math.Round(l), y0 = (int)Math.Round(t), x1 = (int)Math.Round(r), y1 = (int)Math.Round(b);
            if (x0 == mpx[0] && y0 == mpx[1] && x1 == mpx[2] && y1 == mpx[3]) return;
            mpx[0] = x0;
            mpx[1] = y0;
            mpx[2] = x1;
            mpx[3] = y1;
            SetWindowPos(hwnd, IntPtr.Zero, x0, y0, x1 - x0, y1 - y0, SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_NOCOPYBITS);
        }

        void SetAccent(int modeIndex, bool animate) {
            Color c = Ui.ModeColor(modeIndex);
            if (!animate) { accentSrc.BeginAnimation(ColorSource.ColorProperty, null); accentSrc.Color = c; }
            else Ui.GlideColor(accentSrc, c, 320);
            if (curveView != null) curveView.Repaint();
        }

        // ---------- keyboard lighting ----------
        void BuildKeyboard() {
            if (E.Light == null) return;
            var layout = BuildLayout();
            kbdBig = new KeyboardView { Interactive = true, Gap = 5, RowPitch = 39 }; kbdBig.SetLayout(layout); kbdHost.Child = kbdBig;
            kbdBig.KeyClicked += delegate(KeyDef k) { if (k != null) SelectGroup(k); };
            kbdBig.KeyHovered += delegate(KeyDef k) {
                kbdBig.Hover.Clear();
                if (k != null) foreach (int i in Group(k)) kbdBig.Hover.Add(i);
                kbdBig.Repaint();
            };
            kbdModes = new LinkSeg(E.WhiteBacklight ? L.All(new[] { "Off", "On" }) : L.All(Choice.Light), 22, 13.5, 4, new[] { null, null, L.T("The zone colours pulse"), L.T("Every zone through the spectrum together"), L.T("The spectrum travels across the zones"), L.T("Hand the keyboard to Windows Dynamic Lighting") });
            F<Border>("KbdModeHost").Child = kbdModes;
            if (E.Light.Inert)
                for (int i = 1; i <= 4; i++) kbdModes.SetEnabled(i, false, L.T("This keyboard offers no lighting interface Ohman can drive; see the note below"));
            if (E.StillOnly)
                for (int i = 2; i <= 4; i++) kbdModes.SetEnabled(i, false, L.T("This keyboard keeps its colours in memory, and an animation would wear it out"));
            if (E.Light is McuKeyboardLighting) kbdModes.SetEnabled(5, false, L.T("Windows Dynamic Lighting cannot drive this keyboard"));
            kbdModes.Picked += delegate(int i) {
                int m = Choice.LightMode(i), fx = Choice.LightEffect(i);
                E.S.Light = m;
                E.S.LightEffect = fx;
                if (E.Light is McuKeyboardLighting) E.S.McuLightChosen = true;     // show the editor now, not after the write
                ApplyEditorState();
                Bg(delegate { E.SetLight(m, fx, false); });
            };
            // what one click takes. Key and Row need per-key hardware; the firmware's zone table cannot address one key.
            granSeg = new Seg(new[] { L.T("Key"), L.T("Row"), L.T("Zone"), L.T("All") }, null, null, Seg.Kind.Row);
            F<Border>("GranHost").Child = granSeg;
            bool perKey = E.Light.Kind == LightKind.PerKey && E.Light.Zones > 4;
            granSeg.SetEnabled(0, perKey, L.T("This keyboard lights in zones, not per key"));
            granSeg.SetEnabled(1, perKey, L.T("This keyboard lights in zones, not per key"));
            gran = perKey ? "Key" : "Zone";
            granSeg.Select(perKey ? 0 : 2, false);
            granSeg.Picked += delegate(int i) { gran = new[] { "Key", "Row", "Zone", "All" }[i]; kbdBig.Selected.Clear(); kbdBig.Hover.Clear(); kbdBig.Repaint(); UpdateSelectionText(); };
            hueBar = new StripPicker { Cells = 36 }; F<Border>("HueHost").Child = hueBar;
            shadeBar = new StripPicker { Cells = 30, Shade = true }; F<Border>("ShadeHost").Child = shadeBar;
            hueBar.Picked += delegate(Rgb c) { Paint(c, false); };
            shadeBar.Picked += delegate(Rgb c) { Paint(c, false); };
            colorDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            colorDebounce.Tick += delegate { colorDebounce.Stop(); Rgb v = curColor; int[] z = SelectedZones(); Bg(delegate { E.SetLightColor(z, v); }); };
            txtHex.TextChanged += delegate {
                if (syncing) return;
                string t = txtHex.Text.Trim().TrimStart('#');
                Rgb c;
                if (t.Length == 6 && Rgb.TryParse(t, out c)) { hexTyping = true; Paint(c, true); hexTyping = false; }
            };
            levelDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            levelDebounce.Tick += delegate { levelDebounce.Stop(); int lv = (int)slLevel.Value; Bg(delegate { E.SetLightLevel(lv); }); };
            RoutedPropertyChangedEventHandler<double> level = delegate(object o, RoutedPropertyChangedEventArgs<double> ev) {
                bool was = syncing;
                if (!was) { syncing = true; try { if (ReferenceEquals(o, slLevel)) slLevel2.Value = slLevel.Value; else slLevel.Value = slLevel2.Value; } finally { syncing = false; } }
                int v = (int)slLevel.Value;
                txtLevel.Text = v + "%";
                txtLevel2.Text = v + "%";
                if (kbdBig != null) { kbdBig.Level = kbdMini.Level = v / 100.0; kbdBig.Repaint(); kbdMini.Repaint(); }   // the drawing dims with the slider
                if (!was) { levelDebounce.Stop(); levelDebounce.Start(); }
            };
            slLevel.ValueChanged += level;
            slLevel2.ValueChanged += level;
            speedDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            speedDebounce.Tick += delegate { speedDebounce.Stop(); int sp = (int)slSpeed.Value; Bg(delegate { E.SetLightSpeed(sp); }); };
            slSpeed.ValueChanged += delegate {
                txtSpeed.Text = ((int)slSpeed.Value).ToString(CultureInfo.InvariantCulture);
                if (!syncing) { speedDebounce.Stop(); speedDebounce.Start(); }
            };
            btnWinLighting.MouseLeftButtonUp += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:personalization-lighting") { UseShellExecute = true }); } catch (Exception ex) { ShowToast("Cannot open Windows settings: " + ex.Message, true); } };
            // the drawings show the frames the keyboard actually received; the Home glyph only while the pointer is over the row
            E.FrameChanged += delegate(Rgb[] f) { if (E.EffectOn && !watched) return; Dispatcher.BeginInvoke((Action)delegate { OnFrame(f); }); };
        }
        /// <summary>The keys one click takes: this key, its row, its zone, or the whole board.</summary>
        List<int> Group(KeyDef k) {
            var l = new List<int>();
            foreach (var x in kbdBig.Keys)
                if (gran == "All" || (gran == "Row" && x.Row == k.Row) || (gran == "Zone" && x.Zone == k.Zone) || (gran == "Key" && x.Index == k.Index)) l.Add(x.Index);
            return l;
        }
        void SelectGroup(KeyDef k) {
            bool add = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (!add) kbdBig.Selected.Clear();
            foreach (int i in Group(k)) kbdBig.Selected.Add(i);
            kbdBig.Repaint();
            UpdateSelectionText();
            SyncPickerFromSelection();
        }
        int[] SelectedZones() {
            var set = new List<int>();
            foreach (var k in kbdBig.Keys) if (kbdBig.Selected.Contains(k.Index) && !set.Contains(k.Zone)) set.Add(k.Zone);
            set.Sort();
            return set.ToArray();
        }
        void UpdateSelectionText() {
            int n = kbdBig.Selected.Count;
            if (n == 0) { txtKeySel.Text = L.T("Click the map to select"); return; }
            if (gran == "All") { txtKeySel.Text = L.T("whole keyboard"); return; }
            if (gran == "Zone") {
                var z = SelectedZones();
                var names = new List<string>();
                foreach (int zz in KeyboardLayouts.DisplayOrder(E.Light.Zones)) if (Array.IndexOf(z, zz) >= 0) names.Add(KeyboardLayouts.ZoneName(E.Light.Zones, zz, Platforms.WideGamingZone(E.Board)).ToLowerInvariant());
                txtKeySel.Text = z.Length == E.Light.Zones ? L.T("every zone") : string.Join(" + ", names.ToArray());
                return;
            }
            txtKeySel.Text = n + (n == 1 ? L.T(" key selected") : L.T(" keys selected"));
        }
        /// <summary>Paint the selection: the drawing and the swatch update at once, the firmware write is debounced.</summary>
        void Paint(Rgb c, bool fromHex) {
            if (kbdBig.Selected.Count == 0) { foreach (var k in kbdBig.Keys) kbdBig.Selected.Add(k.Index); UpdateSelectionText(); }
            curColor = c;
            foreach (int z in SelectedZones()) if (z < E.LightColors.Length) E.LightColors[z] = c;
            kbdBig.SetColors(E.LightColors, false);
            kbdMini.SetColors(E.LightColors, false);
            SyncSwatch(fromHex);
            colorDebounce.Stop();
            colorDebounce.Start();
        }
        void SyncSwatch(bool fromHex) {
            bool was = syncing;
            syncing = true;
            try {
                bool one = OneColour();
                hexChip.Background = one ? Ui.Brush(curColor) : Ui.Brush("#2C2825");
                if (!fromHex && !hexTyping) txtHex.Text = one ? curColor.Hex.ToLowerInvariant() : "";
                hueBar.Current = curColor;
                hueBar.HasCurrent = one;
                hueBar.Repaint();
                double h, s, v;
                curColor.ToHsv(out h, out s, out v);
                shadeBar.Hue = one ? h : 210;
                shadeBar.Current = curColor;
                shadeBar.HasCurrent = one;
                shadeBar.Repaint();
            } finally { syncing = was; }
        }
        /// <summary>True when the selection is one colour, so there is something to show in the field.</summary>
        bool OneColour() {
            int[] z = SelectedZones();
            if (z.Length == 0) return false;
            for (int i = 1; i < z.Length; i++) {
                if (z[i] >= E.LightColors.Length || z[0] >= E.LightColors.Length) return false;
                var a = E.LightColors[z[0]];
                var b = E.LightColors[z[i]];
                if (a.R != b.R || a.G != b.G || a.B != b.B) return false;
            }
            return true;
        }
        void SyncPickerFromSelection() {
            int[] z = SelectedZones();
            if (z.Length > 0 && E.LightColors.Length > z[0]) curColor = E.LightColors[z[0]];
            SyncSwatch(false);
        }
        void OnFrame(Rgb[] f) {
            if (kbdMini == null) return;
            if (cur == Page.Keyboard && IsVisible) kbdBig.SetColors(f, true);
            if (lightRow.IsMouseOver || miniNeedsFrame) { miniNeedsFrame = false; kbdMini.SetColors(f, true); }
        }
        /// <summary>Show only what the current mode can use: colour for the per-zone modes, speed and brightness for
        /// the effects that paint their own colours.</summary>
        /// <summary>The drawn keyboard for this machine. Four zones come from the layout itself; on a per-key board
        /// the keyboard says which of its lamps sits under each key, so the device decides and we do not carry a table.
        /// A Primax keyboard is drawn from its own table instead, every key it has.</summary>
        List<KeyDef> BuildLayout() {
            var mcu = E.Light as McuKeyboardLighting;
            if (mcu != null) return mcu.Layout();
            var layout = KeyboardLayouts.Build(E.Light.Numpad, E.Light.Zones, Platforms.WideGamingZone(E.Board));
            var perKey = E.Light as PerKeyLighting;
            if (perKey != null) KeyboardLayouts.BindLamps(layout, perKey.Device);
            return layout;
        }

        void ApplyEditorState() {
            if (kbdBig == null) return;
            var S = E.S;
            int m = S.Light, fx = S.LightEffect;
            // A per-key board answers every firmware lighting call and lights nothing by them, so none of our own
            // modes can be offered: Windows Dynamic Lighting talks to the keyboard directly and is the only one
            // that works there. Keeping the editor on screen would just discard everything the user picked.
            bool inert = E.Light.Inert;
            if (inert) m = S.Light == 2 ? 2 : 0;
            // A Primax keyboard nobody has asked us to light yet shows its own lighting, and no mode is ours.
            bool untouched = E.LightUntouched;
            if (untouched) m = -1;
            bool lit = m == 1, pick = lit && !E.WhiteBacklight && (fx == 0 || fx == 1), effect = lit && !E.WhiteBacklight && fx != 0;
            kbdModes.Select(untouched || (E.WhiteBacklight && m == 2) ? -1 : Choice.OfLight(m, fx), IsVisible && cur == Page.Keyboard);
            selectRow.Visibility = pick ? Visibility.Visible : Visibility.Collapsed;
            colorEditor.Visibility = pick ? Visibility.Visible : Visibility.Collapsed;
            // Breathe is the one mode that is both a colour and an effect, so it gets both blocks. Its brightness
            // then comes from the effect row, and the inline one would be a second copy of the same slider.
            effectEditor.Visibility = effect ? Visibility.Visible : Visibility.Collapsed;
            effectEditor.Margin = new Thickness(0, pick ? 18 : 0, 0, 0);
            levelInline.Visibility = pick && !effect ? Visibility.Visible : Visibility.Collapsed;
            kbdInfo.Visibility = lit && !E.WhiteBacklight ? Visibility.Collapsed : Visibility.Visible;
            btnWinLighting.Visibility = m == 2 ? Visibility.Visible : Visibility.Collapsed;
            // Reaching here means both ways in failed: HP's firmware answers and lights nothing, and this keyboard
            // offers no HID lighting interface either. Say which, so it does not read as "per-key is unsupported".
            txtKbdInfo.Text = E.WhiteBacklight
                ? L.T("White backlight only. If the switch has no effect, use the keyboard backlight key.")
                : untouched
                ? L.T("The keyboard is showing its own lighting; Ohman has not written to it. Pick a mode to light it from here.")
                : inert && m != 2
                ? L.T("Ohman cannot light this keyboard. HP's firmware interface answers for per-key boards but does nothing, and this keyboard offers no lighting interface of its own.") + (WinLighting.KeyboardFound ? L.T(" Windows Dynamic Lighting can still light it.") : "") + L.T(" Run Ohman.exe --lamps and open an issue with what it prints.")
                : m == 0 ? L.T("The backlight is off. Pick a mode to turn it back on, or press the keyboard backlight key.")
                : (WinLighting.Present || E.Hw.IsDemo ? L.T("Windows Dynamic Lighting has the keyboard. Its colours and effects come from Windows settings.")
                                                      : L.T("No Dynamic Lighting device for this keyboard was found; Windows cannot drive it."));
            kbdBig.Selectable = pick;
            kbdBig.Off = m <= 0;
            kbdBig.WindowsOwned = m == 2;
            kbdBig.Smooth = effect;
            kbdMini.Off = m <= 0;
            kbdMini.WindowsOwned = m == 2;
            kbdMini.Smooth = effect;
            kbdBig.Level = kbdMini.Level = E.WhiteBacklight ? 1.0 : S.LightLevel / 100.0;
            if (!pick) { kbdBig.Selected.Clear(); kbdBig.Hover.Clear(); }
            string fxName = new[] { L.T("static"), L.T("breathe"), L.T("cycle"), L.T("wave") }[Math.Max(0, Math.Min(3, fx))];
            // Cycle and wave paint colours of their own, so the picker has nothing to set; Ohman draws them itself on a
            // four-zone keyboard, so "firmware effect" was wrong there (#87 read it as a firmware limit).
            txtKbdStatus.Text = E.BlackZones ? L.T("All zones black · pick a colour") : E.WhiteBacklight ? L.T("white backlight") : untouched ? L.T("per-key · keyboard's own lighting") : inert && m != 2 ? L.T("per-key · no interface we can drive") : m == 2 ? L.T("windows lighting") : m == 0 ? L.T("backlight off") : fx >= 2 ? L.TranslateMessage(E.Light.Describe) + " · " + fxName + L.T(" · own colours") : L.TranslateMessage(E.Light.Describe) + " · " + fxName;
            UpdateSelectionText();
            miniNeedsFrame = true;
            kbdBig.Repaint();
            kbdMini.Repaint();
            Remeasure(Page.Keyboard);        // the colour editor and the effect editor are different heights
        }
        void RefreshLighting() {
            if (E.Light == null || kbdMini == null) return;
            var S = E.S;
            ApplyEditorState();
            if (!(S.Light == 1 && S.LightEffect != 0)) { kbdMini.SetColors(E.LightColors, false); kbdBig.SetColors(E.LightColors, false); }   // effects repaint from the engine's frames
            bool was = syncing;
            syncing = true;
            try {
                slLevel.Value = slLevel2.Value = Math.Max(5, S.LightLevel);
                txtLevel.Text = txtLevel2.Text = S.LightLevel + "%";
                slSpeed.Value = S.LightSpeed;
                txtSpeed.Text = S.LightSpeed.ToString(CultureInfo.InvariantCulture);
            } finally { syncing = was; }
            if (cur != Page.Keyboard) SyncPickerFromSelection();
            string fxName = new[] { L.T("Static"), L.T("Breathe"), L.T("Cycle"), L.T("Wave") }[Math.Max(0, Math.Min(3, S.LightEffect))];
            txtLightSub.Text = E.BlackZones ? L.T("All zones black") : E.WhiteBacklight && S.Light == 1 ? L.T("White backlight") : E.LightUntouched ? L.T("Keyboard's own lighting") : S.Light == 2 ? L.T("Windows Dynamic Lighting") : S.Light == 0 ? L.T("Off") : fxName + " · " + L.TranslateMessage(E.Light.Describe);
        }

        // ---------- fans page ----------
        void RefreshFans(bool animate) {
            var S = E.S;
            FanMode f = S.Fan;
            bool linked = S.Cur.CurveLinked;
            bool was = syncing;
            syncing = true;
            try {
                fanSeg.Select(Choice.Of(f), animate && IsVisible);
                curveBlock.Visibility = f == FanMode.Auto || f == FanMode.Custom ? Visibility.Visible : Visibility.Collapsed;
                maxBlock.Visibility = f == FanMode.Max ? Visibility.Visible : Visibility.Collapsed;
                manualBlock.Visibility = f == FanMode.Manual ? Visibility.Visible : Visibility.Collapsed;
                optsAuto.Visibility = f == FanMode.Auto && E.P.ModeCool != E.P.ModeEco ? Visibility.Visible : Visibility.Collapsed;
                optsCurve.Visibility = f == FanMode.Custom ? Visibility.Visible : Visibility.Collapsed;
                optsMax.Visibility = f == FanMode.Max ? Visibility.Visible : Visibility.Collapsed;
                optsManual.Visibility = f == FanMode.Manual ? Visibility.Visible : Visibility.Collapsed;
                tgEcoCool2.IsChecked = S.EcoCool;
                tgMaxCool.IsChecked = S.MaxBackWhenCool;
                tgManualLink.IsChecked = S.ManualLinked;
                tgLink.IsChecked = linked;
                for (int i = 0; i < stopAfterSeg.Count; i++) if ((int)stopAfterSeg.Tags[i] == S.MaxStopAfterMin) stopAfterSeg.Select(i, animate && IsVisible);
                if (linked || f != FanMode.Custom) curveGpu = false;
                curveWhichHost.Visibility = f == FanMode.Custom && !linked ? Visibility.Visible : Visibility.Collapsed;
                curveWhich.Select(curveGpu ? 1 : 0, animate && IsVisible);
                int floor = S.Cur.CurveFloor <= E.P.Curve.Floor ? E.P.Curve.Floor : S.Cur.CurveFloor;
                slFloor.Value = Math.Min(slFloor.Maximum, floor);
                txtFloor.Text = floor <= E.P.Curve.Floor ? L.T("off") : Pct(floor);
                slRamp.Value = S.Cur.CurveRamp;
                txtRamp.Text = S.Cur.CurveRamp + L.T(" s");
                curveView.ReadOnly = f != FanMode.Custom;
                curveView.UserFloor = f == FanMode.Custom && floor > E.P.Curve.Floor ? floor : 0;
                if (f == FanMode.Auto) {
                    curveView.Levels = E.VendorCurveAt(false);
                    txtCurveTitle.Text = E.P.FirmwareFansOnly ? L.T("BIOS fan control") : L.T("This model's curve");
                    txtCurveHint.Text = L.T("read-only");
                } else if (f == FanMode.Custom) {
                    if (!curveDebounce.IsEnabled && !curveView.Dragging && Volatile.Read(ref curvePending) == 0) curveView.Levels = (int[])(curveGpu ? S.Cur.GpuCurveLevels : S.Cur.CurveLevels).Clone();
                    txtCurveTitle.Text = !linked ? L.T("Fan curve") : L.T("CPU curve");      // unlinked, the CPU / GPU switch beside it names the fan
                    // With the CPU / GPU switch beside the title the full hint runs into it (#89), so it keeps the half
                    // that is not obvious.
                    txtCurveHint.Text = linked ? L.T("drag a point · shift-drag moves all") : L.T("shift-drag moves all");
                }
                slFan1.Value = S.Fan1;
                slFan2.Value = S.Fan2;
                txtFan1.Text = Pct(S.Fan1);
                txtFan2.Text = Pct(S.Fan2);
                manPct1.Text = Pct(S.Fan1).TrimEnd('%');
                manPct2.Text = Pct(S.Fan2).TrimEnd('%');
                manSub1.Text = E.Rpm(S.Fan1) + L.T(" · CPU fan");
                manSub2.Text = E.Rpm(S.Fan2) + L.T(" · GPU fan");
                UpdateCurveLive();
                UpdateMaxBlock();
                UpdateFanStatus();
                UpdateFanFooter();
            } finally { syncing = was; }
            Remeasure(Page.Fans);            // the curve, max and manual blocks are different heights
        }
        void UpdateMaxBlock() {
            if (E.S.Fan != FanMode.Max) return;
            int f1 = lastFans != null && lastFans[0] > 0 ? lastFans[0] : 0, f2 = lastFans != null && lastFans[1] > 0 ? lastFans[1] : 0;
            maxFan1.Text = Level(f1);
            maxFan2.Text = Level(f2);
            maxFan1Sub.Text = L.T("CPU fan") + (f1 > 0 ? " · " + Pct(f1) : "");
            maxFan2Sub.Text = L.T("GPU fan") + (f2 > 0 ? " · " + Pct(f2) : "");
            maxTemp.Text = double.IsNaN(E.CpuTemp) ? "--" : E.CpuTemp.ToString("0", CultureInfo.InvariantCulture);
            maxTempSub.Text = "CPU · " + Trend();
            var left = E.MaxLeft;
            if (E.S.MaxStopAfterMin > 0 && left > TimeSpan.Zero) { maxMins.Text = ((int)Math.Ceiling(left.TotalMinutes)).ToString(CultureInfo.InvariantCulture); maxMinsUnit.Text = L.T(" min"); maxMinsSub.Text = L.T("Until it stops"); }
            else { maxMins.Text = E.MaxMinutes.ToString(CultureInfo.InvariantCulture); maxMinsUnit.Text = L.T(" min"); maxMinsSub.Text = L.T("Running at max"); }
        }
        string Trend() {
            if (tempTrail.Count < 4) return L.T("steady");
            double a = 0, b = 0;
            int half = tempTrail.Count / 2;
            for (int i = 0; i < half; i++) a += tempTrail[i];
            for (int i = half; i < tempTrail.Count; i++) b += tempTrail[i];
            double d = b / (tempTrail.Count - half) - a / half;
            return d > 0.8 ? L.T("rising") : d < -0.8 ? L.T("falling") : L.T("steady");
        }
        void UpdateFanFooter() {
            var S = E.S;
            bool link = !E.P.FirmwareFansOnly && (S.Fan == FanMode.Auto || S.Fan == FanMode.Custom);
            btnFanAction.Visibility = link ? Visibility.Visible : Visibility.Collapsed;
            txtFanRight.Visibility = link ? Visibility.Collapsed : Visibility.Visible;
            btnFanAction.Text = S.Fan == FanMode.Auto ? L.T("Edit as curve") : L.T("Reset curve");
            if (S.Fan == FanMode.Max) {
                txtFanApplied.Text = L.T("Loud") + (ShowChassis(lastBiosTemp) ? L.T(" · ambient ") + lastBiosTemp + "°" : "");
                txtFanRight.Text = L.T("Ctrl+Alt+M toggles");
            } else {
                txtFanApplied.Text = E.GuardActive ? (E.GuardLevel > 0 ? L.F("Thermal guard: at least {0} until cool", E.Rpm(E.GuardLevel)) : L.T("Thermal guard: max fan until cool")) : L.F("Applied to {0}", L.T(E.ModeName));
                txtFanRight.Text = "CPU " + (double.IsNaN(E.CpuTemp) ? "--" : E.CpuTemp.ToString("0") + "°") + " · GPU " + (E.GpuAsleep ? L.T("asleep") : double.IsNaN(E.GpuTemp) ? "--" : E.GpuTemp.ToString("0") + "°");
            }
        }
        void UpdateCurveLive() {
            var S = E.S;
            double t;
            int lvl;
            if (S.Fan == FanMode.Custom && !S.Cur.CurveLinked && curveGpu) { t = E.GpuTemp; lvl = E.AutoLevel2; }
            else if (S.Fan == FanMode.Custom && S.Cur.CurveLinked) { t = double.IsNaN(E.CpuTemp) ? E.GpuTemp : double.IsNaN(E.GpuTemp) ? E.CpuTemp : Math.Max(E.CpuTemp, E.GpuTemp); lvl = E.AutoLevel1; }
            else { t = E.CpuTemp; lvl = E.AutoLevel1; }
            curveView.LiveTemp = t;
            curveView.LiveLevel = lvl;
            curveView.Repaint();
        }
        void UpdateFanStatus() {
            if (lastFans == null) { txtFansStatus.Text = ""; return; }
            string rpm = Level(lastFans[0]) + " / " + E.Rpm(Math.Max(0, lastFans[1]));
            int pct = lastFans[0] > 0 && E.P.Curve.Ceiling > 0 ? (int)Math.Round(100.0 * Math.Max(lastFans[0], lastFans[1]) / E.P.Curve.Ceiling) : -1;
            txtFansStatus.Text = rpm + (pct >= 0 ? " · " + pct + "%" : "");
        }
        string Pct(int level) { return E.Percent(level); }
        /// <summary>A fan level as a bare number for the big readouts: rpm on a model that reports rpm, else a percentage.</summary>
        string Level(int level) {
            if (level < 0) return "--";
            return E.P.RpmPerLevel > 0 ? (level * E.P.RpmPerLevel).ToString(CultureInfo.InvariantCulture) : E.Percent(level).TrimEnd('%');
        }

        // ---------- refresh rate, graphics, key command, tray temperature ----------
        void BuildRefreshRates() {
            int[] rates = Display.Choices();
            if (rates.Length < 2) return;
            hzRow.Visibility = Visibility.Visible;
            lowHzRow.Visibility = Visibility.Visible;
            var names = new string[rates.Length];
            var tags = new object[rates.Length];
            for (int i = 0; i < rates.Length; i++) { names[i] = i == rates.Length - 1 ? rates[i] + " Hz" : rates[i].ToString(CultureInfo.InvariantCulture); tags[i] = rates[i]; }
            hzSeg = new Seg(names, null, tags, Seg.Kind.Row);
            hzSeg.SetMono(11.5);
            F<Border>("HzSegHost").Child = hzSeg;
            hzSeg.Picked += delegate(int i) { int h = (int)hzSeg.Tags[i]; Bg(delegate { E.SetRefreshRate(h); }); };
        }
        /// <summary>Graphics modes the firmware offers, as a segment; a change is written at once and needs a restart to take effect.</summary>
        void BuildGraphicsModes() {
            if (!E.BiosOk && !E.Hw.IsDemo) return;
            var names = new List<string>();
            var tags = new List<object>();
            foreach (int mode in Engine.GpuModeOrder) if (E.GpuModeOffered(mode)) { names.Add(L.T(Engine.GpuModeNames[mode])); tags.Add(mode); }
            if (names.Count < 2) return;
            gfxSeg = new Seg(names.ToArray(), null, tags.ToArray(), Seg.Kind.Row);
            var host = F<Border>("GfxSegHost");
            host.Child = gfxSeg;
            // Four choices (a firmware offering Hybrid and Optimus both) do not fit beside the label: it was squeezed
            // to "Graphi". They go on their own line under it, left-aligned with the text.
            if (names.Count >= 4) {
                var g = host.Parent as Grid;
                if (g != null && g.RowDefinitions.Count == 0) {
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Grid.SetRow(host, 1); Grid.SetColumn(host, 0); Grid.SetColumnSpan(host, 2);
                    host.HorizontalAlignment = HorizontalAlignment.Left;
                    host.Margin = new Thickness(0, 10, 0, 0);
                }
            }
            gfxRow.Visibility = Visibility.Visible;
            gfxSeg.Picked += delegate(int i) { SwitchGraphics((int)gfxSeg.Tags[i]); };
        }
        void RunKeyCommand() {
            string cmd = E.S.KeyCommand.Trim();
            if (cmd.Length == 0) { ShowToast(L.T("OMEN key: no command set (Settings)"), true); return; }
            try {
                string file = cmd, args = "";
                if (cmd.StartsWith("\"")) { int q = cmd.IndexOf('"', 1); if (q > 0) { file = cmd.Substring(1, q - 1); args = cmd.Substring(q + 1).Trim(); } }
                else { int sp = cmd.IndexOf(' '); if (sp > 0) { file = cmd.Substring(0, sp); args = cmd.Substring(sp + 1); } }
                Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
                Flash(L.T("OMEN key"), cmd, E.ModeIndex);
            } catch (Exception ex) { ShowToast(L.T("OMEN key command failed: ") + ex.Message, true); }
        }
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilter(uint message, uint action);
        int trayTempShown = int.MinValue;
        SD.Icon trayTempIcon;
        void UpdateTrayTemp(double cpu) {
            if (tray == null || exiting) return;
            if (!E.S.TrayTemp || double.IsNaN(cpu)) { if (trayTempShown != int.MinValue) { trayTempShown = int.MinValue; try { tray.Icon = icons[E.ModeIndex]; } catch { } } return; }
            int t = (int)Math.Round(cpu);
            int key = t * 8 + E.ModeIndex + (E.S.TrayDigits ? 4 : 0);
            if (key == trayTempShown) return;
            try {
                var old = trayTempIcon;
                trayTempIcon = TempIcon(t, Ui.ModeColor(E.ModeIndex), E.S.TrayDigits);
                tray.Icon = trayTempIcon;
                trayTempShown = key;
                if (old != null) { IntPtr h = old.Handle; old.Dispose(); DestroyIcon(h); }
            } catch (Exception ex) { Log.Write("tray temp icon: " + ex.Message); }
        }
        static SD.Icon TempIcon(int temp, Color c, bool digits) {
            using (var bmp = DrawMark(SD.Color.FromArgb(c.R, c.G, c.B), 32, temp.ToString(CultureInfo.InvariantCulture), digits)) return SD.Icon.FromHandle(bmp.GetHicon());
        }

        // ---------- helpers ----------
        /// <summary>Hand work to the engine's worker thread. Ordered: two quick clicks reach the firmware in order.</summary>
        void Bg(Action a) { E.Post(a); }
        /// <summary>Work that is slow and touches no firmware (the network, schtasks, the diagnostics dump). Keeping it off
        /// the ordered queue means a 15 s update check cannot sit in front of a mode the user just clicked.</summary>
        static void Slow(Action a) { ThreadPool.QueueUserWorkItem(delegate { try { a(); } catch (Exception ex) { Log.Write("slow: " + ex); } }); }
        /// <summary>Set controls from state without the handlers reading it back as a user action. Restores the
        /// previous value, so it nests: a Refresh inside a Synced block cannot clear the flag underneath it.</summary>
        void Synced(Action a) {
            bool was = syncing;
            syncing = true;
            try { a(); } finally { syncing = was; }
        }
        /// <summary>Wire a switch once: the flag check and the "only when the user did it" rule live here, not in
        /// eleven copies that each have to remember them.</summary>
        void OnSwitch(ToggleButton t, Action<bool> set) {
            RoutedEventHandler h = delegate { if (syncing) return; set(t.IsChecked == true); };
            t.Checked += h;
            t.Unchecked += h;
        }
        /// <summary>"HP OMEN Transcend 14 (2024, 14-fb0xxx)" reads as "Transcend 14" in a footer.</summary>
        string ShortModel() {
            string n = E.P.Name ?? "";
            if (n == "(detecting)") return L.T("(detecting)");
            int p = n.IndexOf('(');
            if (p > 0) n = n.Substring(0, p);
            n = n.Replace("HP ", "").Replace("OMEN ", "").Trim();
            return n.Length == 0 ? "OMEN" : n;
        }
        /// <summary>The key line: green when the OMEN key is known, amber when it has never been seen.</summary>
        void UpdateKeyStatus() {
            if (E.Learning) return;
            bool learned = E.S.KeyId != 0, seen = E.LastEventTime != DateTime.MinValue;
            bool known = learned || seen || (E.P.Verified && E.KeyId != 0);
            keyDot.Fill = Ui.Brush(known ? Ui.Ok : Ui.Warn);
            txtKeyInfo.Text = learned ? L.T("OMEN key learned") : known ? L.T("OMEN key auto-detected") : L.T("OMEN key not detected");
            btnLearn.Text = known ? L.T("Relearn") : L.T("Learn");
        }
        void UpdateUpdateRow() {
            string staged = E.Staged;
            bool newer = E.UpdateAvailable;
            // Three states, and the difference that matters is whether the new build is already on disk. Only
            // then is restarting a promise we can keep, so only then does the row offer it.
            // The title is the button once there is a build to install. It names what restarts, which a laptop
            // utility has to, and it does it in the space a heading takes anyway - so the right of the row is
            // free for Changelog, and nothing has to wrap.
            // Accent only on the words that are the action. "to update" is what it is for, not part of the press,
            // and colouring it too made the whole heading read as one long link.
            // Only when it actually changes. This runs on the refresh tick, and tearing the inline collection down
            // and building two Runs every time is a layout invalidation a second for a heading that changes twice
            // in the life of the process.
            if (updateTitleFor != (staged ?? "")) {
                updateTitleFor = staged ?? "";
                txtUpdateTitle.Inlines.Clear();
                if (staged != null) {
                    txtUpdateTitle.Inlines.Add(new Run(L.T("Restart ") + Program.DisplayName) { Foreground = accent });
                    txtUpdateTitle.Inlines.Add(new Run(L.T(" to update")) { Foreground = Ui.TextB });
                } else txtUpdateTitle.Inlines.Add(new Run(L.T("Check for updates")) { Foreground = Ui.TextB });
                updateText.Cursor = staged != null ? Cursors.Hand : null;
            }
            txtUpdate.Text = staged != null
                ? Program.Version + " → " + staged
                : Program.Version + " · " + Update.Ago(E.LastUpdateCheck) + (newer ? L.F(" · {0} available", E.LatestVersion) : "");
            // Only the thing that can be clicked is accent. The version line under it went blue too, which put
            // two competing blues in one row and made a plain caption look like a second link.
            txtUpdate.Foreground = (staged == null && newer) ? (Brush)accent : Ui.Desc;
            btnUpdate.Text = staged != null ? L.T("Changelog") : newer && E.Downloading ? L.T("Downloading…") : newer ? (Update.CanReplace ? L.T("Download") : "GitHub") : L.T("Check now");
            if (navUpdate != null) {
                var want = staged != null ? Visibility.Visible : Visibility.Collapsed;
                if (navUpdate.Visibility != want) {
                    navUpdate.Visibility = want;
                    Remeasure(cur);
                    navUpdate.ToolTip = staged == null ? L.T("Update available") : L.F("Update to {0} is ready", staged);
                    // The button sits above Settings, so showing it moves the gear down by its own height. The
                    // rail pill is placed from the selected button's position and is only replaced on navigation
                    // or a rail resize, neither of which happens here, so it would sit detached until the owner
                    // clicked something else.
                    Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)delegate { PlaceRailPill(true); });
                }
            }
        }
        // ---------- the driver row and the Home nudge ----------
        /// <summary>The row's state, as one string: rebuilt only when it changes, since Refresh runs on a timer.</summary>
        void UpdateDriverRow() {
            var S = E.S;
            bool demo = E.Hw.IsDemo;
            bool installed = E.DriverInstalled;
            string title = L.T("Hardware driver"), sub, link = null, name = null;
            bool showSwitch = installed && !E.DriverBusy;
            // In the words of somebody who does not know what a register is. Only Intel gives up its power limits
            // and throttle reasons to the module we carry, so a Ryzen is promised the one thing it will get.
            bool intel = demo || CpuRegisters.IsIntel;
            string gains = (intel ? L.T("more accurate CPU temperature, power limits & throttle reasons") : L.T("a more accurate CPU temperature"))
                + ((E.P.DriverFor & DriverFor.FanLevels) != 0 ? L.T(", and fan levels on this board") : "");
            if (E.DriverBusy) { sub = L.TranslateMessage(E.DriverProgress); driverState = DriverState.Busy; }
            // A pending restart is a more specific state than "not installed", so it is asked about first: the
            // installer has done its half and the device only appears after a reboot.
            else if (S.DriverRestartPending && !E.DriverReady) { sub = "Installed · restart Windows to finish"; link = L.T("Restart now"); driverState = DriverState.RestartPending; }
            else if (!installed) { sub = "Adds " + gains; link = "Install"; driverState = DriverState.NotInstalled; }
            else if (!S.DriverUse) { sub = "Off · adds " + gains; driverState = DriverState.Off; }
            else if (E.DriverOutdated) { name = DriverName(); sub = " · needs " + PawnIo.MinVersion + " or newer"; link = "Update"; driverState = DriverState.Outdated; }
            else if (E.DriverReady) {
                // Said as what it is doing, not as what it opened. "CPU registers" answered a question nobody asked.
                // The simulated build takes this branch too, so the preview shows the row people will actually see.
                name = DriverName();
                string does = E.Route == Engine.FanRoute.Ec ? L.T("fan levels") : null;
                if (E.Cpu != null) does = (does != null ? does + L.T(" and ") : "") + (intel ? L.T("CPU temperature and power limits") : L.T("CPU temperature"));
                sub = " · " + (demo ? L.T("simulated") : does ?? L.T("open"));
                driverState = DriverState.Ready;
                if (!demo && S.DriverInstalledByOhman) link = L.T("Remove");
            } else { title = L.T("Hardware driver not detected"); sub = L.TranslateMessage(E.DriverWhy); link = L.T("Troubleshoot"); driverState = DriverState.Broken; }
            string key = title + "|" + (name ?? "") + sub + "|" + (link ?? "") + "|" + showSwitch;
            if (key != driverRowFor) {
                driverRowFor = key;
                txtDriverTitle.Text = title;
                if (name != null) DriverSubLinked(name, sub); else txtDriverSub.Text = sub;
                btnDriver.Text = link ?? "";
                btnDriver.Visibility = link != null ? Visibility.Visible : Visibility.Collapsed;
                // Not whose it is and not what it is called: an unfamiliar name in front of a decision is what
                // made the old dialog read as a warning. The row credits PawnIO by link once it is installed.
                btnDriver.ToolTip =
                    driverState == DriverState.NotInstalled || driverState == DriverState.Outdated
                        ? L.T("Same driver FanControl, LibreHardwareMonitor and a dozen other hardware tools install. Removable any time.")
                    : driverState == DriverState.Ready
                        ? L.T("Safe, ") + Program.DisplayName + L.T(" falls back to the temperature Windows reports.")
                    : null;
                tgDriver.Visibility = showSwitch ? Visibility.Visible : Visibility.Collapsed;
            }
            tgDriver.IsChecked = demo || S.DriverUse;
            // The Home nudge: the same install, from where the owner is.
            string nudge = E.DriverNudge;
            var want = nudge != null ? Visibility.Visible : Visibility.Collapsed;
            if (nudge != null) {
                txtDriverNudge.Text = nudge;
                bool restart = S.DriverRestartPending;
                txtDriverNudgeSub.Text = restart ? L.T("The driver is installed and waits for a restart") : E.CpuBlind ? L.T("Windows gives one fixed number for this CPU, so the fans hold a safe speed. The driver reads the real one.") : L.T("Your firmware refuses fan levels through BIOS commands. ") + Program.DisplayName + L.T(" can set them through a driver.");
                btnDriverNudge.Text = restart ? L.T("Restart now") : L.T("Install driver");
            }
            if (driverBanner.Visibility != want) { driverBanner.Visibility = want; if (cur == Page.Home) Remeasure(cur); }
        }
        /// <summary>"PawnIO 2.2.0", and never the fourth field: nobody needs the build number of somebody else's driver.</summary>
        string DriverName() {
            Version v = E.DriverVersion;
            return v == null ? "PawnIO" : "PawnIO " + (v.Build >= 0 ? v.ToString(3) : v.ToString());
        }
        /// <summary>The sub-line with the driver's name as a link to its source. Somebody who has just been asked to
        /// trust a kernel driver should be one click from its code, not one search away from whatever a search finds.</summary>
        void DriverSubLinked(string name, string rest) {
            var link = new Hyperlink(new Run(name)) { Foreground = accent, TextDecorations = null, Cursor = Cursors.Hand, ToolTip = PawnIo.SourceUrl };
            link.Click += delegate { OpenUrl(PawnIo.SourceUrl); };
            link.MouseEnter += delegate { link.TextDecorations = TextDecorations.Underline; };
            link.MouseLeave += delegate { link.TextDecorations = null; };
            txtDriverSub.Inlines.Clear();
            txtDriverSub.Inlines.Add(link);
            txtDriverSub.Inlines.Add(new Run(rest));
        }
        void OpenUrl(string url) {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { ShowToast(L.T("Cannot open ") + url + ": " + ex.Message, true); }
        }
        void DriverAction() {
            // On the state, not on the words: comparing against btnDriver.Text made the label load-bearing, and
            // rewording the row would have disconnected the click from its action with nothing to notice it.
            if (driverState == DriverState.NotInstalled || driverState == DriverState.Outdated) InstallDriver();
            else if (driverState == DriverState.RestartPending) RestartWindows("the driver");
            else if (driverState == DriverState.Broken) DriverCheck();
            // Removing asks no more than installing did. It is one click to put back, the row says what else
            // uses it before the press, and a dialog between somebody and the button they aimed at is the thing
            // that made this feel like a warning rather than a setting.
            else if (driverState == DriverState.Ready) Slow(delegate { E.RemoveDriver(); });
        }
        void InstallDriver() {
            if (E.Hw.IsDemo) { ShowToast(L.T("Simulated hardware: nothing to install"), true); return; }
            if (E.DriverBusy) return;
            // No confirmation: pressing Install is the consent. Windows wants nothing here either, since the app
            // is already elevated and hands that token to the installer. What the dialog said is on the tooltip.
            Slow(delegate { E.InstallDriver(); });
        }
        void DriverCheck() {
            btnDriver.Text = L.T("checking…");
            Slow(delegate {
                string d;
                try { d = Support.DriverReport(E); } catch (Exception ex) { d = "driver check failed: " + ex.Message; }
                Log.Write(d);
                Dispatcher.BeginInvoke((Action)delegate {
                    driverRowFor = "?";
                    UpdateDriverRow();
                    bool copied = false;
                    try { Clipboard.SetText(d); copied = true; } catch { }
                    txtDiag.Text = d.TrimEnd();
                    txtDiag.Visibility = Visibility.Visible;
                    Remeasure(cur);
                    ShowToast(copied ? L.T("Copied - paste it into a GitHub issue or Discord") : L.T("See below"), false);
                });
            });
        }
        void RestartWindows(string why) {
            if (MessageBox.Show(IsVisible ? (Window)this : null, L.F("Restart Windows now to finish installing {0}?", why), Program.DisplayName,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5 /c \"" + Program.DisplayName + L.T(": finishing the driver install") + "\"") { CreateNoWindow = true, UseShellExecute = false }); }
            catch (Exception ex) { ShowToast(L.T("Restart failed: ") + ex.Message, true); }
        }

        /// <summary>The rail button and the Settings link both end here. The row is near the bottom of a page that
        /// scrolls, so arriving at Settings without this puts the thing that was clicked for off-screen.</summary>
        void ShowUpdateRow() { ShowRow(updateRow); }
        void ShowDriverRow() { ShowRow(driverRow); }
        void ShowRow(FrameworkElement row) {
            Navigate(Page.Settings, true);
            // After the page has laid out, or the row has no position yet. BringIntoView would do the smallest
            // scroll that makes it visible, which leaves it jammed against the bottom edge; this puts it a little
            // way up the page and eases there the way every other scroll in the app does.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)delegate {
                try {
                    if (cur != Page.Settings) return;
                    var content = scroll.Content as FrameworkElement;
                    if (content == null) return;
                    double y = row.TranslatePoint(new Point(0, 0), content).Y;
                    scrollTo = Math.Max(0, Math.Min(scroll.ScrollableHeight, y - 96));
                    if (screenshotPath != null) { scroll.ScrollToVerticalOffset(scrollTo); return; }   // no frames to ease over before the capture
                    StartScroll();
                } catch { }
            });
        }
        void OpenReleases() { OpenPage(Update.ReleasesUrl, "the releases page"); }
        void OpenPage(string url, string what) {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { ShowToast(L.T("Cannot open ") + L.T(what) + ": " + ex.Message, true); }
        }
        void DoUpdate() {
            string err;
            if (!E.StartUpdate(out err)) { ShowToast(L.T("Could not install the update: ") + err, true); return; }
            // The replacement is already starting and is waiting on the single-instance mutex for this process to
            // end, so the fans are handed straight over: no reason to raise the parting level for a gap that is
            // about a second long.
            quietExit = true;
            ExitApp();
        }

        void ApplyLang(bool refresh) {
            TranslateTree(this);
            langSeg = new Seg(L.LangLabels, null, null, Seg.Kind.Row);
            F<Border>("LangSegHost").Child = langSeg;
            langSeg.Picked += delegate(int i) {
                if (i < 0 || i >= L.LangCodes.Length) return;
                E.SetLang(L.LangCodes[i]);
                ApplyLang(true);
                ShowToast(L.T("Restart Ohman to finish changing the language"), false);
            };
            if (refresh) {
                driverRowFor = updateTitleFor = hotkeySubFor = "?";              // rows built once per state: again, in the new language
                Refresh();
                UpdateFooter();
                if (benchPage != null) benchPage.Render();
            }
        }

        /// <summary>A label's text in the current language, or null when it is not this pass's to change: the text on it
        /// now is not what the last pass put there, so the app has since given it a state of its own. Written back
        /// regardless, picking a language turned the driver row's "Remove" into the "Install" the XAML starts with, on
        /// a link that still removed it.</summary>
        static string Relabel(Dictionary<object, string[]> seen, object label, string now) {
            string[] was;                                                       // { the original, what the last pass wrote }
            if (!seen.TryGetValue(label, out was)) seen[label] = was = new[] { now, now };
            else if (now != was[1]) return null;
            if (string.IsNullOrEmpty(was[0])) return null;
            return was[1] = L.T(was[0]);
        }
        void TranslateTree(DependencyObject node) {
            if (node == null) return;
            var fe = node as FrameworkElement;
            if (fe != null && fe.ToolTip is string) {
                string tip = (string)fe.ToolTip;
                tip = Relabel(xamlTips, fe, tip);
                if (tip != null) fe.ToolTip = tip;
            }
            var tb = node as TextBlock;
            if (tb != null) {
                if (tb.Inlines.Count <= 1) {
                    string text = Relabel(xamlOrig, tb, tb.Text);
                    if (text != null) tb.Text = text;
                } else {
                    var inlines = new List<Inline>();
                    foreach (var inl in tb.Inlines) inlines.Add(inl);
                    foreach (var inl in inlines) {
                        var run = inl as Run;
                        if (run != null) {
                            string text = Relabel(xamlOrig, run, run.Text);
                            if (text != null) run.Text = text;
                        }
                    }
                }
            } else {
                var tr = node as Tracked;
                if (tr != null) {
                    string text = Relabel(xamlOrig, tr, tr.Text);
                    if (text != null) { tr.Text = text; tr.InvalidateMeasure(); tr.InvalidateVisual(); }
                } else {
                    var cc = node as ContentControl;
                    if (cc != null && cc.Content is string && !(cc is Window)) {
                        string text = Relabel(xamlOrig, cc, (string)cc.Content);
                        if (text != null) cc.Content = text;
                    }
                }
            }
            var children = new List<DependencyObject>();
            foreach (var child in LogicalTreeHelper.GetChildren(node)) {
                var dep = child as DependencyObject;
                if (dep != null) children.Add(dep);
            }
            foreach (var dep in children) TranslateTree(dep);
        }

        void ApplyModeAsync(int idx) {
            SelectMode(idx, true);
            Bg(delegate { E.SetMode(idx, false); });
        }
        void SelectMode(int idx, bool animate) {
            modeSeg.Select(idx, animate && IsVisible);
            txtHomeTitle.Text = L.T(Engine.ModeNames[idx]);
            if (shownMode != idx) {
                shownMode = idx; SetAccent(idx, animate && IsVisible); SetAppIcon(idx);
                if (trayTempShown == int.MinValue) try { tray.Icon = icons[idx]; } catch { }
            }
        }

        public void Refresh() {
            PollRate();                       // the fan mode decides how fast the sensors have to run; it changes here
            bool wasSyncing = syncing;
            syncing = true;
            try {
                var S = E.S;
                int mi = E.ModeIndex;
                SelectMode(mi, true);
                slPower.Value = S.TdpOffset;
                txtPower.Text = "+" + S.TdpOffset + " W";
                Visibility gain = E.HasPowerGain ? Visibility.Visible : Visibility.Collapsed;      // not on this laptop, not in this mode, or the firmware said no (ApplyPowerCore)
                if (powerRow.Visibility != gain) { powerRow.Visibility = gain; Remeasure(Page.Home); }
                txtPower.Opacity = E.GainHeld ? 0.45 : 1;
                txtPower.ToolTip = E.GainHeld ? "Waiting for the charger and 40% battery" : null;
                gpuRow.Visibility = E.P.HasGpuPower ? Visibility.Visible : Visibility.Collapsed;   // a later answer to 0x21 brings it in
                GpuLevel g = E.EffectiveGpu;
                string gpuName = g == GpuLevel.Max ? L.T("GPU max") : g == GpuLevel.Boost ? L.T("GPU boost") : L.T("GPU base");
                // Two ways this number lies. 0 means the firmware does not implement 0x23 at all. And on a board
                // nobody has measured, the scale is unknown: one 8BCD sits at 50 and above around the clock while
                // the laptop is cool to the touch. We already refuse to let that sensor drive the fans there
                // (FanCurve.UseChassis), and showing it beside real temperatures is the same mistake one layer up.
                // Same rule as the chassis reading: a board whose firmware never reported a base TDP has no
                // wattage to show, and CurrentTdp there is a leftover slider offset with nothing under it.
                txtHomeStatus.Text = (E.P.HasGpuPower ? gpuName : E.HasPowerGain ? E.CurrentTdp + " W" : "")
                    + (ShowChassis(lastBiosTemp) ? L.T(" · ambient ") + lastBiosTemp + "°" : "");
                // Firmware fan control has just Auto and Max (#226), including on the very first refresh.
                if (!E.P.FirmwareFansOnly) fanLinks.SetText(2, S.Fan == FanMode.Custom ? L.T("Curve") : L.T("Manual"));
                fanLinks.Select(S.Fan == FanMode.Auto ? 0 : S.Fan == FanMode.Max ? 1 : 2, IsVisible);
                if (pollSeg != null) pollSeg.Select(S.PollMs <= 500 ? 0 : S.PollMs <= 1000 ? 1 : 2, IsVisible && cur == Page.Settings);
                if (langSeg != null) langSeg.Select(Math.Max(0, Array.IndexOf(L.LangCodes, S.Lang)), IsVisible && cur == Page.Settings);
                if (gpuSeg != null) { gpuSeg.Select(S.GpuAuto ? 3 : (int)g, IsVisible && cur == Page.Settings); txtGpuSub.Text = S.GpuAuto ? L.T("Follows the mode") : g == GpuLevel.Max ? L.T("Custom TGP + PPAB") : g == GpuLevel.Boost ? L.T("PPAB") : L.T("Base TGP"); }
                RefreshLighting();
                if (cur == Page.Fans) RefreshFans(true);
                keySeg.Select(Choice.Of(S.Key), IsVisible && cur == Page.Settings);
                keyCmdRow.Visibility = S.Key == KeyAction.Run ? Visibility.Visible : Visibility.Collapsed;
                if (!txtKeyCmd.IsKeyboardFocused) txtKeyCmd.Text = S.KeyCommand;
                tgLowHzBattery.IsChecked = S.LowHzOnBattery;
                tgTrayTemp.IsChecked = S.TrayTemp;
                trayStyle.Visibility = S.TrayTemp ? Visibility.Visible : Visibility.Collapsed;
                trayStyle.Select(S.TrayDigits ? 1 : 0, IsVisible && cur == Page.Settings);
                UpdateTrayTemp(E.CpuTemp);       // a style or mode change need not wait for a different temperature
                tgBenchPill.IsChecked = S.BenchPill;
                tgLightPage.IsChecked = !S.HideLight;
                txtLightPageSub.Text = !S.HideLight && E.Light == null ? L.T("Back when Ohman next starts") : L.T("Turn off for a white-only backlight. Fn still switches it");
                tgGuard.IsChecked = S.Guard;
                GuardText();          // the limits, the release points and whether the chassis counts all change after start
                tgUpdateAuto.IsChecked = S.UpdateOnLaunch;
                int hzNow = Display.CurrentHz();
                PickTag(hzSeg, hzNow);
                foreach (var m in trayHz) m.Checked = (int)m.Tag == hzNow;
                int gfx = E.GpuModePending >= 0 ? E.GpuModePending : E.GpuMode;
                PickTag(gfxSeg, gfx);
                txtGfxSub.Text = E.GpuModePending >= 0 && E.GpuModePending != E.GpuMode ? L.T(Engine.GpuModeNames[E.GpuModePending]) + L.T(" after the next restart") : L.T("Takes effect after a restart");
                UpdateKeyStatus();
                UpdateUpdateRow();
                UpdateDriverRow();
                tgSuppress.IsChecked = S.SuppressOgh;
                tgHotkeys.IsChecked = S.Hotkeys;
                string omen = S.Key == KeyAction.Show ? Program.DisplayName : S.Key == KeyAction.Cycle ? L.T("cycles") : S.Key == KeyAction.MaxFan ? L.T("max fan") : S.Key == KeyAction.Run ? L.T("runs a command") : null;
                string hk = HotkeyTable.Summary(E.GetHotkeys(), omen);
                if (hk != hotkeySubFor) { hotkeySubFor = hk; txtHotkeysSub.Text = hk; if (hotkeysOpen) BuildHotkeyPanel(); }
                tgEcoBattery.IsChecked = S.EcoOnBattery;
                tgSyncPower.IsChecked = S.SyncWinPower;
                tgAutostart.IsChecked = autostart;
                demoBadge.Visibility = E.Hw.IsDemo && screenshotPath == null ? Visibility.Visible : Visibility.Collapsed;
                bool err = (!E.BiosOk || E.ReadOnly) && !E.Hw.IsDemo;
                errBanner.Visibility = err ? Visibility.Visible : Visibility.Collapsed;
                if (err) txtErr.Text = !E.BiosOk ? L.T("BIOS interface unavailable: ") + E.LastError
                    : E.Desktop ? L.T("Desktops aren't supported (board ") + E.Board + L.T("). Read-only: nothing is written to the firmware and OMEN Gaming Hub stays in charge.")
                    : L.F("Fan and performance controls unavailable on board {0}. Keyboard lighting is detected separately. Run tools\\support-info.cmd and open a GitHub issue to add it.", E.Board);
                bool firstHere = E.Generic && !E.Hw.IsDemo && !S.InfoDismissed && !Platforms.Reported(E.Board);
                infoBanner.Visibility = firstHere ? Visibility.Visible : Visibility.Collapsed;
                if (firstHere) txtInfo.Text = L.T("You're the first to try this on your laptop. If it works, tell us on Discord or Reddit and we'll mark it verified.");
                RefreshTray();
                TrayTip();
                UpdateFooter();
            } finally { syncing = wasSyncing; }
        }

        void UpdateFooter() {
            txtFoot.Foreground = Ui.Foot;
            if (E.Hw.IsDemo && screenshotPath == null) { dotHb.Fill = Ui.Brush(Ui.Warn); txtFoot.Text = L.T("Demo · run as administrator"); return; }
            if (!E.BiosOk) { dotHb.Fill = Ui.Brush(Ui.Danger); txtFoot.Text = L.T("Firmware unavailable"); return; }
            if (E.GuardActive) { dotHb.Fill = Ui.Brush(Ui.Danger); txtFoot.Foreground = Ui.Brush(Ui.Danger); txtFoot.Text = L.T("Thermal guard · CPU ") + (double.IsNaN(E.CpuTemp) ? "?" : E.CpuTemp.ToString("0")) + "°"; return; }
            double age = (DateTime.Now - E.LastHeartbeat).TotalSeconds;
            bool fresh = E.LastHeartbeat != DateTime.MinValue && age < E.S.HeartbeatSec * 2.5;
            dotHb.Fill = Ui.Brush(fresh ? Ui.Ok : Ui.Warn);
            // A firmware without the fan table reports no count; saying "-1 fans" is worse than saying nothing.
            txtFoot.Text = ShortModel() + (E.FanCount > 0 ? L.F(" · {0} fans", E.FanCount) : "");
            txtFoot.ToolTip = fresh ? L.F("Ohman is driving this laptop's firmware, last refreshed {0}", E.LastHeartbeat.ToString("HH:mm:ss")) : L.T("Ohman is driving this laptop's firmware; the refresh is overdue");
        }

        bool sensorsSeen;
        void OnSensors(SensorSnapshot s) {
            E.NoteCpuSource(s);
            E.CpuTemp = s.CpuTemp;
            E.CpuTempNow = s.CpuTempNow;
            E.BatteryPercent = s.BatteryPercent;
            if (!double.IsNaN(s.CpuTemp)) { int d = (int)Math.Round(s.CpuTemp); if (d != cpuTipFor) { cpuTipFor = d; chipCpu.ToolTip = L.T("CPU is ") + d + L.T("\u00b0 right now"); } }
            // a sleeping GPU makes no heat; its last reading is from before it slept and must not drive the fans (#95)
            E.GpuTemp = s.GpuAsleep ? double.NaN : s.GpuTemp;
            E.GpuAsleep = s.GpuAsleep;
            onBattery = s.OnBattery;
            UpdateTrayTemp(s.CpuTemp);
            TrayTip();
            if (!double.IsNaN(s.CpuTemp)) { tempTrail.Add(s.CpuTemp); if (tempTrail.Count > 8) tempTrail.RemoveAt(0); sensorsSeen = true; }
            bench.Feed(s);
            benchPage.OnSensors(s);
            lastSensors = s;
            // With the window shut the guard reads the fans, and it leaves a board Ohman only watches alone: there the
            // overlay asks for itself, at the guard's own pace.
            if (E.ReadOnly && !IsVisible && overlay.Showing && (DateTime.UtcNow - overlayFansAt).TotalSeconds >= 10) { overlayFansAt = DateTime.UtcNow; ReadHardwareAsync(); }
            if (cur == Page.Overlay) overlayPage.Refresh(false);
            if (!IsVisible) return;          // the rest of this writes text nobody is looking at
            if (cur == Page.Fans) { UpdateCurveLive(); UpdateMaxBlock(); UpdateFanFooter(); }
            bigCpu.Text = double.IsNaN(s.CpuTemp) ? "--" : s.CpuTemp.ToString("0", CultureInfo.InvariantCulture);
            bigGpu.Text = double.IsNaN(s.GpuTemp) ? "--" : s.GpuTemp.ToString("0", CultureInfo.InvariantCulture);
            bigCpu.Foreground = TempBrush(s.CpuTemp);
            bigGpu.Foreground = TempBrush(s.GpuTemp);
            runCpuHead.Text = "CPU" + (double.IsNaN(s.CpuLoad) ? "" : " · " + s.CpuLoad.ToString("0") + "%") + (double.IsNaN(s.CpuMhz) || s.CpuMhz <= 0 ? "" : " · " + (s.CpuMhz / 1000).ToString("0.0") + " GHz");
            runCpuWatts.Text = double.IsNaN(s.CpuWatts) ? "" : " · " + s.CpuWatts.ToString("0") + " W";
            // Only when it changes. Assigning a tooltip invalidates the inline it hangs off, and these two move
            // twice in a session while this runs every couple of seconds.
            string limits = PowerLimits(s);
            if (limits != cpuLimitsTip) { cpuLimitsTip = limits; runCpuWatts.ToolTip = limits; }
            runCpuTail.Text = s.Throttle.Length > 0 ? " · " + s.Throttle : "";
            // Amber while the CPU says it is being held back, and the caption says why: that is the one word
            // the ACPI zone could never supply, and the reason the driver exists on boards with working fans.
            subCpu.Foreground = s.Throttle.Length > 0 ? Ui.Brush(Ui.Warn) : subCpuBrush;
            if (s.CpuFromDriver != cpuTipFromDriver) {
                cpuTipFromDriver = s.CpuFromDriver;
                bigCpu.ToolTip = s.CpuFromDriver ? L.T("Die temperature, read from the CPU itself") : null;
            }
            subGpu.Text = "GPU" + (double.IsNaN(s.GpuLoad) ? "" : " · " + s.GpuLoad.ToString("0") + "%") + (double.IsNaN(s.GpuWatts) ? "" : " · " + s.GpuWatts.ToString("0") + " W");
            txtFootRight.Text = s.BatteryPercent >= 0 && s.BatteryPercent <= 100 ? (s.OnBattery ? L.T("Battery ") : L.T("AC · ")) + s.BatteryPercent + "%" : "";
        }
        Brush TempBrush(double t) { return double.IsNaN(t) ? Ui.TextB : t >= E.GuardCpuHot ? Ui.Brush(Ui.Danger) : t >= E.P.Guard.WarnAt ? Ui.Brush(Ui.Warn) : Ui.TextB; }
        /// <summary>What the wattage is measured against, for the tooltip on it. Null without the driver: the
        /// limits are the CPU's own registers and nothing else on this machine will say what they are.</summary>
        static string PowerLimits(SensorSnapshot s) {
            string a = double.IsNaN(s.Pl1) ? null : "PL1: " + s.Pl1.ToString("0", CultureInfo.InvariantCulture) + " W";
            string b = double.IsNaN(s.Pl2) ? null : "PL2: " + s.Pl2.ToString("0", CultureInfo.InvariantCulture) + " W";
            if (a == null && b == null) return null;
            return a != null && b != null ? a + " · " + b : (a ?? b);
        }

        void ReadHardwareAsync() {
            if (reading || (!E.BiosOk && !E.Hw.IsDemo)) return;
            reading = true;
            ThreadPool.QueueUserWorkItem(delegate {
                int[] f = null;
                int t = -1;
                f = E.ReadFans();
                try { if (f != null) E.NoteFanLevels(f); } catch { }
                t = E.ReadChassis();
                Dispatcher.BeginInvoke((Action)delegate {
                    if (f != null) {
                        lastFans = f;
                        benchPage.OnFans(f);
                        if (t >= 0) { lastChassis = t; if (t != chassisTipFor) { chassisTipFor = t; chipChassis.ToolTip = L.T("Chassis is ") + t + L.T("\u00b0 right now"); } }
                        bigFan1.Text = Level(f[0]);
                        bigFan2.Text = Level(f[1]);
                        UpdateFanStatus();
                        if (cur == Page.Fans) UpdateMaxBlock();
                    }
                    if (t >= 0 && t != lastBiosTemp) {
                        lastBiosTemp = t;
                        GpuLevel g = E.EffectiveGpu;
                        txtHomeStatus.Text = (E.P.HasGpuPower ? (g == GpuLevel.Max ? L.T("GPU max") : g == GpuLevel.Boost ? L.T("GPU boost") : L.T("GPU base")) : E.HasPowerGain ? E.CurrentTdp + " W" : "")
                            + (ShowChassis(t) ? L.T(" · ambient ") + t + "°" : "");
                    }
                    reading = false;
                });
            });
        }

        void OnKey(KeyAction a) {
            switch (a) {
                case KeyAction.Cycle: CycleWithFlash(); break;
                case KeyAction.Show: TogglePanel(); break;
                case KeyAction.MaxFan: ToggleMaxWithFlash(); break;
                case KeyAction.Run: RunKeyCommand(); break;
            }
        }
        /// <summary>The mode flash's second line. Fans are remembered per mode, so a mode whose own fan setting is not
        /// Auto says so: a Max picked once in Performance came back with every switch to Performance, and its owner
        /// read that as the mode itself sending the fans to max (#98).</summary>
        string ModeDetail(int idx) {
            if (idx == Engine.Unleashed && E.OnBattery) return L.T("Runs as Performance until you plug in");
            FanMode f = E.S.Modes[Math.Max(0, Math.Min(E.ModeCount - 1, idx))].Fan;
            return ModeSubs[idx] + (f == FanMode.Max ? L.T(" · max fan") : f == FanMode.Manual ? L.T(" · manual fans") : "");
        }
        void CycleWithFlash() {
            int next = (E.ModeIndex + 1) % E.ModeCount;
            Flash(L.T(Engine.ModeNames[next]) + L.T(" mode"), ModeDetail(next), next);
            ApplyModeAsync(next);
        }
        void ToggleMaxWithFlash() {
            bool on = E.S.Fan != FanMode.Max;
            Flash(on ? L.T("Max fan") : L.T("Fans auto"), on ? L.T("Both fans to full speed") : L.T("Back to the firmware curve"), -1);
            Bg(delegate { E.ToggleMaxFan(); });
        }

        void OnPowerMode(object o, Microsoft.Win32.PowerModeChangedEventArgs e) {
            // The app has no WM_DEVICECHANGE hook, and these two are the only notice it gets that the machine it
            // woke up on is not the machine it went to sleep on: a dock or an undock arrives as one or the other.
            // Cheap to be wrong here (one HID enumeration on next use), expensive to be stale (see Forget).
            WinLighting.Forget();
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) E.OnResume();
            else if (e.Mode == Microsoft.Win32.PowerModes.StatusChange) {
                bool bat; int charge;
                if (!Power.TryRead(out bat, out charge)) { E.BatteryPercent = -1; return; }
                bool flipped = bat != onBattery || bat != batteryOnBattery;
                E.BatteryPercent = charge;
                onBattery = bat;
                PollRate();
                Bg(delegate { E.OnPowerSource(bat); });
                if (flipped && cur == Page.Battery && IsVisible) ReadBatteryAsync(true);
            }
        }

        /// <summary>How hard the app works right now. Reading sensors wakes performance counters and, on a hybrid
        /// laptop, sometimes the discrete GPU, so this is the app's largest recurring power cost and it is worth
        /// scaling. In front of you it has to keep up with the eye; behind you it only feeds the tray number and the
        /// fan curve, and on battery even that can wait longer. The per-frame work (the footer, the fan readouts)
        /// has no reader at all when the window is hidden, so its timer stops outright.</summary>
        /// <summary>Whether the chassis reading is worth putting on screen: it has to be a real number, and
        /// it has to come from a board where somebody has seen what that number means.</summary>
        bool ShowChassis(int c) { return c > 0 && E.P != null && E.P.Curve != null && E.P.Curve.UseChassis; }

        /// <summary>Light the button whose tag is the machine's current value, or none: a rate set outside Ohman has no
        /// button, and the last one staying lit read as the current rate and could not be clicked to go back to.</summary>
        void PickTag(Seg seg, int value) {
            if (seg == null) return;
            int at = -1;
            for (int i = 0; i < seg.Count; i++) if ((int)seg.Tags[i] == value) at = i;
            seg.Select(at, IsVisible && cur == Page.Settings);
        }
        bool displayOff;                          // the display is asleep: an open window has no reader either
        volatile bool watched;                    // the window is up and the display is on; read by the effect's thread
        void PollRate() {
            watched = IsVisible && !displayOff;
            // Whoever is reading these numbers sets the floor. The software fan curve steps every 5 s and steps from
            // the last reading it was given, so polling slower than that would make the fans answer a poll interval
            // late, not a saving worth having. With nothing but the tray number waiting on them, they can wait.
            bool curveDrivesFans = !E.ReadOnly && (E.S.Fan == FanMode.Auto || E.S.Fan == FanMode.Custom);
            // Reading the discrete GPU means running nvidia-smi, and on a hybrid laptop that wakes a GPU which was
            // asleep in D3. Doing it on battery with the window shut costs real runtime for a number nobody is
            // looking at, so we stop entirely: the curve reads max(CPU, GPU) and falls back to the CPU alone when
            // the GPU is unknown, and the thermal guard never used the GPU. On AC, or with the window open, or on
            // a machine where the GPU is the only thing there is, it polls as before.
            // From warm-up on: waiting for a game (up to ten minutes in a launcher) reads nothing, so it costs nothing
            bool benchOn = bench != null && bench.Sampling;
            // The overlay over a game reads at the same pace, and so gets the same cheap GPU reads
            bool every = benchOn || (overlay != null && overlay.Showing);
            sensors.Bench = every;
            bool hovered = trayHover != null && trayHover.IsEnabled;        // the tray tip is being read
            sensors.SkipGpu = E.GpuMode == 3 || (onBattery && !watched && !every && !hovered);
            int ms = every ? 1000                                           // a benchmark keeps a sample a second
                   : watched || hovered ? E.S.PollMs
                   : curveDrivesFans ? 5000
                   : E.S.TrayTemp ? (onBattery ? 10000 : 5000)
                   : (onBattery ? 30000 : 15000);
            sensors.SetInterval(ms);
            if (uiTimer == null) return;
            if (watched) { if (!uiTimer.IsEnabled) uiTimer.Start(); } else uiTimer.Stop();
        }

        // ---------- window plumbing ----------
        void OnSourceInit(object o, EventArgs e) {
            hwnd = new WindowInteropHelper(this).Handle;
            src = HwndSource.FromHwnd(hwnd);
            if (src != null) src.AddHook(Hook);
            try { displayNotify = RegisterPowerSettingNotification(hwnd, ref GUID_CONSOLE_DISPLAY_STATE, 0); if (displayNotify == IntPtr.Zero) Log.Write("display state notification: error " + Marshal.GetLastWin32Error()); }
            catch (Exception ex) { Log.Write("display state notification: " + ex.Message); }
            try { int pref = 2; DwmSetWindowAttribute(hwnd, 33, ref pref, 4); int dark = 1; DwmSetWindowAttribute(hwnd, 20, ref dark, 4); int border = 0x0025282C; DwmSetWindowAttribute(hwnd, 34, ref border, 4); } catch { }
            if (E.S.Hotkeys) RegisterHotkeys();
        }
        /// <summary>Every binding in the table, id = action + 1. One Windows refuses (another program holds it) is
        /// remembered so the panel can say so next to it rather than the shortcut silently doing nothing.</summary>
        void RegisterHotkeys() {
            if (hotkeysRegistered) return;
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            Hotkey[] b = E.GetHotkeys();
            for (int i = 0; i < b.Length; i++) {
                hotkeyBusy[i] = false;
                if (b[i].IsEmpty) continue;
                // NOREPEAT: holding the keys a moment too long sent the hotkey again, and a toggle pressed twice is a
                // toggle not pressed. Max fan went off and straight back on, and read as stuck on.
                if (!RegisterHotKey(h, i + 1, b[i].Mods | MOD_NOREPEAT, b[i].Vk)) { hotkeyBusy[i] = true; Log.Write("hotkey " + b[i] + " (" + HotkeyTable.NamesEn[i] + ") not available: another program has it"); }
            }
            hotkeysRegistered = true;
        }
        void UnregisterHotkeys() {
            if (!hotkeysRegistered) return;
            var h = new WindowInteropHelper(this).Handle;
            for (int i = 1; i <= HotkeyTable.Count; i++) UnregisterHotKey(h, i);
            hotkeysRegistered = false;
        }

        // ---------- customising them ----------
        /// <summary>A filled pencil to open and a tick to close, drawn rather than typed: the icon font's pencil is
        /// a hairline at this size and reads as a scratch on the row.</summary>
        static System.Windows.Shapes.Path PencilGlyph(bool open) {
            const string pencil = "M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04a1 1 0 0 0 0-1.41l-2.34-2.34a1 1 0 0 0-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z";
            const string tick = "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z";
            return new System.Windows.Shapes.Path { Data = Geometry.Parse(open ? tick : pencil), Fill = Ui.Sub, Width = 14, Height = 14, Stretch = Stretch.Uniform };
        }
        void ToggleHotkeyPanel() {
            hotkeysOpen = !hotkeysOpen;
            if (!hotkeysOpen) StopListening();
            // A pencil to open, a tick to close: the same spot, one glyph, no words to wrap the sub-line around.
            btnHotkeys.Content = PencilGlyph(hotkeysOpen);
            btnHotkeys.ToolTip = hotkeysOpen ? L.T("Done") : L.T("Change the shortcuts: click one, then press the keys you want. Esc keeps the old one, Backspace removes it.");
            txtHotkeysSub.Visibility = hotkeysOpen ? Visibility.Collapsed : Visibility.Visible;   // the panel is the sub-line, in full
            if (hotkeysOpen) BuildHotkeyPanel();
            hotkeyPanel.Visibility = hotkeysOpen ? Visibility.Visible : Visibility.Collapsed;
            Remeasure(cur);
        }
        /// <summary>One line per action, name then one key cap, tight rows. The page is about 325 device pixels
        /// wide, which two columns of name and cap do not fit at any size, so five short rows it is. Rebuilt whole
        /// on every change, which is nothing. The hint lives on the pencil's tooltip, not down here.</summary>
        void BuildHotkeyPanel() {
            hotkeyPanel.Children.Clear();
            Hotkey[] b = E.GetHotkeys();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var list = HotkeyTable.Shown(E.HasUnleashed);
            int rows = list.Length;
            for (int r = 0; r < rows; r++) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            if (E.HotkeysCustomised) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            for (int row = 0; row < rows; row++) {
                int i = (int)list[row], idx = i;
                var name = new TextBlock { Text = HotkeyTable.Names[i], FontFamily = Ui.UiFont, FontSize = 13, Foreground = Ui.TextB, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
                Grid.SetRow(name, row);
                var cell = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                Grid.SetRow(cell, row); Grid.SetColumn(cell, 1);
                if (listening == i && cur != Page.Overlay) {
                    cell.Children.Add(WaitingCap());
                } else if (b[i].IsEmpty) {
                    cell.Children.Add(KeyCap(L.T("none"), Ui.Desc));
                } else {
                    Border cap = KeyCap(b[i].ToString(), hotkeyBusy[i] ? Ui.Brush(Ui.Warn) : null);
                    // Amber is the whole signal; the words are on hover, where they cost no width.
                    if (hotkeyBusy[i]) { cap.BorderBrush = Ui.Brush(Ui.Warn); cap.ToolTip = L.T("In use by another program, so it does nothing here. Click to pick a different one."); }
                    cell.Children.Add(cap);
                }
                name.MouseLeftButtonUp += delegate { StartListening(idx); };
                cell.MouseLeftButtonUp += delegate { StartListening(idx); };
                g.Children.Add(name);
                g.Children.Add(cell);
            }
            if (E.HotkeysCustomised) {
                var reset = new TextBlock { Text = L.T("Reset all"), FontFamily = Ui.UiFont, FontSize = 12.5, Foreground = accent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetRow(reset, rows); Grid.SetColumn(reset, 1);
                reset.MouseLeftButtonUp += delegate { StopListening(); UnregisterHotkeys(); E.ResetHotkeys(); if (HotkeysOn) RegisterHotkeys(); BuildHotkeyPanel(); };
                g.Children.Add(reset);
            }
            hotkeyPanel.Children.Add(g);
            ShowOverlayKeys();
        }
        /// <summary>The Overlay page has its own shortcut on it, and takes a new one there.</summary>
        void ShowOverlayKeys() {
            if (overlayPage == null) return;
            overlayPage.ShowKeys(listening == (int)HotkeyAction.Overlay && cur == Page.Overlay ? WaitingCap() : null);
            Remeasure(Page.Overlay);                 // a long one wraps the line beside it
        }
        Border WaitingCap() {
            Border cap = KeyCap(L.T("Press keys…"), accent);
            listeningCap = (TextBlock)cap.Child;
            cap.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(600)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            return cap;
        }
        Border KeyCap(string text, Brush fg) {
            return new Border {
                Background = Ui.Pill, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0),
                BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = text, FontFamily = Ui.MonoFont, FontSize = 11, Foreground = fg ?? Ui.TextB }
            };
        }
        /// <summary>Wait for the next key press and bind it. The global hotkeys come off while waiting, so the
        /// combination being typed reaches this window rather than firing whatever it is bound to now.</summary>
        void StartListening(int idx) {
            listening = idx;
            UnregisterHotkeys();
            BuildHotkeyPanel();
            Focus();
        }
        /// <summary>What the switch says, not E.S.Hotkeys: the switch handler posts the engine update to a queue,
        /// and this can run before that item does.</summary>
        bool HotkeysOn { get { return tgHotkeys.IsChecked == true; } }
        void StopListening() {
            if (listening < 0) return;
            listening = -1;
            if (HotkeysOn) RegisterHotkeys();
            if (hotkeysOpen) BuildHotkeyPanel(); else ShowOverlayKeys();
        }
        void OnHotkeyCapture(object o, KeyEventArgs e) {
            if (listening < 0) return;
            e.Handled = true;
            int idx = listening;
            var action = (HotkeyAction)idx;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { StopListening(); return; }
            if (key == Key.Back) { E.SetHotkey(action, Hotkey.None); StopListening(); return; }
            Hotkey h;
            if (!KeyNames.FromKey(key, Keyboard.Modifiers, out h)) { ShowHeldModifiers(); return; }   // a modifier on its own: show it, keep waiting
            if (!h.Valid) { ShowToast(L.T("Hold Ctrl, Alt, Shift or Win with it, or use an F-key"), true); return; }
            string[] before = E.SnapshotHotkeys();
            E.SetHotkey(action, h);
            listening = -1;
            hotkeyBusy[idx] = false;                 // a verdict on the old key is not one on the new
            if (HotkeysOn) RegisterHotkeys();
            // Windows said no: another program owns that combination. The old binding comes back, and the
            // toast says why nothing changed rather than leaving a shortcut on screen that does nothing.
            // Only a registration that ran can say so; with the switch off the new key is simply kept.
            if (HotkeysOn && hotkeyBusy[idx]) {
                UnregisterHotkeys();
                E.RestoreHotkeys(before);          // including any action the new key was taken from
                if (HotkeysOn) RegisterHotkeys();
                ShowToast(h + L.T(" is already used by another program"), true);
            }
            BuildHotkeyPanel();
        }
        /// <summary>The cap follows the hands: Ctrl held reads "Ctrl+…", Ctrl and Alt read "Ctrl+Alt+…", and it
        /// goes back to L.T("Press keys…") when they are let go, so the owner sees the combination forming.</summary>
        void ShowHeldModifiers() {
            if (listening < 0 || listeningCap == null) return;
            uint mods = 0;
            ModifierKeys m = Keyboard.Modifiers;
            if ((m & ModifierKeys.Control) != 0) mods |= Hotkey.Ctrl;
            if ((m & ModifierKeys.Alt) != 0) mods |= Hotkey.Alt;
            if ((m & ModifierKeys.Shift) != 0) mods |= Hotkey.Shift;
            if ((m & ModifierKeys.Windows) != 0) mods |= Hotkey.Win;
            if (mods == 0) { listeningCap.Text = L.T("Press keys\u2026"); return; }
            string t = new Hotkey(mods, 'X').ToString();
            listeningCap.Text = t.Substring(0, t.Length - 1) + "\u2026";
        }

        // ---------- the thermal guard's rule, as a sentence ----------
        static string HoldText(int s) { return s % 60 == 0 && s >= 60 ? (s / 60) + L.T(" min") : s + L.T(" s"); }
        static TextBlock Word(string t) { return new TextBlock { Text = t, FontFamily = Ui.UiFont, FontSize = 12.5, Foreground = Ui.Desc, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) }; }
        static string[] Degrees(int lo, int hi) { var r = new string[hi - lo + 1]; for (int i = 0; i < r.Length; i++) r[i] = (lo + i) + "\u00b0"; return r; }
        /// <summary>"When CPU [95°] or chassis [62°], turn fans [Max] for (dial) 1 min". The words are the sub-line's
        /// and the numbers are the controls, so there is nothing to open and the rule reads as the rule.</summary>
        void BuildGuardLine() {
            guardLine.Children.Clear();
            int tj = 100;
            try { if (E.Cpu != null) { int t = E.Cpu.Poll(false).TjMax; if (t > 0) tj = t; } } catch { }   // light: TjMax is cached, no need to spend the energy window
            // Every list contains the value the engine is running, wherever it came from: a hand-edited file, a
            // ceiling the learner has since moved, a limit past the usual range. The words must never say one
            // rule while the guard runs another.
            cpuLo = Math.Min(70, E.GuardCpuHot); chassisLo = Math.Min(40, E.GuardChassisHot);
            chipCpu = new ValueLink { Items = Degrees(cpuLo, Math.Max(Math.Max(90, tj - 5), E.GuardCpuHot)) };
            chipChassis = new ValueLink { Items = Degrees(chassisLo, Math.Max(75, E.GuardChassisHot)) };
            // Max, then a ladder of levels down to half of the ceiling, in the unit this board shows fans in.
            int ceiling = E.P.Curve.Ceiling;
            var levels = new System.Collections.Generic.List<int> { 0 };
            for (int pct = 90; pct >= 50; pct -= 10) { int lvl = (int)Math.Round(ceiling * pct / 100.0); if (!levels.Contains(lvl)) levels.Add(lvl); }
            if (E.GuardLevel > 0 && !levels.Contains(E.GuardLevel)) { levels.Add(E.GuardLevel); levels.Sort(); levels.Reverse(); levels.Remove(0); levels.Insert(0, 0); }
            guardLevels = levels.ToArray();
            var names = new string[guardLevels.Length];
            for (int i = 0; i < names.Length; i++) names[i] = guardLevels[i] == 0 ? L.T("max") : E.Rpm(guardLevels[i]);
            chipFans = new ValueLink { Items = names, ToolTip = L.T("A stalled fan always gets max, whatever this says") };
            var holdList = new System.Collections.Generic.List<int>(HoldChoices);
            if (!holdList.Contains(E.GuardHoldSeconds)) { holdList.Add(E.GuardHoldSeconds); holdList.Sort(); }
            holdChoices = holdList.ToArray();
            var holds = new string[holdChoices.Length];
            for (int i = 0; i < holds.Length; i++) holds[i] = HoldText(holdChoices[i]);
            chipHold = new ValueLink { Items = holds, ToolTip = L.T("How long it holds on after the CPU is back under") };
            foreach (ValueLink v in new[] { chipCpu, chipChassis, chipFans, chipHold }) v.Editable = guardOpen;
            Action changed = delegate { if (syncing) return; guardDebounce.Stop(); guardDebounce.Start(); };
            chipCpu.Changed += delegate { changed(); };
            chipChassis.Changed += delegate { changed(); };
            chipFans.Changed += delegate { changed(); };
            chipHold.Changed += delegate { changed(); };
            // Word by word, so the line runs up to the pencil before it breaks.
            foreach (string w in L.T("When CPU").Split(' ')) guardLine.Children.Add(Word(w));
            guardLine.Children.Add(chipCpu);
            foreach (string w in L.T("for a minute,").Split(' ')) guardLine.Children.Add(Word(w));
            foreach (string w in L.T("turn fans").Split(' ')) guardLine.Children.Add(Word(w));
            guardLine.Children.Add(chipFans);
            guardLine.Children.Add(Word(L.T("for")));
            guardLine.Children.Add(chipHold);
        }
        /// <summary>The controls from the settings, inside Synced so their Changed does not write them back.</summary>
        void SyncGuardLine() {
            // Rebuild when the engine's rule is not on the lists, so the sentence never shows a neighbour of it.
            bool stale = E.GuardCpuHot < cpuLo || E.GuardCpuHot >= cpuLo + chipCpu.Items.Length
                || E.GuardChassisHot < chassisLo || E.GuardChassisHot >= chassisLo + chipChassis.Items.Length
                || Array.IndexOf(guardLevels, E.GuardLevel) < 0 || Array.IndexOf(holdChoices, E.GuardHoldSeconds) < 0;
            if (stale) BuildGuardLine();
            Synced(delegate {
                chipCpu.Index = E.GuardCpuHot - cpuLo;
                chipChassis.Index = E.GuardChassisHot - chassisLo;
                chipFans.Index = Array.IndexOf(guardLevels, E.GuardLevel);
                chipHold.Index = Array.IndexOf(holdChoices, E.GuardHoldSeconds);
            });
            // The sentence reads as "max for 60 s", and an owner set it expecting the fans back after that long (#115).
            // The time only starts once both readings are under the release points, which sit below the limits.
            // Each number named: an owner who had lowered the chassis limit could not tell that the 32° was the chassis point
            // their sensor barely reaches at idle (#127). A chassis limit not armed yet does not hold anything, so it is left out.
            txtGuardRelease.Text = L.F("Lets go once the CPU is under {0}°", E.GuardCpuSafe);
            txtGuardRelease.Visibility = guardLine.Visibility;
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) {
            if (msg == WM_HOTKEY) {
                int id = wp.ToInt32() - 1;
                if (id >= 0 && id < HotkeyTable.Count && PassAltGr(id)) { handled = true; return IntPtr.Zero; }
                if (id >= 0 && id <= 2) { Flash(L.T(Engine.ModeNames[id]) + L.T(" mode"), ModeDetail(id), id); ApplyModeAsync(id); }
                else if (id == (int)HotkeyAction.Unleashed) { Flash(L.T(Engine.ModeNames[Engine.Unleashed]) + L.T(" mode"), ModeDetail(Engine.Unleashed), Engine.Unleashed); ApplyModeAsync(Engine.Unleashed); }
                else if (id == (int)HotkeyAction.MaxFan) ToggleMaxWithFlash();
                else if (id == (int)HotkeyAction.Cycle) CycleWithFlash();
                else if (id == (int)HotkeyAction.Benchmark) ToggleBench();
                else if (id == (int)HotkeyAction.Overlay) ToggleOverlay();
                handled = true;
            }
            else if (msg == WM_POWERBROADCAST && wp.ToInt32() == PBT_POWERSETTINGCHANGE && lp != IntPtr.Zero) {
                // POWERBROADCAST_SETTING: GUID (16 bytes), DataLength (4), then the data
                var g = (Guid)Marshal.PtrToStructure(lp, typeof(Guid));
                if (g == GUID_CONSOLE_DISPLAY_STATE && Marshal.ReadInt32(lp, 16) >= 4) {
                    bool on = Marshal.ReadInt32(lp, 20) != 0;         // dimmed counts as on: somebody is still there
                    displayOff = !on;
                    PollRate();
                    overlay.Hold(displayOff || bench.Running);
                    if (on && IsVisible) ReadHardwareAsync();
                    Bg(delegate { E.OnDisplay(on); });
                }
            }
            return IntPtr.Zero;
        }

        /// <summary>Windows reports AltGr as Ctrl+Alt, so on a keyboard where AltGr+E is a letter the Eco hotkey took
        /// it: a Polish owner could not type "ę". When the right Alt is held and the foreground window's layout
        /// types a character with this combination, the key goes back to that window instead: the hotkey steps
        /// aside, the key is sent again, and the hotkey returns a moment later. Left Ctrl+Alt still switches.</summary>
        bool PassAltGr(int id) {
            if ((GetAsyncKeyState(0xA5) & 0x8000) == 0) return false;          // right Alt not held: Ctrl+Alt on purpose
            Hotkey k = E.GetHotkey((HotkeyAction)id);
            IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero));
            if (!k.TypesCharacter(layout)) return false;
            IntPtr h = new WindowInteropHelper(this).Handle;
            UnregisterHotKey(h, id + 1);
            byte scan = (byte)MapVirtualKey(k.Vk, 0);
            keybd_event((byte)k.Vk, scan, 0, UIntPtr.Zero);
            keybd_event((byte)k.Vk, scan, 2, UIntPtr.Zero);                     // KEYEVENTF_KEYUP
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            t.Tick += delegate {
                t.Stop();
                // Only if nothing re-registered or switched the hotkeys off in the meantime.
                if (hotkeysRegistered && !exiting && E.GetHotkey((HotkeyAction)id).Same(k)) RegisterHotKey(h, id + 1, k.Mods | MOD_NOREPEAT, k.Vk);
            };
            t.Start();
            return true;
        }

        void OnLoaded(object o, RoutedEventArgs e) {
            string page = Program.StartPage;
            if (openSettings) page = "settings";
            if (Program.KeyboardTest) page = "keyboard";
            if (page == "fans") Navigate(Page.Fans, false);
            else if (page == "keyboard" && E.Light != null) Navigate(Page.Keyboard, false);
            else if (page == "settings") Navigate(Page.Settings, false);
            else if (page == "update") ShowUpdateRow();          // where the rail button goes: settings, at the update row
            else if (page == "driver") ShowDriverRow();          // settings, at the driver row (screenshot aid)
            else if (page == "hotkeys") { Navigate(Page.Settings, false); ToggleHotkeyPanel(); }   // settings, hotkey panel open (screenshot aid)
            else if (page == "guard") { Navigate(Page.Settings, false); btnGuard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            else if (page == "guardrow") Navigate(Page.Settings, false);      // the row closed, for screenshots
            else if (page == "bench") { if (Program.BenchPose != null) bench.Pose(Program.BenchPose); Navigate(Page.Bench, false); if (Program.BenchPose != null) benchPage.Pose(Program.BenchPose); }
            else if (page == "overlay") Navigate(Page.Overlay, false);
            else if (page == "battery") Navigate(Page.Battery, false);
            Morph(false);
            if (Program.BenchSelfTest && E.Hw.IsDemo) BenchSelfTest();
            if (Program.JustUpdated) ShowToast(L.T("Updated to ") + Program.Version, false);
            if (Program.FlashTest) Flash("Performance mode", ModeDetail(2), 2);
            if (screenshotPath == null) return;
            var started = DateTime.Now;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Program.FlashTest ? 600 : 500) };
            t.Tick += delegate {
                double age = (DateTime.Now - started).TotalMilliseconds;
                if (!Program.FlashTest && !sensorsSeen && age < 9000) return;       // wait for real temperatures unless they never come
                if (!Program.FlashTest && age < 2800) return;                        // let the first layout settle
                t.Stop();
                try {
                    Morph(false);
                    root.UpdateLayout();
                    // --page update / driver: the eased scroll never ran (no frames rendered off-screen), so put
                    // the row in view now that the page has its final layout.
                    FrameworkElement at = Program.StartPage == "driver" ? driverRow : Program.StartPage == "update" ? updateRow : Program.StartPage == "hotkeys" ? (FrameworkElement)hotkeyPanel : Program.StartPage == "guard" || Program.StartPage == "guardrow" ? (FrameworkElement)txtGuardSub.Parent : null;
                    if (at != null && cur == Page.Settings) {
                        try {
                            var content = scroll.Content as FrameworkElement;
                            if (content != null) { scroll.ScrollToVerticalOffset(Math.Max(0, at.TranslatePoint(new Point(0, 0), content).Y - 96)); root.UpdateLayout(); }
                        } catch { }
                    }
                    SnapshotElement(root, screenshotPath);
                    Log.Write("screenshot saved " + screenshotPath);
                    if (osd != null && osd.IsVisible) { var f = (FrameworkElement)osd.Content; osd.Opacity = 1; SnapshotElement(f, screenshotPath + ".osd.png"); }
                    try { using (var bmp = DrawMark(SD.Color.FromArgb(Ui.BalColor.R, Ui.BalColor.G, Ui.BalColor.B), 256)) bmp.Save(screenshotPath + ".icon.png", System.Drawing.Imaging.ImageFormat.Png); } catch { }
                    try { using (var bmp = DrawMark(SD.Color.FromArgb(Ui.PerfColor.R, Ui.PerfColor.G, Ui.PerfColor.B), 32, "70", E.S.TrayDigits)) bmp.Save(screenshotPath + ".tray.png", System.Drawing.Imaging.ImageFormat.Png); } catch { }
                } catch (Exception ex) { Log.Write("screenshot failed: " + ex); }
                ExitApp();
            };
            t.Start();
        }
        static void SnapshotElement(FrameworkElement el, string path) {
            el.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(el);
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(el.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(el);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = System.IO.File.Create(path)) enc.Save(fs);
        }

        void Position() {
            var S = E.S;
            if (screenshotPath != null) { WindowStartupLocation = WindowStartupLocation.Manual; Left = -4000; Top = 0; ShowInTaskbar = false; return; }   // rendered off-screen, out of the way
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;   // monitors left of/above the primary have negative coordinates
            if (S.WinX != -1 && S.WinY != -1 && S.WinX >= vl && S.WinY >= vt && S.WinX < vl + SystemParameters.VirtualScreenWidth - 100 && S.WinY < vt + SystemParameters.VirtualScreenHeight - 100) {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = S.WinX;
                Top = S.WinY;
            } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        public void ShowPanel() {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)delegate { Morph(false); PlaceRailPill(false); });
        }
        void TogglePanel() { if (IsVisible) HideToTray(); else ShowPanel(); }
        void HideToTray() {
            StopListening();
            StopScroll();
            scrollTo = scroll.VerticalOffset;
            StopMorph();
            E.S.Save();
            Hide();
            // hidden in the tray it is a background process again: hand back the pages WPF cached while it was on
            // screen. The pages are rebuilt from the same visual tree on the next show, so nothing is lost.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, (Action)delegate {
                if (IsVisible) return;
                try { GC.Collect(2, GCCollectionMode.Optimized); SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1)); } catch { }
            });
        }
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);
        void StartShowListener() {
            var t = new Thread(delegate() {
                var handles = new List<WaitHandle>();
                if (Program.ShowEvent != null) handles.Add(Program.ShowEvent);
                if (Program.ExitEvent != null) handles.Add(Program.ExitEvent);
                if (handles.Count == 0) return;
                var signals = handles.ToArray();
                while (!exiting) {
                    try {
                        int i = WaitHandle.WaitAny(signals);      // a background thread: it ends with the process
                        if (handles[i] == Program.ExitEvent) { Log.Write("exit requested by another instance"); Dispatcher.BeginInvoke((Action)ExitApp); break; }
                        Dispatcher.BeginInvoke((Action)ShowPanel);
                    } catch { break; }
                }
            }) { IsBackground = true, Name = "show-listener" };
            t.Start();
        }
        bool resetting, quietExit;
        void ExitApp() {
            if (exiting) return;
            exiting = true;
            if (resetting) { try { E.S.Delete(); } catch { } } else { try { E.S.Save(); } catch { } }
            try { UnregisterHotkeys(); } catch { }
            try { uiTimer.Stop(); } catch { }
            try { Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerMode; } catch { }
            try { if (displayNotify != IntPtr.Zero) { UnregisterPowerSettingNotification(displayNotify); displayNotify = IntPtr.Zero; } } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
            try { if (osd != null) osd.Close(); } catch { }
            try { if (trayTempIcon != null) { IntPtr h = trayTempIcon.Handle; trayTempIcon.Dispose(); DestroyIcon(h); } } catch { }
            try { E.Park(quietExit); } catch { }   // before Dispose: the timers must still be alive to write
            // After the fans are handed back: stopping a capture can take a few seconds, and at logoff Windows may not wait.
            try { overlay.Dispose(); } catch { }
            try { bench.Dispose(); } catch { }
            try { if (pill != null) pill.Close(); } catch { }
            // Reset promises nothing is left beside the exe: PresentMon and the runs go too
            if (resetting) { try { if (System.IO.Directory.Exists(PresentMon.Dir)) System.IO.Directory.Delete(PresentMon.Dir, true); } catch (Exception ex) { Log.Write("reset: bench folder: " + ex.Message); } }
            // Sensors first. Its thread reads the CPU's registers through a handle the engine owns, so disposing
            // the engine first left a tick in flight holding a closed handle and wrote a driver failure into the
            // log of every clean exit.
            try { sensors.Dispose(); } catch { }
            try { E.Dispose(); } catch { }
            Log.Write("exit");
            // Last, because everything above still logs. The dialog said the log goes too, so it has to.
            if (resetting) { try { Log.Delete(); } catch { } }
            Application.Current.Shutdown();
        }

        // ---------- transient status: a small strip over the bottom of the page ----------
        void ShowToast(string msg, bool err) {
            if (E.GuardActive && !err) return;
            txtToast.Text = L.TranslateMessage(msg);
            txtToast.Foreground = err ? Ui.Brush(Ui.Danger) : Ui.TextB;
            Ui.Fade(toast, 0.92, 140);
            if (toastTimer == null) {
                toastTimer = new DispatcherTimer();
                toastTimer.Tick += delegate { toastTimer.Stop(); Ui.Fade(toast, 0, 260); };
            }
            toastTimer.Interval = TimeSpan.FromMilliseconds(err ? 4200 : 1900);
            toastTimer.Stop();
            toastTimer.Start();
        }

        // ---------- autostart (scheduled task with highest privileges = no UAC prompt at logon) ----------
        void QueryAutostartAsync() {
            Slow(delegate {
                bool on = RunSchtasks("/Query /TN " + Program.AppName) == 0;
                if (on && !E.Hw.IsDemo) {
                    // tasks made by 1.1 stop the app when the laptop goes on battery; re-register those once
                    string xml = SchtasksOut("/Query /TN " + Program.AppName + " /XML");
                    // The task names one exe by its full path, and only the first run ever wrote it. Download a new
                    // build to another folder, or let the browser save it as "Ohman (1).exe", and the switch still
                    // reads on while logon starts the old copy, or nothing once that copy is deleted. The copy the
                    // owner is running now is the one they mean. Not from a development tree (Update.CanReplace),
                    // or building Ohman would take the task away from the copy that is actually installed.
                    // Compared with the path we registered, not the task's own XML: schtasks prints that in the console
                    // code page, and a profile folder with letters outside it never matched, so every start re-registered.
                    string self = SelfExe(), was = E.S.AutostartExe ?? "";
                    bool elsewhere = self != null && Update.CanReplace
                        && !string.Equals(FullPath(was), FullPath(self), StringComparison.OrdinalIgnoreCase);
                    if (elsewhere) Log.Write("logon task was registered for " + (was.Length > 0 ? was : "an earlier copy") + "; pointing it at " + self);
                    // Tasks made before 1.4.8 have priority 7, which is the default, and Windows leaves a default out of the
                    // XML it prints. Every task has it, so not from a development build either, or it would take the task.
                    bool belowNormal = Update.CanReplace && xml.IndexOf("<Settings>", StringComparison.OrdinalIgnoreCase) >= 0 && xml.IndexOf("<Priority>", StringComparison.OrdinalIgnoreCase) < 0;
                    if (elsewhere || xml.IndexOf("<StopIfGoingOnBatteries>true", StringComparison.OrdinalIgnoreCase) >= 0 || xml.IndexOf("<DisallowStartIfOnBatteries>true", StringComparison.OrdinalIgnoreCase) >= 0
                        || belowNormal) {
                        if (!elsewhere) Log.Write("logon task has battery restrictions or runs below normal priority; re-registering it");
                        SetAutostart(true);
                        on = autostart;
                    }
                }
                if (!on && E.S.FirstRun && !E.Hw.IsDemo) {              // first launch: start with Windows like every vendor app does; the switch turns it off
                    SetAutostart(true);
                    on = autostart;
                    if (on && !autostartTemp) Dispatcher.BeginInvoke((Action)delegate { ShowToast(L.T("Starts with Windows from now on (Settings to change)"), false); });
                }
                Dispatcher.BeginInvoke((Action)delegate { autostart = on; syncing = true; tgAutostart.IsChecked = on; syncing = false; });
            });
        }
        void SetAutostart(bool on) {
            if (E.Hw.IsDemo) { Dispatcher.BeginInvoke((Action)delegate { ShowToast(L.T("Autostart needs the administrator build"), true); }); return; }
            string exe = SelfExe();
            int rc;
            if (on) {
                // registered from XML: a task made with plain "schtasks /Create" stops the app when the laptop goes on battery and refuses to start it on battery
                string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Program.FileStem + "-task.xml");
                try { System.IO.File.WriteAllText(tmp, TaskXml(exe), System.Text.Encoding.Unicode); } catch (Exception ex) { Log.Write("task xml: " + ex.Message); }
                rc = RunSchtasks("/Create /TN " + Program.AppName + " /XML \"" + tmp + "\" /F");
                try { System.IO.File.Delete(tmp); } catch { }
            } else rc = RunSchtasks("/Delete /TN " + Program.AppName + " /F");
            Log.Write("autostart " + on + " rc=" + rc);
            autostart = on && rc == 0;
            if (autostart) { E.S.AutostartExe = exe; E.S.Save(); }
            // Opened straight from the zip, Explorer runs it out of %TEMP%\Temp1_...zip and deletes that later, and
            // the logon task goes with it. Say so once, now, rather than let the next restart find out.
            if (autostart && FullPath(exe).StartsWith(FullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) {
                Log.Write("autostart: running from a temporary folder (" + exe + ")");
                autostartTemp = true;
                Dispatcher.BeginInvoke((Action)delegate { ShowToast(L.T("Ohman is running from a temporary folder. Move it somewhere permanent or it will not start with Windows"), true); });
                return;
            }
            if (!E.S.FirstRun) Dispatcher.BeginInvoke((Action)delegate { ShowToast(rc == 0 ? (on ? L.T("Starts with Windows") : L.T("Autostart removed")) : L.T("schtasks failed (") + rc + ")", rc != 0); });
        }
        bool autostartTemp;                        // registered from %TEMP%: that warning is the one to keep on screen
        static string SelfExe() { try { return Process.GetCurrentProcess().MainModule.FileName; } catch { return null; } }
        static string FullPath(string p) { try { return System.IO.Path.GetFullPath(p); } catch { return p; } }
        /// <summary>Logon task for this user: highest privileges (no UAC prompt), starts and keeps running on battery, no time limit.</summary>
        static string TaskXml(string exe) {
            string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" +
                "<Task version=\"1.4\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
                "  <RegistrationInfo><Description>" + Program.AppName + " starts with Windows</Description></RegistrationInfo>\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + sid + "</UserId></LogonTrigger></Triggers>\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>false</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable>" +
                "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
                "<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle><WakeToRun>false</WakeToRun>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority></Settings>\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(exe) + "</Command><Arguments>--hidden</Arguments></Exec></Actions>\n" +
                "</Task>\n";
        }
        static string SchtasksOut(string args) {
            try {
                var psi = new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
                var outLines = new System.Text.StringBuilder();
                using (var p = new Process()) {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (outLines) outLines.Append(e.Data).Append("\n"); };
                    p.Start();
                    p.BeginOutputReadLine();
                    if (p.WaitForExit(5000)) { p.WaitForExit(); return outLines.ToString(); }
                    try { p.Kill(); } catch { }
                    p.WaitForExit(2000);
                    if (!p.HasExited) Log.Write("could not stop schtasks: " + args);
                    Log.Write("schtasks timed out: " + args);
                    return "";
                }
            } catch (Exception ex) { Log.Write("schtasks: " + ex.Message); return ""; }
        }
        static int RunSchtasks(string args) {
            try {
                using (var p = Process.Start(new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden })) {
                    if (p.WaitForExit(5000)) return p.ExitCode;
                    try { p.Kill(); } catch { }
                    p.WaitForExit(2000);
                    if (!p.HasExited) Log.Write("could not stop schtasks: " + args);
                    Log.Write("schtasks timed out: " + args);
                    return -1;
                }
            } catch (Exception ex) { Log.Write("schtasks: " + ex.Message); return -1; }
        }
    }
}
