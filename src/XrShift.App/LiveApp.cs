using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using XrShift.Scene;
using XrShift.Tracking;

namespace XrShift.App;

/// <summary>The running app: the scene on the glasses, the settings window on the PC, and what ties them together.</summary>
internal static class LiveApp
{
    const float DegToRad = MathF.PI / 180f;

    /// <summary>What the drawing thread should show. Replaced whole by the window thread; never changed in place.</summary>
    sealed record Snapshot(Layout Layout, IReadOnlyList<DisplayInfo> Sources, IReadOnlyDictionary<string, IntPtr> Windows, ViewSettings View, bool StatusPinned, bool Blank);

    sealed class Shared
    {
        public volatile Snapshot Snapshot = null!;
        /// <summary>How far the screens have drifted after the head (radians, + = left). Written by the drawing thread.</summary>
        public float FollowYaw;
        /// <summary>Gesture mode while the glasses are in Anchor mode: they hold their picture still in the room themselves, so the scene must stop following the head.</summary>
        public volatile bool HoldHead;
        public volatile bool HandsShown, HandsPinching;
        public volatile HandFrame? HandsFrame;
        public volatile string HandsStatus = "";
        /// <summary>The settings window wants a small picture of what the glasses show (written by the window thread).</summary>
        public volatile bool PreviewWanted;
        /// <summary>The latest such picture, handed from the drawing thread to the window thread.</summary>
        public Bitmap? Preview;
        /// <summary>The glasses are in their UltraWide mode: the picture they hold still is 32:9, not their 3D mode.</summary>
        public volatile bool UltraWide;
        /// <summary>The hand quick menu's buttons while it is open (null when closed), and the lit one.</summary>
        public volatile string[]? MenuItems;
        /// <summary>A hand's ray and cursor to draw (aim and pinch), or null.</summary>
        public volatile AimView? Aim;
        /// <summary>XR Home's panel: shown or not, which way it faces, and a new picture for it (taken by the drawing thread).</summary>
        public volatile bool HomeVisible;
        public volatile float HomeYaw, HomePitch;
        public Bitmap? HomePicture;
        /// <summary>The controls bar under a screen and the start card: shown or not, which way they face, and new pictures (taken by the drawing thread).</summary>
        public volatile bool BarVisible, CardVisible;
        public volatile float BarYaw, BarPitch, CardYaw, CardPitch;
        public Bitmap? BarPicture, CardPicture;
        /// <summary>Look to click's mark where you look, or null.</summary>
        public volatile DwellView? Dwell;
        public volatile int MenuHighlight;
        /// <summary>Pictures per second from each copied screen, measured on the drawing thread.</summary>
        public volatile string CaptureRates = "";
        /// <summary>The heads-up strip: shown or not, and a new picture for it (taken by the drawing thread).</summary>
        public volatile bool HudVisible;
        public Bitmap? HudPicture;
        /// <summary>The commands box in the middle of the view: shown or not, and its picture.</summary>
        public volatile bool CommandsVisible;
        public Bitmap? CommandsPicture;
        /// <summary>The quick menu is open from a game controller (shown even with hand gestures off).</summary>
        public volatile bool PadMenu;
    }

    static bool s_unplugged;

    /// <summary>A real error in a window or timer of this thread, waiting to be thrown once its message loop has ended.</summary>
    static Exception? s_windowError;
    static bool s_staleCallNoted;

    /// <summary>
    /// Every error from a window or timer comes here. A stale cross-thread call (Windows completing a call for a
    /// window of a session that has already ended) is harmless and ignored; anything else ends the message loop
    /// and is thrown from there, so the session's clean-up and restart run as before.
    /// </summary>
    public static void WindowError(Exception e)
    {
        if (e is ObjectDisposedException && (e.StackTrace ?? "").Contains("ThreadMethodEntry", StringComparison.Ordinal))
        {
            if (!s_staleCallNoted) Log.Line("Ignored a stale call from an earlier session's window.");
            s_staleCallNoted = true;
            return;
        }
        s_windowError ??= e;
        Application.ExitThread();
    }

    /// <summary>
    /// Routes errors from windows and timers to <see cref="WindowError"/>. Must be called before every message
    /// loop: Windows Forms keeps this per loop, and forgets it when a loop ends, so without it every session after
    /// the first (after an unplug, say) showed Windows' own "Continue / Quit" box and logged nothing.
    /// </summary>
    public static void CatchWindowErrors()
    {
        Application.ThreadException -= OnThreadException;
        Application.ThreadException += OnThreadException;
    }

    static void OnThreadException(object? sender, System.Threading.ThreadExceptionEventArgs e) => WindowError(e.Exception);

    static void ThrowWindowError()
    {
        Exception? e = s_windowError;
        s_windowError = null;
        if (e is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e);
    }

    /// <summary>The PC's own screens (not the glasses, not virtual monitors) when the app started, by device name.</summary>
    static readonly HashSet<string> s_realScreens = new(StringComparer.OrdinalIgnoreCase);
    static bool s_live;

    /// <summary>
    /// Nothing may be left where nobody can see it: windows sitting on the glasses' part of the desktop (under the
    /// scene while it runs, or left there by Windows when virtual monitors go away) are moved to the PC's main
    /// screen, and if one of the PC's own screens has gone dark, Windows is asked to extend the desktop again
    /// (what Win+P > Extend does). Only in the tray app, never in a developer's trial run.
    /// </summary>
    static void KeepWindowsOnRealScreens(string why)
    {
        if (!s_live) return;
        try
        {
            List<DisplayInfo> now = Displays.List();
            if (s_realScreens.Count == 0)
                foreach (DisplayInfo d in now.Where(d => !d.IsGlasses && !VirtualMonitors.IsVirtual(d))) s_realScreens.Add(string.Join("+", d.MonitorNames));
            if (s_realScreens.Count > 0 && !s_realScreens.All(n => now.Any(d => string.Equals(string.Join("+", d.MonitorNames), n, StringComparison.OrdinalIgnoreCase))))
            {
                Log.Line($"{why}: one of the PC's own screens was off; asking Windows to extend the desktop again.");
                Process.Start(new ProcessStartInfo("DisplaySwitch.exe", "/extend") { UseShellExecute = true })?.WaitForExit(5000);
                Thread.Sleep(1500);
                now = Displays.List();
            }
            DisplayInfo? home = now.FirstOrDefault(d => d.Primary && !d.IsGlasses && !VirtualMonitors.IsVirtual(d))
                ?? now.FirstOrDefault(d => !d.IsGlasses && !VirtualMonitors.IsVirtual(d));
            if (home is null) return;
            int moved = 0;
            foreach (DisplayInfo glasses in now.Where(d => d.IsGlasses))
                moved += WindowFinder.MoveAll(glasses.Bounds, Screen.FromRectangle(home.Bounds).WorkingArea);
            if (moved > 0) Log.Line($"{why}: moved {moved} window(s) from the glasses to the PC's screen.");
        }
        catch (Exception e)
        {
            Log.Line($"{why}: could not check the PC's screens ({e.Message}).");
        }
    }
    /// <summary>The session that just ended created virtual monitors and expects them taken away.</summary>
    static bool s_ownsMonitors;

    /// <summary>What to do when the app is started a second time: the running copy shows itself.</summary>
    static volatile Action? s_show;
    static readonly EventWaitHandle s_showSignal = new(false, EventResetMode.AutoReset, @"Local\XrShift.Show");
    static RegisteredWaitHandle? s_showWait;

    /// <summary>
    /// Runs the app. Normally it lives in the tray: with no glasses it waits, when they are plugged in it
    /// brings the screens up, and when they are unplugged it tidies up and waits again. Asked for a window,
    /// a particular monitor or a time limit, it runs one session and ends, as a developer needs.
    /// </summary>
    public static int Run(string[] args)
    {
        bool once = args.Contains("--window") || Program.Option(args, "--monitor") is not null || Program.Number(args, "--seconds", 0) > 0;
        s_showWait = ThreadPool.RegisterWaitForSingleObject(s_showSignal, (_, _) => s_show?.Invoke(), null, -1, executeOnlyOnce: false);
        var crashes = new List<DateTime>();
        while (true)
        {
            bool ready;
            try
            {
                ready = once || GlassesReady() || WaitForGlasses(args);
            }
            catch (Exception e) when (!once)
            {
                // An error while waiting (the tray icon, a timer): note it and keep waiting.
                Log.Line("Waiting for the glasses stopped because of an error:");
                Log.Line(e.ToString());
                crashes.Add(DateTime.Now);
                crashes.RemoveAll(t => DateTime.Now - t > TimeSpan.FromMinutes(2));
                if (crashes.Count >= 3) throw;
                Thread.Sleep(3000);
                continue;
            }
            if (!ready) return 0;
            s_unplugged = false;
            s_live = !once;
            KeepWindowsOnRealScreens("Start");
            int code;
            try
            {
                code = RunSession(args);
            }
            catch (Exception e) when (!once)
            {
                // Something went wrong mid-session (the glasses restarting while plugged in, say). Tidy up and
                // go back to waiting, so the PC is never left with screens nobody can see. Three in two minutes
                // is a real fault: stop and say so.
                Log.Line("The session stopped because of an error:");
                Log.Line(e.ToString());
                Cleanup(args);
                KeepWindowsOnRealScreens("After the error");
                crashes.Add(DateTime.Now);
                crashes.RemoveAll(t => DateTime.Now - t > TimeSpan.FromMinutes(2));
                if (crashes.Count >= 3) throw;
                Log.Line("Starting again when the glasses are ready.");
                Thread.Sleep(3000);
                continue;
            }
            if (s_ownsMonitors) Cleanup(args);
            if (once || !s_unplugged)
            {
                KeepWindowsOnRealScreens("Quit");
                return code;
            }
            Log.Line("Glasses unplugged. Waiting for them to come back.");
        }
    }

    /// <summary>
    /// No virtual monitors left behind, and the mouse pointer free. Called once a session is completely torn down
    /// (or failed), never while its window, drawing device or monitor copies still exist. It waits until Windows
    /// has really let the monitors go, so the app never exits in the middle of that.
    /// </summary>
    static void Cleanup(string[] args)
    {
        s_ownsMonitors = false;
        try { ViewWindow.ConfineCursor(null); } catch (Exception) { }
        if (args.Contains("--keep-monitors")) return;
        try
        {
            if (!VirtualMonitors.Installed || (VirtualMonitors.Count() ?? 0) == 0) return;
            // A moment for Windows to finish with the scene's window and the copies just released.
            Thread.Sleep(300);
            var clock = Stopwatch.StartNew();
            if (!VirtualMonitors.TrySetCount(0, out string why))
            {
                Log.Line($"Could not remove the virtual monitors ({why}). The 'XrShift - reset screens' shortcut removes them.");
                return;
            }
            while (clock.ElapsedMilliseconds < 8000 && Displays.List().Any(VirtualMonitors.IsVirtual)) Thread.Sleep(250);
            bool gone = !Displays.List().Any(VirtualMonitors.IsVirtual);
            Log.Line(gone
                ? $"Virtual monitors removed ({clock.ElapsedMilliseconds} ms); any windows on them are back on your real screens."
                : "Asked for the virtual monitors to be removed; Windows had not finished after 8 s.");
        }
        catch (Exception) { }
    }

    /// <summary>The glasses are plugged in and Windows gives them a screen of their own (Extend, not Duplicate).</summary>
    /// <summary>
    /// XR Home is a place you go to, not where a mode starts: a workspace saved or loaded while in its "Home"
    /// profile opens on the profile in use before it (or the first other one).
    /// </summary>
    static Workspace OutOfHome(Workspace w, int backTo = -1)
    {
        static bool IsHome(Profile p) => string.Equals(p.Name, "Home", StringComparison.OrdinalIgnoreCase);
        if (!IsHome(w.Current)) return w;
        if (backTo >= 0 && backTo < w.Profiles.Count && !IsHome(w.Profiles[backTo])) return w.Select(backTo);
        int other = w.Profiles.ToList().FindIndex(p => !IsHome(p));
        return other >= 0 ? w.Select(other) : w;
    }

    static bool GlassesReady() => Displays.List().Any(d => d.IsGlasses && !d.Mirrored) || (!s_heldOffDesktop && DirectDisplay.GlassesOffDesktop());

    /// <summary>
    /// The glasses are plugged in but kept off the Windows desktop where XrShift cannot drive them: SteamVR's
    /// "direct display mode" does this (2026-11-28). Until they are back on the desktop, waiting does not end for them.
    /// </summary>
    static bool s_heldOffDesktop;
    const string HeldOffDesktopHelp = "SteamVR is holding the glasses for its direct display mode, so Windows (and XrShift) can't use them. " +
        "Open SteamVR, then Settings > Developer > Disable Direct Display Mode. Or plug the glasses into the other USB-C port.";

