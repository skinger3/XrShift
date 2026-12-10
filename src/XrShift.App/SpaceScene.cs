using Vortice.Direct3D11;
using XrShift.Scene;
using Panel = XrShift.Scene.Panel;

namespace XrShift.App;

/// <summary>
/// Everything floating around the wearer: one item per screen in the layout, each fed by a live
/// monitor, a live window or a stand-in picture, plus the horizon ruler, crosshair and status line.
/// All of it must be called from the drawing thread.
/// </summary>
internal sealed class SpaceScene : IDisposable
{
    sealed class LiveScreen
    {
        public required ScreenSpec Spec;
        public required SceneItem Item;
        /// <summary>The source whose frames go on this screen, or null when it shows a still picture.</summary>
        public string? Feed;
        /// <summary>What the still picture says, so it is only redrawn when that changes.</summary>
        public string Still = "";
        public Panel? Panel;
        /// <summary>Whether the layout says this screen is drawn (it is visible and has something to show).</summary>
        public bool Shown;
    }

    static readonly long RetryTicks = System.Diagnostics.Stopwatch.Frequency; // one second
    static readonly IReadOnlyDictionary<string, IntPtr> NoWindows = new Dictionary<string, IntPtr>();

    readonly Renderer _renderer;
    readonly bool _live;
    readonly Dictionary<string, LiveScreen> _screens = [];
    // Live copies, by the source they copy ("display:..." or "window:...").
    readonly Dictionary<string, MonitorCapture> _captures = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, System.Drawing.Size> _captureSizes = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Rectangle> _captureBounds = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, long> _refused = new(StringComparer.OrdinalIgnoreCase); // source -> when it was last refused
    readonly SceneItem _ruler, _crosshair, _status, _hands, _menu, _edges, _ray, _cursor, _home, _bar, _card, _dwell, _hud, _commands;
    int _dwellLook = -1;
    int _cursorLook = -1;
    string _edgesShown = "";
    string _menuShown = "";
    HandFrame? _handsShown;
    bool _handsPinch;
    Layout? _layout;
    IReadOnlyList<DisplayInfo>? _displays;
    IReadOnlyDictionary<string, IntPtr> _windows = NoWindows;
    readonly Dictionary<string, long> _framesSeen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// New pictures per second from each copied screen since the last call, e.g. "copies 60, 58, 4/s".
    /// A copy far below its screen's rate is a screen that is really updating that slowly in Windows.
    /// Call on the drawing thread only.
    /// </summary>
    public string CaptureRates(double seconds)
    {
        if (_captures.Count == 0 || seconds <= 0) return "";
        var rates = new List<string>();
        foreach ((string source, MonitorCapture capture) in _captures)
        {
            long frames = capture.Frames;
            long before = _framesSeen.GetValueOrDefault(source, frames);
            _framesSeen[source] = frames;
            long delta = frames >= before ? frames - before : frames; // a copy started afresh counts from zero
            rates.Add((delta / seconds).ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
        }
        return $"copies {string.Join(", ", rates)}/s";
    }
    DisplayOptics? _optics;
    string _statusText = "";

    /// <summary>Monitors and windows that are being shown live right now.</summary>
    public int LiveCount => _captures.Count;
    /// <summary>Screen pictures brought up to date since start.</summary>
    public long Updates { get; private set; }
    /// <summary>The last reason something could not be shown, for the log.</summary>
    public string? LastProblem { get; private set; }

    /// <param name="live">False to draw stand-in pictures instead of copying monitors and windows (for test frames).</param>
    public SpaceScene(Renderer renderer, bool live)
    {
        _renderer = renderer;
        _live = live;

        // Horizon ruler: a band all the way round, far behind the screens.
        const float radius = 10f;
        float degreesTall = Pictures.RulerHeight / (Pictures.RulerWidth / 360f);
        float height = 2f * radius * MathF.Tan(degreesTall / 2f * MathF.PI / 180f);
        using (Bitmap ruler = Pictures.Ruler())
            _ruler = renderer.Add(PanelMesh.Build(Panel.Ring(radius, height)), ruler, distance: radius);

        using (Bitmap cross = Pictures.Crosshair())
            _crosshair = renderer.Add(PanelMesh.HeadLocked(0, 0, 1.2f, 1.2f), cross, headLocked: true);

        // Gesture mode: a small view of the hands, low on the right.
        using (Bitmap handsPicture = Pictures.Hands([], false, ""))
            _hands = renderer.Add(PanelMesh.HeadLocked(17f, -7.5f, 12f, 9f), handsPicture, headLocked: true);
        _hands.Visible = false;

        // Arrows along the edges of the view pointing to screens that are out of sight, with their names.
        using (Bitmap edgesPicture = Pictures.Edges([]))
            _edges = renderer.Add(PanelMesh.HeadLocked(0, 0, 44f, 44f * Pictures.EdgesHeight / Pictures.EdgesWidth), edgesPicture, headLocked: true);
        _edges.Visible = false;

        // The hand quick menu, in the middle of the view.
        using (Bitmap menuPicture = Pictures.Menu([], -1))
            _menu = renderer.Add(PanelMesh.HeadLocked(0, 2f, 36f, 36f * Pictures.MenuHeight / Pictures.MenuWidth), menuPicture, headLocked: true);
        _menu.Visible = false;

        // XR Home's launcher panel, standing in the room where it was called up (see SetHome).
        _home = renderer.Add(PanelMesh.HeadLocked(0, 0, HomePanel.WidthDeg, HomePanel.HeightDeg, HomePanel.Distance),
            HomePanel.PictureWidth, HomePanel.PictureHeight, distance: HomePanel.Distance, mips: true);
        _home.Visible = false;

        // The controls under a screen and the start card: panels of buttons standing in the room (see SetBar).
        var toolbar = new ButtonBar(ButtonBar.ScreenRows, ButtonBar.ScreenBarWidthDeg, ButtonBar.ScreenBarRowDeg, 0, 0);
        _bar = renderer.Add(PanelMesh.HeadLocked(0, 0, toolbar.WidthDeg, toolbar.HeightDeg, 1.3f), toolbar.PictureWidth, toolbar.PictureHeight, distance: 1.3f, mips: true);
        _bar.Visible = false;
        ButtonBar startCard = ButtonBar.StartCard(0, 0);
        _card = renderer.Add(PanelMesh.HeadLocked(0, 0, startCard.WidthDeg, startCard.HeightDeg, 1.4f), startCard.PictureWidth, startCard.PictureHeight, distance: 1.4f, mips: true);
        _card.Visible = false;
        // Look to click's mark where you look.
        using (Bitmap dwell = Pictures.Dwell(LookPhase.Idle, 0))
            _dwell = renderer.Add(PanelMesh.HeadLocked(0, 0, 1.6f, 1.6f), dwell, distance: 0.38f);
        _dwell.Visible = false;

        // A hand's ray and the ring where it lands: placed in the room every frame (see SetAim).
        using (Bitmap ring = Pictures.Ring(0, false))
            _cursor = renderer.Add(PanelMesh.HeadLocked(0, 0, 1.8f, 1.8f), ring, distance: 0.4f);
        _cursor.Visible = false;
        using (Bitmap strip = Pictures.RayStrip())
            _ray = renderer.Add(new Mesh(
            [
                new MeshVertex(new System.Numerics.Vector3(-0.5f, 0, 0), new System.Numerics.Vector2(0, 0)),
                new MeshVertex(new System.Numerics.Vector3(-0.5f, 0, -1), new System.Numerics.Vector2(0, 1)),
                new MeshVertex(new System.Numerics.Vector3(0.5f, 0, 0), new System.Numerics.Vector2(1, 0)),
                new MeshVertex(new System.Numerics.Vector3(0.5f, 0, -1), new System.Numerics.Vector2(1, 1)),
            ],
            [0, 1, 2, 2, 1, 3]), strip, distance: 0.45f);
        _ray.Visible = false;

        // The heads-up display: a see-through layer over nearly the whole view, its panels in the corners. Drawn over the
        // room without a depth test, and first of the things fixed to the view, so the menu, pointer and commands box draw over it.
        using (Bitmap hud = new Bitmap(Pictures.HudWidth, Pictures.HudHeight))
            _hud = renderer.Add(PanelMesh.HeadLocked(0, 0, HudDegreesWide, HudDegreesWide * Pictures.HudHeight / Pictures.HudWidth, 1f), hud, headLocked: true, distance: 5f);
        _hud.Visible = false;
        _hud.Overlay = true;
        // The commands box, in the middle of the view.
        using (Bitmap commands = new Bitmap(Pictures.CommandsWidth, Pictures.CommandsHeight))
            _commands = renderer.Add(PanelMesh.HeadLocked(0, 0, 38f, 38f * Pictures.CommandsHeight / Pictures.CommandsWidth, 1.2f), commands, headLocked: true, distance: 1.2f);
        _commands.Visible = false;

        const float statusDegreesWide = 26f;
        using (Bitmap status = Pictures.Status(""))
            _status = renderer.Add(
                PanelMesh.HeadLocked(0, -12.3f, statusDegreesWide, statusDegreesWide * Pictures.StatusHeight / Pictures.StatusWidth),
                status, headLocked: true);
    }

    /// <summary>How often the glasses refresh: each screen's picture is copied that often (see Apply).</summary>
    public int GlassesHz { get; set; } = 60;

    public bool OverlayVisible
    {
        get => _status.Visible;
        set => _status.Visible = _crosshair.Visible = value;
    }

    public bool RulerVisible
    {
        get => _ruler.Visible;
        set => _ruler.Visible = value;
    }

    /// <summary>Shows the hand quick menu with one button lit, or hides it (items null). Drawing thread only.</summary>
    public void SetMenu(IReadOnlyList<string>? items, int highlight)
    {
        _menu.Visible = items is not null;
        if (items is null) return;
        string key = string.Join("|", items) + "#" + highlight;
        if (key == _menuShown) return;
        _menuShown = key;
        using Bitmap picture = Pictures.Menu(items, highlight);
        _renderer.SetPicture(_menu, picture);
    }

    /// <summary>Shows or hides the hand view and brings it up to date with the latest camera frame. Drawing thread only.</summary>
    public void SetHands(bool show, HandFrame? frame, bool pinching, string status)
    {
        _hands.Visible = show;
        if (!show || (ReferenceEquals(frame, _handsShown) && pinching == _handsPinch && frame is not null)) return;
        _handsShown = frame;
        _handsPinch = pinching;
        IReadOnlyList<System.Numerics.Vector3[]> points = frame is { Camera: true } ? frame.Hands.Select(h => h.Points).ToList() : [];
        using Bitmap picture = Pictures.Hands(points, pinching, status);
        _renderer.SetPicture(_hands, picture);
    }

    /// <summary>Shows XR Home's panel facing the given room direction, with a new picture if one is given (it is disposed here). Drawing thread only.</summary>
    public void SetHome(bool visible, float yawDeg, float pitchDeg, Bitmap? picture)
    {
        if (picture is not null)
        {
            _renderer.SetPicture(_home, picture);
            picture.Dispose();
        }
        _home.Visible = visible;
        if (visible) _home.Model = System.Numerics.Matrix4x4.CreateFromYawPitchRoll(yawDeg * MathF.PI / 180f, pitchDeg * MathF.PI / 180f, 0);
    }

    /// <summary>Shows the controls bar (card false) or the start card facing a room direction, with a new picture if one is given (disposed here). Drawing thread only.</summary>
    public void SetBar(bool card, bool visible, float yawDeg, float pitchDeg, Bitmap? picture)
    {
        SceneItem item = card ? _card : _bar;
        if (picture is not null)
        {
            _renderer.SetPicture(item, picture);
            picture.Dispose();
        }
        item.Visible = visible;
        if (visible) item.Model = System.Numerics.Matrix4x4.CreateFromYawPitchRoll(yawDeg * MathF.PI / 180f, pitchDeg * MathF.PI / 180f, 0);
    }

    /// <summary>Shows look to click's mark where you look, or hides it (null). Drawing thread only.</summary>
    public void SetDwell(DwellView? dwell)
    {
        _dwell.Visible = dwell is not null;
        if (dwell is null) return;
        System.Numerics.Vector3 to = System.Numerics.Vector3.Normalize(dwell.Direction);
        System.Numerics.Vector3 up = MathF.Abs(to.Y) > 0.98f ? System.Numerics.Vector3.UnitZ : System.Numerics.Vector3.UnitY;
        _dwell.Model = System.Numerics.Matrix4x4.CreateWorld(System.Numerics.Vector3.Zero, to, up);
        int look = (int)dwell.Phase * 100 + (int)MathF.Round(dwell.Progress * 24);
        if (look == _dwellLook) return;
        _dwellLook = look;
        using Bitmap ring = Pictures.Dwell(dwell.Phase, dwell.Progress);
        _renderer.SetPicture(_dwell, ring);
    }

    /// <summary>Shows a hand's ray and the cursor where it lands, or hides them (null). Drawing thread only.</summary>
    public void SetAim(AimView? aim)
    {
        _ray.Visible = _cursor.Visible = aim is not null;
        if (aim is null) return;
        System.Numerics.Vector3 to = System.Numerics.Vector3.Normalize(aim.CursorDirection);
        System.Numerics.Vector3 up = MathF.Abs(to.Y) > 0.98f ? System.Numerics.Vector3.UnitZ : System.Numerics.Vector3.UnitY;
        _cursor.Model = System.Numerics.Matrix4x4.CreateWorld(System.Numerics.Vector3.Zero, to, up);
        int look = (int)MathF.Round(aim.Closeness * 5) + (aim.Grab ? 10 : 0);
        if (look != _cursorLook)
        {
            _cursorLook = look;
            using Bitmap ring = Pictures.Ring(aim.Closeness, aim.Grab);
            _renderer.SetPicture(_cursor, ring);
        }

        // The strip runs from A (near the hand) to B (where it lands), turned to face the eyes.
        System.Numerics.Vector3 a = aim.RayStart, b = aim.RayEnd, along = b - a, middle = (a + b) / 2f;
        if (along.LengthSquared() < 1e-6f) { _ray.Visible = false; return; }
        System.Numerics.Vector3 side = System.Numerics.Vector3.Cross(along, middle);
        if (side.LengthSquared() < 1e-9f) { _ray.Visible = false; return; }
        side = System.Numerics.Vector3.Normalize(side) * 0.006f * MathF.Max(middle.Length(), 0.3f);
        _ray.Model = new System.Numerics.Matrix4x4(
            side.X, side.Y, side.Z, 0,
            0, 0, 0, 0,
            -along.X, -along.Y, -along.Z, 0,
            a.X, a.Y, a.Z, 1);
    }

    /// <summary>How wide the heads-up layer is: a little inside the glasses' 50 degrees, so its corners stay sharp.</summary>
    public const float HudDegreesWide = 44f;

    /// <summary>Shows or hides the commands box, with a new picture if one is given (disposed here). Drawing thread only.</summary>
    public void SetCommands(bool visible, Bitmap? picture)
    {
        if (picture is not null)
        {
            _renderer.SetPicture(_commands, picture);
            picture.Dispose();
        }
        _commands.Visible = visible;
    }

    /// <summary>Shows or hides the heads-up display, with a new picture if one is given (disposed here). Drawing thread only.</summary>
    public void SetHud(bool visible, Bitmap? picture)
    {
        if (picture is not null)
        {
            _renderer.SetPicture(_hud, picture);
            picture.Dispose();
        }
        _hud.Visible = visible;
    }

    public void SetStatus(string text)
    {
        if (text == _statusText) return;
        _statusText = text;
        using Bitmap picture = Pictures.Status(text);
        _renderer.SetPicture(_status, picture);
    }

    /// <summary>
    /// Makes the scene match the layout: adds, moves, resizes and removes screens, and starts or
    /// stops copying monitors and windows. Costs nothing when called again with the same objects.
    /// </summary>
    /// <param name="displays">Monitors that may be shown (never the one the scene itself is on).</param>
    /// <param name="windows">Pinned windows that are open now: source to window handle. Looked up by the caller, off the drawing thread.</param>
    public void Apply(Layout layout, IReadOnlyList<DisplayInfo> displays, IReadOnlyDictionary<string, IntPtr>? windows, DisplayOptics optics)
    {
        windows ??= NoWindows;
        if (ReferenceEquals(layout, _layout) && ReferenceEquals(displays, _displays) && ReferenceEquals(windows, _windows) && optics == _optics) return;
        _layout = layout;
        _displays = displays;
        _windows = windows;
        _optics = optics;

        DisplayInfo? DisplayOf(ScreenSpec spec) =>
            spec.DisplayName is { } id ? displays.FirstOrDefault(d => Same(d.Id, id)) : null;

        // What should be copied live: connected monitors and open windows that a visible screen shows.
        var wanted = new Dictionary<string, ScreenSpec>(StringComparer.OrdinalIgnoreCase);
        foreach (ScreenSpec spec in layout.Screens)
        {
            if (!_live || !spec.Visible) continue;
            if (DisplayOf(spec) is not null || (spec.Window is not null && windows.ContainsKey(spec.Source)))
                wanted[spec.Source] = spec;
        }

        // A copy is tied to one monitor or window as Windows knew it when the copy started. If the monitor has
        // since been rebuilt, moved or resized (virtual monitors are rebuilt whenever their number changes), or
        // the window was closed and opened again, the old copy is stale: drop it and start again.
        foreach (string source in _captures.Keys.ToList())
        {
            MonitorCapture capture = _captures[source];
            bool keep = wanted.TryGetValue(source, out ScreenSpec? spec) && !capture.Closed;
            if (keep && spec!.Window is not null)
            {
                keep = capture.Target == windows[source] && WindowFinder.StillOpen(capture.Target);
            }
            else if (keep)
            {
                DisplayInfo display = DisplayOf(spec!)!;
                keep = _captureBounds[source] == display.Bounds && capture.Target == MonitorCapture.HandleFor(display.Bounds);
            }
            if (keep) continue;
            capture.Dispose();
            _captures.Remove(source);
            _captureSizes.Remove(source);
            _captureBounds.Remove(source);
        }
        foreach (string source in _refused.Keys.Where(k => !wanted.ContainsKey(k)).ToList()) _refused.Remove(source);

        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach ((string source, ScreenSpec spec) in wanted)
        {
            if (_captures.ContainsKey(source)) continue;
            // Windows often refuses something that has only just appeared. Try again after a moment, for as long as it takes.
            if (_refused.TryGetValue(source, out long refusedAt) && now - refusedAt < RetryTicks) continue;
            try
            {
                MonitorCapture capture;
                if (spec.Window is not null)
                {
                    capture = MonitorCapture.OfWindow(_renderer.Device, windows[source]);
                }
                else
                {
                    DisplayInfo display = DisplayOf(spec)!;
                    capture = new MonitorCapture(_renderer.Device, display.Bounds);
                    _captureBounds[source] = display.Bounds;
                }
                _captures[source] = capture;
                _captureSizes[source] = new System.Drawing.Size(capture.Width, capture.Height);
                _refused.Remove(source);
            }
            catch (Exception e)
            {
                _refused[source] = now;
                LastProblem = $"Could not copy {spec.Name}: {e.Message}";
            }
        }

        // Every screen's picture comes as often as the glasses refresh (120 a second at 120 Hz), so scrolling,
        // video and the mouse move as smoothly as the glasses can show; one set to 60 Hz spares the graphics card.
        foreach ((string source, ScreenSpec spec) in wanted)
        {
            if (_captures.TryGetValue(source, out MonitorCapture? running)) running.LimitTo(spec.RefreshHz == 60 ? 60 : Math.Max(60, GlassesHz));
        }

        // Screens.
        foreach (string gone in _screens.Keys.Where(k => layout.Find(k) is null).ToList())
        {
            _renderer.Remove(_screens[gone].Item);
            _screens.Remove(gone);
        }

        foreach (ScreenSpec spec in layout.Screens)
        {
            string? feed = null;
            string still = "";
            int width = 1920, height = 1080;
            bool visible = spec.Visible;

            if (_captures.TryGetValue(spec.Source, out MonitorCapture? capture))
            {
                feed = spec.Source;
                (width, height) = (Math.Max(capture.Width, 16), Math.Max(capture.Height, 16));
            }
            else if (spec.DisplayName is not null)
            {
                DisplayInfo? display = DisplayOf(spec);
                if (display is not null)
                {
                    (width, height) = (display.Bounds.Width, display.Bounds.Height);
                    still = $"{spec.Name}|{(_refused.ContainsKey(spec.Source) ? "waiting for Windows to share this monitor" : display.Label)}|{width}x{height}";
                }
                else
                {
                    // A screen whose monitor is away keeps its place in the layout but is not drawn.
                    visible = false;
                    still = $"{spec.Name}|monitor not connected|{width}x{height}";
                }
            }
            else if (spec.Window is { } window)
            {
                (width, height) = (1280, 720);
                string why = !_live ? $"window of {window.Program}"
                    : _refused.ContainsKey(spec.Source) ? $"waiting for Windows to share {window.Program}"
                    : $"{window.Program} is not open";
                still = $"{spec.Name}|{why}|{width}x{height}";
            }
            else
            {
                still = $"{spec.Name}|test picture|{width}x{height}";
            }

            // A side-by-side 3D video takes the shape of one of its halves.
            Panel panel = spec.ToPanel(spec.SideBySide ? Math.Max(width / 2, 16) : width, height, optics);
            // Shown smaller than life, a picture needs its smaller copies to stay readable; near full size
            // they are never used, and skipping them saves the graphics card work on every update.
            bool mips = spec.Scale < 0.95f;

            if (_screens.TryGetValue(spec.Id, out LiveScreen? before) && before.Item.HeadLocked != spec.FollowsMe)
            {
                // Following you or staying in the room is decided when the screen is made: make it again.
                _renderer.Remove(before.Item);
                _screens.Remove(spec.Id);
            }
            if (!_screens.TryGetValue(spec.Id, out LiveScreen? screen))
            {
                screen = new LiveScreen
                {
                    Spec = spec,
                    Item = _renderer.Add(PanelMesh.Build(panel), width, height, spec.FollowsMe, panel.Distance, mips),
                    Panel = panel,
                };
                _screens[spec.Id] = screen;
            }
            else if (screen.Item.PictureSize.Width != width || screen.Item.PictureSize.Height != height || screen.Item.Mips != mips)
            {
                _renderer.Reshape(screen.Item, PanelMesh.Build(panel), width, height, mips);
                _renderer.SetMesh(screen.Item, PanelMesh.Build(panel), panel.Distance);
                screen.Panel = panel;
                screen.Still = "";
            }
            else if (screen.Panel != panel)
            {
                _renderer.SetMesh(screen.Item, PanelMesh.Build(panel), panel.Distance);
                screen.Panel = panel;
            }

            if (feed is null && screen.Still != still)
            {
                string[] parts = still.Split('|');
                using Bitmap picture = Pictures.Screen(parts[0], parts[1], width, height);
                _renderer.SetPicture(screen.Item, picture);
            }
            screen.Spec = spec;
            screen.Feed = feed;
            screen.Still = feed is null ? still : "";
            screen.Shown = visible;
            screen.Item.Visible = visible && !_blank;
        }
    }

    bool _blank;

    /// <summary>
    /// Once per frame: hides every screen while <paramref name="blank"/> (the glasses show the room through
    /// black), and with <paramref name="dim"/> darkens the screens the wearer is not looking at, fading over
    /// about a tenth of a second so the change is not a flicker at the edges.
    /// </summary>
    public void Look(System.Numerics.Quaternion head, bool dim, bool blank, float seconds, float easyReading = 0, bool peekDown = false)
    {
        _blank = blank;
        foreach (LiveScreen screen in _screens.Values)
        {
            // Reading without glasses: sharper edges and a little more contrast on every screen. A screen in crisp
            // reading mode gets at least a firm amount of both; one in dark reading mode has its pages turned dark.
            bool crisp = screen.Spec.Reading == 2;
            screen.Item.Sharpen = MathF.Max(easyReading * 1.4f, crisp ? 0.8f : 0f);
            screen.Item.Contrast = MathF.Max(1f + easyReading * 0.3f, crisp ? 1.25f : 1f);
            screen.Item.Dark = screen.Spec.Reading == 1;
            screen.Item.SideBySide = screen.Spec.SideBySide;
        }
        System.Numerics.Vector3 gaze = System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ, head);
        LiveScreen? looked = null;
        if (dim)
        {
            foreach (LiveScreen screen in _screens.Values)
            {
                if (!screen.Shown || screen.Spec.FollowsMe || screen.Panel is not { } panel || !panel.TryHit(gaze, out float s, out float t)) continue;
                if (MathF.Abs(s) > 0.5f || MathF.Abs(t) > 0.5f) continue;
                if (looked is null || panel.Distance < looked.Panel!.Distance) looked = screen;
            }
        }
        // Looking down below the screens, at the keyboard or the desk: every screen fades out until you look up
        // again. Not while the gaze is on a screen, so a screen placed low still works.
        float pitch = MathF.Asin(Math.Clamp(gaze.Y, -1f, 1f)) * 180f / MathF.PI;
        if (!peekDown || pitch > PeekLeaveDeg) _peeking = false;
        else if (pitch < PeekEnterDeg && !GazeOnScreen(gaze)) _peeking = true;
        float step = Math.Clamp(seconds * 10f, 0f, 1f);
        foreach (LiveScreen screen in _screens.Values)
        {
            screen.Item.Visible = screen.Shown && !blank;
            float target = _peeking ? 0f : (!dim || looked is null || screen == looked || screen.Spec.FollowsMe ? 1f : DimTo) * screen.Spec.Brightness;
            screen.Item.Tint += (target - screen.Item.Tint) * step;
        }
    }

    /// <summary>
    /// Points the edge arrows at every shown room screen that is out of sight from this head direction. Drawing
    /// thread only; the picture is only redrawn when an arrow moves by more than a few degrees.
    /// </summary>
    public void PointToHiddenScreens(System.Numerics.Quaternion head, DisplayOptics optics, bool show)
    {
        var hints = new List<(float AngleDeg, string Name)>();
        if (show && !_blank && !_peeking)
        {
            var toView = System.Numerics.Quaternion.Conjugate(head);
            float halfX = optics.HorizontalFovDeg / 2f, halfY = optics.VerticalFovDeg / 2f;
            foreach (LiveScreen screen in _screens.Values)
            {
                if (!screen.Shown || screen.Spec.FollowsMe || screen.Panel is not { } panel) continue;
                System.Numerics.Vector3 v = System.Numerics.Vector3.Transform(panel.Centre, toView);
                float across = MathF.Atan2(v.X, -v.Z) * 180f / MathF.PI, up = MathF.Atan2(v.Y, MathF.Sqrt(v.X * v.X + v.Z * v.Z)) * 180f / MathF.PI;
                float halfW = panel.AngularWidthDeg / 2f;
                if (MathF.Abs(across) < halfX + halfW * 0.5f && MathF.Abs(up) < halfY) continue; // at least half in view
                hints.Add((MathF.Atan2(up, across) * 180f / MathF.PI, screen.Spec.Name));
            }
        }
        _edges.Visible = hints.Count > 0;
        string key = string.Join("|", hints.Select(h => $"{MathF.Round(h.AngleDeg / 8f)}:{h.Name}"));
        if (key == _edgesShown) return;
        _edgesShown = key;
        using Bitmap picture = Pictures.Edges(hints);
        _renderer.SetPicture(_edges, picture);
    }