    /// <summary>Sits in the tray until the glasses are ready to use. False if the user chose to quit instead.</summary>
    static bool WaitForGlasses(string[] args)
    {
        Log.Line("Waiting for the glasses. Plug them in, or quit from the XrShift icon in the tray.");
        // Without the glasses nobody can see a virtual monitor: there must be none, whatever happened before
        // (a crash, a forced shutdown). Windows on them come back to the real screens.
        Cleanup(args);
        bool quit = false, asked = false;
        using var context = new ApplicationContext();
        using var tray = new NotifyIcon { Icon = AppIcon.Value, Text = s_heldOffDesktop ? "XrShift: SteamVR is holding the glasses" : "XrShift: waiting for the glasses", Visible = true };
        // Menus are disposed with the loop: a menu left alive keeps listening for Windows' display messages
        // through a loop that has ended, which is what crashed the next session.
        using var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Waiting for the glasses...") { Enabled = false });
        menu.Items.Add("Quit", null, (_, _) => { quit = true; Log.Line("Quit from the tray while waiting for the glasses."); context.ExitThread(); });
        tray.ContextMenuStrip = menu;
        // Say plainly that XrShift is still here, waiting, and how to quit it.
        if (s_heldOffDesktop) tray.ShowBalloonTip(15000, "XrShift can't reach your glasses", HeldOffDesktopHelp, ToolTipIcon.Warning);
        else tray.ShowBalloonTip(6000, "XrShift is waiting for your glasses", "Plug them in and your screens come up. To quit, right-click the XrShift icon by the clock.", ToolTipIcon.Info);
        var invoker = new Control();
        invoker.CreateControl();
        s_show = () => invoker.BeginInvoke(() => tray.ShowBalloonTip(4000, "XrShift", "XrShift is already running. It brings your screens up when the glasses are plugged in.", ToolTipIcon.Info));
        var timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += (_, _) =>
        {
            List<DisplayInfo> now = Displays.List();
            if (now.Any(d => d.IsGlasses && !d.Mirrored) || (!s_heldOffDesktop && DirectDisplay.GlassesOffDesktop()))
            {
                context.ExitThread();
                return;
            }
            if (asked || !now.Any(d => d.IsGlasses)) return;

            // Plugged in, but Windows is showing the same picture on the glasses as on the PC's screen.
            asked = true;
            timer.Stop();
            Log.Line("The glasses are duplicating the PC's screen; asking whether to switch Windows to Extend.");
            DialogResult answer = MessageBox.Show(
                "Windows is showing the same picture on the glasses as on your screen.\n\n" +
                "XrShift needs the glasses as a screen of their own. Switch Windows to Extend now?\n\n" +
                "(You can also do it yourself: press Win+P and choose Extend.)",
                "XrShift", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("DisplaySwitch.exe", "/extend") { UseShellExecute = true });
                    Log.Line("Asked Windows to extend the desktop onto the glasses.");
                }
                catch (Exception e)
                {
                    Log.Line($"Could not switch to Extend: {e.Message}");
                }
            }
            tray.Text = "XrShift: waiting for Extend (Win+P)";
            timer.Start();
        };
        timer.Start();
        CatchWindowErrors();
        Application.Run(context);
        ThrowWindowError();
        timer.Stop();
        timer.Dispose();
        s_show = null;
        invoker.Dispose();
        tray.Visible = false;
        if (quit) return false;
        Thread.Sleep(2000); // give Windows a moment to finish setting the new monitor up
        return true;
    }

    static int RunSession(string[] args)
    {
        using var parts = new System.ComponentModel.Container(); // the session's timers: all disposed when it ends
        ViewSettings savedView = ViewSettings.Load();
        ViewSettings view = savedView with
        {
            FovDeg = Math.Clamp(Program.Number(args, "--fov", savedView.FovDeg), ViewSettings.MinFovDeg, ViewSettings.MaxFovDeg),
            DelayMs = Math.Clamp(Program.Number(args, "--delay", savedView.DelayMs), ViewSettings.MinDelayMs, ViewSettings.MaxDelayMs),
        };
        float seconds = Program.Number(args, "--seconds", 0);
        var clock = Stopwatch.StartNew();
        object gate = new();
        bool recenter = false;
        Action recentre = () => { lock (gate) recenter = true; }; // becomes Recentre() once everything it needs exists
        int recentres = 0, setDowns = 0, modeSwitches = 0; // for the first-run tour
        (int Recentres, int SetDowns, int Switches) tourFrom = (0, 0, 0);
        double overlayUntil = 12;

        // ---- where the scene goes ----------------------------------------------------------
        List<DisplayInfo> displays = Displays.List();
        DisplayInfo? target = Program.Option(args, "--monitor") is { } index && int.TryParse(index, out int n)
            ? displays.ElementAtOrDefault(n)
            : displays.FirstOrDefault(d => d.IsGlasses);

        // Direct mode: the glasses are off the Windows desktop and XrShift drives them itself.
        DirectDisplay? directOut = null;
        if (target is null && !args.Contains("--window") && Program.Option(args, "--monitor") is null)
        {
            directOut = DirectDisplay.TryOpen(120);
            Log.Line($"Direct mode: {DirectDisplay.Status}.");
        }
        using DirectDisplay? directLease = directOut;
        bool direct = directOut is not null;
        if (direct)
            target = new DisplayInfo("direct:glasses", "", [directOut!.Name], new Rectangle(-30000, -30000, 64, 64), false, directOut.RefreshHz);
        bool fullScreen = !args.Contains("--window") && target is not null;
        if (target is null && s_live && !args.Contains("--window") && Program.Option(args, "--monitor") is null)
        {
            // Off the desktop and out of reach: say why and wait for them, rather than open a window nobody wanted.
            s_heldOffDesktop = s_unplugged = true;
            Log.Line("The glasses are plugged in but kept off the Windows desktop, out of XrShift's reach. " + HeldOffDesktopHelp);
            return 0;
        }
        if (target is { IsGlasses: true }) s_heldOffDesktop = false;

        Rectangle area;
        GlassesLink? glassesLink = null;
        if (fullScreen)
        {
            area = target!.Bounds;
            Log.Line($"Showing on {target}");
            if (target.IsGlasses && !direct && GlassesLink.Of(target) is { } link0)
            {
                // Windows sometimes leaves the glasses below the most they offer at this size (60 Hz where they do
                // 120): put them at their best, without touching the size (UltraWide stays UltraWide).
                if (link0.BelowBest && !args.Contains("--keep-modes"))
                {
                    var best = new DisplayModes.Mode(link0.Now.Width, link0.Now.Height, link0.BestHzHere);
                    Log.Line(DisplayModes.TrySet(target.DeviceName, best, out string why)
                        ? $"The glasses were at {link0.Now.Hz} Hz; switched them to {best.Hz} Hz, the most they offer at this size."
                        : $"Could not switch the glasses to {best.Hz} Hz ({why}).");
                    target = Displays.List().FirstOrDefault(d => d.Id == target.Id) ?? target;
                }
                glassesLink = GlassesLink.Of(target) ?? link0;
                Log.Line(glassesLink.ToString());
            }
            if (target.IsGlasses && target.Mirrored)
                Log.Line("The glasses are duplicating another screen. It works, but Win+P -> Extend gives them their own 1920x1080.");
        }
        else
        {
            if (!args.Contains("--window")) Log.Line("Glasses not found among the monitors; opening a window instead.");
            Rectangle main = (displays.FirstOrDefault(d => d.Primary) ?? displays[0]).Bounds;
            area = new Rectangle(main.X + 60, main.Y + 60, 1280, 720);
        }

        // Every other monitor can be shown as a floating screen. In a window nothing is copied live:
        // a monitor showing a picture of itself would be a hall of mirrors.
        bool live = fullScreen && !args.Contains("--no-capture");
        string targetId = fullScreen ? target!.Id : "";
        IReadOnlyList<DisplayInfo> SourcesOf(List<DisplayInfo> all) =>
            all.Where(d => fullScreen ? d.Id != targetId : !d.IsGlasses).ToList();
        IReadOnlyList<DisplayInfo> sources = SourcesOf(displays);

        static DisplayOptics OpticsOf(ViewSettings v) => DisplayOptics.OnePro with { HorizontalFovDeg = v.FovDeg };
        // The app owns the virtual monitors: it creates the ones the profile in use needs, and takes them away
        // again in game mode and on quitting. Left in place they slow Windows down for everything (measured: 8 ms
        // from head pose to screen with none, about 20 with one, about 33 with three) and strand windows on
        // screens nobody can see.
        bool manageMonitors = fullScreen && !args.Contains("--keep-monitors");
        string? removing = null;    // id of the screen the user asked to remove along with its virtual monitor
        // Stationary: the glasses are in their own stationary (Anchor) mode and hold their picture still in the room;
        // XrShift then keeps its head still and shows a separate set of profiles, arranged to fit in that picture.
        bool stationary = false;
        string linedUpFor = ""; // the set of monitors last lined up on the desktop (LineUpDesktops)
        Func<bool> layoutEmpty = () => true;
        // In stationary mode the picture the glasses hold still can be set larger than their view in the glasses'
        // own menu; the scene is then drawn for that angle, so a screen's place in degrees is its real direction.
        // Stationary is a canvas: the flat picture the glasses hold still, as many pixels as Windows sends them (1920x1080,
        // or 3840x1080 in their UltraWide mode), and as wide as their own menu's size and distance make it.
        int outW = direct ? directOut!.Width : area.Width, outH = direct ? directOut!.Height : area.Height;
        bool ultraWide = outW >= outH * 3 && !view.Wide3D;
        DisplayOptics CanvasOf(ViewSettings v, bool wide)
        {
            int w = outW >= outH * 3 && !wide ? outW / 2 : outW; // the glasses' 3D mode: a picture per eye
            return CanvasLayout.Held(w, outH); // drawn at a fixed pixel size: the glasses' menu sizes the whole picture
        }
        DisplayOptics OpticsFor(ViewSettings v) => stationary ? CanvasOf(v, ultraWide) : OpticsOf(v);
        IReadOnlyList<DisplayInfo> AutoAddable() =>
            stationary
                // Stationary starts with the main screen only; a monitor the wearer has just added joins it too.
                ? (layoutEmpty() ? sources.Where(d => d.Primary).Take(1).ToList() : sources.Where(VirtualMonitors.IsVirtual).ToList())
                // Every extra monitor that exists gets a screen, so none sits on the desktop unseen.
                : sources.ToList();
        // On a switch of mode or profile: an extra monitor made for the other one gets no screen here (it is
        // removed straight after), so switching back and forth never adds monitors.
        IReadOnlyList<DisplayInfo> AddableFor(Layout target) =>
            AutoAddable().Where(d => !VirtualMonitors.IsVirtual(d) ||
                target.Screens.Any(s => string.Equals(s.DisplayName, d.Id, StringComparison.OrdinalIgnoreCase))).ToList();

        Workspace workspace = OutOfHome(LayoutStore.Load() ?? new Workspace());
        layoutEmpty = () => workspace.Current.Layout.Screens.Count == 0;
        Layout layout = LayoutStore.WithScreensFor(workspace.Current.Layout, AutoAddable(), OpticsFor(view));
        bool statusPinned = false, gameMode = false;
        // XR Home (see EnterHome): the launcher panel and what is on it.
        const string HomeName = "Home";
        HomePanel? homePanel = null;
        List<WindowInfo> homeWindows = [];
        List<InstalledApps.App> homeApps = [];
        // An app opened from Home: its window comes into the room where the panel was, once it appears.
        (InstalledApps.App App, HashSet<IntPtr> Before, double Since, float Yaw, float Pitch)? opening = null;
        int homeHighlight = -1, homeBackTo = 0;
        double homeAimedAt = -10;
        string homeShownKey = "";
        var homeIcons = new Dictionary<string, Bitmap?>(StringComparer.OrdinalIgnoreCase);
        Action<HomeTile> pickHomeTile = _ => { }; // set once XR Home is set up below; hands reach it through this
        // The in-glasses controls (see "In-glasses controls" below), reached from the hand code through these.
        Func<Vector3, Vector3, HandRay, Vector3, bool> barTakesRay = (_, _, _, _) => false;
        Action<HandSign> onSign = _ => { };
        Action afterSetDown = () => { };
        // Pinned windows parked at the edge beside the glasses to keep drawing (see KeepPinnedWindowsDrawing).
        var parkedFrom = new Dictionary<IntPtr, Point>(); // where the wearer had a parked window
        var usedUntil = new Dictionary<IntPtr, double>();
        bool dirty = !ReferenceEquals(layout, workspace.Current.Layout);
        workspace = workspace.WithLayout(layout);

        // Pinned windows that are open right now. Found here, on the window thread, never on the drawing thread.
        IReadOnlyDictionary<string, IntPtr> pinned = WindowFinder.Resolve(layout, new Dictionary<string, IntPtr>(), search: true);
        bool blank = false;
        var shared = new Shared { Snapshot = new Snapshot(layout.Zoomed(view.Zoom), sources, pinned, view, statusPinned, blank), UltraWide = ultraWide };
        Action afterPublish = () => { };
        void Publish()
        {
            pinned = WindowFinder.Resolve(layout, pinned, search: false);
            shared.Snapshot = new Snapshot(layout.Zoomed(view.Zoom), sources, pinned, view, statusPinned, blank);
            afterPublish();
        }

        // ---- head tracking -------------------------------------------------------------------
        using var cts = new CancellationTokenSource();
        HeadTracker tracker = TrackingConfig.CreateTracker();
        GlassesConnection link = Program.NewLink(args);
        // VR mode: every reading also goes to XrShift's SteamVR driver, a little ahead in time to cover SteamVR's
        // own drawing (see VrBridge).
        VrBridge? vrBridge = null;
        VrWindow? vrWindow = null; // shows SteamVR's frames on the glasses
        bool vrMode = false;
        // SteamVR's frames shown in XrShift's VR window reach the glasses one refresh later than its own window would.
        float vrLead = 0.012f;
        link.Sample += s =>
        {
            tracker.Update(s);
            if (vrBridge is { } vr && tracker.HasPose) vr.Publish(tracker.GetPose(vrLead).Orientation);
        };
        Thread reader = link.Start(cts.Token);

        // ---- the scene window ----------------------------------------------------------------
        using var window = new ViewWindow(area, fullScreen);
        if (direct)
        {
            // In direct mode this window only carries the keys and the message loop: out of sight, never in the way.
            window.ShowInTaskbar = false;
            window.Opacity = 0;
        }
        window.Show();
        if (fullScreen && window.Bounds != area) window.Bounds = area; // a DPI change on the way over can resize it

        DisplayInfo shownOn = fullScreen
            ? target!
            : displays.FirstOrDefault(d => d.Bounds.IntersectsWith(area)) ?? displays[0];
        using var renderer = direct
            ? new Renderer(directOut!.Width, directOut.Height, directOut.Adapter)
            : new Renderer(window.ClientSize.Width, window.ClientSize.Height, shownOn.DeviceName);
        if (live) MonitorCapture.RequestBorderless(); // on this thread, before the drawing thread starts copying monitors
        using var scene = new SpaceScene(renderer, live);
        using var presenter = direct ? new Presenter(renderer, directOut!) : new Presenter(renderer, window.Handle);
        if (!direct) presenter.RefreshMs = shownOn.RefreshHz > 1 ? 1000.0 / shownOn.RefreshHz : 0;
        presenter.LeadMs = Math.Clamp(Program.Number(args, "--lead", 0f), 0f, 8f);
        Log.Line($"Drawing {renderer.Width}x{renderer.Height} on {renderer.AdapterName}{(renderer.Software ? " (software renderer: no graphics card took it)" : "")}.");
        if (renderer.CanStereo && fullScreen)
            Log.Line(view.Wide3D ? "The glasses are in their 3D mode: drawing a picture per eye." : "The glasses show 3840x1080; 3D drawing is off (Settings).");
        Log.Line($"Profile {workspace.Current.Name}: {layout.Screens.Count} screens ({string.Join(", ", layout.Screens.Select(s => s.Name))}).");

        // ---- keys ------------------------------------------------------------------------------
        // Recentre gets three tries, because other programs often hold one of them already.
        (Keys Key, string Name)[] recentreKeys = [(Keys.D0, "0"), (Keys.Home, "Home"), (Keys.Space, "Space")];
        List<string> recentreNames = recentreKeys.Where(k => window.AddHotKey(k.Key)).Select(k => k.Name).ToList();
        (Keys Key, string Name)[] otherKeys =
        [
            (Keys.Q, "Q"), (Keys.S, "S"), (Keys.H, "H"), (Keys.G, "G"), (Keys.OemOpenBrackets, "["), (Keys.OemCloseBrackets, "]"),
            (Keys.OemMinus, "-"), (Keys.Oemplus, "="), (Keys.D1, "1"), (Keys.D2, "2"), (Keys.D3, "3"), (Keys.D4, "4"),
            (Keys.M, "M"), (Keys.L, "L"), (Keys.B, "B"), (Keys.PageUp, "PgUp"), (Keys.PageDown, "PgDn"), (Keys.K, "K"), (Keys.P, "P"), (Keys.V, "V"), (Keys.A, "A"), (Keys.W, "W"), (Keys.R, "R"), (Keys.Enter, "Enter"), (Keys.D, "D"), (Keys.I, "I"), (Keys.OemQuestion, "/"), (Keys.T, "T"), (Keys.F, "F"),
        ];
        List<string> taken = otherKeys.Where(k => !window.AddHotKey(k.Key)).Select(k => k.Name).ToList();
        string recentreKey = recentreNames.Count > 0 ? $"Ctrl+Alt+{recentreNames[0]}" : "Space";
        Log.Line($"Keys, from any program: {recentreKey} recentre, Ctrl+Alt+M mouse to where you look, Ctrl+Alt+L look-to-move on/off, Ctrl+Alt+B hide all, Ctrl+Alt+A arrows on/off, Ctrl+Alt+W throw the window you use to where you look, Ctrl+Alt+PgUp/PgDn zoom, Ctrl+Alt+K hand gestures, Ctrl+Alt+D look to click, Ctrl+Alt+P pick up / set down a screen, Ctrl+Alt+I heads-up display, Ctrl+Alt+/ all commands, Ctrl+Alt+S settings, Ctrl+Alt+Q quit, Ctrl+Alt+1-4 profiles, Ctrl+Alt+G game mode, Ctrl+Alt+H status line, Ctrl+Alt+[ ] glasses delay, Ctrl+Alt+- = view angle.");
        if (taken.Count > 0)
            Log.Line($"Another program already owns Ctrl+Alt+{string.Join(", Ctrl+Alt+", taken)}; those only work with the glasses' window in front.");

        // ---- settings window and tray ------------------------------------------------------------
        using var settings = new SettingsWindow(layout, view, sources, recentreKey);
        settings.SetGlassesLink(glassesLink);
        // Every screen's picture is copied as often as the glasses refresh (unless set to 60 Hz to spare the card).
        scene.GlassesHz = (int)Math.Round(shownOn.RefreshHz);
        void ShowProfiles() => settings.SetProfiles(workspace.Profiles.Select(p => p.Name).ToList(), workspace.Active);
        ShowProfiles();
        IntPtr inFront = IntPtr.Zero; // the program that had the keyboard before the settings window took it
        void ShowSettings()
        {
            IntPtr front = WindowFinder.Foreground();
            if (front != IntPtr.Zero && front != settings.Handle && front != window.Handle) inFront = front;
            if (!settings.Visible)
            {
                Rectangle home = (sources.FirstOrDefault(d => d.Primary) ?? (sources.Count > 0 ? sources[0] : shownOn)).Bounds;
                // Inside the part of the screen the taskbar leaves free: the window is tall on a laptop.
                Rectangle free = Screen.FromRectangle(home).WorkingArea;
                settings.Location = new Point(Math.Max(free.Left, free.Right - settings.Width - 40), Math.Max(free.Top, free.Bottom - settings.Height - 16));
                settings.Show();
            }
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Activate();
        }

        var saveTimer = new System.Windows.Forms.Timer(parts) { Interval = 700 };
        void Save()
        {
            saveTimer.Stop();
            if (!dirty) return;
            dirty = false;
            try
            {
                LayoutStore.Save(workspace, stationary);
                view.Save();
            }
            catch (IOException e)
            {
                Log.Line($"Could not save settings: {e.Message}");
            }
        }
        saveTimer.Tick += (_, _) => Save();
        void Touch(bool showOverlay = false)
        {
            dirty = true;
            saveTimer.Stop();
            saveTimer.Start();
            if (showOverlay) lock (gate) overlayUntil = clock.Elapsed.TotalSeconds + 6;
            Publish();
        }
        if (dirty) saveTimer.Start();

        // Hiding the settings window must hand the keyboard back to a real program, never to the scene.
        settings.VisibleChanged += (_, _) =>
        {
            if (settings.Visible || window.IsDisposed) return;
            window.BeginInvoke(() =>
            {
                IntPtr front = WindowFinder.Foreground();
                if (front != IntPtr.Zero && front != window.Handle && front != settings.Handle) return;
                WindowFinder.Activate(WindowFinder.StillOpen(inFront) ? inFront : IntPtr.Zero);
                Log.Line("Settings hidden: the keyboard went back to the program that had it.");
            });
        };

        Action tuneNow = () => { };
        static bool SameModes(Layout a, Layout b) =>
            a.Screens.Select(s => (s.Id, s.PixelWidth, s.PixelHeight, s.RefreshHz))
                .SequenceEqual(b.Screens.Select(s => (s.Id, s.PixelWidth, s.PixelHeight, s.RefreshHz)));
        settings.LayoutChanged += changed =>
        {
            bool modes = !SameModes(layout, changed);
            layout = OnCanvas(changed);
            if (!ReferenceEquals(layout, changed)) settings.SetLayout(layout, sources);
            workspace = workspace.WithLayout(layout);
            Touch();
            if (modes) tuneNow();
        };

        // Switching, adding, renaming and removing profiles all end the same way: show the one now in use.
        Action<string> matchVirtual = _ => { };
        void UseWorkspace(Workspace changed)
        {
            if (ReferenceEquals(changed, workspace)) return;
            workspace = changed;
            layout = LayoutStore.WithScreensFor(workspace.Current.Layout, AddableFor(workspace.Current.Layout), OpticsFor(view));
            workspace = workspace.WithLayout(layout);
            ShowProfiles();
            settings.SetLayout(layout, sources);
            settings.SetHomeOn(string.Equals(workspace.Current.Name, HomeName, StringComparison.OrdinalIgnoreCase));
            Touch(showOverlay: true);
            matchVirtual("Profile " + workspace.Current.Name);
        }
        settings.ProfileSelected += index => UseWorkspace(workspace.Select(index));
        settings.ProfileAddRequested += () => UseWorkspace(workspace.AddCopy());
        settings.ProfileRenameRequested += name => UseWorkspace(workspace.Rename(name));
        settings.ProfileRemoveRequested += () => UseWorkspace(workspace.RemoveCurrent());
        settings.ViewChanged += changed =>
        {
            // The glasses' own size and distance only line up looking and pointing (CanvasGain): nothing moves.
            view = changed;
            Touch(showOverlay: true);
        };
        settings.StatusPinnedChanged += pinned => { statusPinned = pinned; lock (gate) overlayUntil = 0; Publish(); };
        settings.RecentreRequested += () => recentre();
        settings.QuitRequested += window.Close;
        settings.MouseToGazeRequested += () => PointerToGaze();
        settings.BlankChanged += on => { blank = on; Publish(); };

        // Notes what is loading the graphics cards whenever the glasses start dropping frames.
        using var perf = new PerfWatch(() => (presenter.FramesPerSecond, shownOn.RefreshHz, presenter.SlowFrames, presenter.PoseToScreenMs));
        // The heads-up strip (Ctrl+Alt+I): redrawn once a second, only when what it says has changed.
        using var hud = new Hud(perf);
        string hudShown = "";
        // The voice assistant's last exchange (shown in the HUD for a while) and the HUD's countdown timer.
        string assistantHeard = "", assistantReply = "";
        DateTime assistantAt = DateTime.MinValue, timerEnd = DateTime.MinValue;
        double timerTotal = 0;
        bool timerRunning = false, listening = false;
        Action refreshHud = () => { };
        Action<string> speak = _ => { }; // set once the voice exists (below)
        var hudTimer = new System.Windows.Forms.Timer(parts) { Interval = 1000 };
        hudTimer.Tick += (_, _) =>
        {
            refreshHud();
        };
        refreshHud = () =>
        {
            DateTime now = DateTime.Now;
            if (timerRunning && now >= timerEnd)
            {
                timerRunning = false;
                string done = timerTotal >= 60 ? $"Your {timerTotal / 60:F0} minute timer is done." : "Your timer is done.";
                Notice(done, 6);
                assistantHeard = "timer";
                assistantReply = done;
                assistantAt = now;
                speak(done);
                timerEnd = now; // shows DONE for a while
            }
            bool showTimer = timerRunning || (timerTotal > 0 && now - timerEnd < TimeSpan.FromSeconds(15));
            if (!showTimer && !timerRunning) timerTotal = 0;
            if (now - assistantAt > TimeSpan.FromSeconds(12)) { assistantHeard = ""; assistantReply = ""; }
            // A timer or a voice answer shows even with the HUD off, so you always see it.
            bool wanted = view.Hud || showTimer || assistantReply.Length > 0;
            shared.HudVisible = wanted && !gameMode && !blank;
            if (!shared.HudVisible) { hudShown = ""; return; }
            int parts = view.Hud ? view.HudParts : (showTimer ? HudParts.Timer : 0) | (assistantReply.Length > 0 ? HudParts.Assistant : 0);
            bool tracking = link.State == XrShift.Tracking.LinkState.Connected && tracker.HasPose;
            Hud.Reading r = hud.Now() with
            {
                Parts = parts,
                Mode = vrMode ? "VR" : stationary ? "Stationary" : "Follow",
                Profile = workspace.Current.Name,
                Fps = tracking ? presenter.FramesPerSecond : 0,
                LatencyMs = tracking ? presenter.PoseToScreenMs : 0,
                Listening = listening,
                Heard = assistantHeard,
                Reply = assistantReply,
                TimerLeft = showTimer ? (timerRunning ? timerEnd - now : TimeSpan.Zero) : null,
                TimerTotal = timerTotal,
            };
            string key = string.Create(CultureInfo.InvariantCulture,
                $"{r.Time}|{r.Seconds}|{r.Date}|{r.BatteryPercent}|{r.Charging}|{r.Playing}|{r.Cpu:F0}|{r.Gpu:F0}|{parts}|{r.Mode}|{r.Profile}|{r.Fps:F0}|{r.LatencyMs:F0}|{listening}|{assistantHeard}|{assistantReply}|{r.TimerLeft}");
            if (key == hudShown) return;
            hudShown = key;
            Interlocked.Exchange(ref shared.HudPicture, Pictures.Hud(r))?.Dispose();
        };
        hudTimer.Start();
        // Where the time goes when frames drop: Windows (wait, hand-over), the app (draw, window thread), or the
        // copied screens themselves updating slowly in Windows (copies per second).
        long worstWindowTicks = 0, windowBeat = Stopwatch.GetTimestamp();
        var beatTimer = new System.Windows.Forms.Timer(parts) { Interval = 50 };
        beatTimer.Tick += (_, _) =>
        {
            long now = Stopwatch.GetTimestamp();
            long gap = now - windowBeat;
            windowBeat = now;
            if (gap > Interlocked.Read(ref worstWindowTicks)) Interlocked.Exchange(ref worstWindowTicks, gap);
        };
        beatTimer.Start();
        perf.Extra = () =>
        {
            double windowMs = Interlocked.Exchange(ref worstWindowTicks, 0) * 1000.0 / Stopwatch.Frequency;
            return $"{presenter.TakeWorst()}, window thread {windowMs:F0} ms{(shared.CaptureRates.Length > 0 ? ", " + shared.CaptureRates : "")}{(direct ? ", direct" : "")}";
        };

        // The live numbers at the top of the settings window.
        var liveTimer = new System.Windows.Forms.Timer(parts) { Interval = 1000 };
        liveTimer.Tick += (_, _) =>
        {
            bool tracking = link.State == XrShift.Tracking.LinkState.Connected && tracker.HasPose;
            settings.SetLive(gameMode ? "game mode"
                : tracking ? string.Create(CultureInfo.InvariantCulture, $"{presenter.FramesPerSecond:F0} fps · {presenter.PoseToScreenMs:F0} ms")
                : "no head tracking", tracking || gameMode);
        };
        liveTimer.Start();

        Action<bool> setGameMode = _ => { };
        using var tray = new NotifyIcon { Icon = AppIcon.Value, Text = "XrShift", Visible = true };
        using var menu = new ContextMenuStrip();
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        menu.Items.Add($"Recentre ({recentreKey})", null, (_, _) => recentre());
        menu.Items.Add("Plain screen / game mode (Ctrl+Alt+G)", null, (_, _) => setGameMode(!gameMode));
        s_show = () => window.BeginInvoke(ShowSettings);
        menu.Items.Add("Quit", null, (_, _) => window.Close());
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => ShowSettings();

        // Game mode: the app steps aside so the glasses show their own Windows desktop at full speed.
        Action planCursor = () => { };
        Action<bool> pauseGlassesLinks = _ => { }; // plain screen: no camera listening, no requests to the glasses
        // Before the driver rebuilds or removes its monitors, the scene lets go of its live copies of them, and
        // only then are the monitors touched. Tearing monitors down while they were still being copied is what
        // froze the PC once on quitting (2026-11-17); the same order is kept for every change of their number.
        void LetGoOfVirtualCopies()
        {
            if (!live || presenter.Paused) return;
            Snapshot current = shared.Snapshot;
            if (!current.Sources.Any(VirtualMonitors.IsVirtual)) return;
            shared.Snapshot = current with { Sources = current.Sources.Where(d => !VirtualMonitors.IsVirtual(d)).ToList() };
            // The drawing thread applies it on its next frame; give it a few.
            long frames = presenter.Frames;
            var waited = Stopwatch.StartNew();
            while (presenter.Frames < frames + 3 && waited.ElapsedMilliseconds < 300) Thread.Sleep(4);
        }

        void SetGameMode(bool on)
        {
            if (on == gameMode) return;
            if (on && direct)
            {
                Log.Line("Plain screen is not available in direct mode: the glasses are off the Windows desktop.");
                settings.SetGameMode(false);
                return;
            }
            if (on) LetGoOfVirtualCopies();
            gameMode = on;
            pauseGlassesLinks(on);
            presenter.Paused = on;
            if (on)
            {
                window.Hide();
                // A game should have the machine to itself: no virtual monitors while it runs.
                if (manageMonitors && VirtualMonitors.Installed && (VirtualMonitors.Count() ?? 0) > 0)
                {
                    VirtualMonitors.TrySetCount(0, out _);
                    Log.Line("Game mode: virtual monitors removed.");
                }
            }
            else
            {
                if (fullScreen && !direct && Displays.List().FirstOrDefault(d => d.Id == targetId) is { } g && g.Bounds.Size != area.Size)
                {
                    // The game left the glasses at another size: start the scene again at that size.
                    Log.Line($"Game mode off; the glasses are now {g.Bounds.Width}x{g.Bounds.Height}, so the scene starts again.");
                    s_unplugged = true;
                    window.Close();
                    return;
                }
                window.Show();
                if (fullScreen && window.Bounds != area) window.Bounds = area;
                lock (gate) recenter = true;
                matchVirtual("Game mode off");
            }
            planCursor();
            settings.SetGameMode(on);
            Log.Line(on ? "Game mode on: the glasses show their own desktop." : "Game mode off.");
        }
        IntPtr autoPlain = IntPtr.Zero;
        settings.GameModeChanged += on =>
        {
            if (!on && vrMode) SetVrMode(false);
            else SetGameMode(on);
            if (!on) autoPlain = IntPtr.Zero;
        };

        // A game or video that goes full screen on the glasses gets them to itself (Plain screen), so it looks
        // exactly as it does without XrShift (UltraWide included); when it closes or is minimised, the screens
        // come back. A program put full screen on the glasses by hand (Win+Shift+arrow) counts too.
        double autoPlainGoneAt = -1;
        var plainTimer = new System.Windows.Forms.Timer(parts) { Interval = 700 };
        plainTimer.Tick += (_, _) =>
        {
            if (!fullScreen || direct || vrMode) return;
            if (autoPlain == IntPtr.Zero)
            {
                if (gameMode || !view.AutoPlain) return;
                IntPtr w = FullScreenWatch.Covering(area);
                if (w == IntPtr.Zero) return;
                autoPlain = w;
                autoPlainGoneAt = -1;
                Log.Line("A program went full screen on the glasses: Plain screen until it closes.");
                SetGameMode(true);
                return;
            }
            if (!gameMode) { autoPlain = IntPtr.Zero; return; } // turned off by hand
            if (FullScreenWatch.Covers(autoPlain, area)) { autoPlainGoneAt = -1; return; }
            double t = clock.Elapsed.TotalSeconds;
            if (autoPlainGoneAt < 0) { autoPlainGoneAt = t; return; }
            if (t - autoPlainGoneAt < 2) return;
            autoPlain = IntPtr.Zero;
            Log.Line("The full-screen program closed: screens back.");
            SetGameMode(false);
        };
        plainTimer.Start();

        // VR mode: plain screen, plus the glasses as a SteamVR headset (rotation only, seated).
        void SetVrMode(bool on)
        {
            if (on == vrMode) return;
            if (on)
            {
                string? why = direct ? "VR mode needs the glasses on the Windows desktop (direct mode is on)."
                    : stationary ? "Switch the glasses to Follow with their button first. In stationary mode they hold one picture still, so a VR game could not follow your head."
                    : !VrBridge.DriverPresent ? "The VR driver is not part of this copy of XrShift yet."
                    : VrBridge.SteamVrFolder() is null ? "SteamVR is not installed. Install it from Steam, then try again."
                    // SteamVR reads where the glasses are and gets the head tracking only as it starts, so one already
                    // running (a VR game started first) would never see them.
                    : System.Diagnostics.Process.GetProcessesByName("vrserver").Length > 0
                        ? "SteamVR is already running, so it can't pick up the glasses. Close the VR game and SteamVR first, then turn on VR mode here, and start the game after that."
                    : null;
                if (why is null)
                {
                    // SteamVR hands its frames to XrShift, and XrShift's VR window shows them on the glasses, drawn by the
                    // card fit for games whichever port the glasses are on. Without such a card, SteamVR shows the
                    // game in a window of its own.
                    long game = 0;
                    try { game = Renderer.GameAdapterLuid(); } catch (SharpGen.Runtime.SharpGenException) { }
                    SetGameMode(true);
                    try { vrBridge ??= new VrBridge(); }
                    catch (IOException e) { why = "Could not share the head tracking with SteamVR: " + e.Message; }
                    // Steady: the game at half the glasses' rate, each frame shown twice (see ViewSettings.VrSteady).
                    double displayHz = Math.Max(shownOn.RefreshHz, 30);
                    double gameHz = view.VrSteady && game != 0 && displayHz >= 100 ? displayHz / 2 : displayHz;
                    // The head's direction is read as the game starts a frame; it reaches the glasses a game frame
                    // and a refresh later, plus the glasses' own few milliseconds.
                    vrLead = game != 0 ? (float)(1.0 / gameHz + 1.0 / displayHz + 0.004) : 0.012f;
                    Log.Line($"VR mode: the game runs at {gameHz:F0} frames a second; head direction {vrLead * 1000:F0} ms ahead.");
                    why ??= VrBridge.Start(area, gameHz, view.FovDeg, game != 0 ? game : null);
                    if (why is null && game != 0)
                    {
                        vrWindow?.Close();
                        vrWindow = new VrWindow(area, vrBridge!, game);
                        vrWindow.Show();
                    }
                    if (why is not null) SetGameMode(false);
                }
                if (why is not null)
                {
                    settings.SetVrMode(false);
                    Log.Line("VR mode not started: " + why);
                    MessageBox.Show(settings, why, "XrShift - VR mode", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                vrMode = true;
                // Nothing of XrShift's should hold the keyboard or the controller during a game, but it must not look
                // as if it closed either: it goes to the taskbar, and says what to do next.
                settings.WindowState = FormWindowState.Minimized;
                tray.ShowBalloonTip(8000, "XrShift: VR mode is on", "Now start your VR game from Steam. XrShift hands the game the controller by itself; no need to click on it. Ctrl+Alt+V ends VR mode.", ToolTipIcon.Info);
            }
            else
            {
                vrMode = false;
                vrWindow?.Close();
                vrWindow = null;
                SetGameMode(false);
                Log.Line("VR mode off.");
            }
            settings.SetVrMode(vrMode);
        }
        settings.VrModeChanged += SetVrMode;

        // In VR mode SteamVR's own windows (its compositor, Room Setup, its status window) can take the focus, and
        // Steam only passes a controller to the program that has it: the game then stops answering the gamepad.
        // While one of them has held the focus for a moment, it is handed back to the program that had it last.
        string[] steamVrPrograms = ["vrcompositor", "vrmonitor", "vrserver", "vrwebhelper", "vrdashboard", "steamvr_room_setup", "vrstartup"];
        string[] neverAGame = ["XrShift", "explorer", "steam", "steamwebhelper", "ShellExperienceHost", "SearchHost", "StartMenuExperienceHost", "TextInputHost"];
        double stolenSince = -1, lastHandBack = -100;
        var vrFocusTimer = new System.Windows.Forms.Timer(parts) { Interval = 500 };
        vrFocusTimer.Tick += (_, _) =>
        {
            if (!vrMode) { stolenSince = -1; return; }
            string? owner = WindowFinder.ProgramOfWindow(WindowFinder.Foreground());
            bool stolen = owner is not null && steamVrPrograms.Contains(owner, StringComparer.OrdinalIgnoreCase);
            double time = clock.Elapsed.TotalSeconds;
            if (!stolen) { stolenSince = -1; return; }
            if (stolenSince < 0) { stolenSince = time; return; }
            if (time - stolenSince < 1.5 || time - lastHandBack < 4) return;
            // Room Setup and the first-run questions need the keyboard and mouse: leave them be.
            if (string.Equals(owner, "steamvr_room_setup", StringComparison.OrdinalIgnoreCase)) return;
            stolenSince = -1;
            // Only a window filling a monitor counts as the game. Anything else (a chat app, a browser) is not
            // what the controller is for, and taking the focus from SteamVR for it keeps the game from starting.
            // The game is the program SteamVR is showing (from its own log); failing that, a window filling a monitor.
            // Anything else (a chat app, a browser) is not what the controller is for.
            IntPtr gameWindow = VrBridge.SceneWindow();
            string gameName = gameWindow != IntPtr.Zero ? WindowFinder.ProgramOfWindow(gameWindow) ?? "the game" : "";
            if (gameWindow == IntPtr.Zero && WindowFinder.List().FirstOrDefault(w =>
                    !steamVrPrograms.Contains(w.Program, StringComparer.OrdinalIgnoreCase) && !neverAGame.Contains(w.Program, StringComparer.OrdinalIgnoreCase)
                    && WindowFinder.CoversAMonitor(w.Handle)) is { } full)
            {
                gameWindow = full.Handle;
                gameName = full.Program;
            }
            if (gameWindow == IntPtr.Zero) return;
            lastHandBack = time;
            WindowFinder.Activate(gameWindow);
            Log.Line($"VR mode: {owner} had the focus; gave it to {gameName} so the controller reaches the game.");
        };
        vrFocusTimer.Start();
        setGameMode = on => SetGameMode(on);

        // ---- virtual monitors: real extra desktops made by the Virtual Display Driver ------------------------
        void ShowVirtual()
        {
            int? count = VirtualMonitors.Installed ? VirtualMonitors.Count() : null;
            settings.CanAddMonitors = count is not null;
            settings.SetVirtualNote(count switch
            {
                null => "+ Monitor sets up extra monitors",
                0 => "",
                1 => "1 extra monitor",
                _ => $"{count} extra monitors",
            });
        }
        ShowVirtual();

        void SetVirtualCount(int want, string what)
        {
            want = Math.Clamp(want, 0, VirtualMonitors.Max);
            LetGoOfVirtualCopies(); // the driver rebuilds all its monitors on any change of their number
            if (VirtualMonitors.TrySetCount(want, out string problem))
            {
                Log.Line($"{what}: asked the driver for {want} virtual monitor{(want == 1 ? "" : "s")}.");
                settings.SetVirtualNote($"Changing to {want}...");
            }
            else
            {
                Log.Line($"{what} failed: {problem}");
                settings.SetVirtualNote("The driver did not answer");
                removing = null;
                Publish(); // nothing changed after all: show the monitors again
            }
        }
        settings.MonitorAddRequested += () =>
        {
            int have = VirtualMonitors.Count() ?? 0;
            if (have >= VirtualMonitors.Max)
            {
                settings.SetVirtualNote($"{VirtualMonitors.Max} is the most");
                return;
            }
            SetVirtualCount(have + 1, "Add monitor");
        };

        // Makes the number of virtual monitors what the profile in use needs: more, fewer or none.
        void MatchVirtualCount(string why)
        {
            if (!manageMonitors || gameMode || !VirtualMonitors.Installed) return;
            // XR Home shows windows, never whole monitors: it keeps the monitors there are. (It once asked for 4
            // because hidden screens of an old profile came along: a 10 s freeze and twice the delay, 2026-11-30.)
            if (string.Equals(workspace.Current.Name, HomeName, StringComparison.OrdinalIgnoreCase)) return;
            int needed = VirtualMonitors.Needed(layout), have = VirtualMonitors.Count() ?? 0;
            // Each mode has exactly the monitors its own screens use. (Keeping a monitor made for the other mode
            // gave it a screen here too, so every switch added one more; 2026-11-18.) Windows moves any window on a
            // monitor that goes to the main screen.
            if (needed != have) SetVirtualCount(needed, why);
        }
        matchVirtual = MatchVirtualCount;
        MatchVirtualCount("Start");
        Func<Layout, Layout, Layout> placeNewAtGaze = (_, after) => after;
        Action putSelectedHere = () => { };
        // Pins a window as a screen of its own; if it already is one, just selects it. Returns the screen.
        ScreenSpec PinWindow(WindowInfo window)
        {
            string source = ScreenSpec.WindowSource(window.Program, window.Title);
            if (layout.Screens.FirstOrDefault(s => string.Equals(s.Source, source, StringComparison.OrdinalIgnoreCase)) is { } already)
            {
                settings.Select(already.Id);
                return already;
            }
            WindowFinder.Restore(window.Handle); // Windows does not draw a minimised window, so there would be nothing to show
            ScreenSpec spec = layout.PlaceNew(WindowFinder.FriendlyName(window.Program), source, window.Width, window.Height, OpticsFor(view));
            Layout beforePin = layout;
            layout = placeNewAtGaze(beforePin, layout.Add(spec));
            workspace = workspace.WithLayout(layout);
            pinned = new Dictionary<string, IntPtr>(pinned, StringComparer.OrdinalIgnoreCase) { [source] = window.Handle };
            settings.SetLayout(layout, sources);
            settings.Select(spec.Id);
            Log.Line($"Pinned a window of {window.Program} as screen '{spec.Name}'.");
            Touch();
            return layout.Find(spec.Id) ?? spec;
        }
        settings.WindowPinRequested += window => PinWindow(window);
        settings.MonitorRemoveRequested += id =>
        {
            int have = VirtualMonitors.Count() ?? 0;
            if (have <= 0 || layout.Find(id) is null) return;
            removing = id;
            SetVirtualCount(have - 1, "Remove monitor");
        };

        // The screen in the middle of the wearer's view, and the spot on the real desktop that the middle falls
        // on: a point of a monitor, or of a pinned window wherever that window really is. If the gaze is
        // between screens it is the nearest edge of the nearest one, and Miss says how far off it was.
        (string Id, Point Point, Rectangle Area, IntPtr Window, float Miss)? FindGaze()
        {
            if (!tracker.HasPose || gameMode) return null;
            Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -view.LevelDeg * DegToRad, view.RollDeg * DegToRad);
            Quaternion drift = stationary ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, -shared.FollowYaw);
            Vector3 gaze = Vector3.Transform(-Vector3.UnitZ, drift * tracker.GetPose().Orientation * trim);
            DisplayOptics optics = OpticsFor(view);

            (string, Point, Rectangle, IntPtr, float)? best = null;
            float bestMiss = float.MaxValue, bestDistance = float.MaxValue;
            if (blank) return null;
            foreach (ScreenSpec spec in layout.Zoomed(view.Zoom).Screens)
            {
                if (!spec.Visible || spec.FollowsMe) continue;
                Rectangle on; // where this screen's picture lives on the real desktop
                IntPtr handle = IntPtr.Zero;
                if (spec.DisplayName is { } id)
                {
                    DisplayInfo? d = sources.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (d is null) continue;
                    on = d.Bounds;
                }
                else if (spec.Window is not null && pinned.TryGetValue(spec.Source, out handle)
                    && !WindowFinder.Minimized(handle) && WindowFinder.Bounds(handle) is { } rect)
                {
                    on = rect;
                }
                else continue;
                if (on.Width < 2 || on.Height < 2) continue;
                if (!spec.ToPanel(on.Width, on.Height, optics).TryHit(gaze, out float s, out float t)) continue;

                float miss = MathF.Max(MathF.Max(MathF.Abs(s) - 0.5f, MathF.Abs(t) - 0.5f), 0f); // 0 = looking right at it
                if (miss > bestMiss + 1e-4f || (MathF.Abs(miss - bestMiss) <= 1e-4f && spec.Distance >= bestDistance)) continue;
                s = Math.Clamp(s, -0.49f, 0.49f);
                t = Math.Clamp(t, -0.49f, 0.49f);
                var spot = new Point(on.Left + (int)((s + 0.5f) * on.Width), on.Top + (int)((0.5f - t) * on.Height));
                // A pinned window reaches a little way under the glasses' picture to keep it drawing (see
                // KeepPinnedWindowsDrawing); the pointer must stay on the part that is on a real screen.
                if (handle != IntPtr.Zero && fullScreen && !direct && area.Contains(spot))
                {
                    Point[] ways =
                    [
                        new(area.Left - 1, spot.Y), new(area.Right, spot.Y), new(spot.X, area.Top - 1), new(spot.X, area.Bottom),
                    ];
                    spot = ways.Where(on.Contains).OrderBy(w => Math.Abs(w.X - spot.X) + Math.Abs(w.Y - spot.Y)).DefaultIfEmpty(spot).First();
                }
                best = (spec.Id, spot, on, handle, miss);
                bestMiss = miss;
                bestDistance = spec.Distance;
            }
            return best;
        }

        // Puts the mouse pointer on the spot the wearer is looking at. A pinned window is brought to the
        // front as well, or the pointer would land on whatever happens to cover it on the real desktop.
        void PointerToGaze()
        {
            if (FindGaze() is not { } found) return;
            var hit = Unparked(found);
            PlacePointer(hit.Point);
            if (hit.Window != IntPtr.Zero) WindowFinder.Activate(hit.Window);
        }

        // Look to move, two ways.
        // Jump: rest your eyes on another screen for a quarter of a second and the pointer jumps to the spot you
        //   look at, unless the mouse was just moved by hand or a button is held.
        // Follow: the pointer rides the middle of your view, like a mouse steered by the head: aim, then click.
        //   A hand movement fine-tunes it, and it stays where the hand put it until the head moves on.
        // Either way the window looked at gets the keyboard if Look to focus is on (a pinned window always does,
        // or the pointer would land on whatever covers it on the real desktop).
        Point pointerSeen = Cursor.Position, pointerPlaced = new(int.MinValue, int.MinValue);
        double handMovedAt = -10, gazeSince = 0;
        string? gazeOn = null, focusedOn = null;
        (string Id, Point At)? handAnchor = null;
        IntPtr leftGame = IntPtr.Zero; // the game let go of by looking at another screen
        bool toldLeftGame = false;

        void PlacePointer(Point p)
        {
            Cursor.Position = p;
            pointerPlaced = pointerSeen = Cursor.Position;
        }

        void FocusOn((string Id, Point Point, Rectangle Area, IntPtr Window, float Miss) hit)
        {
            if (focusedOn == hit.Id) return;
            focusedOn = hit.Id;
            if (hit.Window != IntPtr.Zero) WindowFinder.Activate(hit.Window);
            else if (view.LookFocus && WindowFinder.TopLevelAt(hit.Point) is var under && under != IntPtr.Zero) WindowFinder.Activate(under);
        }

        void LookTick(bool slowTick)
        {
            double time = clock.Elapsed.TotalSeconds;
            Point now = Cursor.Position;
            if (now != pointerSeen && now != pointerPlaced) handMovedAt = time;
            pointerSeen = now;

            // A game that has taken the mouse (pointer hidden while you play): while you look at the game's own
            // screen it is left alone, as moving the pointer would turn its camera. Rest your eyes on another screen
            // and the game is let go of: that screen's window gets the keyboard and the pointer appears where you
            // look. Look back at the game and it gets the keyboard back (see BackToGame).
            if (WindowFinder.MouseTakenByProgram())
            {
                handAnchor = null;
                if (!slowTick) return;
                IntPtr game = WindowFinder.Foreground();
                // Windows also hides the pointer while you type; only a window filling a monitor is a game.
                if (!view.LookPointer || gameMode || blank || shared.HoldHead || game == IntPtr.Zero || !WindowFinder.CoversAMonitor(game)
                    || FindGaze() is not { Miss: < 1e-4f } away || OnScreenOf(away, game))
                {
                    gazeOn = null;
                    return;
                }
                if (away.Id != gazeOn)
                {
                    gazeOn = away.Id;
                    gazeSince = time;
                    return;
                }
                if (time - gazeSince < 0.4 || (Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right | MouseButtons.Middle)) != 0) return;
                leftGame = game;
                WindowFinder.Activate(away.Window != IntPtr.Zero ? away.Window : WindowFinder.TopLevelAt(away.Point));
                WindowFinder.FreeCursor();
                PlacePointer(away.Point);
                focusedOn = away.Id;
                if (!toldLeftGame) Log.Line("Look to point: left a game for the screen looked at.");
                toldLeftGame = true;
                return;
            }
            if (!view.LookPointer || gameMode || blank || shared.HoldHead)
            {
                gazeOn = focusedOn = null;
                handAnchor = null;
                return;
            }
            if (!view.LookFollow && !slowTick) return;
            if (FindGaze() is not { Miss: < 1e-4f } hit)
            {
                gazeOn = null; // between screens: nothing changes
                return;
            }
            if (hit.Id != gazeOn)
            {
                gazeOn = hit.Id;
                gazeSince = time;
            }
            if ((Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right | MouseButtons.Middle)) != 0) return;

            if (view.LookFollow)
            {
                if (time - handMovedAt < 0.5)
                {
                    handAnchor = (hit.Id, hit.Point); // the hand is steering; remember where the head was
                    return;
                }
                if (handAnchor is { } anchor && anchor.Id == hit.Id &&
                    Math.Abs(anchor.At.X - hit.Point.X) + Math.Abs(anchor.At.Y - hit.Point.Y) < 60) return;
                handAnchor = null;
                hit = Unparked(hit);
                if (Math.Abs(now.X - hit.Point.X) + Math.Abs(now.Y - hit.Point.Y) > 2) PlacePointer(hit.Point);
                FocusOn(hit);
                BackToGame(hit);
                return;
            }

            if (time - handMovedAt < 0.8 || time - gazeSince < 0.25 || hit.Area.Contains(now))
            {
                if (hit.Area.Contains(now)) focusedOn = hit.Id;
                return;
            }
            hit = Unparked(hit);
            PlacePointer(hit.Point);
            FocusOn(hit);
            BackToGame(hit);
        }

        // Whether a screen looked at is the one a window is on.
        bool OnScreenOf((string Id, Point Point, Rectangle Area, IntPtr Window, float Miss) hit, IntPtr window)
        {
            if (hit.Window == window) return true;
            if (hit.Window != IntPtr.Zero || WindowFinder.Bounds(window) is not { } r) return false;
            var middle = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
            // A game on the glasses' own picture is not on any screen: never pull away from it.
            return hit.Area.Contains(middle) || (fullScreen && area.Contains(middle));
        }

        // The game left by looking away gets the keyboard back once you look at its screen again.
        void BackToGame((string Id, Point Point, Rectangle Area, IntPtr Window, float Miss) hit)
        {
            if (leftGame == IntPtr.Zero) return;
            if (!WindowFinder.StillOpen(leftGame)) { leftGame = IntPtr.Zero; return; }
            if (!OnScreenOf(hit, leftGame)) return;
            if (WindowFinder.Foreground() != leftGame) WindowFinder.Activate(leftGame);
            leftGame = IntPtr.Zero;
        }

        // Pick up and set down: look at a screen and press Ctrl+Alt+P. It then rides along with your view, keeping
        // its place relative to where you look, while you turn to where you want it; Ctrl+Alt+PgUp / PgDn resize
        // it meanwhile, and Ctrl+Alt+P again sets it down there and saves. Works in both Stationary and Follow.
        string? carried = null;
        float carryYaw = 0, carryPitch = 0;
        string notice = "";
        double noticeUntil = 0;

        // Where the middle of the view points, in the layout's own degrees (yaw + = left, pitch + = up).
        (float Yaw, float Pitch)? GazeAngles()
        {
            if (!tracker.HasPose || gameMode) return null;
            Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -view.LevelDeg * DegToRad, view.RollDeg * DegToRad);
            Quaternion drift = stationary ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, -shared.FollowYaw);
            Vector3 g = Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, drift * tracker.GetPose().Orientation * trim));
            float zoom = view.Zoom > 0.01f ? view.Zoom : 1f;
            return (MathF.Atan2(-g.X, -g.Z) / DegToRad / zoom, MathF.Asin(Math.Clamp(g.Y, -1f, 1f)) / DegToRad / zoom);
        }

        // Recording a clip of what the glasses show (Ctrl+Alt+R): for showing people what XrShift is like.
        ClipRecorder? clip = null;
        void ToggleClip()
        {
            if (clip is { } running)
            {
                if (!running.Stopping) { running.Stop(); Notice("Saving the clip...", 2); }
                return;
            }
            if (gameMode || direct)
            {
                Notice("Recording works while XrShift is drawing the glasses (not in plain screen or VR)", 3);
                return;
            }
            ClipRecorder made;
            try { made = new ClipRecorder(renderer.Device, renderer.Width, renderer.Height, args.Contains("--record") ? Program.Option(args, "--record")! : ClipRecorder.NewFilePath()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SharpGen.Runtime.SharpGenException)
            {
                Notice("Could not start recording", 3);
                Log.Line("Clip: could not start: " + e.Message);
                return;
            }
            made.Finished += (file, info) =>
            {
                Log.Line(file is null ? "Clip not saved: " + info : $"Clip saved ({info}).");
                try
                {
                    window.BeginInvoke(() =>
                    {
                        if (ReferenceEquals(presenter.Recorder, made)) presenter.Recorder = null;
                        if (ReferenceEquals(clip, made)) clip = null;
                        made.Dispose();
                        Notice(file is null ? "The clip could not be saved" : "Clip saved in Videos, XrShift folder", 4);
                        settings.SetRecording(false);
                    });
                }
                catch (InvalidOperationException) { }
            };
            clip = made;
            presenter.Recorder = made;
            settings.SetRecording(true);
            Notice($"Recording starts now: up to {ClipRecorder.MaxSeconds} s, Ctrl+Alt+R stops it", ClipRecorder.LeadSeconds - 0.3);
            Log.Line("Clip: recording what the glasses show.");
        }
        settings.RecordRequested += () => ToggleClip();
        if (args.Contains("--record")) ToggleClip();

        void Notice(string text, double seconds)
        {
            lock (gate)
            {
                notice = text;
                noticeUntil = clock.Elapsed.TotalSeconds + seconds;
            }
        }

        // A game filling the graphics card makes the screens stutter, and the cure is in the game: say so once.
        perf.Hogging += (program, _) => Notice($"{program} is using most of the graphics card. Capping its frame rate (60 to 90) keeps your screens smooth", 8);

        void SetDown()
        {
            if (carried is null) return;
            string name = layout.Find(carried)?.Name ?? "Screen";
            carried = null;
            settings.SetLayout(layout, sources);
            workspace = workspace.WithLayout(layout);
            Touch();
            afterSetDown();
            Notice($"{name} set down here", 2);
            Log.Line("Screen set down.");
            setDowns++;
        }

        // Layouts from the glasses (Ctrl+Alt+T, "Shift, side by side"): in stationary the ways to share the held picture,
        // in Follow the room presets. Focus (Ctrl+Alt+F, like a headset's theater view): the screen you look at fills
        // the view and the others step aside; again, and everything is back as it was.
        CanvasPreset canvasPreset = CanvasPreset.One;
        int followPreset = -1;
        Layout? beforeFocus = null;
        static string CanvasName(CanvasPreset p) => p switch
        {
            CanvasPreset.One => "one screen", CanvasPreset.Two => "side by side", CanvasPreset.Three => "three across",
            CanvasPreset.MainAndSide => "main and two", _ => "grid",
        };
        string? LookedAtOrMain() => FindGaze() is { Miss: < 0.25f } seen ? seen.Id : MainScreenId();
        void UseArranged(Layout arranged, string say)
        {
            layout = arranged;
            Publish();
            SaveArranged();
            Notice(say, 2.5);
        }
        void UseLayout(CanvasPreset preset)
        {
            if (gameMode || vrMode) return;
            beforeFocus = null;
            if (stationary)
            {
                canvasPreset = preset;
                UseArranged(CanvasLayout.Arrange(layout, preset, PictureSize, OpticsFor(view), LookedAtOrMain()), $"Layout: {CanvasName(preset)}");
            }
            else
            {
                Arrangement how = preset == CanvasPreset.One ? Arrangement.Cinema : Arrangement.Row;
                UseArranged(Presets.Arrange(layout, how, PictureSize, OpticsFor(view), LookedAtOrMain()), $"Layout: {how}");
            }
            Log.Line($"Layout: {(stationary ? CanvasName(preset) : preset.ToString())}.");
        }
        void NextLayout()
        {
            if (gameMode || vrMode) return;
            if (stationary)
            {
                UseLayout(CanvasLayout.Next(canvasPreset, layout.Screens.Count(s => !s.FollowsMe)));
                return;
            }
            beforeFocus = null;
            Arrangement[] cycle = [Arrangement.Row, Arrangement.Curve, Arrangement.TwoRows, Arrangement.Focus];
            followPreset = (followPreset + 1) % cycle.Length;
            UseArranged(Presets.Arrange(layout, cycle[followPreset], PictureSize, OpticsFor(view), LookedAtOrMain()), $"Layout: {cycle[followPreset]}");
            Log.Line($"Layout: {cycle[followPreset]}.");
        }
        void FocusScreen()
        {
            if (gameMode || vrMode) return;
            if (beforeFocus is { } back)
            {
                // Back as they were: places from before, for the screens that are still here.
                beforeFocus = null;
                UseArranged(layout with { Screens = layout.Screens.Select(s => back.Find(s.Id) is { } was ? was with { Source = s.Source, Name = s.Name } : s).ToList() },
                    "Screens back as they were");
                Log.Line("Focus off.");
                return;
            }
            if (LookedAtOrMain() is not { } id || layout.Find(id) is not { } spec)
            {
                Notice("Look at a screen first, then Ctrl+Alt+F", 3);
                return;
            }
            beforeFocus = layout;
            UseArranged(stationary
                    ? CanvasLayout.Arrange(layout, CanvasPreset.One, PictureSize, OpticsFor(view), id)
                    : Presets.Arrange(layout, Arrangement.Cinema, PictureSize, OpticsFor(view), id),
                $"{spec.Name} fills the view. Ctrl+Alt+F brings the others back");
            Log.Line("Focus on.");
        }

        void PickUpOrSetDown()
        {
            // The same in both modes: the screen rides along where you look (in stationary, across the picture the
            // glasses hold) until you press again. Not looking at a screen in stationary: the chosen one comes to you.
            if (carried is not null) { SetDown(); return; }
            if (blank) return;
            if (GazeAngles() is not { } at || FindGaze() is not { Miss: < 0.25f } hit || layout.Find(hit.Id) is not { } spec)
            {
                if (stationary && tracker.HasPose) { putSelectedHere(); return; }
                Notice("Look at a screen first, then Ctrl+Alt+P", 3);
                return;
            }
            carried = spec.Id;
            carryYaw = spec.YawDeg - at.Yaw;
            carryPitch = spec.PitchDeg - at.Pitch;
            Notice($"Carrying {spec.Name}: turn to place it, Ctrl+Alt+PgUp / PgDn size, Ctrl+Alt+P set down", 600);
            Log.Line("Screen picked up.");
        }

        var carryTimer = new System.Windows.Forms.Timer(parts) { Interval = 11 };
        carryTimer.Tick += (_, _) =>
        {
            if (carried is null) return;
            if (layout.Find(carried) is not { } spec || gameMode) { carried = null; Notice("", 0); return; }
            if (GazeAngles() is not { } at) return;
            float yaw = at.Yaw + carryYaw;
            yaw = yaw > 180 ? yaw - 360 : yaw < -180 ? yaw + 360 : yaw;
            float pitch = Math.Clamp(at.Pitch + carryPitch, -75f, 75f);
            if (MathF.Abs(yaw - spec.YawDeg) < 0.05f && MathF.Abs(pitch - spec.PitchDeg) < 0.05f) return;
            layout = OnCanvas(layout.With(Layout.Clamp(spec with { YawDeg = yaw, PitchDeg = pitch })));
            Publish();
        };
        carryTimer.Start();

        // Gesture mode. The helper reads the glasses' camera, which only streams while the glasses are in their own
        // Anchor mode; then the glasses hold their picture still in the room by themselves, so the scene stops
        // following the head (HoldHead) and the screen in front of you stays put. The palm steers the pointer like
        // a touchpad and a pinch is the left button: click, or hold and move to drag.
        using var hands = new HandInput();
        var gesture = new HandGesture();
        HandFrame? handSeen = null;
        float carryX = 0, carryY = 0;
        const float PixelsPerPicture = 2600f; // pointer travel for a hand moved across the whole camera picture
        // Aim and pinch (see HandAim): one ray per hand; the hand that pinched last, or the one in view, drives.
        var aims = new Dictionary<bool, HandAim> { [true] = new HandAim(), [false] = new HandAim() };
        var pinchClicks = new PinchClicks();
        bool? activeRight = null;
        (string Id, float YawOff, float PitchOff)? grabbing = null;   // a screen moved by pinching its edge
        (string Id, float Scale, float Angle)? stretching = null;      // a screen resized by pinching with both hands
        float scrollFrom = float.NaN;
        Point aimPointerAt = new(int.MinValue, int.MinValue);
        void SaveArranged()
        {
            settings.SetLayout(layout, sources);
            workspace = workspace.WithLayout(layout);
            Touch();
        }
        void AimLetGo()
        {
            if (pinchClicks.Dragging) HandInput.MouseButton(false);
            pinchClicks.Reset();
            foreach (HandAim a in aims.Values) a.Reset();
            if (grabbing is not null || stretching is not null) SaveArranged();
            grabbing = null;
            stretching = null;
            scrollFrom = float.NaN;
            shared.Aim = null;
        }
        void LetGo()
        {
            if (gesture.Pinching) HandInput.MouseButton(false);
            gesture = new HandGesture();
            AimLetGo();
        }
        // From the head's own axes to the room's, as the screens are laid out.
        Quaternion HeadToRoom()
        {
            Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -view.LevelDeg * DegToRad, view.RollDeg * DegToRad);
            Quaternion drift = stationary ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, -shared.FollowYaw);
            Quaternion look = drift * tracker.GetPose().Orientation * trim;
            return stationary ? CanvasLayout.Gaze(look, view.CanvasGain) : look;
        }
        // Where a ray from 'origin' is as far from the eyes as 'distance': the direction from the eyes to that spot.
        static Vector3? EyeDirectionAt(Vector3 origin, Vector3 direction, float distance)
        {
            float b = Vector3.Dot(origin, direction), c = origin.LengthSquared() - distance * distance;
            float disc = b * b - c;
            if (disc < 0) return null;
            float t = -b + MathF.Sqrt(disc);
            return t > 0 ? Vector3.Normalize(origin + direction * t) : null;
        }
        (float Yaw, float Pitch) AnglesOf(Vector3 eye)
        {
            float zoom = view.Zoom > 0.01f ? view.Zoom : 1f;
            return (MathF.Atan2(-eye.X, -eye.Z) / DegToRad / zoom, MathF.Asin(Math.Clamp(eye.Y, -1f, 1f)) / DegToRad / zoom);
        }
        // The screen a hand's ray lands on, where on it (s, t: -0.5..0.5 across, + right and up), and the spot on the
        // real desktop under it. Like FindGaze, but along a ray from the shoulder, and in stationary mode too.
        (string Id, Point Point, IntPtr Window, float S, float T, Vector3 Eye, float Distance)? FindRay(Vector3 origin, Vector3 direction)
        {
            if (blank || gameMode) return null;
            DisplayOptics optics = OpticsFor(view);
            (string, Point, IntPtr, float, float, Vector3, float)? best = null;
            float bestDistance = float.MaxValue;
            foreach (ScreenSpec spec in layout.Zoomed(view.Zoom).Screens)
            {
                if (!spec.Visible || spec.FollowsMe || spec.Distance >= bestDistance) continue;
                Rectangle on;
                IntPtr handle = IntPtr.Zero;
                if (spec.DisplayName is { } id)
                {
                    DisplayInfo? d = sources.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (d is null) continue;
                    on = d.Bounds;
                }
                else if (spec.Window is not null && pinned.TryGetValue(spec.Source, out handle)
                    && !WindowFinder.Minimized(handle) && WindowFinder.Bounds(handle) is { } rect)
                {
                    on = rect;
                }
                else continue;
                if (on.Width < 2 || on.Height < 2) continue;
                if (EyeDirectionAt(origin, direction, spec.Distance) is not { } eye) continue;
                if (!spec.ToPanel(on.Width, on.Height, optics).TryHit(eye, out float s, out float t) || MathF.Abs(s) > 0.5f || MathF.Abs(t) > 0.5f) continue;
                var spot = new Point(on.Left + (int)((Math.Clamp(s, -0.49f, 0.49f) + 0.5f) * on.Width), on.Top + (int)((0.5f - Math.Clamp(t, -0.49f, 0.49f)) * on.Height));
                if (handle != IntPtr.Zero && fullScreen && !direct && area.Contains(spot))
                {
                    Point[] ways = [new(area.Left - 1, spot.Y), new(area.Right, spot.Y), new(spot.X, area.Top - 1), new(spot.X, area.Bottom)];
                    spot = ways.Where(on.Contains).OrderBy(w => Math.Abs(w.X - spot.X) + Math.Abs(w.Y - spot.Y)).DefaultIfEmpty(spot).First();
                }
                best = (spec.Id, spot, handle, s, t, eye, spec.Distance);
                bestDistance = spec.Distance;
            }
            return best;
        }

        // One camera picture's worth of aim and pinch; between pictures (fresh false) the ray glides on at display rate.
        void AimStep(HandFrame frame, bool fresh = true)
        {
            double now = clock.Elapsed.TotalSeconds;
            var camera = new HandCamera(view.CameraFovDeg, UpsideDown: view.CameraFlipped);
            Quaternion toRoom = HeadToRoom();
            var rays = new Dictionary<bool, HandRay>();
            aims[true].Gain = aims[false].Gain = view.HandReach;
            if (!fresh)
            {
                rays[true] = aims[true].Now(now);
                rays[false] = aims[false].Now(now);
            }
            else foreach (TrackedHand h in frame.Hands.OrderByDescending(h => h.Score).Take(2))
            {
                bool right = h.Side switch { "Left" => true, "Right" => false, _ => h.Points[0].X > 0.5f };
                if (rays.ContainsKey(right)) right = !right; // two hands given the same label: the second is the other one
                rays[right] = aims[right].Step(h.Points, right ? "Left" : "Right", now, camera);
            }
            foreach (bool side in new[] { true, false })
                if (!rays.ContainsKey(side)) rays[side] = aims[side].Step(null, "", now, camera);
            foreach ((bool side, HandRay r) in rays)
                if (r.PinchStarted && !(activeRight is { } act && rays[act].Pinching && act != side)) activeRight = side;
            if (activeRight is not { } current || !rays[current].Tracking)
                activeRight = rays[true].Tracking ? true : rays[false].Tracking ? false : null;
            if (activeRight is not { } a)
            {
                AimLetGo();
                shared.HandsPinching = false;
                return;
            }

            HandRay ray = rays[a], other = rays[!a];
            Vector3 origin = Vector3.Transform(HandAim.Shoulder(a), toRoom);
            Vector3 dir = Vector3.Normalize(Vector3.Transform(ray.Direction, toRoom));
            Vector3 handAt = Vector3.Transform(ray.Origin, toRoom);
            if (carried is not null)
            {
                // A screen riding along with the gaze (Move on its controls): a pinch sets it down.
                if (ray.PinchStarted) SetDown();
                shared.Aim = null;
                shared.HandsPinching = ray.Pinching;
                return;
            }
            if (HomeTakesRay(origin, dir, ray, handAt)) return;
            if (barTakesRay(origin, dir, ray, handAt)) return;
            var hit = FindRay(origin, dir);
            if (hit is { Window: var w } found && w != IntPtr.Zero && parkedFrom.ContainsKey(w) && Unpark(w)) hit = FindRay(origin, dir);
            bool onEdge = !view.LockScreens && hit is { } e && (MathF.Abs(e.S) > 0.42f || MathF.Abs(e.T) > 0.40f);

            // Both hands pinching: pull apart or together to resize the screen in hand (or the one pointed at).
            if (!view.LockScreens && ray.Pinching && other.Tracking && other.Pinching)
            {
                Vector3 otherDir = Vector3.Normalize(Vector3.Transform(other.Direction, toRoom));
                float angle = MathF.Acos(Math.Clamp(Vector3.Dot(dir, otherDir), -1f, 1f));
                string? id = stretching?.Id ?? grabbing?.Id ?? hit?.Id;
                if (id is not null && layout.Find(id) is { } spec)
                {
                    if (stretching?.Id != id)
                    {
                        if (pinchClicks.Dragging) HandInput.MouseButton(false);
                        pinchClicks.Reset();
                        grabbing = null;
                        stretching = (id, spec.Scale, MathF.Max(angle, 0.05f));
                    }
                    else if (stretching is { } st)
                    {
                        float scale = Math.Clamp(st.Scale * angle / st.Angle, 0.2f, 3f);
                        if (MathF.Abs(scale - spec.Scale) > 0.002f) { layout = OnCanvas(layout.With(spec with { Scale = scale })); Publish(); }
                    }
                }
            }
            else if (stretching is not null)
            {
                stretching = null;
                pinchClicks.Reset();
                SaveArranged();
            }

            if (stretching is null)
            {
                // Pinch a screen's edge to pick it up; it follows the ray until you let go.
                if (ray.PinchStarted && onEdge && hit is { } g && layout.Find(g.Id) is { } picked)
                {
                    (float yaw, float pitch) = AnglesOf(g.Eye);
                    grabbing = (g.Id, picked.YawDeg - yaw, picked.PitchDeg - pitch);
                    pinchClicks.Reset();
                    Log.Line("Hands: moving a screen by its edge.");
                }
                if (grabbing is { } held)
                {
                    if (ray.Pinching && layout.Find(held.Id) is { } spec)
                    {
                        if (EyeDirectionAt(origin, dir, spec.Distance) is { } eye)
                        {
                            (float yaw, float pitch) = AnglesOf(eye);
                            yaw = MathF.IEEERemainder(yaw + held.YawOff, 360f);
                            pitch = Math.Clamp(pitch + held.PitchOff, -75f, 75f);
                            if (MathF.Abs(yaw - spec.YawDeg) > 0.05f || MathF.Abs(pitch - spec.PitchDeg) > 0.05f)
                            {
                                layout = OnCanvas(layout.With(Layout.Clamp(spec with { YawDeg = yaw, PitchDeg = pitch })));
                                Publish();
                            }
                        }
                    }
                    else
                    {
                        grabbing = null;
                        SaveArranged();
                    }
                }
                else
                {
                    // The pointer follows the ray over the screens; pinches click, drag and right-click.
                    if (hit is { } h && Math.Abs(h.Point.X - aimPointerAt.X) + Math.Abs(h.Point.Y - aimPointerAt.Y) > 1)
                    {
                        PlacePointer(h.Point);
                        aimPointerAt = h.Point;
                    }
                    switch (pinchClicks.Step(ray, now))
                    {
                        case PinchEvent.Click when hit is not null:
                            if (hit.Value.Window != IntPtr.Zero) WindowFinder.Activate(hit.Value.Window);
                            HandInput.MouseButton(true);
                            HandInput.MouseButton(false);
                            break;
                        case PinchEvent.RightClick when hit is not null:
                            HandInput.RightClick();
                            break;
                        case PinchEvent.DragStart when hit is not null:
                            if (hit.Value.Window != IntPtr.Zero) WindowFinder.Activate(hit.Value.Window);
                            HandInput.MouseButton(true);
                            break;
                        case PinchEvent.DragEnd:
                            HandInput.MouseButton(false);
                            break;
                    }
                    // Thumb on the middle finger and move up or down: scroll, like dragging a page on a phone.
                    if (ray.MiddlePinching && hit is not null)
                    {
                        float pitchNow = MathF.Asin(Math.Clamp(dir.Y, -1f, 1f)) / DegToRad;
                        if (float.IsNaN(scrollFrom)) scrollFrom = pitchNow;
                        int notches = (int)((pitchNow - scrollFrom) / 1.5f);
                        if (notches != 0)
                        {
                            HandInput.Wheel(-notches);
                            scrollFrom += notches * 1.5f;
                        }
                    }
                    else scrollFrom = float.NaN;
                }
            }

            Vector3 end = hit is { } hv ? hv.Eye * hv.Distance : origin + dir * 3f;
            shared.Aim = new AimView(handAt + dir * 0.06f, end, hit?.Eye ?? Vector3.Normalize(end), ray.Closeness,
                onEdge || grabbing is not null || stretching is not null);
            shared.HandsPinching = ray.Pinching;
        }
        // The hand quick menu: hold a flat hand up, palm out, still for a moment.
        // The hand quick menu: a thumb up, held for a moment.
        string[] MenuChoices = ["Hide all", "Recentre", "Put here", "Next profile", "Commands", "Home", "Look to click", "Lock screens", "HUD", "Close"];
        var handMenu = new HandMenu(MenuChoices.Length) { Opener = HandShape.ThumbUp };
        var signs = new HandSigns();
        double menuClosedAt = -10;
        int handsLight = -1;
        bool swallowRelease = false;
        Action<int> menuPick = _ => { };
        var handTimer = new System.Windows.Forms.Timer(parts) { Interval = 15 };
        handTimer.Tick += (_, _) =>
        {
            bool wanted = view.Hands && stationary && !gameMode && fullScreen;
            if (wanted && hands.Running && handsLight != view.HandLight) { LetGo(); hands.Stop(); } // the light help changed: start afresh with it
            if (wanted && !hands.Running) { hands.Start(view.HandLight); handsLight = view.HandLight; }
            else if (!wanted && hands.Running) { LetGo(); hands.Stop(); }
            shared.HandsShown = view.Hands && !gameMode;
            shared.PreviewWanted = settings.Visible && settings.PreviewOn && !gameMode && settings.WindowState != FormWindowState.Minimized;
            if (Interlocked.Exchange(ref shared.Preview, null) is { } previewShot) settings.SetPreview(previewShot);
            shared.HandsStatus = hands.Status;
            settings.SetHandStatus(!HandInput.Installed ? "not set up" : !view.Hands ? "off" : !stationary ? "on; works in stationary" : hands.Status);
            (byte[]? cameraJpeg, int cameraCount) = hands.Running && hands.CameraLive ? hands.Preview : (null, 0);
            settings.SetCameraPicture(cameraJpeg, cameraCount,
                cameraJpeg is null ? "Shows here while the glasses are in stationary mode and gestures are on."
                : hands.Light is >= 0 and < 45 ? "Too dark for the camera. Turn on a light, or face one."
                : hands.Latest is { Hands.Count: > 0 } ? "Hand found."
                : "Hold your hand up in front of you, palm out, about a forearm away.");
            bool live = hands.Running && hands.CameraLive;
            if (!live)
            {
                LetGo();
                handMenu.Close();
                if (!shared.PadMenu) shared.MenuItems = null;
                shared.HandsPinching = false;
                shared.HandsFrame = hands.Latest;
                return;
            }
            HandFrame? frame = hands.Latest;
            if (frame is null) return;
            if (ReferenceEquals(frame, handSeen))
            {
                // No new camera picture yet (15 a second): carry the pointer on smoothly in between.
                if (view.HandAim && !blank && !handMenu.IsOpen && activeRight is not null) AimStep(frame, false);
                return;
            }
            handSeen = frame;
            shared.HandsFrame = frame;
            TrackedHand? hand = frame.Hands.OrderByDescending(h => h.Score).FirstOrDefault();
            HandAction action = gesture.Step(hand?.Points);

            // The quick menu takes the hand while it is open: no pointer moves, no clicks reach Windows.
            handMenu.UpsideDown = signs.UpsideDown = view.CameraFlipped;
            bool menuWasOpen = handMenu.IsOpen;
            int? picked = handMenu.Step(hand?.Points, clock.Elapsed.TotalSeconds, action.Press == true);
            if (handMenu.IsOpen || menuWasOpen || picked is not null)
            {
                if (action.Press == true) swallowRelease = true;
                shared.MenuItems = handMenu.IsOpen ? MenuChoices : null;
                shared.MenuHighlight = handMenu.Highlight;
                shared.HandsPinching = gesture.Pinching;
                if (picked is { } choice) menuPick(choice);
                if (handMenu.IsOpen && !menuWasOpen) Log.Line("Hand quick menu opened.");
                menuClosedAt = clock.Elapsed.TotalSeconds;
                return;
            }

            // Hand signs: an open palm held still, both palms, a fist; a pointing finger moved up or down scrolls.
            // (A thumb up opens the menu above.) The fist that closed the menu does not count as a sign.
            HandSign sign = signs.Step(frame.Hands.OrderByDescending(h => h.Score).Take(2).Select(h => (IReadOnlyList<Vector3>)h.Points).ToList(), clock.Elapsed.TotalSeconds);
            if (sign is not (HandSign.None or HandSign.ThumbUp) && clock.Elapsed.TotalSeconds - menuClosedAt > 1.0) onSign(sign);
            if (blank) { LetGo(); return; } // everything hidden (a fist): only signs count until it comes back
            if (signs.ScrollNotches != 0 && !gesture.Pinching) HandInput.Wheel(-signs.ScrollNotches);
            if (view.HandAim)
            {
                if (action.Press == false) swallowRelease = false;
                AimStep(frame);
                return;
            }
            if (action.Press == false && swallowRelease) { swallowRelease = false; action = action with { Press = null }; }
            if (action.Move != Vector2.Zero)
            {
                // y runs over the picture's height, x over its width: the same distance in the room moves the same.
                carryX += action.Move.X * PixelsPerPicture;
                carryY += action.Move.Y * PixelsPerPicture * 378f / 504f;
                int dx = (int)carryX, dy = (int)carryY;
                carryX -= dx;
                carryY -= dy;
                HandInput.MoveMouse(dx, dy);
                pointerPlaced = pointerSeen = Cursor.Position;
            }
            if (action.Press is bool press) HandInput.MouseButton(press);
            shared.HandsPinching = gesture.Pinching;
        };
        handTimer.Start();


        // ---- pinned windows keep drawing -------------------------------------------------------------
        // Teams, Chrome, Edge and similar programs stop drawing while other windows cover them completely, so
        // their floating screen froze until clicked. XrShift keeps a strip of each pinned window under its own
        // picture on the glasses, where such programs count as uncovered. Maximised and full-screen windows
        // (games) are left alone, and nothing moves while a mouse button is held.
        // A window is only parked there while it is out of use: covered by other windows and not used for 10 s.
        // As soon as it is used (clicked on the taskbar, Alt+Tab, or looked at with look-to-point) it goes back to
        // where you had it, so it never sits half under the taskbar while you work in it, and moving it yourself
        // is never undone while you use it.
        var awakeNoted = new HashSet<IntPtr>();
        void KeepPinnedWindowsDrawing()
        {
            if (!fullScreen || direct || gameMode || pinned.Count == 0) return;
            if ((Control.MouseButtons & (MouseButtons.Left | MouseButtons.Right)) != 0) return;
            DisplayInfo? home = sources.Where(d => !VirtualMonitors.IsVirtual(d))
                .FirstOrDefault(d => d.Bounds.Right == area.Left || d.Bounds.Left == area.Right || d.Bounds.Bottom == area.Top || d.Bounds.Top == area.Bottom);
            if (home is null) return;
            double time = clock.Elapsed.TotalSeconds;
            IntPtr front = WindowFinder.Foreground();
            foreach (IntPtr handle in pinned.Values.Distinct())
            {
                if (handle == front) { usedUntil[handle] = time + 10; continue; }
                if (usedUntil.TryGetValue(handle, out double until) && time < until) continue;
                if (parkedFrom.ContainsKey(handle) || !WindowFinder.FullyCovered(handle, area)) continue;
                Rectangle? before = WindowFinder.Bounds(handle);
                if (!WindowFinder.ReachUnder(handle, home.Bounds, area)) continue;
                if (before is { } b) parkedFrom[handle] = b.Location;
                if (awakeNoted.Add(handle)) Log.Line("Parked a covered pinned window at the edge beside the glasses so it keeps drawing.");
            }
        }

        // Puts a parked window back where the wearer had it. True if it moved.
        bool Unpark(IntPtr handle)
        {
            usedUntil[handle] = clock.Elapsed.TotalSeconds + 10;
            if (!parkedFrom.Remove(handle, out Point to) || WindowFinder.Bounds(handle) is not { } now) return false;
            var back = new Rectangle(to, now.Size);
            // Never back under the glasses' picture or off the real screens: then just inside a real screen's
            // working area (above the taskbar).
            Rectangle work = Screen.FromRectangle(back).WorkingArea;
            if (back.IntersectsWith(area) || !work.Contains(back))
            {
                Screen nearest = Screen.AllScreens.Where(s => !s.Bounds.IntersectsWith(area)).OrderBy(s => s.Primary ? 0 : 1).FirstOrDefault() ?? Screen.PrimaryScreen!;
                work = nearest.WorkingArea;
                back = new Rectangle(Math.Clamp(back.X, work.Left, Math.Max(work.Left, work.Right - back.Width)),
                    Math.Clamp(back.Y, work.Top, Math.Max(work.Top, work.Bottom - back.Height)), back.Width, back.Height);
            }
            return WindowFinder.MoveTo(handle, back.Location);
        }

        // Before the pointer goes onto a pinned window: if it was parked, it comes back first, and the spot is found again.
        (string Id, Point Point, Rectangle Area, IntPtr Window, float Miss) Unparked((string Id, Point Point, Rectangle Area, IntPtr Window, float Miss) hit) =>
            hit.Window != IntPtr.Zero && parkedFrom.ContainsKey(hit.Window) && Unpark(hit.Window) && FindGaze() is { } again ? again : hit;

        // Used from the taskbar or with Alt+Tab: back where it was, at once.
        var unparkTimer = new System.Windows.Forms.Timer(parts) { Interval = 200 };
        unparkTimer.Tick += (_, _) =>
        {
            if (parkedFrom.Count == 0) return;
            IntPtr front = WindowFinder.Foreground();
            if (parkedFrom.ContainsKey(front)) Unpark(front);
        };
        unparkTimer.Start();
        var awakeTimer = new System.Windows.Forms.Timer(parts) { Interval = 2000 };
        awakeTimer.Tick += (_, _) => KeepPinnedWindowsDrawing();
        awakeTimer.Start();

        // ---- stationary and follow: the glasses' own two modes ---------------------------------------
        using var camera = new GlassesCamera();
        if (live) camera.Start();
        using var glassesControl = new GlassesControl();
        if (live) glassesControl.Start();
        pauseGlassesLinks = on => { glassesControl.Paused = on; camera.Paused = on; };

        // Stationary mode, screens all around the room. The glasses can hold only one picture still, but they glide
        // it to wherever you look when asked (their recentre). So XrShift keeps its own map of where every screen is
        // in the room, follows your head with the motion sensor, and when you turn to look at a screen outside the
        // held picture and keep your head still for a moment, asks the glasses to glide the picture there and draws
        // that part of the room into it. Each screen is then held still by the glasses themselves while you use it.
        (float Yaw, float Pitch) HeadDirection()
        {
            Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -view.LevelDeg * DegToRad, view.RollDeg * DegToRad);
            Vector3 g = Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, tracker.GetPose().Orientation * trim));
            return (MathF.Atan2(-g.X, -g.Z) / DegToRad, MathF.Asin(Math.Clamp(g.Y, -1f, 1f)) / DegToRad);
        }
        // Where the wearer looks, in the layout's own directions: in follow mode the screens may have drifted after them.
        (float Yaw, float Pitch) GazeDirection()
        {
            Vector3 g = Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, HeadToRoom()));
            return (MathF.Atan2(-g.X, -g.Z) / DegToRad, MathF.Asin(Math.Clamp(g.Y, -1f, 1f)) / DegToRad);
        }
        // Ctrl+Alt+W: the window you are working in becomes a screen where you are looking (or moves there).
        void ThrowWindow()
        {
            if (!tracker.HasPose || gameMode)
            {
                Notice("Put the glasses on first: the window goes where you look", 3);
                return;
            }
            IntPtr foreground = WindowFinder.Foreground();
            if (WindowFinder.List().FirstOrDefault(w => w.Handle == foreground) is not { } window)
            {
                Notice("Click the window you want first, then Ctrl+Alt+W", 3);
                return;
            }
            ScreenSpec spec = PinWindow(window);
            (float yaw, float pitch) = GazeDirection();
            layout = OnCanvas(layout.With(Layout.Clamp(spec with { YawDeg = MathF.IEEERemainder(yaw, 360f), PitchDeg = pitch, Visible = true })));
            workspace = workspace.WithLayout(layout);
            settings.SetLayout(layout, sources);
            Touch();
            Notice($"{spec.Name} is now where you look", 2);
            Log.Line($"Threw a window of {window.Program} to yaw {yaw:F0}, pitch {pitch:F0}.");
        }
        // Stationary: every screen stays wholly on the picture the glasses hold (the glasses show nothing beyond it).
        // The picture itself never moves by itself: it moved only when you asked (recentre), which is what made
        // screens jump and need recentring twice before (2026-12-09).
        Layout OnCanvas(Layout l) => stationary ? CanvasLayout.KeepOn(l, PictureSize, OpticsFor(view)) : l;
        settings.PlaceRequested += PickUpOrSetDown;

        // In stationary mode a new screen appears where you are looking, not beside the last one; and a screen can be
        // sent to where you look (Ctrl+Alt+P, or the button on the Stationary page).
        placeNewAtGaze = (before, after) =>
        {
            if (!stationary || !tracker.HasPose) return after;
            List<ScreenSpec> fresh = after.Screens.Where(s => before.Find(s.Id) is null).ToList();
            if (fresh.Count == 0) return after;
            (float yaw, float pitch) = HeadDirection();
            float apart = 0;
            foreach (ScreenSpec s in fresh)
            {
                after = after.With(Layout.Clamp(s with { YawDeg = MathF.IEEERemainder(yaw - apart, 360f), PitchDeg = pitch }));
                apart += 35;
            }
            return OnCanvas(after);
        };
        putSelectedHere = () =>
        {
            if (!stationary || !tracker.HasPose) return;
            ScreenSpec? spec = settings.SelectedId is { } id ? layout.Find(id) : null;
            spec ??= layout.Screens.LastOrDefault(s => s.Visible);
            if (spec is null) return;
            (float yaw, float pitch) = HeadDirection();
            layout = OnCanvas(layout.With(Layout.Clamp(spec with { YawDeg = yaw, PitchDeg = pitch, Visible = true })));
            workspace = workspace.WithLayout(layout);
            settings.SetLayout(layout, sources);
            Touch();
            Notice($"{spec.Name} is now where you look", 2);
            Log.Line($"Stationary: put '{spec.Name}' at yaw {yaw:F0}, pitch {pitch:F0}.");
        };
        settings.PutHereRequested += () => putSelectedHere();
        (int Width, int Height) PictureSize(ScreenSpec s)
        {
            if (s.DisplayName is { } id && sources.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)) is { } d)
                return (d.Bounds.Width, d.Bounds.Height);
            if (s.Window is not null && pinned.TryGetValue(s.Source, out IntPtr w) && WindowFinder.Bounds(w) is { } r)
                return (r.Width, r.Height);
            return (1920, 1080);
        }
        // Recentre from the keys, the settings window or the tray: the same everywhere.
        void Recentre()
        {
            recentres++;
            if (stationary) RoomInFront();
            else if (vrMode) tracker.Recenter(); // the scene is not drawing in VR mode, so recentre here
            else lock (gate) recenter = true;
        }
        recentre = Recentre;
        // Stationary recentre: the room turns so its front is where you look, and the glasses glide the picture there.
        string? MainScreenId() => layout.Screens.FirstOrDefault(s => s.Visible && s.DisplayName is { } id
            && sources.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)) is { Primary: true })?.Id;
        void RoomInFront()
        {
            if (!tracker.HasPose) return;
            if (OnCanvas(layout) is var kept && !ReferenceEquals(kept, layout))
            {
                layout = kept;
                Publish();
                SaveArranged();
            }
            // The glasses put their picture where you look, and XrShift's own sense of straight ahead moves with it,
            // so looking, pointing and hands keep matching what you see.
            tracker.Recenter();
            glassesControl.RecentreHeldPicture();
        }
        void SwitchMode(bool toStationary)
        {
            modeSwitches++;
            if (carried is not null) SetDown();
            if (OutOfHome(workspace, homeBackTo) is var outside && !ReferenceEquals(outside, workspace))
            {
                workspace = outside;
                layout = workspace.Current.Layout;
                homePanel = null;
                shared.HomeVisible = false;
            }
            dirty = true;
            Save(); // the mode being left keeps its screens
            Layout leaving = layout;
            string leavingProfile = workspace.Current.Name;
            stationary = toStationary;
            DisplayOptics shape = CanvasOf(view, ultraWide);
            LayoutStore.Shape = stationary ? LayoutStore.ShapeOf(shape.Width, shape.Height) : ""; // each shape keeps screens of its own
            bool roomy = shape.Width >= shape.Height * 2.5f; // UltraWide: two full screens side by side
            Workspace? stored = LayoutStore.Load(stationary) is { } loaded ? OutOfHome(loaded) : null;
            workspace = stored ?? new Workspace();
            // The profile of the same name, if this mode has one.
            int sameName = workspace.Profiles.ToList().FindIndex(p => string.Equals(p.Name, leavingProfile, StringComparison.OrdinalIgnoreCase));
            if (sameName >= 0 && sameName != workspace.Active) workspace = workspace.Select(sameName);
            // The same screens as the mode just left, each where this mode had it (see Presets.ForMode): no monitor
            // is made or removed, so nothing flashes and no window jumps, and a squeezed layout is put right.
            bool squeezed = stored is not null && Presets.IsSqueezed(workspace.Current.Layout);
            Layout next = Presets.ForMode(leaving, stored is null ? null : workspace.Current.Layout);
            layout = LayoutStore.WithScreensFor(next, AddableFor(next), OpticsFor(view));
            if (squeezed) Log.Line("This mode's screens were squeezed into one view; they take their places from the other mode.");
            string? main = MainScreenId();
            if (stationary)
            {
                // The first time (or screens saved by an older XrShift all around the room, off the held picture):
                // the main screen fills the picture in front of you, flat and sharp; in UltraWide two screens sit
                // side by side. Other screens are hidden, not removed, so no monitor is rebuilt.
                DisplayOptics held = OpticsFor(view);
                CanvasLayout.Box whole = CanvasLayout.Whole(held);
                bool lost = layout.Screens.Any(s => s.Visible && !s.FollowsMe && !whole.Contains(CanvasLayout.PixelOf(s.YawDeg, s.PitchDeg, held)));
                if (stored is null || lost || !layout.Screens.Any(s => s.Visible && !s.FollowsMe))
                {
                    layout = CanvasLayout.Arrange(layout, roomy ? CanvasPreset.Two : CanvasPreset.One, PictureSize, held, main);
                    Log.Line($"Stationary: laid the screens out on the held picture, {held.Width}x{held.Height} ({(roomy ? "side by side" : "one screen")}).");
                }
                layout = OnCanvas(layout);
            }
            workspace = workspace.WithLayout(layout);
            dirty = true;
            shared.HoldHead = stationary;
            // The room starts where you look: the screens of this mode appear in front of you, wherever you were
            // facing when you pressed the glasses' button, instead of somewhere behind you to be fixed in settings.
            if (stationary) RoomInFront();
            else lock (gate) recenter = true; // Follow too: its screens come up in front of you, not where you last faced
            ShowProfiles();
            settings.SetLayout(layout, sources);
            settings.SetHomeOn(string.Equals(workspace.Current.Name, HomeName, StringComparison.OrdinalIgnoreCase));
            DisplayOptics canvasNow = CanvasOf(view, ultraWide);
            settings.SetCanvas(canvasNow.Width, canvasNow.Height);
            settings.SetGlassesMode(stationary);
            Touch(showOverlay: true);
            matchVirtual(stationary ? "Stationary mode" : "Follow mode");
            Notice(stationary ? "Stationary: the glasses hold your screens in the room" : "Follow: XrShift tracks your head", 3);
            Log.Line(stationary
                ? $"The glasses are in stationary mode (camera on): profile {workspace.Current.Name}, {layout.Screens.Count} screens, head held still."
                : $"The glasses are in follow mode: profile {workspace.Current.Name}, {layout.Screens.Count} screens.");
        }
        settings.SetGlassesMode(false);
        var modeTimer = new System.Windows.Forms.Timer(parts) { Interval = 250 };
        modeTimer.Tick += (_, _) =>
        {
            if (gameMode) return;
            bool anchored = glassesControl.Stationary ?? camera.Anchored;
            // The glasses' UltraWide mode: Windows sends a 3840x1080 picture that is one flat 32:9 canvas (their 3D
            // mode sends the same size, a picture per eye). Switching it on or off brings up that mode's own screens.
            bool wide = outW >= outH * 3 && (glassesControl.Mode == 3 || !view.Wide3D);
            if (wide != ultraWide)
            {
                ultraWide = wide;
                shared.UltraWide = wide;
                Log.Line(wide ? "The glasses are in UltraWide: one 32:9 picture." : "The glasses' 3840x1080 picture is their 3D mode.");
                DisplayOptics canvasNow = CanvasOf(view, wide);
                settings.SetCanvas(canvasNow.Width, canvasNow.Height);
                if (stationary && anchored) { SwitchMode(true); return; }
            }
            if (anchored != stationary) SwitchMode(anchored);
        };
        modeTimer.Start();

        // ---- XR Home ----------------------------------------------------------------------------------
        // A mode like the home screen of XR glasses' own devices (the Beam Pro, Android XR): a launcher panel in the
        // room with your open windows as tiles. Point and pinch a tile (or look at it and press Ctrl+Alt+Enter) and
        // the window comes into the room in front of you as a screen of its own. It is a profile of its own ("Home"),
        // made the first time from the one in use with every screen hidden, so your usual arrangement is untouched;
        // "Leave Home" goes back to it.
        bool InHome() => string.Equals(workspace.Current.Name, HomeName, StringComparison.OrdinalIgnoreCase);
        void EnterHome()
        {
            if (InHome()) { ShowHomeHere(); return; }
            homeBackTo = workspace.Active;
            int at = workspace.Profiles.ToList().FindIndex(p => string.Equals(p.Name, HomeName, StringComparison.OrdinalIgnoreCase));
            Workspace next;
            if (at >= 0) next = workspace.Select(at);
            else
            {
                next = workspace.AddCopy(HomeName);
                next = next.WithLayout(next.Current.Layout with { Screens = next.Current.Layout.Screens.Select(s => s with { Visible = false }).ToList() });
            }
            UseWorkspace(next);
            ShowHomeHere();
            // Hands need the camera, and the camera only runs with the glasses in Stationary: say so in the glasses.
            Notice(stationary ? "XR Home: point and pinch a tile, or look at it and press Ctrl+Alt+Enter"
                : view.Hands ? "XR Home: switch the glasses to Stationary for your hands. Looking + Ctrl+Alt+Enter works now"
                : "XR Home: look at a tile and press Ctrl+Alt+Enter", 5);
            Log.Line("XR Home on.");
        }
        void LeaveHome()
        {
            if (!InHome()) return;
            HideHome();
            int back = homeBackTo >= 0 && homeBackTo < workspace.Profiles.Count && homeBackTo != workspace.Active ? homeBackTo
                : workspace.Profiles.ToList().FindIndex(p => !string.Equals(p.Name, HomeName, StringComparison.OrdinalIgnoreCase));
            if (back >= 0) UseWorkspace(workspace.Select(back));
            if (blank)
            {
                // Hidden by a fist while in Home: leaving always brings your screens back.
                blank = false;
                settings.SetBlank(false);
                Publish();
            }
            settings.SetHomeOn(InHome());
            Notice($"Back to {workspace.Current.Name}", 2);
            Log.Line("XR Home off.");
        }
        void HideHome()
        {
            homePanel = null;
            homeHighlight = -1;
            shared.HomeVisible = false;
            settings.SetHomeOn(InHome());
        }
        // The panel comes up where you look.
        void ShowHomeHere()
        {
            (float yaw, float pitch) = tracker.HasPose ? GazeDirection() : (0f, 0f);
            homeWindows = HomeWindowList();
            homeApps = HomeAppList();
            homePanel = new HomePanel(homeWindows.Count, layout.Screens.Count, MathF.IEEERemainder(yaw, 360f), Math.Clamp(pitch, -30f, 30f), homeApps.Count);
            homeHighlight = -1;
            homeShownKey = "";
            RedrawHome();
            shared.HomeYaw = homePanel.YawDeg;
            shared.HomePitch = homePanel.PitchDeg;
            shared.HomeVisible = true;
            settings.SetHomeOn(true);
        }
        // Open windows worth bringing in: not XrShift's own, and not already a screen here.
        List<WindowInfo> HomeWindowList() => WindowFinder.List()
            .Where(w => !string.Equals(w.Program, "XrShift", StringComparison.OrdinalIgnoreCase)
                && !layout.Screens.Any(s => string.Equals(s.Source, ScreenSpec.WindowSource(w.Program, w.Title), StringComparison.OrdinalIgnoreCase)))
            .Take(HomePanel.MaxWindows).ToList();
        // Installed apps not already open here.
        List<InstalledApps.App> HomeAppList() => InstalledApps.Current
            .Where(a => !homeWindows.Any(w => string.Equals(w.Program, a.Program, StringComparison.OrdinalIgnoreCase)))
            .Take(HomePanel.MaxApps).ToList();
        Bitmap? IconOf(WindowInfo w)
        {
            if (WindowFinder.ExePath(w.Handle) is not { } path) return null;
            if (homeIcons.TryGetValue(path, out Bitmap? known)) return known;
            Bitmap? icon = null;
            try { using Icon? big = Icon.ExtractIcon(path, 0, 128); icon = big?.ToBitmap(); } catch (Exception) { }
            if (homeIcons.Count > 64) homeIcons.Clear();
            return homeIcons[path] = icon;
        }
        // A new picture of the panel, only when something on it changed.
        void RedrawHome()
        {
            if (homePanel is null) return;
            var windows = homeWindows.Select(w => new Pictures.HomeItem(IconOf(w), WindowFinder.FriendlyName(w.Program), w.Title)).ToList();
            var screens = layout.Screens.Take(HomePanel.MaxScreens).Select(s => new Pictures.HomeItem(null, s.Name, "", s.Visible)).ToList();
            var apps = homeApps.Select(a => new Pictures.HomeItem(InstalledApps.Icon(a), a.Name, "")).ToList();
            string clock = DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture);
            string backName = homeBackTo >= 0 && homeBackTo < workspace.Profiles.Count && !string.Equals(workspace.Profiles[homeBackTo].Name, HomeName, StringComparison.OrdinalIgnoreCase)
                ? workspace.Profiles[homeBackTo].Name : "your screens";
            string key = string.Join("|", homeWindows.Select(w => w.Handle + w.Title)) + "#" + string.Join("|", screens.Select(s => s.Name + s.On)) + "#"
                + string.Join("|", homeApps.Select(a => a.Name)) + "#" + homeHighlight + clock + backName;
            if (key == homeShownKey) return;
            homeShownKey = key;
            Bitmap picture = Pictures.Home(homePanel, windows, apps, screens, homeHighlight, backName, clock);
            Interlocked.Exchange(ref shared.HomePicture, picture)?.Dispose();
        }
        void PickHomeTile(HomeTile tile)
        {
            switch (tile.Kind)
            {
                case HomeTileKind.Window when tile.Index < homeWindows.Count && homePanel is { } panel:
                {
                    WindowInfo window = homeWindows[tile.Index];
                    ScreenSpec spec = PinWindow(window);
                    layout = layout.With(Layout.Clamp(spec with { YawDeg = panel.YawDeg, PitchDeg = panel.PitchDeg, Visible = true }));
                    workspace = workspace.WithLayout(layout);
                    settings.SetLayout(layout, sources);
                    Touch();
                    HideHome();
                    Notice($"{spec.Name} is here. Ctrl+Alt+Enter brings Home back", 3);
                    Log.Line($"XR Home: brought in a window of {window.Program}.");
                    break;
                }
                case HomeTileKind.App when tile.Index < homeApps.Count && homePanel is { } panel:
                {
                    InstalledApps.App app = homeApps[tile.Index];
                    if (!InstalledApps.Open(app)) { Notice($"Could not open {app.Name}", 3); break; }
                    opening = (app, WindowFinder.List().Select(w => w.Handle).ToHashSet(), clock.Elapsed.TotalSeconds, panel.YawDeg, panel.PitchDeg);
                    HideHome();
                    Notice($"Opening {app.Name}...", 6);
                    Log.Line($"XR Home: opening an app ({app.Program}).");
                    break;
                }
                case HomeTileKind.Screen when tile.Index < layout.Screens.Count:
                {
                    ScreenSpec spec = layout.Screens[tile.Index];
                    layout = layout.With(spec with { Visible = !spec.Visible });
                    workspace = workspace.WithLayout(layout);
                    settings.SetLayout(layout, sources);
                    Touch();
                    RedrawHome();
                    break;
                }
                case HomeTileKind.Recentre:
                    Act(Keys.D0);
                    HideHome();
                    break;
                case HomeTileKind.HideAll:
                    HideHome();
                    Notice("Ctrl+Alt+Enter brings Home back", 2);
                    break;
                case HomeTileKind.Leave:
                    LeaveHome();
                    break;
            }
        }
        // A hand's ray on the panel: light the tile under it, pick it with a pinch. True if the panel took the ray.
        bool HomeTakesRay(Vector3 origin, Vector3 dir, HandRay ray, Vector3 handAt)
        {
            if (homePanel is not { } panel || !shared.HomeVisible) return false;
            if (EyeDirectionAt(origin, dir, HomePanel.Distance) is not { } eye || panel.PictureSpot(eye) is null) return false;
            homeAimedAt = clock.Elapsed.TotalSeconds;
            HomeTile? tile = panel.TileAt(eye);
            int lit = tile is { } t ? panel.Tiles.ToList().IndexOf(t) : -1;
            if (lit != homeHighlight) { homeHighlight = lit; RedrawHome(); }
            if (pinchClicks.Dragging) HandInput.MouseButton(false);
            pinchClicks.Reset();
            if (ray.PinchStarted && tile is { } picked) pickHomeTile(picked);
            shared.Aim = new AimView(handAt + dir * 0.06f, eye * HomePanel.Distance, eye, ray.Closeness, false);
            shared.HandsPinching = ray.Pinching;
            return true;
        }
        // Ctrl+Alt+Enter: into Home; in Home, pick the tile you look at, or bring the panel up or put it away.
        void HomeKey()
        {
            if (!InHome()) { EnterHome(); return; }
            if (homePanel is null) { ShowHomeHere(); return; }
            Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -view.LevelDeg * DegToRad, view.RollDeg * DegToRad);
            Quaternion drift = stationary ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, -shared.FollowYaw);
            Vector3 gaze = Vector3.Transform(-Vector3.UnitZ, drift * tracker.GetPose().Orientation * trim);
            if (homePanel.TileAt(gaze) is { } tile) PickHomeTile(tile);
            else HideHome();
        }
        pickHomeTile = PickHomeTile;
        settings.HomeRequested += () => { if (InHome()) LeaveHome(); else EnterHome(); };
        // While the panel is up: the tile you look at is lit (unless a hand is pointing), and the window list and clock stay fresh.
        double homeListAt = 0;
        var homeTimer = new System.Windows.Forms.Timer(parts) { Interval = 100 };
        homeTimer.Tick += (_, _) =>
        {
            if (homePanel is null) return;
            if (!InHome() || gameMode) { HideHome(); return; }
            double time = clock.Elapsed.TotalSeconds;
            if (time - homeAimedAt > 1 && tracker.HasPose)
            {
                Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -view.LevelDeg * DegToRad, view.RollDeg * DegToRad);
                Quaternion drift = stationary ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, -shared.FollowYaw);
                Vector3 gaze = Vector3.Transform(-Vector3.UnitZ, drift * tracker.GetPose().Orientation * trim);
                int lit = homePanel.TileAt(gaze) is { } t ? homePanel.Tiles.ToList().IndexOf(t) : -1;
                if (lit != homeHighlight) { homeHighlight = lit; RedrawHome(); }
            }
            if (time - homeListAt > 2)
            {
                homeListAt = time;
                List<WindowInfo> fresh = HomeWindowList();
                bool windowsChanged = fresh.Count != homeWindows.Count || !fresh.Select(w => w.Handle).SequenceEqual(homeWindows.Select(w => w.Handle));
                if (windowsChanged) homeWindows = fresh;
                List<InstalledApps.App> freshApps = HomeAppList();
                bool appsChanged = !freshApps.Select(a => a.Target).SequenceEqual(homeApps.Select(a => a.Target));
                if (appsChanged) homeApps = freshApps;
                if (windowsChanged || appsChanged)
                {
                    homePanel = new HomePanel(homeWindows.Count, layout.Screens.Count, homePanel.YawDeg, homePanel.PitchDeg, homeApps.Count);
                    homeHighlight = -1;
                }
                RedrawHome();
            }
        };
        homeTimer.Start();
        settings.SetHomeOn(InHome());
        _ = InstalledApps.Current; // start reading the apps now, so Home has them when it opens

        // The window of an app opened from Home: a new window of that program (or, for an app that was already
        // running and only came to the front, its window) becomes a screen where the panel was.
        var openTimer = new System.Windows.Forms.Timer(parts) { Interval = 300 };
        openTimer.Tick += (_, _) =>
        {
            if (opening is not { } o) return;
            double waited = clock.Elapsed.TotalSeconds - o.Since;
            List<WindowInfo> mine = WindowFinder.List().Where(w => string.Equals(w.Program, o.App.Program, StringComparison.OrdinalIgnoreCase)
                && !layout.Screens.Any(s => string.Equals(s.Source, ScreenSpec.WindowSource(w.Program, w.Title), StringComparison.OrdinalIgnoreCase))).ToList();
            WindowInfo? found = mine.FirstOrDefault(w => !o.Before.Contains(w.Handle)) ?? (waited > 4 ? mine.FirstOrDefault() : null);
            if (found is { } w)
            {
                opening = null;
                ScreenSpec spec = PinWindow(w);
                layout = layout.With(Layout.Clamp(spec with { YawDeg = o.Yaw, PitchDeg = o.Pitch, Visible = true }));
                workspace = workspace.WithLayout(layout);
                settings.SetLayout(layout, sources);
                Touch();
                Notice($"{spec.Name} is here. Ctrl+Alt+Enter brings Home back", 3);
                Log.Line($"XR Home: {o.App.Program} opened and came into the room after {waited:F1} s.");
            }
            else if (waited > 25)
            {
                opening = null;
                Notice($"{o.App.Name} did not open a window", 3);
                Log.Line($"XR Home: no window of {o.App.Program} after 25 s.");
            }
        };
        openTimer.Start();
        if (args.Contains("--xr-home")) EnterHome(); // start in XR Home (for trying it out)

        // ---- In-glasses controls ----------------------------------------------------------------------
        // Look just below a screen and a bar of controls appears there: move, nearer, further, smaller, bigger,
        // turn, shape (pinned windows), hide, and play/pause, volume and brightness for watching. Pick with a
        // pinch, or by looking (look to click: rest your gaze until the rings fill). Hand signs: an open palm
        // recentres (or brings back the screen just hidden), both palms open Home, a fist hides everything until
        // the next fist. When XR Home has been used, a start card offers Resume or Home. Several of these ideas
        // come from XReelOs (MIT licence), an Android shell for the same glasses.
        var lookClick = new LookClick();
        ButtonBar? bar = null, card = null;
        string? barFor = null, barNearFor = null, lastHidden = null;
        double barSeenAt = -10, barNearSince = 0, barAimedAt = -10, cardUntil = 0, lastHiddenAt = -100;
        int barHighlight = -1, cardHighlight = -1;
        string barShownKey = "", cardShownKey = "";
        bool cardPending = false; // XR Home never opens by itself: the screens come up as they were (user, 2026-12-09)
        bool dwellDragging = false, pressOnScreen = false;
        (string Id, Point Point, IntPtr Window, float S, float T, Vector3 Eye, float Distance)? pressHit = null;

        Vector3 RoomGaze() => Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, HeadToRoom()));
        ButtonBar BarUnder(ScreenSpec zoomed)
        {
            (int w, int h) = PictureSize(zoomed);
            return ButtonBar.Under(zoomed, zoomed.ToPanel(w, h, OpticsFor(view)));
        }
        void RedrawBar()
        {
            if (bar is null) return;
            string key = barFor + "#" + barHighlight.ToString(CultureInfo.InvariantCulture);
            if (key == barShownKey) return;
            barShownKey = key;
            Interlocked.Exchange(ref shared.BarPicture, Pictures.Bar(bar, barHighlight))?.Dispose();
        }
        void ShowBar(string id)
        {
            if (layout.Zoomed(view.Zoom).Find(id) is not { } spec) return;
            bar = BarUnder(spec);
            barFor = id;
            barHighlight = -1;
            barShownKey = "";
            RedrawBar();
            shared.BarYaw = bar.YawDeg;
            shared.BarPitch = bar.PitchDeg;
            shared.BarVisible = true;
            barSeenAt = clock.Elapsed.TotalSeconds;
        }
        void HideBar()
        {
            if (bar is null) return;
            bar = null;
            barFor = barNearFor = null;
            shared.BarVisible = false;
        }
        // After a change the bar moves along with its screen.
        void BarFollows()
        {
            if (barFor is null || layout.Zoomed(view.Zoom).Find(barFor) is not { } spec) return;
            bar = BarUnder(spec);
            shared.BarYaw = bar.YawDeg;
            shared.BarPitch = bar.PitchDeg;
        }
        void ChangeScreen(ScreenSpec changed, string? say = null)
        {
            layout = OnCanvas(layout.With(Layout.Clamp(changed)));
            SaveArranged();
            BarFollows();
            if (say is not null) Notice(say, 2);
        }
        // Shape: a pinned window becomes 16:9, 21:9 or 32:9 (the next one up), keeping its height if it fits.
        void Reshape(ScreenSpec spec)
        {
            if (spec.Window is null || !pinned.TryGetValue(spec.Source, out IntPtr handle) || WindowFinder.Bounds(handle) is not { } r || r.Height < 100)
            {
                Notice("A monitor keeps its own shape. Shape works on pinned windows", 3);
                return;
            }
            float[] shapes = [16f / 9f, 21f / 9f, 32f / 9f];
            float now = r.Width / (float)r.Height;
            int next = Array.FindIndex(shapes, s => s > now + 0.05f);
            float ratio = shapes[next < 0 ? 0 : next];
            Rectangle work = Screen.FromHandle(handle).WorkingArea;
            int height = r.Height, width = (int)MathF.Round(height * ratio);
            if (width > work.Width) { width = work.Width; height = (int)MathF.Round(width / ratio); }
            if (!WindowFinder.Resize(handle, width, height)) { Notice("That window would not change shape", 2); return; }
            string name = ratio < 2 ? "16:9" : ratio < 3 ? "21:9" : "32:9";
            BarFollows();
            Notice($"{spec.Name}: {name}", 2);
            Log.Line($"Screen controls: a window of {spec.Window?.Program} reshaped to {name}.");
        }
        void BarPick(int index)
        {
            if (barFor is null || layout.Find(barFor) is not { } spec) return;
            Log.Line($"Screen controls: {ButtonBar.ScreenRows.SelectMany(r => r).ElementAtOrDefault(index)}.");
            switch (index)
            {
                case 0: // Move: the screen rides along with the gaze until set down
                    HideBar();
                    if (GazeAngles() is not { } at) return;
                    carried = spec.Id;
                    carryYaw = spec.YawDeg - at.Yaw;
                    carryPitch = spec.PitchDeg - at.Pitch;
                    lookClick.Reset();
                    Notice($"Moving {spec.Name}: turn to place it, then hold still or pinch to set it down", 600);
                    return;
                case 1: ChangeScreen(spec.AtDistanceKeepingSize(MathF.Max(0.5f, spec.Distance / 1.2f))); return;
                case 2: ChangeScreen(spec.AtDistanceKeepingSize(MathF.Min(9f, spec.Distance * 1.2f))); return;
                case 3: ChangeScreen(spec with { Scale = spec.Scale / 1.12f }); return;
                case 4: ChangeScreen(spec with { Scale = spec.Scale * 1.12f }); return;
                case 5:
                    if (spec.CurveDeg > 0.5f) { Notice("Turn works on flat screens", 2); return; }
                    float turn = spec.TurnDeg is > -10 and < 10 ? 25f : spec.TurnDeg >= 10 ? -25f : 0f;
                    ChangeScreen(spec with { TurnDeg = turn }, turn == 0 ? "Facing you" : "Turned");
                    return;
                case 6: Reshape(spec); return;
                case 7:
                    HideBar();
                    lastHidden = spec.Id;
                    lastHiddenAt = clock.Elapsed.TotalSeconds;
                    ChangeScreen(spec with { Visible = false }, $"{spec.Name} hidden. Hold up an open palm to bring it back");
                    return;
                case 8: HandInput.MediaKey(0xB3); Notice("Play / pause", 1); return;
                case 9: HandInput.MediaKey(0xAE); return;
                case 10: HandInput.MediaKey(0xAF); return;
                case 11: ChangeScreen(spec with { Brightness = MathF.Max(0.2f, spec.Brightness - 0.15f) }); return;
                case 12: ChangeScreen(spec with { Brightness = MathF.Min(1f, spec.Brightness + 0.15f) }); return;
            }
        }

        void RedrawCard()
        {
            if (card is null) return;
            string key = cardHighlight.ToString(CultureInfo.InvariantCulture);
            if (key == cardShownKey) return;
            cardShownKey = key;
            Interlocked.Exchange(ref shared.CardPicture, Pictures.Bar(card, cardHighlight))?.Dispose();
        }
        void ShowCard()
        {
            (float yaw, float pitch) = GazeDirection();
            card = ButtonBar.StartCard(MathF.IEEERemainder(yaw, 360f), Math.Clamp(pitch, -30f, 30f));
            cardHighlight = -1;
            cardShownKey = "";
            RedrawCard();
            shared.CardYaw = card.YawDeg;
            shared.CardPitch = card.PitchDeg;
            shared.CardVisible = true;
            cardUntil = clock.Elapsed.TotalSeconds + 10;
            Log.Line("Start card: Resume or Home.");
        }
        void HideCard()
        {
            card = null;
            shared.CardVisible = false;
        }
        void CardPick(int index)
        {
            HideCard();
            if (index == 1) EnterHome();
            else Notice($"{workspace.Current.Name}: your screens are back", 2);
            Log.Line(index == 1 ? "Start card: Home." : "Start card: Resume.");
        }

        // A hand's ray on the start card or the controls bar: light the button under it, pick it with a pinch.
        barTakesRay = (origin, dir, ray, handAt) =>
        {
            ButtonBar? target = card ?? bar;
            if (target is null) return false;
            float distance = card is not null ? 1.4f : 1.3f;
            if (EyeDirectionAt(origin, dir, distance) is not { } eye || !target.Covers(eye)) return false;
            barAimedAt = barSeenAt = clock.Elapsed.TotalSeconds;
            int lit = target.ButtonAt(eye)?.Index ?? -1;
            if (card is not null) { if (lit != cardHighlight) { cardHighlight = lit; RedrawCard(); } }
            else if (lit != barHighlight) { barHighlight = lit; RedrawBar(); }
            if (pinchClicks.Dragging) HandInput.MouseButton(false);
            pinchClicks.Reset();
            if (ray.PinchStarted && lit >= 0)
            {
                if (card is not null) CardPick(lit);
                else BarPick(lit);
            }
            shared.Aim = new AimView(handAt + dir * 0.06f, eye * distance, eye, ray.Closeness, false);
            shared.HandsPinching = ray.Pinching;
            return true;
        };
        afterSetDown = () => { };

        onSign = sign =>
        {
            Log.Line($"Hand sign: {sign}.");
            // In XR Home the hand is busy pointing at tiles: an open hand or a closed one there is not a sign.
            if (homePanel is not null && sign is HandSign.Palm or HandSign.Fist) return;
            switch (sign)
            {
                case HandSign.Palm when blank: // everything hidden: an open palm brings it back too
                    blank = false;
                    settings.SetBlank(false);
                    Publish();
                    Notice("Screens back", 2);
                    return;
                case HandSign.Palm:
                    if (lastHidden is { } id && clock.Elapsed.TotalSeconds - lastHiddenAt < 120 && layout.Find(id) is { Visible: false } back)
                    {
                        lastHidden = null;
                        ChangeScreen(back with { Visible = true }, $"{back.Name} is back");
                        return;
                    }
                    Act(Keys.D0);
                    Notice("Recentred: the way you face is the front", 2);
                    return;
                case HandSign.TwoPalms when !blank:
                    if (!InHome()) EnterHome();
                    else if (homePanel is null) ShowHomeHere();
                    else HideHome();
                    return;
                case HandSign.Fist:
                    blank = !blank;
                    settings.SetBlank(blank);
                    Publish();
                    Notice(blank ? "Screens hidden: make a fist again to bring them back" : "Screens back", 3);
                    return;
            }
        };

        void DwellOff()
        {
            if (dwellDragging) HandInput.MouseButton(false);
            dwellDragging = false;
            lookClick.Reset();
            shared.Dwell = null;
        }
        var glanceTimer = new System.Windows.Forms.Timer(parts) { Interval = 30 };
        glanceTimer.Tick += (_, _) =>
        {
            double time = clock.Elapsed.TotalSeconds;
            if (gameMode || !tracker.HasPose)
            {
                HideBar();
                HideCard();
                DwellOff();
                return;
            }
            Vector3 gaze = RoomGaze();
            var hit = FindRay(Vector3.Zero, gaze);

            // The start card, once: it goes by itself after a while (and you carry on with your screens).
            if (cardPending && time > 2) { cardPending = false; ShowCard(); }
            if (card is not null && (time > cardUntil || InHome())) HideCard();

            // The controls bar: appears when you look just below a screen (at nothing else) for a moment, stays while
            // you look at it or its screen, and goes a moment after you look away.
            bool barAllowed = view.ScreenControls && !view.LockScreens && !blank && carried is null && card is null;
            if (!barAllowed) HideBar();
            else if (bar is not null)
            {
                if (bar.Covers(gaze, 1.5f) || hit?.Id == barFor || time - barAimedAt < 1) barSeenAt = time;
                else if (time - barSeenAt > 1.5) HideBar();
            }
            else
            {
                string? near = null;
                if (hit is null && !shared.HomeVisible)
                    foreach (ScreenSpec s in layout.Zoomed(view.Zoom).Screens)
                        if (s.Visible && !s.FollowsMe && BarUnder(s).Covers(gaze, 0.5f)) { near = s.Id; break; }
                if (near != barNearFor) { barNearFor = near; barNearSince = time; }
                else if (near is not null && time - barNearSince > 0.35) ShowBar(near);
            }

            // What the gaze is on: a card button, a Home tile, a bar button, or a screen.
            int cardButton = card?.ButtonAt(gaze)?.Index ?? -1;
            HomeTile? tile = shared.HomeVisible && homePanel is not null ? homePanel.TileAt(gaze) : null;
            int barButton = bar is not null && card is null ? bar.ButtonAt(gaze)?.Index ?? -1 : -1;
            if (time - barAimedAt > 0.5)
            {
                if (card is not null && cardButton != cardHighlight) { cardHighlight = cardButton; RedrawCard(); }
                if (bar is not null && barButton != barHighlight) { barHighlight = barButton; RedrawBar(); }
            }

            // Look to click: when turned on, and always for setting down a screen being moved and for the start card.
            bool wanted = (view.LookClick || carried is not null || card is not null) && shared.Aim is null && shared.MenuItems is null;
            if (!wanted) { DwellOff(); return; }
            bool onTarget = carried is not null || cardButton >= 0 || tile is not null || barButton >= 0 || (view.LookClick && hit is not null && !blank);
            float yaw = MathF.Atan2(-gaze.X, -gaze.Z) / DegToRad, pitch = MathF.Asin(Math.Clamp(gaze.Y, -1f, 1f)) / DegToRad;
            LookPhase before = lookClick.Phase;
            LookEvent happened = lookClick.Step(yaw, pitch, onTarget, time);
            if (before == LookPhase.Arming && lookClick.Phase == LookPhase.Deciding)
            {
                pressHit = hit;
                pressOnScreen = carried is null && cardButton < 0 && tile is null && barButton < 0 && hit is not null && view.LookClick;
            }
            switch (happened)
            {
                case LookEvent.Click:
                    if (carried is not null) SetDown();
                    else if (cardButton >= 0) CardPick(cardButton);
                    else if (tile is { } t) pickHomeTile(t);
                    else if (barButton >= 0) BarPick(barButton);
                    else if (pressOnScreen && pressHit is { } p)
                    {
                        if (p.Window != IntPtr.Zero) WindowFinder.Activate(p.Window);
                        PlacePointer(p.Point);
                        HandInput.MouseButton(true);
                        HandInput.MouseButton(false);
                    }
                    break;
                case LookEvent.DragStart when pressOnScreen && pressHit is { } p:
                    if (p.Window != IntPtr.Zero) WindowFinder.Activate(p.Window);
                    PlacePointer(p.Point);
                    HandInput.MouseButton(true);
                    dwellDragging = true;
                    break;
                case LookEvent.DragEnd when dwellDragging:
                    HandInput.MouseButton(false);
                    dwellDragging = false;
                    break;
            }
            if (dwellDragging && hit is { } h) PlacePointer(h.Point);
            shared.Dwell = new DwellView(gaze, lookClick.Phase, lookClick.Progress);
        };
        glanceTimer.Start();

        // Break reminder: a line in the glasses every so many minutes.
        double lastBreak = clock.Elapsed.TotalSeconds;
        var breakTimer = new System.Windows.Forms.Timer(parts) { Interval = 15000 };
        breakTimer.Tick += (_, _) =>
        {
            double time = clock.Elapsed.TotalSeconds;
            if (view.BreakMinutes <= 0 || gameMode || time - lastBreak < view.BreakMinutes * 60) return;
            lastBreak = time;
            lock (gate)
            {
                notice = "Break time: look at something far away for 20 seconds";
                noticeUntil = time + 20;
            }
            Log.Line($"Break reminder after {view.BreakMinutes} minutes.");
        };
        breakTimer.Start();

        menuPick = choice =>
        {
            string name = choice >= 0 && choice < MenuChoices.Length ? MenuChoices[choice] : "";
            Log.Line($"Hand quick menu: {name}.");
            switch (choice)
            {
                case 0:
                    blank = !blank;
                    settings.SetBlank(blank);
                    Publish();
                    Notice(blank ? "Screens hidden: make a fist to bring them back" : "Screens back", 3);
                    break;
                case 1:
                    Act(Keys.D0);
                    Notice("Recentred: the way you face is the front", 2);
                    break;
                case 2:
                    putSelectedHere();
                    break;
                case 3:
                    UseWorkspace(workspace.Select((workspace.Active + 1) % workspace.Profiles.Count));
                    Notice($"Profile: {workspace.Current.Name}", 2);
                    break;
                case 4:
                    ShowCommands(!shared.CommandsVisible);
                    break;
                case 5:
                    EnterHome();
                    break;
                case 6:
                    Act(Keys.D);
                    break;
                case 7:
                    view = view with { LockScreens = !view.LockScreens };
                    settings.SetView(view);
                    Touch();
                    Notice(view.LockScreens ? "Screens locked where they are" : "Screens unlocked: hands and controls can move them", 3);
                    break;
                case 8:
                    Act(Keys.I);
                    break;
            }
        };

        // Game controller (see Gamepad): View + Menu together opens the quick menu in the glasses; the d-pad or left
        // stick moves along it, A picks, B or the chord again closes it.
        var pad = new Gamepad();
        int padHighlight = 1;
        void PadMenu(bool open)
        {
            shared.PadMenu = open;
            shared.MenuItems = open ? MenuChoices : null;
            shared.MenuHighlight = padHighlight;
        }
        var padTimer = new System.Windows.Forms.Timer(parts) { Interval = 16 };
        padTimer.Tick += (_, _) =>
        {
            if (!view.Gamepad || vrMode || gameMode)
            {
                if (shared.PadMenu) PadMenu(false);
                return;
            }
            pad.Poll(clock.Elapsed.TotalSeconds);
            Gamepad.Buttons p = pad.Pressed;
            if (p == Gamepad.Buttons.None) return;
            const Gamepad.Buttons Chord = Gamepad.Buttons.View | Gamepad.Buttons.Menu;
            bool chord = pad.Holding(Chord) && (p & Chord) != 0;
            if (!shared.PadMenu)
            {
                if (!chord) return;
                padHighlight = 1;
                PadMenu(true);
                Log.Line("Controller quick menu opened.");
                return;
            }
            if (chord || p.HasFlag(Gamepad.Buttons.B)) { PadMenu(false); return; }
            int n = MenuChoices.Length;
            if ((p & (Gamepad.Buttons.Left | Gamepad.Buttons.Up)) != 0) padHighlight = (padHighlight + n - 1) % n;
            if ((p & (Gamepad.Buttons.Right | Gamepad.Buttons.Down)) != 0) padHighlight = (padHighlight + 1) % n;
            shared.MenuHighlight = padHighlight;
            if (p.HasFlag(Gamepad.Buttons.A))
            {
                int choice = padHighlight;
                PadMenu(false);
                menuPick(choice);
            }
        };
        padTimer.Start();

        // Voice commands (see Voice): "Shift, recenter", "Shift, hide", ... Started and stopped with the setting.
        Voice? voice = null;
        bool voiceTried = false;
        // The commands box in the glasses (Ctrl+Alt+/, "Shift, commands", the quick menu): every everyday command.
        void ShowCommands(bool on)
        {
            if (on) Interlocked.Exchange(ref shared.CommandsPicture, Pictures.CommandsBox(Commands.All(recentreKey)))?.Dispose();
            shared.CommandsVisible = on;
            if (on) Log.Line("Commands box shown.");
        }
        // An answer from the assistant: in the HUD, and spoken when replies are on.
        void Reply(string heard, string answer)
        {
            assistantHeard = heard;
            assistantReply = answer;
            assistantAt = DateTime.Now;
            speak(answer);
            refreshHud();
        }
        static string Percent(double v) => string.Create(CultureInfo.InvariantCulture, $"{v:F0} percent");
        string BatteryLine()
        {
            Hud.Reading r = hud.Now();
            return r.BatteryPercent is { } b ? $"Battery at {b} percent{(r.Charging ? ", charging" : "")}." : "This PC runs on mains power.";
        }
        string SystemLine()
        {
            Hud.Reading r = hud.Now();
            bool tracking = link.State == XrShift.Tracking.LinkState.Connected && tracker.HasPose;
            string glasses = tracking
                ? string.Create(CultureInfo.InvariantCulture, $" The glasses run at {presenter.FramesPerSecond:F0} frames a second, {presenter.PoseToScreenMs:F0} milliseconds behind your head.")
                : " Head tracking is not connected.";
            return $"Processor at {Percent(r.Cpu)}, graphics at {Percent(r.Gpu)}.{glasses}";
        }
        speak = text => { if (view.VoiceReplies) voice?.Say(text); };
        void VoiceCommand(string command)
        {
            Log.Line($"Voice: {command}.");
            string heard = command;
            if (command.StartsWith("timer:", StringComparison.Ordinal) && int.TryParse(command[6..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes))
            {
                timerTotal = minutes * 60.0;
                timerEnd = DateTime.Now.AddMinutes(minutes);
                timerRunning = true;
                Reply($"timer {minutes} min", minutes == 1 ? "Timer set for one minute." : $"Timer set for {minutes} minutes.");
                return;
            }
            switch (command)
            {
                case "recentre": Recentre(); Reply(heard, "Screens in front of you."); break;
                case "hide": blank = true; settings.SetBlank(true); Publish(); Notice("Screens hidden: say \"Shift, show\"", 3); Reply(heard, "Screens hidden."); break;
                case "show": blank = false; settings.SetBlank(false); Publish(); Reply(heard, "Screens back."); break;
                case "layout": NextLayout(); Reply(heard, "Next layout."); break;
                case "sidebyside": UseLayout(CanvasPreset.Two); Reply(heard, "Side by side."); break;
                case "onescreen": UseLayout(CanvasPreset.One); Reply(heard, "One screen."); break;
                case "three": UseLayout(CanvasPreset.Three); Reply(heard, "Three across."); break;
                case "focus": FocusScreen(); Reply(heard, beforeFocus is null ? "Back as they were." : "Focused."); break;
                case "move": PickUpOrSetDown(); Reply(heard, carried is not null ? "Look where you want it, then say move again." : "Done."); break;
                case "bigger": Act(Keys.PageUp); Reply(heard, "Bigger."); break;
                case "smaller": Act(Keys.PageDown); Reply(heard, "Smaller."); break;
                case "game": Act(Keys.G); Reply(heard, gameMode ? "Game mode on." : "Game mode off."); break;
                case "hud": Act(Keys.I); Reply(heard, view.Hud ? "Heads-up display on." : "Heads-up display off."); break;
                case "home": if (InHome()) LeaveHome(); else EnterHome(); Reply(heard, InHome() ? "XR Home." : "Back to your screens."); break;
                case "settings": ShowSettings(); Reply(heard, "Settings are open on your PC."); break;
                case "profile": menuPick(3); Reply(heard, $"Profile {workspace.Current.Name}."); break;
                case "record": ToggleClip(); Reply(heard, "Recording."); break;
                case "commands": ShowCommands(true); Reply(heard, "Here's what you can say."); break;
                case "close": ShowCommands(false); Reply(heard, "Closed."); break;
                case "time": Reply(heard, $"It's {DateTime.Now.ToString("t", CultureInfo.CurrentCulture)}."); break;
                case "battery": Reply(heard, BatteryLine()); break;
                case "system": Reply(heard, SystemLine()); break;
                case "playing":
                    Reply(heard, hud.Playing.Length > 0 ? $"Now playing: {hud.Playing.Replace("  ·  ", ", by ")}." : "Nothing is playing.");
                    break;
                case "pause" or "play" or "next" or "previous":
                    _ = hud.Media(command);
                    Reply(heard, command switch { "pause" => "Paused.", "play" => "Playing.", "next" => "Next track.", _ => "Previous track." });
                    break;
                case "untimer":
                    bool had = timerRunning;
                    timerRunning = false;
                    timerTotal = 0;
                    Reply(heard, had ? "Timer cancelled." : "There's no timer running.");
                    break;
                case "report":
                {
                    int hour = DateTime.Now.Hour;
                    string hello = hour < 12 ? "Good morning." : hour < 18 ? "Good afternoon." : "Good evening.";
                    string timer = timerRunning ? $" Your timer has {Math.Ceiling((timerEnd - DateTime.Now).TotalMinutes):F0} minutes left." : "";
                    Reply("status report", $"{hello} It's {DateTime.Now.ToString("t", CultureInfo.CurrentCulture)}. {BatteryLine()} {SystemLine()}{timer}");
                    break;
                }
                case "thanks": Reply(heard, "Any time."); break;
                case "hello": Reply(heard, "I'm here. Say \"Shift, commands\" to see what I can do."); break;
            }
        }
        var voiceTimer = new System.Windows.Forms.Timer(parts) { Interval = 1000 };
        voiceTimer.Tick += (_, _) =>
        {
            if (view.Voice && voice is null && !voiceTried)
            {
                voiceTried = true; // one try per switch-on: a missing microphone is not asked about every second
                voice = Voice.TryStart(out string problem);
                if (voice is null)
                {
                    Log.Line("Voice commands: " + problem);
                    Notice("Voice commands: " + problem, 6);
                    return;
                }
                voice.Heard += command => { try { window.BeginInvoke(() => VoiceCommand(command)); } catch (InvalidOperationException) { } };
                listening = true;
                Log.Line("Voice commands: listening for \"Shift\" and a command.");
                Notice("Voice on: say \"Shift, commands\" to see what you can say", 4);
                refreshHud();
            }
            else if (!view.Voice)
            {
                voiceTried = false;
                voice?.Dispose();
                voice = null;
                listening = false;
            }
        };
        voiceTimer.Start();

        // The first-run tour: a few lines in the glasses, each waiting until you have tried it (or a while has passed).
        // Shown once, the first time the glasses are on; Settings > Take the tour shows it again.
        (string Text, Func<bool> Done, double Seconds)[] tour =
        [
            ("Welcome to XrShift. Turn your head: your screens stay where they are in the room", () => false, 7),
            ($"Press {recentreKey} (or say \"Shift, recenter\") to bring your screens in front of you", () => recentres > tourFrom.Recentres, 25),
            ("To move a screen: look at it, press Ctrl+Alt+P, look where you want it, press Ctrl+Alt+P again", () => setDowns > tourFrom.SetDowns, 40),
            ("The glasses' mode button switches Follow and Stationary. Stationary holds your screens rock-steady", () => modeSwitches > tourFrom.Switches, 25),
            ("Ctrl+Alt+I heads-up info  ·  Ctrl+Alt+S settings  ·  View + Menu on a controller. Enjoy", () => false, 8),
        ];
        int tourStep = -1;
        double tourStepAt = 0, tourWait = 0;
        void StartTour()
        {
            tourFrom = (recentres, setDowns, modeSwitches); // each step waits for something done from now on
            tourStep = 0;
            tourStepAt = clock.Elapsed.TotalSeconds;
            Notice(tour[0].Text, 600);
            Log.Line("Tour started.");
        }
        settings.TourRequested += () => { tourWait = 0; StartTour(); };
        var tourTimer = new System.Windows.Forms.Timer(parts) { Interval = 250 };
        tourTimer.Tick += (_, _) =>
        {
            double time = clock.Elapsed.TotalSeconds;
            if (tourStep < 0)
            {
                // Starts by itself once: the glasses on (head tracking running) for three seconds, in the scene.
                if (view.TourDone || !fullScreen || gameMode || vrMode || !tracker.HasPose) { tourWait = 0; return; }
                if (tourWait == 0) tourWait = time;
                if (time - tourWait < 3) return;
                StartTour();
                return;
            }
            (string _, Func<bool> done, double seconds) = tour[tourStep];
            if (!done() && time - tourStepAt < seconds) return;
            tourStep++;
            tourStepAt = time;
            if (tourStep >= tour.Length)
            {
                tourStep = -1;
                Notice("", 0);
                if (!view.TourDone) { view = view with { TourDone = true }; Touch(); }
                Log.Line("Tour finished.");
                return;
            }
            Notice(tour[tourStep].Text, 600);
        };
        tourTimer.Start();

        void Act(Keys key)
        {
            switch (key)
            {
                case Keys.D0 or Keys.Home or Keys.Space:
                    Recentre();
                    return;
                case Keys.V:
                    SetVrMode(!vrMode);
                    return;
                case Keys.G:
                    if (vrMode) SetVrMode(false);
                    else SetGameMode(!gameMode);
                    return;
                case Keys.M:
                    PointerToGaze();
                    return;
                case Keys.L:
                    // Off, then jump, then follow, then off again.
                    view = !view.LookPointer ? view with { LookPointer = true, LookFollow = false }
                        : !view.LookFollow ? view with { LookFollow = true }
                        : view with { LookPointer = false, LookFollow = false };
                    break;
                case Keys.K:
                    view = view with { Hands = !view.Hands };
                    break;
                case Keys.D:
                    view = view with { LookClick = !view.LookClick };
                    Notice(view.LookClick ? "Look to click on: rest your gaze until the rings fill. Ctrl+Alt+D turns it off" : "Look to click off", 3);
                    break;
                case Keys.P:
                    PickUpOrSetDown();
                    return;
                case Keys.PageUp or Keys.PageDown when carried is not null && layout.Find(carried) is { } held:
                    layout = OnCanvas(layout.With(Layout.Clamp(held with { Scale = held.Scale * (key == Keys.PageUp ? 1.06f : 1f / 1.06f) })));
                    Publish();
                    return;
                case Keys.B:
                    blank = !blank;
                    settings.SetBlank(blank);
                    Publish();
                    return;
                case Keys.PageUp: view = view with { Zoom = MathF.Min(ViewSettings.MaxZoom, MathF.Round(view.Zoom * 20 + 1) / 20) }; break;
                case Keys.PageDown: view = view with { Zoom = MathF.Max(ViewSettings.MinZoom, MathF.Round(view.Zoom * 20 - 1) / 20) }; break;
                case Keys.D1 or Keys.D2 or Keys.D3 or Keys.D4:
                    UseWorkspace(workspace.Select(key - Keys.D1));
                    return;
                case Keys.S:
                    ShowSettings();
                    return;
                case Keys.H:
                    bool showing;
                    lock (gate)
                    {
                        showing = statusPinned || clock.Elapsed.TotalSeconds < overlayUntil;
                        overlayUntil = 0;
                    }
                    statusPinned = !showing;
                    settings.SetStatusPinned(statusPinned);
                    Publish();
                    return;
                case Keys.W:
                    ThrowWindow();
                    return;
                case Keys.R:
                    ToggleClip();
                    return;
                case Keys.Enter:
                    HomeKey();
                    return;
                case Keys.I:
                    view = view with { Hud = !view.Hud };
                    Notice(view.Hud ? "Heads-up display on" : "Heads-up display off", 2);
                    settings.SetView(view);
                    refreshHud();
                    break;
                case Keys.OemQuestion:
                    ShowCommands(!shared.CommandsVisible);
                    return;
                case Keys.T:
                    NextLayout();
                    return;
                case Keys.F:
                    FocusScreen();
                    return;
                case Keys.A:
                    view = view with { EdgeArrows = !view.EdgeArrows };
                    Notice(view.EdgeArrows ? "Arrows to other screens on" : "Arrows off", 2);
                    break;
                case Keys.OemOpenBrackets: view = view with { DelayMs = MathF.Max(ViewSettings.MinDelayMs, view.DelayMs - 2f) }; break;
                case Keys.OemCloseBrackets: view = view with { DelayMs = MathF.Min(ViewSettings.MaxDelayMs, view.DelayMs + 2f) }; break;
                case Keys.OemMinus: view = view with { FovDeg = MathF.Max(ViewSettings.MinFovDeg, view.FovDeg - 0.5f) }; break;
                case Keys.Oemplus: view = view with { FovDeg = MathF.Min(ViewSettings.MaxFovDeg, view.FovDeg + 0.5f) }; break;
                default: return;
            }
            settings.SetView(view);
            Touch(showOverlay: true);
        }

        window.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Escape or Keys.Q) window.Close();
            else Act(e.KeyCode);
        };
        window.HotKey += key =>
        {
            if (key == Keys.Q) window.Close();
            else Act(key);
        };

        // ---- keeping up with monitors coming and going, and the mouse off the glasses -------------
        // The glasses' own desktop area is covered by the scene, so there is nothing to click there and a
        // pointer in it is lost from the real screens. Whenever it strays in, it is carried across to the
        // monitor on the far side, or put back if there is none. That works wherever Windows has placed the
        // glasses among the monitors, including between two of them.
        bool guideCursor = false;
        Point lastOutside = Cursor.Position;
        void PlanCursor() => guideCursor = fullScreen && !direct && !gameMode && !args.Contains("--free-cursor") && sources.Count > 0;
        planCursor = PlanCursor;
        PlanCursor();
        var cursorTimer = new System.Windows.Forms.Timer(parts) { Interval = 10 };
        int cursorTicks = 0;
        cursorTimer.Tick += (_, _) =>
        {
            LookTick(++cursorTicks % 5 == 0);
            Point at = Cursor.Position;
            if (!guideCursor || !area.Contains(at))
            {
                lastOutside = at;
                return;
            }
            PlacePointer(DesktopPath.Redirect(at, lastOutside, area, sources.Select(d => d.Bounds).ToList()));
        };
        cursorTimer.Start();

        static string Signature(IEnumerable<DisplayInfo> all) =>
            string.Join("|", all.Select(d => $"{d.Id}@{d.Bounds}"));
        string seen = Signature(displays);
        var displayTimer = new System.Windows.Forms.Timer(parts) { Interval = 2000 };
        displayTimer.Tick += (_, _) =>
        {
            List<DisplayInfo> now = Displays.List();
            if (direct ? !directOut!.StillConnected : fullScreen && !gameMode && !now.Any(d => d.Id == targetId))
            {
                // The glasses are gone: end this session; the tray takes over until they are back.
                s_unplugged = true;
                displayTimer.Stop();
                window.Close();
                return;
            }
            if (fullScreen && !direct && now.FirstOrDefault(d => d.Id == targetId) is { Mirrored: true })
            {
                // Windows switched to Duplicate (it can, when the glasses change mode and look like a new monitor):
                // the scene would cover the PC's own screen. Step back and ask to Extend again.
                Log.Line("Windows is now duplicating the PC's screen onto the glasses; pausing until it extends again.");
                s_unplugged = true;
                displayTimer.Stop();
                window.Close();
                return;
            }
            string signature = Signature(now);
            if (signature == seen) return;
            seen = signature;

            // Windows can move the glasses among the monitors at any time (Display settings, or a monitor
            // coming or going). The scene and the rule that keeps the pointer out of it have to move along:
            // left where they were, they blocked the pointer from whichever monitor took that place.
            if (fullScreen && !direct && !gameMode && now.FirstOrDefault(d => d.Id == targetId) is { } resized && resized.Bounds.Size != area.Size)
            {
                Log.Line($"The glasses changed to {resized.Bounds.Width}x{resized.Bounds.Height} (their ultrawide, say); starting the scene again at that size.");
                s_unplugged = true;
                displayTimer.Stop();
                window.Close();
                return;
            }
            if (fullScreen && now.FirstOrDefault(d => d.Id == targetId) is { } glassesNow && glassesNow.Bounds != area)
            {
                area = glassesNow.Bounds;
                if (!gameMode && window.Bounds != area) window.Bounds = area;
                lastOutside = Cursor.Position;
                Log.Line($"The glasses are now at {area.X},{area.Y} on the desktop; the scene moved with them.");
            }

            sources = SourcesOf(now);
            bool Connected(string? id) => id is not null && sources.Any(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

            // The driver rebuilds all its monitors when their number changes, so wait until Windows shows as
            // many as the driver says before tidying up; in between, monitors come and go.
            int? virtualCount = VirtualMonitors.Installed ? VirtualMonitors.Count() : null;
            bool settled = virtualCount is null || sources.Count(VirtualMonitors.IsVirtual) == virtualCount;
            if (settled)
            {
                if (removing is { } gone && layout.Find(gone) is { } goneSpec)
                {
                    // The driver always drops its last monitor, which may not be the one that was picked. If the
                    // picked screen's monitor survived, hand it to the screen whose monitor went instead, so the
                    // screens that stay keep their places.
                    ScreenSpec? orphan = layout.Screens.FirstOrDefault(s =>
                        s.Id != gone && VirtualMonitors.IsVirtualId(s.DisplayName) && !Connected(s.DisplayName));
                    if (orphan is not null && Connected(goneSpec.DisplayName))
                        layout = layout.With(orphan with { Source = goneSpec.Source });
                    layout = layout.Remove(gone);
                }
                removing = null;
            }

            // A screen whose virtual monitor is away (game mode, another profile) keeps its place and waits.
            int before = layout.Screens.Count;
            Layout beforeLayout = layout;
            // While playing, monitors come and go (extra monitors removed, SteamVR starting): nothing is added then.
            // While the extra monitors are being rebuilt, only real monitors are.
            IReadOnlyList<DisplayInfo> addable = gameMode ? [] : settled ? AutoAddable() : AutoAddable().Where(d => !VirtualMonitors.IsVirtual(d)).ToList();
            layout = placeNewAtGaze(beforeLayout, LayoutStore.WithScreensFor(layout, addable, OpticsFor(view)));
            layout = OnCanvas(layout); // a monitor that changed shape still fits on the held picture
            Log.Line($"Monitors changed: {sources.Count} to show, {layout.Screens.Count} screens{(layout.Screens.Count > before ? " (new screen added)" : "")}.");
            LineUpDesktops(now);
            ShowVirtual();
            workspace = workspace.WithLayout(layout);
            PlanCursor();
            settings.SetLayout(layout, sources);
            Touch();
        };
        displayTimer.Start();

        // Pinned windows open and close on their own schedule; look for the missing ones now and then.
        var windowTimer = new System.Windows.Forms.Timer(parts) { Interval = 1500 };
        windowTimer.Tick += (_, _) =>
        {
            IReadOnlyDictionary<string, IntPtr> found = WindowFinder.Resolve(layout, pinned, search: true);
            if (ReferenceEquals(found, pinned)) return;
            pinned = found;
            Publish();
        };
        windowTimer.Start();

        // Virtual monitors start at 800x600, and the driver forgets a monitor's mode whenever it rebuilds its
        // monitors. The app owns their modes (size and refresh are set per screen in the settings window) and
        // puts each one right whenever it drifts: not more often than every ten seconds, and it gives up on a
        // change Windows has refused three times.
        var tuned = new Dictionary<string, (double At, int Refused)>(StringComparer.OrdinalIgnoreCase);
        var sizesAdded = new HashSet<(int, int)>();
        // The extra monitors are lined up on the Windows desktop the way they sit in the room: a screen on your left
        // is to the left of the laptop screen, so the mouse crosses between them the way you would expect. The
        // glasses' own area goes below the laptop screen, out of the way. Done once for each set of monitors, so it
        // never fights Windows, and only for monitors XrShift made.
        void LineUpDesktops(List<DisplayInfo> now)
        {
            if (!fullScreen || direct || gameMode || args.Contains("--keep-modes")) return;
            List<DisplayInfo> extra = now.Where(VirtualMonitors.IsVirtual).ToList();
            DisplayInfo? main = now.FirstOrDefault(d => d.Primary && !d.IsGlasses);
            if (extra.Count == 0 || main is null) return;
            string set = string.Join("|", now.Select(d => d.Id).OrderBy(id => id, StringComparer.OrdinalIgnoreCase));
            if (set == linedUpFor) return;
            linedUpFor = set;

            float YawOf(DisplayInfo d) => layout.Screens.FirstOrDefault(s => string.Equals(s.DisplayName, d.Id, StringComparison.OrdinalIgnoreCase))?.YawDeg ?? -90f;
            float mainYaw = YawOf(main) is var y && y > -90f ? y : 0f;
            var places = new List<(string, int, int)>();
            int left = main.Bounds.Left, right = main.Bounds.Right, top = main.Bounds.Top;
            foreach (DisplayInfo d in extra.Where(d => YawOf(d) > mainYaw).OrderBy(YawOf)) // yaw + is left: nearest first
            {
                left -= d.Bounds.Width;
                places.Add((d.DeviceName, left, top));
            }
            foreach (DisplayInfo d in extra.Where(d => YawOf(d) <= mainYaw).OrderByDescending(YawOf))
            {
                places.Add((d.DeviceName, right, top));
                right += d.Bounds.Width;
            }
            if (target is { IsGlasses: true } && now.FirstOrDefault(d => d.Id == targetId) is { } glassesNow)
                places.Add((glassesNow.DeviceName, main.Bounds.Left, main.Bounds.Bottom));
            bool already = places.All(p => now.FirstOrDefault(d => d.DeviceName == p.Item1) is { } d && d.Bounds.X == p.Item2 && d.Bounds.Y == p.Item3);
            if (already) return;
            Log.Line(DisplayModes.TryPlace(places, out string why)
                ? $"Lined up {extra.Count} extra monitor(s) on the desktop to match the room."
                : $"Could not line up the extra monitors: {why}");
        }

        void TuneVirtualMonitors()
        {
            if (!fullScreen || args.Contains("--keep-modes") || shownOn.RefreshHz < 1) return;
            foreach (DisplayInfo d in sources.Where(VirtualMonitors.IsVirtual))
            {
                // As fast as the glasses refresh, so scrolling and video look as smooth as the glasses allow; 60 Hz
                // if the wearer set the screen to spare the graphics card. The size is the wearer's choice too.
                ScreenSpec? spec = layout.Screens.FirstOrDefault(s => string.Equals(s.DisplayName, d.Id, StringComparison.OrdinalIgnoreCase));
                int hz = spec is { RefreshHz: 60 } ? 60 : (int)Math.Round(shownOn.RefreshHz); // matches the glasses unless set to 60
                (int wantWidth, int wantHeight) = (spec?.PixelWidth ?? 0, spec?.PixelHeight ?? 0);

                if (DisplayModes.Current(d.DeviceName) is not { } current) continue;
                List<DisplayModes.Mode> available = DisplayModes.Available(d.DeviceName);
                if (wantWidth > 0 && !available.Any(m => m.Width == wantWidth && m.Height == wantHeight))
                {
                    // The driver's own list has no ultrawides. Add the size to it, once; it rebuilds its monitors
                    // and this runs again when Windows shows them.
                    if (manageMonitors && sizesAdded.Add((wantWidth, wantHeight)))
                    {
                        LetGoOfVirtualCopies(); // reloading the driver rebuilds every virtual monitor
                        bool added = VirtualMonitors.TryAddSize(wantWidth, wantHeight, out string trouble);
                        Log.Line(added
                            ? $"Asked the virtual monitor driver to offer {wantWidth}x{wantHeight}."
                            : $"Could not add {wantWidth}x{wantHeight} to the virtual monitor driver ({trouble}).");
                        if (added) return;
                    }
                    (wantWidth, wantHeight) = (0, 0);
                }
                if (DisplayModes.Better(current, available, hz, wantWidth, wantHeight) is not { } better) continue;
                string change = $"{d.Id}|{current}|{better}";
                double time = clock.Elapsed.TotalSeconds;
                tuned.TryGetValue(change, out (double At, int Refused) tried);
                if (tried.Refused >= 3 || (tried.At > 0 && time - tried.At < 10)) continue;
                bool done = DisplayModes.TrySet(d.DeviceName, better, out string why);
                tuned[change] = (Math.Max(time, 0.001), done ? 0 : tried.Refused + 1);
                Log.Line(done
                    ? $"Virtual monitor {d.DeviceName}: {current} -> {better}."
                    : $"Virtual monitor {d.DeviceName}: could not set {better} ({why}).");
            }
        }
        TuneVirtualMonitors();
        tuneNow = TuneVirtualMonitors;
        var tuneTimer = new System.Windows.Forms.Timer(parts) { Interval = 3000 };
        tuneTimer.Tick += (_, _) => TuneVirtualMonitors();
        tuneTimer.Start();

        // ---- drawing -------------------------------------------------------------------------------
        double statusAt = 0, lastTime = 0, lastLook = 0;
        var steadier = new Steadier();
        // Stationary at rest: the frame last sent, so an unchanged one can be left out (Presenter.SkipFrame).
        Snapshot? drawnSnapshot = null;
        Quaternion drawnLook = Quaternion.Identity;
        double drawnAt = 0, quietSince = 0;
        long lastFrames = 0, lastSamples = 0;
        float fps = 0, trackHz = 0;

        string workspaceName = workspace.Current.Name; // read by the drawing thread for the status line

        var previewClock = Stopwatch.StartNew();
        double previewAt = 0, ratesAt = 0;
        double previewNow0() => previewClock.Elapsed.TotalSeconds;
        void DrawFrame()
        {
            Snapshot now = shared.Snapshot;
            double time = clock.Elapsed.TotalSeconds;
            bool overlayNow, recenterNow;
            string noticeNow;
            lock (gate)
            {
                noticeNow = time < noticeUntil ? notice : "";
                // Everything hidden: say so, and how to bring it back, for as long as it lasts.
                if (now.Blank && noticeNow.Length == 0) noticeNow = "Screens hidden  ·  open palm, Ctrl+Alt+B or \"Shift, show\" brings them back";
                overlayNow = now.StatusPinned || time < overlayUntil || noticeNow.Length > 0;
                recenterNow = recenter;
                recenter = false;
            }
            if (recenterNow)
            {
                tracker.Recenter();
                shared.FollowYaw = 0;
            }

            bool canvas = shared.HoldHead;
            DisplayOptics optics = canvas ? CanvasOf(now.View, shared.UltraWide) : OpticsOf(now.View);
            scene.Apply(now.Layout, now.Sources, now.Windows, optics);
            bool newPicture = scene.Update();
            scene.RulerVisible = now.View.Ruler;
            scene.OverlayVisible = overlayNow;

            // Look ahead by the whole trip: this app's measured share plus the glasses' own delay.
            float predictMs = MathF.Max(0f, (float)presenter.PoseToScreenMs + now.View.DelayMs);
            HeadPose pose = tracker.HasPose
                ? tracker.GetPose(predictMs / 1000f)
                : new HeadPose(0, 0, 0, Quaternion.Identity);

            if (time >= statusAt)
            {
                double span = Math.Max(time - lastTime, 1e-3);
                long frames = presenter.Frames, samples = link.Parser.SamplesParsed;
                if (lastTime > 0)
                {
                    fps = (float)((frames - lastFrames) / span);
                    trackHz = (float)((samples - lastSamples) / span);
                }
                lastFrames = frames;
                lastSamples = samples;
                lastTime = time;
                statusAt = time + 0.5;

                string tracking = link.State != XrShift.Tracking.LinkState.Connected || trackHz < 1
                    ? "no head tracking"
                    : $"yaw {pose.YawDeg,6:F1}  pitch {pose.PitchDeg,6:F1}  roll {pose.RollDeg,6:F1}";
                if (noticeNow.Length > 0) scene.SetStatus(noticeNow);
                else scene.SetStatus(string.Create(CultureInfo.InvariantCulture,
                    $"{fps:F0} fps   {tracking}   predict {predictMs:F1} ms   view {now.View.FovDeg:F1}°   level {now.View.LevelDeg:F2}°   {workspaceName}{(now.View.LookPointer ? (now.View.LookFollow ? "   pointer follows" : "   look-to-move") : "")}{(now.View.Follow ? "   screens follow" : "")}{(MathF.Abs(now.View.Zoom - 1f) > 0.01f ? $"   zoom {now.View.Zoom * 100:F0}%" : "")}{(now.Blank ? "   screens hidden" : "")}") +
                    (time < 12 ? $"   ·   {recentreKey} recentres" : ""));
            }

            // The sensor-to-display angle was only measured through posture; this is the by-eye correction.
            Quaternion trim = Quaternion.CreateFromYawPitchRoll(0, -now.View.LevelDeg * DegToRad, now.View.RollDeg * DegToRad);
            float dt = (float)Math.Clamp(time - lastLook, 0, 0.1);
            lastLook = time;

            // Screens follow: outside a comfortable zone straight ahead, the screens drift after the head and
            // settle in front of it again; inside it they hold still. Off, they ease back to where they belong.
            float drift = shared.FollowYaw;
            if (now.View.Follow && tracker.HasPose && !canvas)
            {
                const float zone = 28f * DegToRad;
                float off = pose.YawDeg * DegToRad - drift;
                off = MathF.IEEERemainder(off, 2 * MathF.PI);
                if (MathF.Abs(off) > zone) drift += MathF.Sign(off) * (MathF.Abs(off) - zone) * MathF.Min(1f, dt * 2.5f);
            }
            else
            {
                drift -= drift * MathF.Min(1f, dt * 3f);
            }
            shared.FollowYaw = drift;
            // Anti-shake (Follow): the tiny movements of a head at rest are not followed, so the screens sit still.
            steadier.Degrees = canvas ? 0 : now.View.SteadyDeg;
            Quaternion steadyPose = steadier.Step(pose.Orientation, dt);
            Quaternion head = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -drift) * steadyPose * trim;
            // Stationary: the glasses hold the picture still in the room themselves, so XrShift's camera stays put and
            // the screens are drawn flat on that picture. Only things fixed to your view follow where you look on it.
            // The glasses' menu size and distance only change where a look lands on the picture (CanvasGain).
            Quaternion look = canvas ? CanvasLayout.Gaze(head, now.View.CanvasGain) : head;
            if (canvas) head = Quaternion.Identity;
            renderer.LockedLook = canvas && tracker.HasPose ? CanvasLayout.Gaze(pose.Orientation * trim, now.View.CanvasGain) : null;
            scene.SetHands(shared.HandsShown, shared.HandsFrame, shared.HandsPinching, shared.HandsStatus);
            scene.SetMenu(shared.HandsShown || shared.PadMenu ? shared.MenuItems : null, shared.MenuHighlight);
            scene.SetAim(shared.HandsShown && shared.MenuItems is null ? shared.Aim : null);
            scene.SetHome(shared.HomeVisible && !now.Blank, shared.HomeYaw, shared.HomePitch, Interlocked.Exchange(ref shared.HomePicture, null));
            scene.SetBar(false, shared.BarVisible && !now.Blank, shared.BarYaw, shared.BarPitch, Interlocked.Exchange(ref shared.BarPicture, null));
            scene.SetBar(true, shared.CardVisible, shared.CardYaw, shared.CardPitch, Interlocked.Exchange(ref shared.CardPicture, null));
            scene.SetDwell(shared.Dwell);
            scene.SetHud(shared.HudVisible && !now.Blank, Interlocked.Exchange(ref shared.HudPicture, null));
            scene.SetCommands(shared.CommandsVisible, Interlocked.Exchange(ref shared.CommandsPicture, null));

            // Peeking at the keyboard only matters in follow mode: in stationary the glasses keep the picture up in the room.
            scene.Look(look, now.View.Dim, now.Blank, dt, now.View.EasyReading, now.View.PeekDown && !canvas);
            scene.PointToHiddenScreens(look, optics, now.View.EdgeArrows && !canvas); // on the held picture every screen is in reach
            renderer.Stereo = now.View.Wide3D && !shared.UltraWide;

            // Stationary, reading a page that does not change, nothing fixed to your view: the glasses already show
            // exactly this picture, so it is not drawn or sent again. Anything new (a picture from a screen, a look
            // at another spot, a message, a menu) draws at once; and once every half second regardless.
            bool still = canvas && !newPicture && ReferenceEquals(now, drawnSnapshot) && !overlayNow
                && !now.View.Ruler && !shared.HudVisible && !shared.HandsShown && !shared.PadMenu && shared.MenuItems is null
                && !shared.HomeVisible && !shared.BarVisible && !shared.CardVisible && !shared.CommandsVisible && shared.Dwell is null
                && !shared.PreviewWanted && presenter.Recorder is null && !now.Layout.Screens.Any(s => s.Visible && s.FollowsMe)
                && Quaternion.Dot(look, drawnLook) is var d && MathF.Abs(d) > 0.9999996f; // within about 0.1 degree
            if (!still) quietSince = time;
            if (still && time - quietSince > 0.4 && time - drawnAt < 0.5)
            {
                presenter.SkipFrame = true;
                return;
            }
            drawnSnapshot = now;
            drawnLook = look;
            drawnAt = time;
            renderer.Draw(head, optics);

            if (previewNow0() - ratesAt >= 2)
            {
                double rateNow = previewNow0();
                shared.CaptureRates = scene.CaptureRates(rateNow - ratesAt);
                ratesAt = rateNow;
            }

            // The preview in the settings window, five times a second while it is open.
            double previewNow = previewClock.Elapsed.TotalSeconds;
            bool startPreview = shared.PreviewWanted && previewNow - previewAt > 0.2;
            if (startPreview) previewAt = previewNow;
            if (renderer.PreviewStep(startPreview) is { } shot) Interlocked.Exchange(ref shared.Preview, shot)?.Dispose();
        }

        afterPublish = () => workspaceName = workspace.Current.Name;

        Exception? failure = null;
        presenter.Start(DrawFrame, e =>
        {
            failure = e;
            try { window.BeginInvoke(window.Close); } catch (InvalidOperationException) { }
        });

        if (seconds > 0)
        {
            var timer = new System.Windows.Forms.Timer(parts) { Interval = (int)(seconds * 1000) };
            timer.Tick += (_, _) => window.Close();
            timer.Start();
        }
        if (!args.Contains("--no-settings")) ShowSettings();

        window.FormClosing += (_, _) => presenter.Stop();
        try
        {
            CatchWindowErrors();
            Application.Run(window);
        }
        finally
        {
            s_show = null;
            presenter.Stop();
            voice?.Dispose();
        }
        Exception? windowError = s_windowError;

        // ---- shutting down -------------------------------------------------------------------------
        if (clip is { } unfinished)
        {
            presenter.Recorder = null;
            unfinished.Dispose(); // finishes the file with what was recorded
        }
        cursorTimer.Stop();
        handTimer.Stop();
        LetGo(); // never leave the mouse button held down
        displayTimer.Stop();
        ViewWindow.ConfineCursor(null);
        // The virtual monitors are removed by Run once this method has returned, i.e. after every copy of them,
        // the drawing device and the scene's window are gone. Removing them while those were still being torn
        // down froze the whole PC once (2026-11-17): Windows was dismantling monitors that were being let go of.
        s_ownsMonitors = manageMonitors;
        settings.HideOnClose = false;
        tray.Visible = false;
        bool savedNow = dirty;
        Save();
        double total = clock.Elapsed.TotalSeconds;
        cts.Cancel();
        reader.Join(3000);
        s_windowError = null;
        if (windowError is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(windowError);

        failure ??= presenter.Failure;
        if (failure is not null)
        {
            Log.Line($"Drawing stopped: {failure.Message}");
            return 2;
        }
        if (scene.LastProblem is not null) Log.Line(scene.LastProblem);
        Log.Line(perf.Summary);
        Log.Line($"{presenter.Frames} frames in {total:F1} s ({presenter.Frames / Math.Max(total, 1e-3):F0} fps on a {shownOn.RefreshHz:F0} Hz screen), " +
            $"{presenter.SlowFrames} slow, {presenter.DrawMs:F2} ms drawing per frame.");
        (double average, double min, double max, long timed) = presenter.PoseToScreen;
        if (timed > 0)
            Log.Line($"Head pose to screen: {average:F1} ms on average ({min:F1} to {max:F1}) over {timed} frames.");
        // The gyro offset as learned today starts the next run: it drifts least from there.
        if (live && tracker.BiasKnown && (tracker.BiasUpdates > 0 || tracker.WornBiasUpdates >= 600))
        {
            try { TrackingConfig.SaveGyroBias(tracker.GyroBias); } catch (IOException) { }
        }
        Log.Line(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Gyro offset {tracker.GyroBias.Length() * 180 / MathF.PI:F3} deg/s; learned {tracker.BiasUpdates} times at rest and {tracker.WornBiasUpdates} times while worn."));
        Log.Line($"Head tracking {link.Parser.SamplesParsed} samples, last reading {trackHz:F0} Hz. " +
            $"{layout.Screens.Count} screens, {scene.LiveCount} live, {scene.Updates} picture updates.");
        Log.Line($"Ended with glasses delay {view.DelayMs:F1} ms, view angle {view.FovDeg:F1}, level {view.LevelDeg:F2}, lean {view.RollDeg:F2} degrees{(savedNow ? " (saved)" : "")}.");
        return 0;
    }
}