    bool _peeking;
    /// <summary>Head pitch, in degrees, below which the screens fade so you can see your keyboard; and above which they return.</summary>
    const float PeekEnterDeg = -35f, PeekLeaveDeg = -28f;

    bool GazeOnScreen(System.Numerics.Vector3 gaze)
    {
        foreach (LiveScreen screen in _screens.Values)
        {
            if (!screen.Shown || screen.Spec.FollowsMe || screen.Panel is not { } panel || !panel.TryHit(gaze, out float s, out float t)) continue;
            if (MathF.Abs(s) <= 0.55f && MathF.Abs(t) <= 0.55f) return true;
        }
        return false;
    }

    /// <summary>How bright a screen not looked at is, with dimming on.</summary>
    const float DimTo = 0.35f;

    /// <summary>Puts the newest frame of every copied monitor and window onto its screens. Call once per drawn frame. True if anything changed.</summary>
    public bool Update()
    {
        bool any = false, redo = false;

        // Start again any copy Windows has closed, and retry any it refused a moment ago.
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_captures.Values.Any(c => c.Closed) || _refused.Values.Any(at => now - at >= RetryTicks)) redo = true;

        foreach ((string source, MonitorCapture capture) in _captures)
        {
            if (_captureSizes[source] != new System.Drawing.Size(capture.Width, capture.Height))
            {
                // The monitor changed resolution or the window was resized: rebuild its screens at the new shape.
                _captureSizes[source] = new System.Drawing.Size(capture.Width, capture.Height);
                redo = true;
                continue;
            }

            any |= capture.TryTakeLatest(texture =>
            {
                Texture2DDescription d = texture.Description;
                foreach (LiveScreen screen in _screens.Values)
                {
                    if (!Same(screen.Feed, source)) continue;
                    if (d.Width == screen.Item.PictureSize.Width && d.Height == screen.Item.PictureSize.Height)
                        _renderer.SetPicture(screen.Item, texture);
                }
            });
        }

        if (redo && _layout is not null && _displays is not null && _optics is not null)
        {
            Layout layout = _layout;
            _layout = null;
            Apply(layout, _displays, _windows, _optics);
        }
        if (any) Updates++;
        return any;
    }

    public void Dispose()
    {
        foreach (MonitorCapture capture in _captures.Values) capture.Dispose();
        _captures.Clear();
        _captureBounds.Clear();
    }

    static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>What to draw of a hand's ray, in room coordinates seen from the eyes (metres).</summary>
/// <summary>Look to click's mark: the direction looked in (room) and the ring's phase and fill.</summary>
internal sealed record DwellView(System.Numerics.Vector3 Direction, LookPhase Phase, float Progress);

internal sealed record AimView(System.Numerics.Vector3 RayStart, System.Numerics.Vector3 RayEnd, System.Numerics.Vector3 CursorDirection, float Closeness, bool Grab);
