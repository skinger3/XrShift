using System.Runtime.InteropServices;
using XrShift.Scene;

namespace XrShift.App;

/// <summary>
/// XrShift's window on the PC, in five pages chosen from a side menu:
/// Home: the four ways to use the glasses (what each gives and does not), the glasses' state, quick actions.
/// Screens: the room with every screen in it (from above in stationary mode), and the selected screen's settings.
/// Hands, Games, Settings: gestures, plain screen and VR, and fine tuning.
/// Every change applies at once.
/// </summary>
internal sealed class SettingsWindow : Form
{
    sealed record SourceChoice(string Source, string Text)
    {
        public override string ToString() => Text;
    }

    /// <summary>The sizes a virtual monitor can be given. The curve is a starting point for the wide ones.</summary>
    static readonly (string Name, int Width, int Height, float Curve)[] Shapes =
    [
        ("Standard 16:9", 1920, 1080, 0),
        ("Ultrawide 21:9", 2560, 1080, 40),
        ("Super ultrawide 32:9", 3840, 1080, 70),
    ];

    /// <summary>TV sizes people know, in inches across the diagonal.</summary>
    static readonly int[] TvSizes = [24, 32, 43, 55, 65, 75, 100, 150];

    const int Rail = 96, TopBar = 64, InspectorWidth = 380, ViewWidth = 960, WindowHeight = 820;
    const int ContentWidth = ViewWidth + InspectorWidth, PageHeight = WindowHeight - TopBar;
    const float FeetPerMetre = 3.2808f;

    // Frame.
    readonly NavRail _rail = new();
    readonly AuroraPanel _homePage = new(), _handsPage = new(), _gamesPage = new(), _settingsPage = new(), _xrHomePage = new();
    // The XR Home page: the steps to get it going (with what is done already), its own copies of the hand settings,
    // the camera picture, and how to use it.
    readonly Label _xhStep1 = new(), _xhStep2 = new(), _xhStep3 = new();
    readonly PillButton _xhStart = new(), _xhHands = new(), _xhRay = new(), _xhFlip = new(), _xhLook = new(), _xhLight0 = new(), _xhLight1 = new(), _xhLight2 = new(), _xhFront = new();
    readonly PictureBox _xhCamera = new() { SizeMode = PictureBoxSizeMode.Zoom };
    bool _homeOn;
    readonly System.Windows.Forms.Panel _screensPage = new();
    readonly System.Windows.Forms.Panel _profileBar = new();
    readonly PillButton _live = new(), _modeChip = new(), _guide = new();
    string _pageTitle = "Home";

    // Home.
    readonly ModeCard _cardFollow = new(), _cardStationary = new(), _cardPlain = new(), _cardVr = new();
    readonly PillButton _game = new(), _vr = new();
    readonly Label _homeStatus = new();
    readonly WelcomeCard _welcome = new();

    // Screens: the room and its dock.
    readonly SpatialView _space = new();
    // Stationary: the picture the glasses hold still, with the screens laid out on it (replaces the room view).
    readonly CanvasView _canvasView = new();
    int _canvasWidth = 1920, _canvasHeight = 1080;
    readonly List<PillButton> _followPresets = [], _canvasPresets = [];
    readonly List<(string Name, float Degrees, PillButton Pill)> _steadyPills = [];
    // The rows of the Screen tab below the ones that only mean something in the room, moved up in stationary.
    readonly List<Control> _rowsBelow = [];
    bool _rowsShifted;
    readonly PillButton _add = new(), _pin = new(), _remove = new(), _previewButton = new();
    readonly PictureBox _preview = new();
    readonly Label _virtualNote = new(), _hint = new();

    // Screens: the inspector.
    readonly PillButton _tabScreen = new(), _tabRoom = new();
    readonly System.Windows.Forms.Panel _pageScreen = new(), _pageStationary = new(), _pageFollow = new();
    readonly TextBox _name = new();
    readonly PillButton _source = new(), _visible = new(), _follows = new(), _sizes = new(), _shape = new(), _rate = new(), _reading = new(), _sbs = new();
    static readonly string[] ReadingNames = ["Reading: normal", "Reading: dark", "Reading: crisp"];
    readonly SliderRow _side, _height, _size, _depth, _turn, _curve, _tilt, _bright;
    readonly PillButton _pointerOff = new(), _pointerJump = new(), _pointerFollow = new(), _focus = new(), _toGaze = new();
    readonly SliderRow _zoom, _glassesSize, _glassesDistance;
    readonly PillButton _dim = new(), _blank = new(), _place = new(), _recentre = new(), _drift = new();
    readonly PillButton _putHere = new();

    // Hands.
    readonly PillButton _hands = new(), _aimMode = new(), _camFlip = new();
    readonly PillButton _vrSteady = new();
    readonly PillButton _autoPlain = new();
    readonly PillButton _lookClick = new(), _barOn = new(), _lockOn = new(), _lightOff = new(), _lightOn = new(), _lightStrong = new();
    SliderRow? _camFov, _reach;
    readonly Label _handState = new();
    readonly PictureBox _cameraView = new() { SizeMode = PictureBoxSizeMode.Zoom };
    readonly Label _cameraNote = new();
    int _cameraCount = -1;

    // Settings.
    SliderRow _delay = null!, _fov = null!, _level = null!, _roll = null!, _easy = null!; // made on the Settings page
    readonly PillButton _bigger = new();
    readonly PillButton _status = new(), _ruler = new(), _arrows = new(), _arrowsRoom = new(), _arrowsFollow = new(), _peek = new(), _break = new(), _autostart = new(), _quit = new(), _github = new(), _record = new(), _clips = new(), _xrHome = new(),
        _hud = new(), _voice = new(), _pad = new(), _wide3d = new(), _bestGuide = new(), _tour = new();

    readonly List<SourceChoice> _choices = [];
    readonly string _defaultHint, _recentreKey;
    // The HUD page: on/off, a switch per part, a preview, and the voice assistant; and the Commands page.
    readonly AuroraPanel _hudPage = new(), _commandsPage = new();
    readonly PillButton _hudOn = new(), _replies = new(), _voiceHud = new();
    readonly List<(int Flag, PillButton Pill)> _hudPartPills = [];
    readonly HudPreview _hudPreview = new();

    Layout _layout;
    ViewSettings _view;
    IReadOnlyList<DisplayInfo> _sources;
    IReadOnlyList<string> _profiles = [];
    int _activeProfile;
    string? _selected;
    bool _loading, _glassesStationary, _gameOn, _vrOn;

    public event Action<Layout>? LayoutChanged;
    public event Action<ViewSettings>? ViewChanged;
    public event Action<bool>? StatusPinnedChanged;
    public event Action? RecentreRequested;
    public event Action? PlaceRequested;
    /// <summary>The first-run tour in the glasses, again.</summary>
    public event Action? TourRequested;
    public event Action? PutHereRequested;
    public event Action? MouseToGazeRequested;
    /// <summary>Start or stop recording a clip of what the glasses show.</summary>
    public event Action? RecordRequested;
    /// <summary>Into or out of XR Home.</summary>
    public event Action? HomeRequested;
    public event Action? QuitRequested;
    public event Action<int>? ProfileSelected;
    public event Action? ProfileAddRequested;
    public event Action<string>? ProfileRenameRequested;
    public event Action? ProfileRemoveRequested;
    public event Action<bool>? GameModeChanged;
    public event Action<bool>? VrModeChanged;
    /// <summary>The wearer asked for one more real (virtual) monitor.</summary>
    public event Action? MonitorAddRequested;
    /// <summary>The wearer asked to remove the screen with this id, which shows a virtual monitor that would have to go with it.</summary>
    public event Action<string>? MonitorRemoveRequested;
    /// <summary>The wearer hid or showed every screen at once.</summary>
    public event Action<bool>? BlankChanged;
    /// <summary>The wearer picked an open window to float as a screen of its own.</summary>
    public event Action<WindowInfo>? WindowPinRequested;

    /// <summary>The screen chosen in this window, if any.</summary>
    public string? SelectedId => _selected;
    /// <summary>True when a virtual monitor driver is there, so Add can make real monitors instead of stand-in pictures.</summary>
    public bool CanAddMonitors { get; set; }
    /// <summary>While the app runs, the window's close button quits the app (the window itself is closed by the app).</summary>
    public bool HideOnClose { get; set; } = true;

    public SettingsWindow(Layout layout, ViewSettings view, IReadOnlyList<DisplayInfo> sources, string recentreKey)
    {
        _layout = layout;
        _view = view;
        _sources = sources;
        _recentreKey = recentreKey;
        _defaultHint = $"{recentreKey} recentre  ·  Ctrl+Alt+P move a screen  ·  Ctrl+Alt+I HUD  ·  Ctrl+Alt+/ all commands (in the glasses too)\n" +
                       "Ctrl+Alt+L pointer  ·  Ctrl+Alt+PgUp / PgDn zoom  ·  Ctrl+Alt+B hide all\n" +
                       "Ctrl+Alt+G plain screen  ·  Ctrl+Alt+V VR  ·  Ctrl+Alt+Q or X quits";

        Text = "XrShift";
        Icon = AppIcon.Value;
        Font = Ui.Text(9.75f);
        BackColor = Ui.Back;
        ForeColor = Ui.Ink;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(Rail + ContentWidth, WindowHeight);
        DoubleBuffered = true;

        // ---- side menu --------------------------------------------------------------------------
        _rail.SetBounds(0, 0, Rail, WindowHeight);
        _rail.Add("", "Home");
        _rail.Add("", "XR Home");
        _rail.Add("", "Screens");
        _rail.Add("", "Hands");
        _rail.Add("", "Games");
        _rail.Add("", "HUD");
        _rail.Add("", "Commands");
        _rail.Add("", "Settings");
        _rail.Selected += i => ShowSection(i);
        Controls.Add(_rail);

        // ---- top bar: page title (painted), profiles, glasses mode, live numbers, guide ----------
        _profileBar.SetBounds(Rail + 190, 15, 560, 34);
        _profileBar.BackColor = Ui.Back;
        Controls.Add(_profileBar);
        Place(_modeChip, this, "", Rail + ContentWidth - 16 - 40 - 8 - 150 - 8 - 168, 15, 168, 34, PillButton.Looks.Ghost,
            "Which way the glasses are working now. Follow and stationary are switched with the button on the glasses; XrShift notices by itself.");
        _modeChip.Cursor = Cursors.Default;
        _modeChip.TabStop = false;
        _modeChip.Click += (_, _) => ShowSection(0);
        Place(_live, this, "starting", Rail + ContentWidth - 16 - 40 - 8 - 150, 15, 150, 34, PillButton.Looks.Ghost,
            "Frames per second in the glasses, and how long a frame takes from reading your head to reaching the glasses.");
        _live.Font = Ui.Mono(9.5f);
        _live.TabStop = false;
        _live.Cursor = Cursors.Default;
        Place(_guide, this, "?", Rail + ContentWidth - 16 - 40, 15, 40, 34, PillButton.Looks.Ghost, "The short guide: the modes and how to add screens.");
        _guide.Click += (_, _) => { ShowSection(0); _welcome.Visible = true; _welcome.BringToFront(); };

        foreach (Control page in new Control[] { _homePage, _xrHomePage, _screensPage, _handsPage, _gamesPage, _hudPage, _commandsPage, _settingsPage })
        {
            page.SetBounds(Rail, TopBar, ContentWidth, PageHeight);
            page.Visible = false;
            Controls.Add(page);
        }

        BuildHome();
        BuildXrHome();

        // ---- Screens: the room ---------------------------------------------------------------------
        _screensPage.BackColor = Ui.Inspector;
        _space.SetBounds(0, 0, ViewWidth, PageHeight);
        _space.Font = Font;
        _space.Picked += id => { if (_selected != id) { _selected = id; Refill(); } };
        _space.Moved += (id, yaw, pitch) =>
        {
            if (_selected != id) { _selected = id; Refill(); }
            Change(s => s with { YawDeg = yaw, PitchDeg = pitch });
            Quietly(() => { if (_side is not null) _side.Value = -yaw; if (_height is not null) _height.Value = pitch; });
        };
        _space.Resized += (id, scale) =>
        {
            if (_selected != id) { _selected = id; Refill(); }
            Change(s => s with { Scale = scale });
            LoadSelected();
        };
        _space.HintWanted += h => _hint.Text = h;
        _space.MouseLeave += (_, _) => _hint.Text = _defaultHint;
        _screensPage.Controls.Add(_space);

        // Stationary mode: the picture the glasses hold still, drawn flat with the screens on it.
        _canvasView.SetBounds(0, 0, ViewWidth, PageHeight - 64);
        _canvasView.Font = Font;
        _canvasView.Visible = false;
        _canvasView.Picked += id => { if (_selected != id) { _selected = id; Refill(); } };
        _canvasView.Placed += (id, yaw, pitch, scale) =>
        {
            if (_selected != id) { _selected = id; Refill(); }
            Change(s => s with { YawDeg = yaw, PitchDeg = pitch, Scale = scale, Visible = true });
            LoadSelected();
        };
        _canvasView.ShowRequested += id =>
        {
            _selected = id;
            if (_layout.Find(id) is { } spec)
            {
                (int w, int h) = PictureSize(spec);
                CanvasLayout.Box whole = CanvasLayout.Whole(Optics);
                float fit = MathF.Min(whole.W / w, whole.H / h) * 0.5f; // half the picture, in the middle, to be placed
                Change(s => CanvasLayout.Within(s with { Visible = true, Scale = MathF.Min(s.Scale, fit), YawDeg = 0, PitchDeg = 0 }, w, h, Optics));
            }
            Refill();
        };
        _canvasView.HintWanted += h => _hint.Text = h;
        _canvasView.MouseLeave += (_, _) => _hint.Text = _defaultHint;
        _space.Controls.Add(_canvasView);

        int dockY = PageHeight - 50;
        Place(_add, _space, "+  Add monitor", 16, dockY, 138, 36, PillButton.Looks.Accent, "");
        _add.MouseEnter += (_, _) => _hint.Text = CanAddMonitors || VirtualMonitors.Installed
            ? "Adds a real extra monitor to Windows and puts it in the room. Drag windows onto it like any monitor. Hold Shift for a test picture instead."
            : "Extra monitors need a free display driver. Click to set it up, or add a test picture.";
        _add.Click += (_, _) =>
        {
            if ((CanAddMonitors || VirtualMonitors.Installed) && (ModifierKeys & Keys.Shift) == 0) MonitorAddRequested?.Invoke();
            else ShowNoMonitorMenu();
        };
        Place(_pin, _space, "Pin a window", 160, dockY, 126, 36, PillButton.Looks.Solid,
            "Floats one window (Teams, a browser, your work desktop...) as a screen of its own. It costs Windows nothing.");
        _pin.Click += (_, _) => ShowWindowMenu();
        Place(_remove, _space, "Remove", 292, dockY, 92, 36, PillButton.Looks.Ghost,
            "Removes the selected screen. An extra monitor goes from Windows too. A real monitor can only be hidden.");
        _remove.Click += (_, _) => RemoveSelected();
        Place(_previewButton, _space, "Glasses view", 390, dockY, 120, 36, PillButton.Looks.Solid,
            "Shows a live picture of what the glasses show, top right of the room.");
        _previewButton.Click += (_, _) =>
        {
            _previewButton.On = !_previewButton.On;
            _preview.Visible = _previewButton.On;
            if (!_previewButton.On) { _preview.Image?.Dispose(); _preview.Image = null; }
        };
        _preview.SetBounds(ViewWidth - 16 - 416, 56, 416, 234);
        _preview.SizeMode = PictureBoxSizeMode.Zoom;
        _preview.BackColor = Color.Black;
        _preview.BorderStyle = BorderStyle.FixedSingle;
        _preview.Visible = false;
        _space.Controls.Add(_preview);
        _preview.BringToFront();
        _virtualNote.SetBounds(16, dockY - 24, 300, 20);
        _virtualNote.ForeColor = Ui.Faint;
        _virtualNote.BackColor = Ui.RoomFloor;
        _virtualNote.Font = Ui.Mono(8.5f);
        _virtualNote.Visible = false;

        int px = ViewWidth - 16 - 6 * 68 + 6;
        // Stationary: ways to share the held picture, like the window layouts of a headset or a desktop.
        int cx = 16 + 132 + 6 + 126 + 6 + 92 + 6 + 120 + 18;
        foreach ((string text, CanvasPreset preset, int width, string hint) in new[]
        {
            ("One", CanvasPreset.One, 56, "One screen as big as the picture. The others are hidden (click them under the picture to bring one back)."),
            ("Side by side", CanvasPreset.Two, 104, "Two screens, half the picture each. In the glasses' UltraWide mode each one is full size."),
            ("Three", CanvasPreset.Three, 62, "Three screens side by side, the selected one in the middle."),
            ("Main + 2", CanvasPreset.MainAndSide, 82, "The selected screen big on the left, two more stacked on the right."),
            ("Grid", CanvasPreset.Grid, 56, "Four screens, two above two."),
        })
        {
            var button = new PillButton();
            Place(button, _space, text, cx, dockY, width, 36, PillButton.Looks.Ghost, hint + " Ctrl+Alt+T goes through these in the glasses.");
            button.Click += (_, _) => ArrangeCanvas(preset);
            button.Visible = false;
            _canvasPresets.Add(button);
            cx += width + 6;
        }
        foreach ((string text, Arrangement how, string hint) in new[]
        {
            ("Row", Arrangement.Row, "All shown screens side by side at eye level."),
            ("Curve", Arrangement.Curve, "Side by side and wrapped around you: one long curved band."),
            ("2 rows", Arrangement.TwoRows, "One row at eye level, the rest in a row above."),
            ("Focus", Arrangement.Focus, "The selected screen straight ahead at full size, the others smaller beside it."),
            ("Cinema", Arrangement.Cinema, "The selected screen big and gently curved straight ahead; the others are hidden (show them again on the Screen tab)."),
            ("Room", Arrangement.Room, "The selected screen in front of you and one on each side, all full size: turn to each. The others are hidden. A calm start."),
        })
        {
            var preset = new PillButton();
            Place(preset, _space, text, px, dockY, 62, 36, PillButton.Looks.Ghost, hint + " It rearranges this profile; to keep the old one, make a copy first with +.");
            preset.Click += (_, _) => Arrange(how);
            _followPresets.Add(preset);
            px += 68;
        }

        // ---- Screens: the inspector ------------------------------------------------------------------
        var inspector = new System.Windows.Forms.Panel { BackColor = Ui.Inspector };
        inspector.SetBounds(ViewWidth, 0, InspectorWidth, PageHeight);
        _screensPage.Controls.Add(inspector);
        Place(_tabScreen, inspector, "Screen", 12, 10, 120, 36, PillButton.Looks.Tab, "The selected screen: where it is, how big, what it shows.");
        _tabScreen.Font = Ui.Text(10.5f, bold: true);
        _tabScreen.Click += (_, _) => ShowInspector(_pageScreen);
        Place(_tabRoom, inspector, "Follow options", 136, 10, 170, 36, PillButton.Looks.Tab, "Options for the way the glasses are working now.");
        _tabRoom.Font = Ui.Text(10.5f, bold: true);
        _tabRoom.Click += (_, _) => ShowInspector(_glassesStationary ? _pageStationary : _pageFollow);
        foreach (System.Windows.Forms.Panel page in new[] { _pageScreen, _pageStationary, _pageFollow })
        {
            page.SetBounds(0, 54, InspectorWidth, 560);
            page.BackColor = Ui.Inspector;
            inspector.Controls.Add(page);
        }
        _hint.SetBounds(20, PageHeight - 120, InspectorWidth - 36, 108);
        _hint.ForeColor = Ui.Muted;
        _hint.BackColor = Ui.Inspector;
        _hint.Font = Ui.Text(8.75f);
        _hint.Text = _defaultHint;
        inspector.Controls.Add(_hint);
        inspector.Paint += (_, e) =>
        {
            using var rule = new Pen(Ui.Line);
            e.Graphics.DrawLine(rule, 0, 0, 0, inspector.Height);
            float d = DeviceDpi / 96f;
            e.Graphics.DrawLine(rule, 20 * d, _hint.Top - 10 * d, inspector.Width - 20 * d, _hint.Top - 10 * d);
        };

        // The selected screen.
        _name.SetBounds(20, 4, InspectorWidth - 40, 34);
        _name.BackColor = Ui.Inspector;
        _name.ForeColor = Ui.Ink;
        _name.BorderStyle = BorderStyle.None;
        _name.Font = Ui.Display(16f);
        _name.TextChanged += (_, _) => Change(s => s with { Name = _name.Text });
        _pageScreen.Controls.Add(_name);
        Place(_source, _pageScreen, "", 20, 42, InspectorWidth - 40, 32, PillButton.Looks.Solid,
            "What this screen shows: a monitor, a pinned window or a test picture. Click to change it.");
        _source.Click += (_, _) => ShowSourceMenu();
        int y = 84;
        _side = Slider(_pageScreen, "Left / right", -180, 180, 1, 0, 0, "°", true,
            "Where the screen sits around you. 0 is straight ahead, 90 is to your right, -90 to your left. Or drag it in the room.", ref y, v => Change(s => s with { YawDeg = -v }));
        _height = Slider(_pageScreen, "Down / up", -60, 60, 1, 0, 0, "°", true,
            "How far above or below eye level the screen sits.", ref y, v => Change(s => s with { PitchDeg = v }));
        _size = Slider(_pageScreen, "Size", 10, 300, 1, 55, 0, " in", false,
            "Its size across the diagonal, like a TV. The Sizes button has the common ones.", ref y, v => ChangeSize(v));
        _depth = Slider(_pageScreen, "Distance", 2, 29.5f, 0.5f, 6.5f, 1, " ft", false,
            "How far away it is, in feet and meters. It keeps its real size, so further away looks smaller, as a real screen would. " +
            "This is XrShift's own screen, not the glasses' menu setting.", ref y,
            v => Change(s => s.AtDistanceKeepingSize(v / FeetPerMetre)), text: v => string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{v:F1} ft  {v / FeetPerMetre:F1} m"), valueWidth: 112);
        _turn = Slider(_pageScreen, "Turn", -75, 75, 1, 0, 0, "°", true,
            "Turns the screen to face left or right, like a TV flat on a side wall. 0 faces you. Flat screens only.", ref y, v => Change(s => s with { TurnDeg = v }));
        _curve = Slider(_pageScreen, "Curve", 0, 120, 1, 0, 0, "°", false,
            "Wraps the screen around you. 0 is flat.", ref y, v => Change(s => s with { CurveDeg = v }));
        _tilt = Slider(_pageScreen, "Tilt", -30, 30, 0.5f, 0, 1, "°", true,
            "Turns the screen clockwise or anticlockwise.", ref y, v => Change(s => s with { TiltDeg = v }));
        _bright = Slider(_pageScreen, "Brightness", 20, 100, 5, 100, 0, " %", false,
            "How bright this screen is in the glasses. Lower it for a screen you only glance at.", ref y, v => Change(s => s with { Brightness = v / 100f }));
        y += 8;
        Place(_visible, _pageScreen, "Shown", 20, y, 104, 32, PillButton.Looks.Solid, "Switch a screen off without losing its place.");
        _visible.Click += (_, _) => Change(s => s with { Visible = !s.Visible });
        Place(_follows, _pageScreen, "Follows me", 130, y, 116, 32, PillButton.Looks.Solid,
            "The screen stays in the same spot of your view as you turn, like a heads-up display: good for a chat or a clock. Off: it stays in the room.");
        _follows.Click += (_, _) => Change(s => s with { FollowsMe = !s.FollowsMe });
        Place(_sizes, _pageScreen, "Sizes  ▾", 252, y, 108, 32, PillButton.Looks.Ghost, "Common TV sizes.");
        _sizes.Click += (_, _) => ShowSizesMenu();
        y += 40;
        Place(_shape, _pageScreen, "Standard 16:9", 20, y, 226, 32, PillButton.Looks.Ghost,
            "For an extra monitor: its shape. An ultrawide is one long desktop for two or three windows side by side.");
        _shape.Click += (_, _) => ShowShapeMenu();
        Place(_rate, _pageScreen, "120 Hz", 252, y, 108, 32, PillButton.Looks.Solid,
            "How often this screen's picture is updated in the glasses. Lit: as often as the glasses refresh (120 Hz in their normal picture), " +
            "for smooth scrolling, video and mouse. Click for 60 Hz: easier on the graphics card, fine for reading.");
        _rate.Click += (_, _) => Change(s => s with { RefreshHz = s.RefreshHz == 60 ? 0 : 60 });
        y += 40;
        Place(_reading, _pageScreen, ReadingNames[0], 20, y, 226, 32, PillButton.Looks.Solid,
            "Reading mode for this screen. Dark turns white pages dark and keeps the colours, easy on the eyes for tickets " +
            "and documents. Crisp makes small text sharper and adds contrast. Click to go through them.");
        _reading.Click += (_, _) => Change(s => s with { Reading = (s.Reading + 1) % 3 });
        Place(_sbs, _pageScreen, "3D video", 252, y, 108, 32, PillButton.Looks.Solid,
            "For a side-by-side 3D movie on this screen: each eye sees its own half. Switch the glasses to their 3D mode " +
            "in their own menu for depth; without it you see the left half, the right shape.");
        _sbs.Click += (_, _) => Change(s => s with { SideBySide = !s.SideBySide });

        // Follow options.
        y = 6;
        Head(_pageFollow, "Look to point", ref y);
        Place(_pointerOff, _pageFollow, "Off", 20, y, 106, 32, PillButton.Looks.Solid, "The mouse pointer moves only by hand.");
        _pointerOff.Click += (_, _) => ChangeView(s => s with { LookPointer = false, LookFollow = false });
        Place(_pointerJump, _pageFollow, "Jump", 132, y, 106, 32, PillButton.Looks.Solid,
            "Look at another screen for a moment and the pointer jumps to the spot you look at. Moving the mouse by hand always wins. Pauses while a game has the mouse.");
        _pointerJump.Click += (_, _) => ChangeView(s => s with { LookPointer = true, LookFollow = false });
        Place(_pointerFollow, _pageFollow, "Follow", 244, y, 116, 32, PillButton.Looks.Solid,
            "The pointer rides the middle of your view: aim with your head, click with the mouse. Pauses while a game has the mouse.");
        _pointerFollow.Click += (_, _) => ChangeView(s => s with { LookPointer = true, LookFollow = true });
        y += 40;
        Place(_focus, _pageFollow, "Keyboard follows", 20, y, 162, 32, PillButton.Looks.Solid,
            "The window the pointer moves to also gets the keyboard, so you can look from a game to your work desktop and type.");
        _focus.Click += (_, _) => ChangeView(s => s with { LookFocus = !s.LookFocus });
        Place(_toGaze, _pageFollow, "Mouse here now", 188, y, 172, 32, PillButton.Looks.Ghost, "Puts the pointer where you are looking, once. Ctrl+Alt+M.");
        _toGaze.Click += (_, _) => MouseToGazeRequested?.Invoke();
        y += 52;
        Head(_pageFollow, "All screens", ref y);
        _zoom = Slider(_pageFollow, "Zoom", ViewSettings.MinZoom * 100, ViewSettings.MaxZoom * 100, 5, 100, 0, " %", false,
            "Every screen bigger or smaller at once, keeping the arrangement. Ctrl+Alt+PgUp / PgDn from anywhere.", ref y,
            v => ChangeView(s => s with { Zoom = v / 100f }));
        y += 6;
        Place(_dim, _pageFollow, "Dim others", 20, y, 106, 32, PillButton.Looks.Solid,
            "Screens you are not looking at go darker, so the one you read stands out.");
        _dim.Click += (_, _) => ChangeView(s => s with { Dim = !s.Dim });
        Place(_blank, _pageFollow, "Hide all", 132, y, 106, 32, PillButton.Looks.Solid, "Hides every screen so you see the room. Ctrl+Alt+B.");
        _blank.Click += (_, _) => { _blank.On = !_blank.On; BlankChanged?.Invoke(_blank.On); };
        Place(_place, _pageFollow, "Pick up", 244, y, 116, 32, PillButton.Looks.Ghost,
            "Picks up the screen you are looking at: turn your head to carry it, then Ctrl+Alt+P to set it down. Ctrl+Alt+P.");
        _place.Click += (_, _) => PlaceRequested?.Invoke();
        y += 40;
        Place(_recentre, _pageFollow, "Recentre", 20, y, 106, 32, PillButton.Looks.Ghost, $"Makes the way you face now straight ahead. {recentreKey}.");
        _recentre.Click += (_, _) => RecentreRequested?.Invoke();
        Place(_drift, _pageFollow, "Drift after me", 132, y, 140, 32, PillButton.Looks.Solid,
            "Turn far away and the screens drift after you, then settle in front again. Off, they stay where you put them.");
        _drift.Click += (_, _) => ChangeView(s => s with { Follow = !s.Follow });
        y += 40;
        Place(_arrowsFollow, _pageFollow, "Arrows to other screens", 20, y, 230, 32, PillButton.Looks.Solid,
            "Arrows at the edge of your view point the way to screens you are not facing. Ctrl+Alt+A.");
        _arrowsFollow.Click += (_, _) => ChangeView(s => s with { EdgeArrows = !s.EdgeArrows });
        y += 40;
        Place(_peek, _pageFollow, "Look down to see keyboard", 20, y, 230, 32, PillButton.Looks.Solid,
            "Look down past your screens, at the keyboard or the desk, and the screens fade away until you look up again. " +
            "Only useful with the glasses' own dimming set to clear (the dimming button on the glasses): XrShift cannot change it.");
        _peek.Click += (_, _) => ChangeView(s => s with { PeekDown = !s.PeekDown });
        y += 46;
        Head(_pageFollow, "Anti-shake", ref y);
        int sx = 20;
        foreach ((string name, float degrees) in ViewSettings.SteadyLevels)
        {
            var pill = new PillButton();
            Place(pill, _pageFollow, name, sx, y, 80, 32, PillButton.Looks.Solid,
                "Smooths away the tiny movements of your head so screens sit still in front of you; a real turn is followed at once. " +
                "Like the glasses' own Stabilizer, which only works in their stationary mode. Medium suits most people.");
            pill.Click += (_, _) => ChangeView(s => s with { SteadyDeg = degrees });
            _steadyPills.Add((name, degrees, pill));
            sx += 86;
        }

        // Stationary options.
        y = 6;
        Head(_pageStationary, "Stationary mode", ref y);
        var about = new Label
        {
            Text = "Your glasses hold one flat picture still in front of you, and your screens sit on it like windows on a " +
                   "monitor: sharp, flat, and they never move by themselves. Arrange them on the left, or in the glasses: " +
                   "Ctrl+Alt+T next layout, Ctrl+Alt+F one screen fills the picture, Ctrl+Alt+P move the screen you look at.",
            ForeColor = Ui.Muted, BackColor = Ui.Inspector, Font = Ui.Text(9f),
        };
        about.SetBounds(20, y, InspectorWidth - 40, 96);
        _pageStationary.Controls.Add(about);
        y += 100;
        Place(_putHere, _pageStationary, "Put it where I look", 20, y, 166, 34, PillButton.Looks.Accent,
            "Moves the selected screen (or the newest) to where you are looking now.");
        _putHere.Click += (_, _) => PutHereRequested?.Invoke();
        var front = new PillButton();
        Place(front, _pageStationary, "Recentre", 194, y, 160, 34, PillButton.Looks.Ghost,
            $"Brings the glasses' picture, with your screens on it, in front of you. {recentreKey}, or hold the glasses' button.");
        front.Click += (_, _) => RecentreRequested?.Invoke();
        y += 48;
        Head(_pageStationary, "Your glasses' own menu", ref y);
        var tips = new Label
        {
            Text = "Double-click the glasses' button, then Spatial Screen:\n" +
                   "•  UltraWide 32:9: two full screens side by side (21:9 and 16:18 work too). XrShift notices it and keeps a layout for each shape.\n" +
                   "•  Stabilizer keeps the picture rock-steady; the glasses turn it on in Anchor by themselves.\n" +
                   "•  Windows must Extend to the glasses, not Duplicate (Win+P).\n" +
                   "•  Text bigger than on the glasses' own desktop? That screen's Windows scale is above 100% (the Screen tab says).",
            ForeColor = Ui.Muted, BackColor = Ui.Inspector, Font = Ui.Text(9f),
        };
        tips.SetBounds(20, y, InspectorWidth - 40, 150);
        _pageStationary.Controls.Add(tips);
        y += 154;
        Head(_pageStationary, "Line up looking and pointing", ref y);
        var match = new Label
        {
            Text = "Only if you changed Screen Size or Distance in the glasses' menu: copy them here so a look or a point lands where you see it. " +
                   "This never resizes your screens; for that, drag a corner or use Size on the Screen tab.",
            ForeColor = Ui.Muted, BackColor = Ui.Inspector, Font = Ui.Text(9f),
        };
        match.SetBounds(20, y, InspectorWidth - 40, 84);
        _pageStationary.Controls.Add(match);
        y += 86;
        _glassesSize = Slider(_pageStationary, "Size", ViewSettings.MinGlassesInches, ViewSettings.MaxGlassesInches, 1, 171, 0, " in", false,
            "The Screen Size in your glasses' own menu (Spatial Screen). One Pro starts at 171 in. Only lines up looking and pointing; nothing on the picture changes.", ref y,
            v => ChangeView(s => s with { GlassesInches = v }));
        _glassesDistance = Slider(_pageStationary, "Distance", ViewSettings.MinGlassesMeters, ViewSettings.MaxGlassesMeters, 0.1f, 4, 1, " m", false,
            "The Screen Distance in your glasses' own menu, in meters. One Pro starts at 4 m.", ref y,
            v => ChangeView(s => s with { GlassesMeters = v }));

        BuildHands();
        BuildGames();
        BuildHud();
        BuildCommands();
        BuildSettings();

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        ShowInspector(_pageScreen);
        ShowSection(0);
        Refill();
        LoadView();
        ShowModes();
    }

    // ---- the pages --------------------------------------------------------------------------------

    void BuildHome()
    {
        var title = new Label { Text = "How do you want to use your glasses?", Font = Ui.Display(20f), ForeColor = Ui.Ink, BackColor = Color.Transparent, AutoSize = true };
        title.Location = new Point(36, 26);
        _homePage.Controls.Add(title);
        var sub = new Label
        {
            Text = "Follow and Stationary are switched with the button on your glasses: XrShift notices by itself. Plain screen and VR are switched here.",
            Font = Ui.Text(10f), ForeColor = Ui.Muted, BackColor = Color.Transparent, AutoSize = true,
        };
        sub.Location = new Point(38, 72);
        _homePage.Controls.Add(sub);

        int w = (ContentWidth - 72 - 3 * 18) / 4, h = 344, top = 112;
        Setup(_cardFollow, "Follow", "", Ui.Accent, 36,
            "XrShift follows your head and keeps your screens all around you.",
            ["Screens in every direction", "Extra monitors and windows", "Look to move the mouse"],
            ["Screens stay put only as you turn", "Hand gestures"],
            "Switch with the button on your glasses.");
        Setup(_cardStationary, "Stationary", "", Ui.Violet, 36 + (w + 18),
            "The glasses hold the picture still; your screens sit on it, sharp and flat.",
            ["Rock steady", "Side by side in UltraWide 32:9", "Hand gestures and quick menu"],
            ["Screens share the glasses' picture"],
            "Switch with the button on your glasses.");
        Setup(_cardPlain, "Plain screen", "", Ui.Warn, 36 + 2 * (w + 18),
            "XrShift steps aside: the glasses are an ordinary monitor.",
            ["Best for games", "Nothing in between"],
            ["No extra screens", "No head tracking"], "");
        Setup(_cardVr, "VR", "", Color.FromArgb(240, 171, 252), 36 + 3 * (w + 18),
            "SteamVR games, seated: the glasses become a headset.",
            ["Look around in games", "Works with a gamepad"],
            ["Leaning or walking", "Motion controllers"], "");

        Place(_game, _cardPlain, "Turn on", 18, h - 56, w - 36, 38, PillButton.Looks.Solid,
            "The glasses become an ordinary extended screen, for a game, say. Extra monitors are removed until you switch it off. Ctrl+Alt+G.");
        _game.Click += (_, _) => GameModeChanged?.Invoke(!_gameOn);
        Place(_vr, _cardVr, "Start VR", 18, h - 56, w - 36, 38, PillButton.Looks.Solid,
            "Starts SteamVR with the glasses as the headset. Put the glasses in Follow first; for depth, switch them to their 3D mode. Ctrl+Alt+V.");
        _vr.Click += (_, _) => VrModeChanged?.Invoke(!_vrOn);
        _ = top;


        // The glasses right now, and things you do often.
        const int quickWidth = 452;
        int statusWidth = ContentWidth - 72 - 18 - quickWidth;
        var status = new Card { Title = "Your glasses now", BackColor = Ui.Inspector };
        status.SetBounds(36, top + h + 22, statusWidth, 216);
        // How the glasses are plugged in: the USB-C port's graphics chip and the picture, with what it means.
        var linkHead = new Label { Text = "USB-C PORT AND PICTURE", Font = Ui.Text(8.5f, true), ForeColor = Ui.Accent, BackColor = Ui.Inspector, AutoSize = true };
        linkHead.Location = new Point(400, 26);
        status.Controls.Add(linkHead);
        _linkText.SetBounds(400, 52, statusWidth - 420, 156);
        _linkText.Font = Ui.Text(9.5f);
        _linkText.ForeColor = Ui.Muted;
        _linkText.BackColor = Ui.Inspector;
        _linkText.Text = "Shows here once the glasses are plugged in: which graphics chip their USB-C port is wired to, and the picture's refresh rate.";
        status.Controls.Add(_linkText);
        _homeStatus.SetBounds(20, 56, 360, 96);
        _homeStatus.Text = "Waiting for the glasses.\nPlug them in, set Windows to Extend (Win+P), and XrShift takes it from there.";
        _homeStatus.Font = Ui.Text(10.5f);
        _homeStatus.ForeColor = Ui.Muted;
        _homeStatus.BackColor = Ui.Inspector;
        status.Controls.Add(_homeStatus);
        // XR Home: a home screen in the room, like the one on XR glasses' own devices.
        Place(_xrHome, status, "Start XR Home", 20, 156, 220, 40, PillButton.Looks.Accent,
            "A home screen in the room with your open windows as tiles: point and pinch one (or look at it and press Ctrl+Alt+Enter) and it comes in front of you. Your usual screens wait in their own profile. Ctrl+Alt+Enter from anywhere.");
        _xrHome.Click += (_, _) => HomeRequested?.Invoke();
        _homePage.Controls.Add(status);

        var quick = new Card { Title = "Quick actions", BackColor = Ui.Inspector };
        quick.SetBounds(36 + statusWidth + 18, top + h + 22, quickWidth, 216);
        _homePage.Controls.Add(quick);
        int qx = 20, qy = 58;
        foreach ((string text, string hint, Action act) in new (string, string, Action)[]
        {
            ("Add a monitor", "Opens the Screens page and adds an extra monitor.", () => { ShowSection(2); _add.PerformClick(); }),
            ("Pin a window", "Opens the Screens page to float a window as a screen.", () => { ShowSection(2); ShowWindowMenu(); }),
            ("Recentre", "Makes the way you face now straight ahead.", () => RecentreRequested?.Invoke()),
            ("Hide all screens", "Hides every screen so you see the room. Click again to bring them back.", () => { _blank.On = !_blank.On; BlankChanged?.Invoke(_blank.On); }),
            ("Glasses view", "Opens the Screens page with a live picture of what the glasses show.", () => { ShowSection(2); if (!_previewButton.On) _previewButton.PerformClick(); }),
            ("Show the guide", "The short guide again.", () => { _welcome.Visible = true; _welcome.BringToFront(); }),
        })
        {
            var b = new PillButton();
            Place(b, quick, text, qx, qy, 200, 40, PillButton.Looks.Solid, hint);
            b.Click += (_, _) => act();
            qx += 212;
            if (qx + 200 > quick.Width - 10) { qx = 20; qy += 50; }
        }

        _welcome.SetBounds((ContentWidth - 600) / 2, 90, 600, 420);
        _welcome.Visible = WelcomeCard.FirstTime;
        _homePage.Controls.Add(_welcome);
        _welcome.BringToFront();

        void Setup(ModeCard card, string name, string glyph, Color colour, int x, string tagline, string[] gets, string[] misses, string howTo)
        {
            card.Text = name;
            card.Glyph = glyph;
            card.LitColour = colour;
            card.Tagline = tagline;
            card.Gets = gets;
            card.Misses = misses;
            card.HowTo = howTo;
            card.BackColor = Ui.Inspector;
            card.SetBounds(x, top, w, h);
            _homePage.Controls.Add(card);
        }
    }

    void BuildXrHome()
    {
        PageTitle(_xrHomePage, "XR Home", "A home screen that floats in your room: open your apps and bring windows in, then steer with your hand or just by looking.");
        int right = 36 + 420 + 18, rw = ContentWidth - right - 36;

        // Getting ready: three steps, each ticked off as it is done.
        var ready = new Card { Title = "Get ready", Subtitle = "Three steps. Each one ticks itself off.", BackColor = Ui.Inspector };
        ready.SetBounds(36, 112, 420, 330);
        int y = 66;
        foreach (Label step in new[] { _xhStep1, _xhStep2, _xhStep3 })
        {
            step.SetBounds(20, y, 380, 62);
            step.BackColor = Ui.Inspector;
            step.Font = Ui.Text(9.5f);
            ready.Controls.Add(step);
            y += 66;
        }
        Place(_xhFront, ready, "Bring it in front of me", 20, y + 4, 185, 38, PillButton.Looks.Ghost,
            "Makes the way you face now straight ahead, so the panel and your screens come up in front of you. Ctrl+Alt+0.");
        _xhFront.Click += (_, _) => RecentreRequested?.Invoke();
        Place(_xhStart, ready, "Start XR Home", 215, y + 4, 185, 38, PillButton.Looks.Accent,
            "Opens the Home panel in front of you; again to go back to your screens. Ctrl+Alt+Enter.");
        _xhStart.Click += (_, _) => HomeRequested?.Invoke();
        _xrHomePage.Controls.Add(ready);

        // How to use it.
        var how = new Card
        {
            Title = "How to use it",
            Subtitle = "·  Open Home: Ctrl+Alt+Enter, or show both open palms.\n" +
                       "·  Pick an app or window: point at it and pinch, or look at it and press Ctrl+Alt+Enter, or rest your eyes on it with Look to click.\n" +
                       "·  What you pick comes into the room in front of you; Home steps aside.\n" +
                       "·  Screens here: pinch a chip to show or hide that screen.\n" +
                       "·  Done: \"Back to ...\" on the panel, or the button here.",
            BackColor = Ui.Inspector,
        };
        how.SetBounds(36, 460, 420, 270);
        _xrHomePage.Controls.Add(how);

        // The hand settings that matter for Home, the same ones as on the Hands page.
        var hands = new Card { Title = "Hands and eyes", Subtitle = "The same settings as on the Hands page.", BackColor = Ui.Inspector };
        hands.SetBounds(right, 112, rw, 200);
        int pw = (rw - 40 - 2 * 10) / 3;
        Place(_xhHands, hands, "Hands: off", 20, 62, pw, 36, PillButton.Looks.Solid, "Point with your hand and pinch to pick. Ctrl+Alt+K.");
        _xhHands.Click += (_, _) =>
        {
            if (!HandInput.Installed) { OfferHandSetup(); return; }
            ChangeView(s => s with { Hands = !s.Hands });
        };
        Place(_xhRay, hands, "Point with a ray", 20 + pw + 10, 62, pw, 36, PillButton.Looks.Ghost,
            "On: a ray from your hand points and a pinch picks. Off: your hand moves the pointer like a touchpad.");
        _xhRay.Click += (_, _) => ChangeView(s => s with { HandAim = !s.HandAim });
        Place(_xhLook, hands, "Look to click", 20 + 2 * (pw + 10), 62, pw, 36, PillButton.Looks.Ghost,
            "Pick by resting your eyes on a tile until the rings fill. Works in any mode, without hands. Ctrl+Alt+D.");
        _xhLook.Click += (_, _) => ChangeView(s => s with { LookClick = !s.LookClick });
        var lightLabel = new Label { Text = "Camera help", ForeColor = Ui.Faint, BackColor = Ui.Inspector, Font = Ui.Text(9f), TextAlign = ContentAlignment.MiddleLeft };
        lightLabel.SetBounds(22, 112, pw, 34);
        hands.Controls.Add(lightLabel);
        int lw = (rw - 40 - pw - 10 - 2 * 8) / 3;
        (PillButton Button, string Text, int Level, string Tip)[] lights =
        [
            (_xhLight0, "Off", 0, "The camera picture as it comes."),
            (_xhLight1, "Auto", 1, "Brightens the picture to suit the room before looking for hands (the usual choice)."),
            (_xhLight2, "Strong", 2, "Brighter still, and smoothed: for a dim room."),
        ];
        for (int i = 0; i < lights.Length; i++)
        {
            int level = lights[i].Level;
            Place(lights[i].Button, hands, lights[i].Text, 20 + pw + 10 + i * (lw + 8), 112, lw, 34, PillButton.Looks.Ghost, lights[i].Tip);
            lights[i].Button.Click += (_, _) => ChangeView(s => s with { HandLight = level });
        }
        Place(_xhFlip, hands, "Picture upside down", 20, 154, pw, 32, PillButton.Looks.Ghost,
            "Turn on if the camera picture below is upside down: then the ray goes the right way.");
        _xhFlip.Click += (_, _) => ChangeView(s => s with { CameraFlipped = !s.CameraFlipped });
        _xrHomePage.Controls.Add(hands);

        // What the camera sees, and where to hold your hand.
        var seen = new Card
        {
            Title = "What the camera sees",
            Subtitle = "Hold your hand up in front of your chest or chin, about a forearm away, palm towards the glasses. It is drawn here once found.",
            BackColor = Ui.Inspector,
        };
        seen.SetBounds(right, 330, rw, 400);
        _xhCamera.SetBounds(20, 86, rw - 40 - 200, 290);
        var record = new PillButton();
        Place(record, seen, "Record 10 s for tuning", rw - 20 - 190, 86, 190, 36, PillButton.Looks.Ghost,
            "Saves the next 10 seconds of the camera's pictures on this PC, so the hand tracking can be tuned on real pictures. Move your hand around in front of you while it records.");
        var recordNote = new Label { ForeColor = Ui.Faint, BackColor = Ui.Inspector, Font = Ui.Text(8.5f),
            Text = "Saves 10 s of what the camera sees, on this PC only, to tune the hand tracking. Hold your hand up and move it around while it records." };
        recordNote.SetBounds(rw - 20 - 190, 130, 190, 150);
        seen.Controls.Add(recordNote);
        var recordTimer = new System.Windows.Forms.Timer { Interval = 11000 };
        recordTimer.Tick += (_, _) => { recordTimer.Stop(); record.Text = "Record 10 s for tuning"; record.Enabled = true; recordNote.Text = "Saved. Ready to be tuned."; };
        record.Click += (_, _) =>
        {
            HandInput.RequestRecording();
            record.Text = "Recording...";
            record.Enabled = false;
            recordNote.Text = "Recording now: hold your hand up and move it around, open and closed, near and far.";
            recordTimer.Start();
        };
        _xhCamera.BackColor = Ui.Dock;
        seen.Controls.Add(_xhCamera);
        _xrHomePage.Controls.Add(seen);
        ShowXrHomeSteps();
    }

    // The steps on the XR Home page, ticked off as they are done.
    void ShowXrHomeSteps()
    {
        bool handsOn = _view is { Hands: true } && HandInput.Installed;
        void Step(Label label, bool done, string text)
        {
            label.Text = (done ? "\u2714  " : "\u25CB  ") + text;
            label.ForeColor = done ? Ui.Accent : Ui.Ink;
        }
        Step(_xhStep1, _glassesStationary, _glassesStationary
            ? "The glasses are in Stationary: your hands and the camera work."
            : "Switch the glasses to Stationary with their own button (the picture stays put in the room). Hands only work then; XrShift follows by itself.");
        Step(_xhStep2, handsOn, handsOn
            ? "Hand gestures are on."
            : HandInput.Installed ? "Turn on Hands (on the right), or use Look to click if you would rather not use your hands." : "Set up hand gestures with the Hands button on the right (a one-time download), or use Look to click.");
        Step(_xhStep3, _homeOn, _homeOn
            ? "XR Home is on. Ctrl+Alt+Enter brings the panel back if you put it away."
            : "Face where you want it, then Start XR Home.");
    }

    void BuildHands()
    {
        PageTitle(_handsPage, "Hand gestures", "Steer with your hand while the glasses are in stationary mode: their camera only runs then. Nothing it sees leaves this PC or is saved.");
        var main = new Card { Title = "Gestures", Subtitle = "Turn this on once; it works whenever the glasses are in stationary mode.", BackColor = Ui.Inspector };
        main.SetBounds(36, 112, 420, 300);
        Place(_hands, main, "Hand gestures: off", 20, 110, 380, 44, PillButton.Looks.Solid,
            "Point with your hand and pinch to click. Ctrl+Alt+K.");
        _hands.Click += (_, _) =>
        {
            if (!HandInput.Installed) { OfferHandSetup(); return; }
            ChangeView(s => s with { Hands = !s.Hands });
        };
        _handState.SetBounds(22, 166, 380, 24);
        _handState.ForeColor = Ui.Accent;
        _handState.BackColor = Ui.Inspector;
        _handState.Font = Ui.Mono(10f);
        main.Controls.Add(_handState);
        var note = new Label
        {
            Text = "The first time, XrShift sets up Google's free hand tracker (about 390 MB, in a folder of its own). Good light helps: the camera sees in grey.",
            ForeColor = Ui.Faint, BackColor = Ui.Inspector, Font = Ui.Text(9f),
        };
        Place(_aimMode, main, "Point with a ray", 20, 198, 185, 36, PillButton.Looks.Ghost,
            "On: a ray from your hand points at things and a pinch clicks, as on XR headsets. Off: your hand moves the pointer like a touchpad.");
        _aimMode.Click += (_, _) => ChangeView(s => s with { HandAim = !s.HandAim });
        Place(_camFlip, main, "Picture upside down", 215, 198, 185, 36, PillButton.Looks.Ghost,
            "Turn on if the camera picture below is upside down: then the ray goes the right way.");
        _camFlip.Click += (_, _) => ChangeView(s => s with { CameraFlipped = !s.CameraFlipped });
        note.SetBounds(22, 244, 380, 50);
        main.Controls.Add(note);
        _handsPage.Controls.Add(main);

        // What the camera sees, with the hand drawn on it once found: shows at a glance whether it is too dark,
        // or the hand is out of the picture.
        var seen = new Card { Title = "What the camera sees", Subtitle = "Your hand is drawn on it once it is found.", BackColor = Ui.Inspector };
        seen.SetBounds(36, 430, 420, 300);
        _cameraView.SetBounds(20, 64, 280, 210);
        _cameraView.BackColor = Ui.Dock;
        seen.Controls.Add(_cameraView);
        _cameraNote.SetBounds(310, 64, 100, 210);
        _cameraNote.ForeColor = Ui.Faint;
        _cameraNote.BackColor = Ui.Inspector;
        _cameraNote.Font = Ui.Text(8.5f);
        _cameraNote.Text = "Shows here while the glasses are in stationary mode and gestures are on.";
        seen.Controls.Add(_cameraNote);
        _handsPage.Controls.Add(seen);

        int x = 36 + 420 + 18, cw = (ContentWidth - x - 36 - 18) / 2;
        (string Title, string Text)[] gestures =
        [
            ("Point and click", "Raise your hand: a ray comes from it, with a ring where it lands. Pinch thumb and index finger and let go to click; the ring fills as your fingers close."),
            ("Drag, right click, scroll", "Pinch and move to drag. Pinch and hold still for a right click. To scroll, point your index finger and move it up or down."),
            ("Move and resize screens", "Pinch a screen's edge (the ring shows arrows) and move your hand. Pinch with both hands and pull apart to resize. Or look just below a screen for its controls."),
            ("Signs", "Thumb up: quick menu. Open palm held still: recentre, or bring back the screen you just hid. Both palms: Home. Fist: hide all; another fist brings them back."),
        ];
        for (int i = 0; i < gestures.Length; i++)
        {
            var card = new Card { Title = gestures[i].Title, Subtitle = gestures[i].Text, BackColor = Ui.Inspector };
            card.SetBounds(x + (i % 2) * (cw + 18), 112 + (i / 2) * 150, cw, 132);
            _handsPage.Controls.Add(card);
        }
        // Without hands: look to click, the controls under each screen, locking them; and help for a dim room.
        var noHands = new Card
        {
            Title = "Without hands, and in low light",
            Subtitle = "Look to click: rest your gaze on something until the rings fill (Ctrl+Alt+D). Look just below a screen for its controls.",
            BackColor = Ui.Inspector,
        };
        noHands.SetBounds(x, 112 + 300, cw * 2 + 18, 160);
        int pw = (cw * 2 + 18 - 40 - 2 * 12) / 3;
        Place(_lookClick, noHands, "Look to click", 20, 66, pw, 36, PillButton.Looks.Ghost,
            "Click with your head alone: look at something, hold still while the cyan ring fills, then the orange one. Move your head during the orange ring to drag instead. Ctrl+Alt+D.");
        _lookClick.Click += (_, _) => ChangeView(s => s with { LookClick = !s.LookClick });
        Place(_barOn, noHands, "Controls under screens", 20 + pw + 12, 66, pw, 36, PillButton.Looks.Ghost,
            "Look just below a screen and a bar appears: move, nearer, further, size, turn, shape, hide, play and volume.");
        _barOn.Click += (_, _) => ChangeView(s => s with { ScreenControls = !s.ScreenControls });
        Place(_lockOn, noHands, "Lock screens", 20 + 2 * (pw + 12), 66, pw, 36, PillButton.Looks.Ghost,
            "Screens stay exactly where they are: hands and the controls cannot move or resize them.");
        _lockOn.Click += (_, _) => ChangeView(s => s with { LockScreens = !s.LockScreens });
        var lightLabel = new Label { Text = "Camera in a dim room", ForeColor = Ui.Faint, BackColor = Ui.Inspector, Font = Ui.Text(9f), TextAlign = ContentAlignment.MiddleLeft };
        lightLabel.SetBounds(22, 112, pw, 34);
        noHands.Controls.Add(lightLabel);
        int lw = (cw * 2 + 18 - 40 - pw - 12 - 2 * 8) / 3;
        (PillButton Button, string Text, int Level, string Tip)[] lights =
        [
            (_lightOff, "Off", 0, "The camera picture as it comes."),
            (_lightOn, "Auto", 1, "Brightens the picture to suit the room before looking for hands (the usual choice)."),
            (_lightStrong, "Strong", 2, "Always brightened and smoothed: for a dim room. Cannot see what the camera does not."),
        ];
        for (int i = 0; i < lights.Length; i++)
        {
            int level = lights[i].Level;
            Place(lights[i].Button, noHands, lights[i].Text, 20 + pw + 12 + i * (lw + 8), 112, lw, 34, PillButton.Looks.Ghost, lights[i].Tip);
            lights[i].Button.Click += (_, _) => ChangeView(s => s with { HandLight = level });
        }
        _handsPage.Controls.Add(noHands);

        var lineUp = new Card
        {
            Title = "Tune the pointer",
            Subtitle = "Ring lands beside what you point at: change Camera view. Stretching to reach the edges: raise Hand reach.",
            BackColor = Ui.Inspector,
        };
        lineUp.SetBounds(x, 112 + 300 + 178, cw * 2 + 18, 150);
        int ly = 70;
        _camFov = Slider(lineUp, "Camera view", ViewSettings.MinCameraFovDeg, ViewSettings.MaxCameraFovDeg, 1, 70, 0, "°", false,
            "How wide the glasses' camera sees. Ring lands further out than you point: raise it. Not far enough: lower it.", ref ly,
            v => ChangeView(s => s with { CameraFovDeg = v }), cw * 2 - 40);
        _reach = Slider(lineUp, "Hand reach", ViewSettings.MinHandReach * 100, ViewSettings.MaxHandReach * 100, 10, 160, 0, "%", false,
            "How far the pointer moves for a small hand movement. Reaching too far for the edges: raise it. Pointer too jumpy: lower it.", ref ly,
            v => ChangeView(s => s with { HandReach = v / 100f }), cw * 2 - 40);
        _handsPage.Controls.Add(lineUp);
    }

    void BuildGames()
    {
        PageTitle(_gamesPage, "Games", "Two ways to play with the glasses, and how to get the best out of each.");
        int w = (ContentWidth - 72 - 18) / 2;
        var plain = new Card
        {
            Title = "Plain screen",
            Subtitle = "XrShift steps aside and the glasses become an ordinary monitor, straight from the graphics card: the smoothest way to play a game on the glasses. " +
                       "Your extra monitors are removed while it is on; they come back when you switch it off. Ctrl+Alt+G.",
            BackColor = Ui.Inspector,
        };
        plain.SetBounds(36, 112, w, 230);
        var plainGo = new PillButton();
        Place(plainGo, plain, "Turn plain screen on", 20, 160, 240, 42, PillButton.Looks.Accent, "Ctrl+Alt+G");
        plainGo.Click += (_, _) => GameModeChanged?.Invoke(!_gameOn);
        Place(_autoPlain, plain, "Automatic", 272, 160, Math.Min(220, w - 292), 42, PillButton.Looks.Ghost,
            "On: a game or video that goes full screen on the glasses gets plain screen by itself, so it looks exactly as without XrShift " +
            "(UltraWide too). Your screens come back when it closes. Start the game on the glasses' display, or move it there with Win+Shift+arrow.");
        _autoPlain.Click += (_, _) => ChangeView(s => s with { AutoPlain = !s.AutoPlain });
        _gamesPage.Controls.Add(plain);

        var vr = new Card
        {
            Title = "VR",
            Subtitle = "Play SteamVR games seated: the glasses become a headset that follows your head as you look around (not as you lean or walk). " +
                       "1 Glasses in Follow.  2 Start VR here, before the game.  3 Start the game from Steam.  Ctrl+Alt+V.",
            BackColor = Ui.Inspector,
        };
        vr.SetBounds(36 + w + 18, 112, w, 230);
        var vrGo = new PillButton();
        Place(vrGo, vr, "Start VR", 20, 160, 240, 42, PillButton.Looks.Accent, "Ctrl+Alt+V");
        vrGo.Click += (_, _) => VrModeChanged?.Invoke(!_vrOn);
        Place(_vrSteady, vr, "Steady 60 fps", 272, 160, Math.Min(220, w - 292), 42, PillButton.Looks.Ghost,
            "On: the game draws 60 frames a second and each is shown twice, half the work for the graphics card, so it stays smooth. " +
            "Off: 120 a second, for a card strong enough to keep up. Takes effect the next time VR starts.");
        _vrSteady.Click += (_, _) => ChangeView(s => s with { VrSteady = !s.VrSteady });
        _gamesPage.Controls.Add(vr);
        _gameButtons = (plainGo, vrGo);

        var tips = new Card
        {
            Title = "Tips",
            Subtitle = "·  Set games to borderless windowed, at the size of the screen they are on (1920 x 1080 for the glasses and extra monitors).\n" +
                       "·  VR games that work with a gamepad are the ones to start with, like No Man's Sky.\n" +
                       "·  For depth in VR, switch the glasses to their 3D mode in their own menu first.\n" +
                       "·  Look to point pauses while a game has the mouse, and picks up again when the pointer shows.\n" +
                       "·  On a laptop with two graphics chips, keep the glasses on the USB-C port wired to the stronger one.",
            BackColor = Ui.Inspector,
        };
        tips.SetBounds(36, 360, ContentWidth - 72, 220);
        _gamesPage.Controls.Add(tips);
    }

    (PillButton Plain, PillButton Vr) _gameButtons;

    void BuildSettings()
    {
        PageTitle(_settingsPage, "Settings", "Fine tuning, what the glasses show besides your screens, and the app itself.");
        int w = (ContentWidth - 72 - 18) / 2;
        var steady = new Card { Title = "Steadiness", BackColor = Ui.Inspector };
        steady.SetBounds(36, 112, w, 250);
        int y = 60;
        _delay = Slider(steady, "Glasses delay", ViewSettings.MinDelayMs, ViewSettings.MaxDelayMs, 0.5f, 0, 1, " ms", true,
            "Screens trail behind when you turn: raise it. They overshoot or jitter as you stop: lower it.", ref y,
            v => ChangeView(s => s with { DelayMs = v }), w - 40);
        _fov = Slider(steady, "View angle", ViewSettings.MinFovDeg, ViewSettings.MaxFovDeg, 0.1f, DisplayOptics.OnePro.HorizontalFovDeg, 1, "°", false,
            "Screens follow your head a little as you turn: lower it. They move against your head: raise it.", ref y,
            v => ChangeView(s => s with { FovDeg = v }), w - 40);
        _level = Slider(steady, "Level", -ViewSettings.MaxLevelDeg, ViewSettings.MaxLevelDeg, 0.25f, 0, 2, "°", true,
            "A screen off to the side tilts or climbs as you turn away from it: adjust until it stops.", ref y,
            v => ChangeView(s => s with { LevelDeg = v }), w - 40);
        _roll = Slider(steady, "Lean", -ViewSettings.MaxRollDeg, ViewSettings.MaxRollDeg, 0.25f, 0, 2, "°", true,
            "Everything looks rotated: straighten it here.", ref y, v => ChangeView(s => s with { RollDeg = v }), w - 40);
        _settingsPage.Controls.Add(steady);

        var glasses = new Card { Title = "In the glasses", BackColor = Ui.Inspector };
        glasses.SetBounds(36 + w + 18, 112, w, 250);
        Place(_arrows, glasses, "Arrows to other screens", 20, 60, 230, 36, PillButton.Looks.Solid,
            "Arrows at the edge of your view point the way to screens you are not facing. Ctrl+Alt+A.");
        _arrows.Click += (_, _) => ChangeView(s => s with { EdgeArrows = !s.EdgeArrows });
        Place(_status, glasses, "Status line", 20, 104, 230, 36, PillButton.Looks.Solid, "Keeps the line of numbers showing in the glasses. Ctrl+Alt+H.");
        _status.Click += (_, _) => { _status.On = !_status.On; StatusPinnedChanged?.Invoke(_status.On); };
        Place(_ruler, glasses, "Horizon ruler", 20, 148, 230, 36, PillButton.Looks.Solid, "A ruler all the way round at eye level, marked in degrees.");
        _ruler.Click += (_, _) => ChangeView(s => s with { Ruler = !s.Ruler });
        Place(_break, glasses, "Break reminder: off", 20, 192, 230, 36, PillButton.Looks.Solid,
            "A line in the glasses every so often reminding you to look into the distance for 20 seconds. Click to change how often.");
        _break.Click += (_, _) => ChangeView(s => s with { BreakMinutes = s.BreakMinutes switch { 0 => 20, 20 => 30, 30 => 45, 45 => 60, _ => 0 } });
        Place(_hud, glasses, "Heads-up display", 270, 60, 230, 36, PillButton.Looks.Solid,
            "Panels in the corners of your view: clock, system, what is playing, the voice assistant. Choose them on the HUD page. Ctrl+Alt+I.");
        _hud.Click += (_, _) => ChangeView(s => s with { Hud = !s.Hud });
        Place(_voice, glasses, "Voice commands", 270, 104, 230, 36, PillButton.Looks.Solid,
            "Say \"Shift\" and a command, like \"Shift, recenter\" or \"Shift, status report\". The Commands page lists them all. " +
            "Windows' own speech recognition, on this PC only; it uses your default microphone.");
        _voice.Click += (_, _) => ChangeView(s => s with { Voice = !s.Voice });
        Place(_pad, glasses, "Game controller", 270, 148, 230, 36, PillButton.Looks.Solid,
            "Press View and Menu together on an Xbox-style controller to open the quick menu in the glasses: the d-pad moves, A picks, B closes.");
        _pad.Click += (_, _) => ChangeView(s => s with { Gamepad = !s.Gamepad });
        Place(_wide3d, glasses, "3D when wide", 270, 192, 230, 36, PillButton.Looks.Solid,
            "When the glasses switch to their 3D mode (one desktop 3840x1080), XrShift draws a picture per eye: screens stand at " +
            "their real distance and 3D videos have depth. Turn off if your glasses' 3840x1080 is a flat ultrawide.");
        _wide3d.Click += (_, _) => ChangeView(s => s with { Wide3D = !s.Wide3D });
        _settingsPage.Controls.Add(glasses);

        var app = new Card
        {
            Title = $"XrShift {Application.ProductVersion.Split('+')[0]}",
            Subtitle = "Free and open source. Made with Claude (Anthropic's AI), shaped by real testing with XREAL One Pro glasses. Not made by XREAL.",
            BackColor = Ui.Inspector,
        };
        app.SetBounds(36, 380, ContentWidth - 72, 168);
        Place(_autostart, app, "Start with Windows", 20, 108, 190, 40, PillButton.Looks.Solid,
            "Starts XrShift quietly when you sign in. It waits in the tray and brings your screens up when the glasses are plugged in.");
        _autostart.On = Autostart.Enabled;
        _autostart.Click += (_, _) => { if (Autostart.Set(!_autostart.On)) _autostart.On = !_autostart.On; };
        Place(_github, app, "XrShift on GitHub", 220, 108, 190, 40, PillButton.Looks.Ghost, "Opens the project page: updates, the code and a place to report problems.");
        _github.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/skinger3/XrShift") { UseShellExecute = true }); }
            catch (Exception) { }
        };
        Place(_quit, app, "Quit XrShift", 1060, 24, 150, 36, PillButton.Looks.Ghost,
            "Closes XrShift. Extra monitors are removed, so windows on them come back to your real screen. Ctrl+Alt+Q.");
        _quit.Click += (_, _) => QuitRequested?.Invoke();
        Place(_bestGuide, app, "Best settings guide", 420, 108, 190, 40, PillButton.Looks.Ghost,
            "How far and how big to set screens, the glasses' own settings, and tips for working and gaming.");
        _bestGuide.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/skinger3/XrShift/blob/main/docs/GUIDE.md") { UseShellExecute = true }); }
            catch (Exception) { }
        };
        Place(_tour, app, "Take the tour", 620, 108, 190, 40, PillButton.Looks.Ghost,
            "A short guided tour in the glasses: bring screens in front of you, move one, and the two glasses modes.");
        _tour.Click += (_, _) => TourRequested?.Invoke();
        Place(_record, app, "Record a clip", 820, 108, 190, 40, PillButton.Looks.Solid,
            $"Records what the glasses show, up to {ClipRecorder.MaxSeconds} seconds, as a video in your Videos folder. Ctrl+Alt+R starts and stops it from anywhere. " +
            "Everything on your screens is in it: for a clip to share, show test pictures or things you don't mind people seeing.");
        _record.Click += (_, _) => RecordRequested?.Invoke();
        Place(_clips, app, "Open clips folder", 1020, 108, 190, 40, PillButton.Looks.Ghost, "Opens the XrShift folder in Videos, where clips are saved.");
        _clips.Click += (_, _) =>
        {
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "XrShift");
                Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception) { }
        };
        _settingsPage.Controls.Add(app);

        var eyes = new Card
        {
            Title = "Without your glasses",
            Subtitle = "Not wearing your glasses or contacts? Sharpening and extra contrast make text easier to read, and bigger screens help most. " +
                       "For real sharpness the glasses take prescription lenses (inserts) from XREAL or an optician.",
            BackColor = Ui.Inspector,
        };
        eyes.SetBounds(36, 566, ContentWidth - 72, 168);
        int ey = 112;
        _easy = Slider(eyes, "Sharpen text", 0, 100, 5, 0, 0, " %", false,
            "Sharpens edges and adds contrast on every screen. 0 is off.", ref ey, v => ChangeView(s => s with { EasyReading = v / 100f }), 520);
        Place(_bigger, eyes, "Make every screen bigger", 600, 108, 240, 40, PillButton.Looks.Solid,
            "Every screen 25 % bigger, keeping the arrangement (Zoom on the Screens page). Ctrl+Alt+PgUp / PgDn from anywhere.");
        _bigger.Click += (_, _) => ChangeView(s => s with { Zoom = MathF.Min(ViewSettings.MaxZoom, MathF.Round(s.Zoom * 1.25f * 20) / 20) });
        _settingsPage.Controls.Add(eyes);
    }

    void BuildHud()
    {
        PageTitle(_hudPage, "Heads-up display", "Information around the edges of your view, and an assistant that answers when you speak. Ctrl+Alt+I.");
        var show = new Card { Title = "What it shows", Subtitle = "Click a part to switch it on or off. Hover for where it sits.", BackColor = Ui.Inspector };
        show.SetBounds(36, 112, 400, 500);
        Place(_hudOn, show, "Show the HUD in the glasses", 20, 84, 360, 44, PillButton.Looks.Solid, "Shows or hides the whole heads-up display. Ctrl+Alt+I, or say \"Shift, heads up\".");
        _hudOn.Click += (_, _) => ChangeView(s => s with { Hud = !s.Hud });
        int y = 146;
        foreach ((int flag, string name, string hint) in HudParts.Named)
        {
            var pill = new PillButton();
            Place(pill, show, name, 20, y, 360, 38, PillButton.Looks.Solid, hint);
            int f = flag;
            pill.Click += (_, _) => ChangeView(s => s with { HudParts = s.HudParts ^ f, Hud = true });
            _hudPartPills.Add((flag, pill));
            y += 46;
        }
        var note = new Label
        {
            Text = "A timer and the assistant's answers show even with the HUD off.",
            ForeColor = Ui.Muted, BackColor = Ui.Inspector, Font = Ui.Text(9f),
        };
        note.SetBounds(20, y + 6, 360, 44);
        show.Controls.Add(note);
        _hudPage.Controls.Add(show);

        int x = 36 + 400 + 18, w = ContentWidth - x - 36;
        var look = new Card { Title = "Preview", Subtitle = "How it sits in your view. Black is see-through in the glasses.", BackColor = Ui.Inspector };
        look.SetBounds(x, 112, w, 320);
        _hudPreview.SetBounds(20, 76, w - 40, 226);
        look.Controls.Add(_hudPreview);
        _hudPage.Controls.Add(look);

        var assistant = new Card
        {
            Title = "Voice assistant",
            Subtitle = "Say \"Shift\", then a command: \"Shift, status report\", \"Shift, timer ten minutes\", \"Shift, pause\". " +
                       "It answers in the HUD and out loud. Windows' own speech recognition, offline, with your default microphone.",
            BackColor = Ui.Inspector,
        };
        assistant.SetBounds(x, 450, w, 162);
        Place(_voiceHud, assistant, "Listen for \"Shift\"", 20, 104, 220, 40, PillButton.Looks.Solid, "Voice commands on or off.");
        _voiceHud.Click += (_, _) => ChangeView(s => s with { Voice = !s.Voice });
        Place(_replies, assistant, "Spoken replies", 252, 104, 200, 40, PillButton.Looks.Solid, "Answers out loud as well as in the HUD, through Windows' default speakers.");
        _replies.Click += (_, _) => ChangeView(s => s with { VoiceReplies = !s.VoiceReplies });
        var all = new PillButton();
        Place(all, assistant, "All commands", 464, 104, 180, 40, PillButton.Looks.Ghost, "Everything you can say, press or do.");
        all.Click += (_, _) => ShowSection(6);
        _hudPage.Controls.Add(assistant);
    }

    void BuildCommands()
    {
        PageTitle(_commandsPage, "Commands", "Everything you can press, say or do. In the glasses: Ctrl+Alt+/, or say \"Shift, commands\".");
        IReadOnlyList<Commands.Group> groups = Commands.All(_recentreKey);
        int w = (ContentWidth - 72 - 36) / 3, h = PageHeight - 112 - 20;
        AddList(groups[0], 36, 112, w, h, "Ctrl+Alt+");
        AddList(groups[1], 36 + w + 18, 112, w, h, "Shift, ");
        int second = 36 + 2 * (w + 18), handsHeight = h - 190;
        AddList(groups[2], second, 112, w, handsHeight, "");
        AddList(groups[3], second, 112 + handsHeight + 14, w, h - handsHeight - 14, "");

        void AddList(Commands.Group group, int x, int y, int width, int height, string prefix)
        {
            var card = new Card { Title = group.Title, Subtitle = group.Hint, BackColor = Ui.Inspector };
            card.SetBounds(x, y, width, height);
            var list = new CommandList { Group = group, Prefix = prefix, BackColor = Ui.Inspector };
            list.SetBounds(12, 84, width - 24, height - 94);
            card.Controls.Add(list);
            _commandsPage.Controls.Add(card);
        }
    }

    static void PageTitle(Control page, string title, string sub)
    {
        var t = new Label { Text = title, Font = Ui.Display(20f), ForeColor = Ui.Ink, BackColor = Color.Transparent, AutoSize = true };
        t.Location = new Point(36, 26);
        page.Controls.Add(t);
        var s = new Label { Text = sub, Font = Ui.Text(10f), ForeColor = Ui.Muted, BackColor = Color.Transparent, AutoSize = true };
        s.Location = new Point(38, 72);
        page.Controls.Add(s);
    }

    void ShowSection(int index)
    {
        Control[] pages = [_homePage, _xrHomePage, _screensPage, _handsPage, _gamesPage, _hudPage, _commandsPage, _settingsPage];
        index = Math.Clamp(index, 0, pages.Length - 1);
        for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == index;
        _rail.SelectedIndex = index;
        _pageTitle = index == 2 ? "Screens" : "XrShift";
        _profileBar.Visible = index == 2; // profiles are sets of screens: shown where the screens are
        Invalidate(new Rectangle(Rail, 0, ContentWidth, TopBar));
    }

    void ShowInspector(System.Windows.Forms.Panel page)
    {
        _pageScreen.Visible = page == _pageScreen;
        _pageFollow.Visible = page == _pageFollow;
        _pageStationary.Visible = page == _pageStationary;
        _tabScreen.On = page == _pageScreen;
        _tabRoom.On = page != _pageScreen;
    }

    DisplayOptics Optics => _glassesStationary
        ? CanvasLayout.Held(_canvasWidth, _canvasHeight)
        : DisplayOptics.OnePro with { HorizontalFovDeg = _view.FovDeg };

    /// <summary>The picture the glasses hold still, in pixels: 1920x1080, or 3840x1080 in their UltraWide mode.</summary>
    public void SetCanvas(int width, int height)
    {
        if (width == _canvasWidth && height == _canvasHeight) return;
        (_canvasWidth, _canvasHeight) = (width, height);
        Refill();
    }

    /// <summary>A screen's size as the glasses' own menu counts it: the whole held picture is their Screen Size.</summary>
    float CanvasInches(ScreenSpec spec)
    {
        (int w, int h) = PictureSize(spec);
        CanvasLayout.Box box = CanvasLayout.BoxOf(spec, w, h, Optics);
        // Every shape of the picture has the same pixel size as the 16:9 one the menu's Screen Size measures.
        return _view.GlassesInches * MathF.Sqrt(box.W * box.W + box.H * box.H) / MathF.Sqrt(1920f * 1920f + 1080f * 1080f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        Ui.Smooth(g);
        float d = DeviceDpi / 96f;
        using (Font title = Ui.Display(15f))
        using (var ink = new SolidBrush(Ui.Ink))
            g.DrawString(_pageTitle, title, ink, (Rail + 26) * d, 19 * d);
        // A fine line under the top bar, teal fading into violet.
        var line = new RectangleF(Rail * d, TopBar * d - 2, (Width - Rail * d), 2);
        using var glow = new System.Drawing.Drawing2D.LinearGradientBrush(line, Ui.Fade(Ui.Accent, 160), Ui.Fade(Ui.Violet, 60), 0f);
        g.FillRectangle(glow, line);
    }

    // ---- called by the app -------------------------------------------------------------------

    /// <summary>The layout or the set of monitors changed outside this window.</summary>
    public void SetLayout(Layout layout, IReadOnlyList<DisplayInfo> sources)
    {
        _layout = layout;
        _sources = sources;
        Refill();
    }

    /// <summary>A hotkey changed a setting.</summary>
    public void SetView(ViewSettings view)
    {
        _view = view;
        LoadView();
        ShowScreens();
    }

    public void SetStatusPinned(bool pinned) => _status.On = pinned;

    public void SetGameMode(bool on) { _gameOn = on; ShowModes(); }

    public void SetVrMode(bool on) { _vrOn = on; ShowModes(); }

    public void SetBlank(bool on) => _blank.On = on;

    /// <summary>Which mode the glasses are in, as XrShift sees it.</summary>
    public void SetGlassesMode(bool stationary)
    {
        _glassesStationary = stationary;
        Refill(); // the room view draws for the angle in use
        _space.HeldFrame = stationary;
        ShowArranger();
        _tabRoom.Text = stationary ? "Stationary options" : "Follow options";
        if (!_pageScreen.Visible) ShowInspector(stationary ? _pageStationary : _pageFollow);
        ShowModes();
        ShowViewToggles();
        ShowXrHomeSteps();
    }

    // The four modes: which one is on, what the buttons say, the chip at the top.
    void ShowModes()
    {
        bool follow = !_gameOn && !_vrOn && !_glassesStationary, stationary = !_gameOn && !_vrOn && _glassesStationary;
        _cardFollow.Lit = follow;
        _cardStationary.Lit = stationary;
        _cardPlain.Lit = _gameOn && !_vrOn;
        _cardVr.Lit = _vrOn;
        foreach (Control c in new Control[] { _cardFollow, _cardStationary, _cardPlain, _cardVr }) c.Invalidate();
        _game.Text = _gameOn && !_vrOn ? "Turn off" : "Turn on";
        _game.Look = _gameOn && !_vrOn ? PillButton.Looks.Solid : PillButton.Looks.Accent;
        _vr.Text = _vrOn ? "Stop VR" : "Start VR";
        _vr.Look = _vrOn ? PillButton.Looks.Solid : PillButton.Looks.Accent;
        if (_gameButtons.Plain is not null)
        {
            _gameButtons.Plain.Text = _gameOn && !_vrOn ? "Turn plain screen off" : "Turn plain screen on";
            _gameButtons.Vr.Text = _vrOn ? "Stop VR" : "Start VR";
        }
        _modeChip.Text = _vrOn ? "●  VR" : _gameOn ? "●  Plain screen" : _glassesStationary ? "●  Stationary" : "●  Follow";
        _modeChip.TextColour = _vrOn ? Color.FromArgb(240, 171, 252) : _gameOn ? Ui.Warn : _glassesStationary ? Ui.Violet : Ui.Accent;
        _modeChip.Invalidate();
    }

    // Stationary: the held picture with its layouts, and only the Screen tab rows that mean something on it.
    void ShowArranger()
    {
        _canvasView.Visible = _glassesStationary;
        foreach (PillButton b in _canvasPresets) { b.Visible = _glassesStationary; b.BringToFront(); }
        foreach (PillButton b in _followPresets) b.Visible = !_glassesStationary;
        // Distance, turn, curve and tilt place a screen in the room; on the held picture they mean nothing, so those
        // rows go and the rest move up. Measured from the hidden rows themselves, which never move, so it stays right
        // whatever the display scaling.
        Control[] roomOnly = [_depth, _turn, _curve, _tilt];
        int gone = _tilt.Top + (_tilt.Top - _curve.Top) - _depth.Top;
        if (_glassesStationary && !_rowsShifted)
        {
            int from = _depth.Top + gone;
            _rowsBelow.Clear();
            foreach (Control c in _pageScreen.Controls)
                if (c.Top >= from - 2 && !roomOnly.Contains(c)) _rowsBelow.Add(c);
            foreach (Control c in _rowsBelow) c.Top -= gone;
            _rowsShifted = true;
        }
        else if (!_glassesStationary && _rowsShifted)
        {
            foreach (Control c in _rowsBelow) c.Top += gone;
            _rowsShifted = false;
        }
        foreach (Control c in roomOnly) c.Visible = !_glassesStationary;
    }

    void ArrangeCanvas(CanvasPreset preset)
    {
        Layout arranged = CanvasLayout.Arrange(_layout, preset, PictureSize, Optics, _selected);
        if (arranged == _layout) return;
        _layout = arranged;
        LayoutChanged?.Invoke(_layout);
        Refill();
    }

    /// <summary>Brings a page to the front by name: home, screens, stationary, follow, hands, games or settings.</summary>
    public void ShowPageNamed(string name)
    {
        switch (name.ToLowerInvariant())
        {
            case "home": ShowSection(0); break;
            case "xrhome" or "xr-home": ShowSection(1); break;
            case "stationary": ShowSection(2); ShowInspector(_pageStationary); break;
            case "follow": ShowSection(2); ShowInspector(_pageFollow); break;
            case "hands": ShowSection(3); break;
            case "games": ShowSection(4); break;
            case "hud": ShowSection(5); break;
            case "commands": ShowSection(6); break;
            case "tune" or "settings": ShowSection(7); break;
            default: ShowSection(2); ShowInspector(_pageScreen); break;
        }
    }

    /// <summary>The Glasses view button is on.</summary>
    public bool PreviewOn => _previewButton.On;

    /// <summary>A new picture of what the glasses show; this window keeps it and lets go of the last one.</summary>
    public void SetPreview(Bitmap picture)
    {
        if (!_previewButton.On) { picture.Dispose(); return; }
        Image? old = _preview.Image;
        _preview.Image = picture;
        old?.Dispose();
    }

    /// <summary>The hand helper's latest camera picture; decoded only while the Hands page is in view.</summary>
    public void SetCameraPicture(byte[]? jpeg, int count, string advice)
    {
        if (_cameraNote.Text != advice) _cameraNote.Text = advice;
        if (jpeg is null)
        {
            if (_cameraView.Image is { } gone) { _cameraView.Image = null; gone.Dispose(); }
            if (_xhCamera.Image is { } gone2) { _xhCamera.Image = null; gone2.Dispose(); }
            _cameraCount = -1;
            return;
        }
        PictureBox? box = _handsPage.Visible ? _cameraView : _xrHomePage.Visible ? _xhCamera : null;
        if (count == _cameraCount || !Visible || box is null || WindowState == FormWindowState.Minimized) return;
        _cameraCount = count;
        try
        {
            using var stream = new MemoryStream(jpeg);
            using var decoded = Image.FromStream(stream);
            var picture = new Bitmap(decoded);
            Image? old = box.Image;
            box.Image = picture;
            old?.Dispose();
        }
        catch (Exception) { }
    }

    public void SetHomeOn(bool on)
    {
        _homeOn = on;
        _xhStart.Text = on ? "Leave XR Home" : "Start XR Home";
        _xhStart.Look = on ? PillButton.Looks.Solid : PillButton.Looks.Accent;
        ShowXrHomeSteps();
        _xrHome.On = on;
        _xrHome.Text = on ? "Leave XR Home" : "Start XR Home";
    }

    public void SetRecording(bool on)
    {
        _record.On = on;
        _record.Text = on ? "Stop recording" : "Record a clip";
    }

    public void SetHandStatus(string text)
    {
        if (_handState.Text != text) _handState.Text = text;
    }

    readonly Label _linkText = new();
    int _glassesHz = 120;

    /// <summary>How the glasses are connected (port, picture, refresh), for the Home page and the Screen tab.</summary>
    public void SetGlassesLink(GlassesLink? link)
    {
        if (link is null) return;
        _glassesHz = link.Now.Hz;
        _linkText.Text = link.Explain();
        _linkText.ForeColor = link.Good ? Ui.Ink : Ui.Warn;
        LoadSelected();
    }

    /// <summary>A short line about the extra monitors, e.g. how many there are.</summary>
    public void SetVirtualNote(string text) => _virtualNote.Text = text;

    /// <summary>The live numbers at the top right, and the glasses' card on the home page.</summary>
    public void SetLive(string text, bool healthy)
    {
        if (_live.Text == text) return;
        _live.Text = text;
        _live.ForeColor = healthy ? Ui.Ink : Ui.Warn;
        string mode = _vrOn ? "VR" : _gameOn ? "Plain screen" : _glassesStationary ? "Stationary" : "Follow";
        _homeStatus.Text = healthy
            ? $"Connected and tracking.\nMode: {mode}.\nGlasses: {text}.\n{_layout.Screens.Count(s => s.Visible)} screens shown{(_virtualNote.Text.Length > 0 ? ", " + _virtualNote.Text : "")}."
            : $"{char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..]}.\nPlug the glasses in, set Windows to Extend (Win+P), and XrShift takes it from there.";
    }

    /// <summary>Selects a screen, e.g. one the app has just added.</summary>
    public void Select(string id)
    {
        if (_layout.Find(id) is null) return;
        _selected = id;
        Refill();
    }

    public void SetProfiles(IReadOnlyList<string> names, int active)
    {
        _profiles = names;
        _activeProfile = names.Count == 0 ? -1 : Math.Clamp(active, 0, names.Count - 1);
        _profileBar.SuspendLayout();
        foreach (Control old in _profileBar.Controls.Cast<Control>().ToList()) old.Dispose();
        _profileBar.Controls.Clear();

        float dpi = DeviceDpi / 96f;
        int x = 0;
        for (int i = 0; i < names.Count; i++)
        {
            int index = i;
            int width = Math.Clamp((int)(TextRenderer.MeasureText(names[i], Font).Width / dpi) + 28, 60, 160);
            var tab = new PillButton { On = i == _activeProfile };
            Place(tab, _profileBar, names[i], x, 0, width, 34, PillButton.Looks.Tab,
                i < 4 ? $"Profile {names[i]}: its own set of screens. Ctrl+Alt+{i + 1} switches to it from anywhere." : $"Profile {names[i]}.");
            tab.Font = Ui.Text(10.5f, bold: true);
            tab.Click += (_, _) => ProfileSelected?.Invoke(index);
            x += width + 2;
        }
        x += 10;
        AddBarButton("+", ref x, 34, "A new profile, starting as a copy of this one.", () => ProfileAddRequested?.Invoke(), true);
        AddBarButton("Rename", ref x, 74, "Give this profile another name.", () =>
        {
            string current = _activeProfile >= 0 && _activeProfile < _profiles.Count ? _profiles[_activeProfile] : "";
            if (AskName(current) is { Length: > 0 } name) ProfileRenameRequested?.Invoke(name);
        }, true);
        AddBarButton("Delete", ref x, 68, "Removes this profile. The last one cannot be removed.", () => ProfileRemoveRequested?.Invoke(), names.Count > 1);
        _profileBar.ResumeLayout();
        if (IsHandleCreated && dpi != 1f)
        {
            // Controls added after the window exists are not scaled for us.
            foreach (Control c in _profileBar.Controls) c.Scale(new SizeF(dpi, dpi));
        }
    }

    void AddBarButton(string text, ref int x, int width, string hint, Action click, bool enabled)
    {
        var pill = new PillButton { Enabled = enabled };
        Place(pill, _profileBar, text, x, 3, width, 28, PillButton.Looks.Ghost, hint);
        pill.Font = Ui.Text(9f);
        pill.Click += (_, _) => click();
        x += width + 4;
    }

    // Hand tracking needs Google's MediaPipe in a folder of its own; it is set up only when asked for, here.
    void OfferHandSetup()
    {
        string script = Path.Combine(AppContext.BaseDirectory, "hands", "setup.ps1");
        if (!File.Exists(script)) { SetHandStatus("setup file missing: reinstall XrShift"); return; }
        if (MessageBox.Show(this,
                "Hand gestures need Google's MediaPipe hand tracker (open source, about 390 MB), kept in a folder of its own in your user profile.\n\nDownload and set it up now? A window shows the progress; it takes a minute or two.",
                "XrShift - hand gestures", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe") { UseShellExecute = true };
            foreach (string a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command",
                         $"& '{script}'; Write-Host ''; Write-Host 'You can close this window and switch Hand gestures on.'; Read-Host 'Press Enter to close'" })
                start.ArgumentList.Add(a);
            System.Diagnostics.Process.Start(start);
            SetHandStatus("setting up...");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetHandStatus("could not start the setup");
        }
    }

    // ---- editing -----------------------------------------------------------------------------

    void Quietly(Action set)
    {
        _loading = true;
        try { set(); }
        finally { _loading = false; }
    }

    void Change(Func<ScreenSpec, ScreenSpec> edit)
    {
        if (_loading || _selected is null || _layout.Find(_selected) is not { } spec) return;
        ScreenSpec changed = XrShift.Scene.Layout.Clamp(edit(spec));
        if (changed == spec) return;
        _layout = _layout.With(changed);
        LayoutChanged?.Invoke(_layout);
        ShowScreens();
        ShowToggles(changed);
        if (changed.Source != spec.Source) UpdateButtons();
    }

    void ChangeSize(float inches)
    {
        if (_selected is null || _layout.Find(_selected) is not { } spec) return;
        (int w, int h) = PictureSize(spec);
        if (_glassesStationary)
        {
            // On the held picture: grow or shrink about its middle, and stay wholly on the picture.
            float now = CanvasInches(spec);
            if (now > 0) Change(s => CanvasLayout.Within(s with { Scale = s.Scale * inches / now }, w, h, Optics));
            return;
        }
        Change(s => s.WithDiagonalInches(inches, w, h, Optics));
    }

    void ChangeView(Func<ViewSettings, ViewSettings> edit)
    {
        if (_loading) return;
        ViewSettings changed = edit(_view);
        if (changed == _view) return;
        _view = changed;
        ShowViewToggles();
        ViewChanged?.Invoke(_view);
        ShowScreens(); // the view angle changes how big screens are
    }

    /// <summary>The size in pixels of what a screen shows, as far as this window knows.</summary>
    (int Width, int Height) PictureSize(ScreenSpec spec)
    {
        if (spec.DisplayName is { } id && _sources.FirstOrDefault(d => Same(d.Id, id)) is { } display)
            return (display.Bounds.Width, display.Bounds.Height);
        return spec.Window is not null ? (1280, 720) : (1920, 1080);
    }

    void Arrange(Arrangement how)
    {
        Layout arranged = Presets.Arrange(_layout, how, PictureSize, Optics, _selected);
        if (arranged == _layout) return;
        _layout = arranged;
        LayoutChanged?.Invoke(_layout);
        Refill();
    }

    void AddScreen()
    {
        ScreenSpec spec = _layout.PlaceNew($"Screen {_layout.Screens.Count + 1}", ScreenSpec.TestSource, 1920, 1080, Optics);
        _layout = _layout.Add(spec);
        _selected = spec.Id;
        LayoutChanged?.Invoke(_layout);
        Refill();
    }

    void RemoveSelected()
    {
        if (_selected is null) return;
        if (!CanRemove(_selected))
        {
            // The only screen of a connected monitor: possible only by removing the monitor itself, if it is a virtual one.
            if (ShowsVirtual(_selected)) MonitorRemoveRequested?.Invoke(_selected);
            return;
        }
        _layout = _layout.Remove(_selected);
        _selected = null;
        LayoutChanged?.Invoke(_layout);
        Refill();
    }

    /// <summary>A connected monitor always keeps one screen (hide it instead), or it would have no way back.</summary>
    bool CanRemove(string id)
    {
        if (_layout.Find(id) is not { } spec) return false;
        if (spec.DisplayName is not { } display || !_sources.Any(d => Same(d.Id, display))) return true;
        return _layout.Screens.Count(s => Same(s.DisplayName, display)) > 1;
    }

    bool ShowsVirtual(string id) =>
        (CanAddMonitors || VirtualMonitors.Installed) && VirtualMonitors.IsVirtualId(_layout.Find(id)?.DisplayName);

    void ShowSourceMenu()
    {
        if (_selected is null || _layout.Find(_selected) is not { } spec) return;
        ContextMenuStrip menu = NewMenu();
        foreach (SourceChoice choice in _choices)
        {
            var item = new ToolStripMenuItem(choice.Text) { ForeColor = Same(choice.Source, spec.Source) ? Ui.Accent : Ui.Ink };
            item.Click += (_, _) =>
            {
                Change(s => s with { Source = choice.Source });
                LoadSelected();
            };
            menu.Items.Add(item);
        }
        menu.Show(_source, new Point(0, _source.Height));
    }

    void ShowSizesMenu()
    {
        if (_selected is null || _layout.Find(_selected) is not { } spec) return;
        ContextMenuStrip menu = NewMenu();
        foreach (int inches in TvSizes)
        {
            var item = new ToolStripMenuItem($"{inches}-inch screen") { ForeColor = Ui.Ink };
            item.Click += (_, _) => { ChangeSize(inches); LoadSelected(); };
            menu.Items.Add(item);
        }
        menu.Show(_sizes, new Point(0, _sizes.Height));
    }

    void ShowShapeMenu()
    {
        if (_selected is null || _layout.Find(_selected) is not { } spec) return;
        ContextMenuStrip menu = NewMenu();
        foreach ((string name, int width, int height, float curve) in Shapes)
        {
            bool current = spec.PixelWidth == width && spec.PixelHeight == height;
            var item = new ToolStripMenuItem($"{name}   {width} x {height}") { ForeColor = current ? Ui.Accent : Ui.Ink };
            item.Click += (_, _) =>
            {
                // A wide screen reads best wrapped around you; a flat one that long has its ends far off to the sides.
                Change(s => s with { PixelWidth = width, PixelHeight = height, CurveDeg = curve > 0 && s.CurveDeg < 1 ? curve : s.CurveDeg });
                LoadSelected();
            };
            menu.Items.Add(item);
        }
        menu.Show(_shape, new Point(0, _shape.Height));
    }

    // Extra monitors are real Windows desktops made by Parsec's free, signed Virtual Display Driver. It is set up
    // only when asked for, here, with Windows' own installer (winget); Windows asks for permission.
    void OfferMonitorSetup()
    {
        if (MessageBox.Show(this,
                "Extra monitors are real Windows desktops: drag windows onto them, run your work desktop full screen on one and a game on another.\n\n" +
                "Windows needs a small display driver for them. XrShift uses Parsec's free Virtual Display Driver (signed by Parsec). " +
                "Its monitors exist only while XrShift runs, so none are ever left behind.\n\n" +
                "Install it now? Windows will ask for permission. Afterwards, click Add monitor again.",
                "XrShift - extra monitors", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("powershell.exe") { UseShellExecute = true };
            foreach (string a in new[] { "-NoProfile", "-Command",
                         "winget install --id Parsec.ParsecVDD -e --accept-package-agreements --accept-source-agreements; Write-Host ''; Write-Host 'Done. You can close this window and click Add monitor in XrShift.'; Read-Host 'Press Enter to close'" })
                start.ArgumentList.Add(a);
            System.Diagnostics.Process.Start(start);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, "Could not start the installer: " + e.Message, "XrShift", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Without an extra-desktop driver there is no real monitor to add: say so plainly instead of adding a dummy.
    void ShowNoMonitorMenu()
    {
        ContextMenuStrip menu = NewMenu();
        menu.Items.Add(new ToolStripMenuItem("Extra monitors need a free display driver") { Enabled = false });
        var setUp = new ToolStripMenuItem("Set up extra monitors...") { ForeColor = Ui.Accent };
        setUp.Click += (_, _) => OfferMonitorSetup();
        menu.Items.Add(setUp);
        menu.Items.Add(new ToolStripSeparator());
        var test = new ToolStripMenuItem("Add a test picture (for trying out layouts)");
        test.Click += (_, _) => AddScreen();
        menu.Items.Add(test);
        menu.Show(_add, new Point(0, -menu.PreferredSize.Height));
    }

    void ShowWindowMenu()
    {
        ContextMenuStrip menu = NewMenu();
        List<WindowInfo> windows = WindowFinder.List().OrderBy(w => w.Label, StringComparer.OrdinalIgnoreCase).ToList();
        if (windows.Count == 0) menu.Items.Add(new ToolStripMenuItem("No windows found") { Enabled = false });
        foreach (WindowInfo window in windows)
        {
            bool minimised = WindowFinder.Minimized(window.Handle);
            var item = new ToolStripMenuItem(window.Label + (minimised ? "   (minimised: it will be opened)" : "")) { ForeColor = Ui.Ink };
            item.Click += (_, _) => WindowPinRequested?.Invoke(window);
            menu.Items.Add(item);
        }
        menu.Show(_pin, new Point(0, _pin.Height));
    }

    ContextMenuStrip NewMenu() => new() { BackColor = Ui.Raised, ForeColor = Ui.Ink, ShowImageMargin = false, Font = Font, Renderer = new MenuLook() };

    /// <summary>Menus in the app's own colours instead of Windows' light grey.</summary>
    sealed class MenuLook : ToolStripProfessionalRenderer
    {
        public MenuLook() : base(new Colours()) { RoundedEdges = false; }

        sealed class Colours : ProfessionalColorTable
        {
            public override Color MenuItemSelected => Ui.AccentDeep;
            public override Color MenuItemBorder => Ui.Accent;
            public override Color MenuBorder => Ui.Rim;
            public override Color ToolStripDropDownBackground => Ui.Raised;
            public override Color ImageMarginGradientBegin => Ui.Raised;
            public override Color ImageMarginGradientMiddle => Ui.Raised;
            public override Color ImageMarginGradientEnd => Ui.Raised;
        }
    }

    // ---- filling the controls ----------------------------------------------------------------

    void Refill()
    {
        if (_selected is null || _layout.Find(_selected) is null) _selected = (_layout.Screens.Count > 0 ? _layout.Screens[0].Id : null);
        ShowScreens();
        LoadSelected();
    }

    /// <summary>Redraws the room from the layout.</summary>
    void ShowScreens()
    {
        var screens = new List<SpatialScreen>();
        foreach (ScreenSpec spec in _layout.Screens)
        {
            (int width, int height) = PictureSize(spec);
            bool missing = spec.DisplayName is { } id && !_sources.Any(d => Same(d.Id, id));
            screens.Add(new SpatialScreen(spec, width, height, SourceLabel(spec), missing));
        }
        _space.Show(screens, _selected, Optics);
        if (_glassesStationary) _canvasView.Show(screens, _selected, Optics, _view.GlassesInches);
    }

    void LoadSelected()
    {
        ScreenSpec? spec = _selected is null ? null : _layout.Find(_selected);
        bool has = spec is not null;
        foreach (Control c in new Control[] { _name, _source, _side, _height, _size, _depth, _turn, _curve, _tilt, _bright, _visible, _follows, _sizes })
            c.Enabled = has;

        _choices.Clear();
        foreach (DisplayInfo d in _sources)
            _choices.Add(new SourceChoice(ScreenSpec.DisplaySource(d.Id), d.ScalePercent is var scale && scale != 100
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{d.Label}  ·  Windows {scale}%") : d.Label));
        _choices.Add(new SourceChoice(ScreenSpec.TestSource, "Test picture"));

        Quietly(() =>
        {
            _source.Text = "";
            if (spec is null)
            {
                _name.Text = "";
                return;
            }
            _name.Text = spec.Name;
            SourceChoice? current = _choices.FirstOrDefault(c => Same(c.Source, spec.Source));
            if (current is null)
            {
                current = new SourceChoice(spec.Source, spec.Window is { } window
                    ? $"Window: {(window.Title.Length > 0 ? window.Title : window.Program)}"
                    : "A monitor that is not connected");
                _choices.Add(current);
            }
            _source.Text = current.Text;
            (int w, int h) = PictureSize(spec);
            _side.Value = -spec.YawDeg;
            _height.Value = spec.PitchDeg;
            _size.Value = _glassesStationary ? CanvasInches(spec) : spec.DiagonalInches(w, h, Optics);
            _depth.Value = spec.Distance * FeetPerMetre;
            _turn.Value = spec.TurnDeg;
            _curve.Value = spec.CurveDeg;
            _tilt.Value = spec.TiltDeg;
            _bright.Value = spec.Brightness * 100f;
        });
        ShowToggles(spec);
        UpdateButtons();
    }

    /// <summary>Shown, follows me, shape and refresh of the selected screen. Shape and refresh only mean something for an extra monitor.</summary>
    void ShowToggles(ScreenSpec? spec)
    {
        _visible.On = spec?.Visible ?? false;
        _visible.Text = spec is { Visible: false } ? "Hidden" : "Shown";
        _follows.On = spec?.FollowsMe ?? false;
        bool virtualMonitor = spec is not null && (CanAddMonitors || VirtualMonitors.Installed) && VirtualMonitors.IsVirtualId(spec.DisplayName);
        _shape.Enabled = virtualMonitor;
        _rate.Enabled = spec is not null;
        (string name, _, _, _) = Shapes.FirstOrDefault(s => spec is not null && s.Width == spec.PixelWidth && s.Height == spec.PixelHeight, Shapes[0]);
        _shape.Text = virtualMonitor ? name : "Shape (extra monitors)";
        bool light = spec is { RefreshHz: 60 };
        _rate.Text = light ? "60 Hz" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{_glassesHz} Hz");
        _rate.On = spec is not null && !light;
        _reading.Text = ReadingNames[Math.Clamp(spec?.Reading ?? 0, 0, 2)];
        _reading.On = spec is { Reading: > 0 };
        _sbs.On = spec?.SideBySide ?? false;
    }

    void UpdateButtons() => _remove.Enabled = _selected is not null && (CanRemove(_selected) || ShowsVirtual(_selected));

    void LoadView()
    {
        Quietly(() =>
        {
            _delay.Value = _view.DelayMs;
            _fov.Value = _view.FovDeg;
            if (_camFov is not null) _camFov.Value = _view.CameraFovDeg;
            if (_reach is not null) _reach.Value = _view.HandReach * 100f;
            _level.Value = _view.LevelDeg;
            _roll.Value = _view.RollDeg;
            _zoom.Value = _view.Zoom * 100f;
            _glassesSize.Value = _view.GlassesInches;
            _glassesDistance.Value = _view.GlassesMeters;
            _easy.Value = _view.EasyReading * 100f;
        });
        ShowViewToggles();
    }

    void ShowViewToggles()
    {
        _ruler.On = _view.Ruler;
        _arrows.On = _arrowsRoom.On = _arrowsFollow.On = _view.EdgeArrows;
        _peek.On = _view.PeekDown;
        _aimMode.On = _view.HandAim;
        _camFlip.On = _view.CameraFlipped;
        _lookClick.On = _view.LookClick;
        _barOn.On = _view.ScreenControls;
        _lockOn.On = _view.LockScreens;
        _lightOff.On = _view.HandLight == 0;
        _lightOn.On = _view.HandLight == 1;
        _lightStrong.On = _view.HandLight == 2;
        _vrSteady.On = _view.VrSteady;
        _autoPlain.On = _view.AutoPlain;
        _pointerOff.On = !_view.LookPointer;
        _pointerJump.On = _view.LookPointer && !_view.LookFollow;
        _pointerFollow.On = _view.LookPointer && _view.LookFollow;
        _focus.On = _view.LookFocus;
        _focus.Enabled = _view.LookPointer;
        _dim.On = _view.Dim;
        _drift.On = _view.Follow;
        foreach ((_, float degrees, PillButton pill) in _steadyPills) pill.On = MathF.Abs(_view.SteadyDeg - degrees) < 0.01f;
        bool handsOn = _view.Hands && HandInput.Installed;
        _hands.On = handsOn;
        _hands.Text = handsOn ? "Hand gestures: on" : "Hand gestures: off";
        _xhHands.On = handsOn;
        _xhHands.Text = handsOn ? "Hands: on" : "Hands: off";
        _xhRay.On = _view.HandAim;
        _xhFlip.On = _view.CameraFlipped;
        _xhLook.On = _view.LookClick;
        _xhLight0.On = _view.HandLight == 0;
        _xhLight1.On = _view.HandLight == 1;
        _xhLight2.On = _view.HandLight == 2;
        ShowXrHomeSteps();
        _break.On = _view.BreakMinutes > 0;
        _break.Text = _view.BreakMinutes > 0 ? $"Break reminder: every {_view.BreakMinutes} min" : "Break reminder: off";
        _hud.On = _view.Hud;
        _voice.On = _view.Voice;
        _pad.On = _view.Gamepad;
        _wide3d.On = _view.Wide3D;
        _hudOn.On = _view.Hud;
        _voiceHud.On = _view.Voice;
        _replies.On = _view.VoiceReplies;
        foreach ((int flag, PillButton pill) in _hudPartPills) pill.On = (_view.HudParts & flag) != 0;
        _hudPreview.Show(_view.HudParts, _view.Voice);
    }

    string SourceLabel(ScreenSpec spec)
    {
        if (spec.Window is { } window) return "window · " + WindowFinder.FriendlyName(window.Program);
        if (spec.DisplayName is not { } id) return "test picture";
        DisplayInfo? d = _sources.FirstOrDefault(x => Same(x.Id, id));
        if (d is null) return "not connected";
        string size = spec.PixelWidth > 0 ? $"{spec.PixelWidth}×{spec.PixelHeight}" : $"{d.Bounds.Width}×{d.Bounds.Height}";
        return VirtualMonitors.IsVirtual(d) ? $"extra monitor · {size}" : $"monitor · {size}";
    }

    // ---- building blocks -------------------------------------------------------------------------

    void Place(PillButton pill, Control parent, string text, int x, int y, int width, int height, PillButton.Looks look, string hint)
    {
        pill.Text = text;
        if (pill.Font == Control.DefaultFont) pill.Font = Font;
        pill.SetBounds(x, y, width, height);
        pill.Look = look;
        pill.Hint = hint;
        pill.HintWanted += h => { if (h.Length > 0) _hint.Text = h; };
        pill.MouseLeave += (_, _) => _hint.Text = _defaultHint;
        parent.Controls.Add(pill);
    }

    void Head(Control page, string text, ref int y)
    {
        var heading = new Heading { Text = text };
        heading.SetBounds(20, y, InspectorWidth - 40, 22);
        page.Controls.Add(heading);
        y += 30;
    }

    SliderRow Slider(Control page, string caption, float min, float max, float step, float reset, int decimals, string unit, bool fromZero,
        string hint, ref int y, Action<float> changed, int width = InspectorWidth - 40, Func<float, string>? text = null, int valueWidth = 62)
    {
        var row = new SliderRow
        {
            Caption = caption, Min = min, Max = max, Step = step, ResetTo = reset, Decimals = decimals, Unit = unit,
            FromZero = fromZero, Hint = hint, Font = Font, ValueText = text, ValueWidth = valueWidth,
        };
        row.SetBounds(20, y, width, 34);
        row.Changed += changed;
        row.HintWanted += text => _hint.Text = text;
        row.MouseLeave += (_, _) => _hint.Text = _defaultHint;
        page.Controls.Add(row);
        y += 36;
        return row;
    }

    /// <summary>A small box asking for a profile name. Null if cancelled.</summary>
    string? AskName(string current)
    {
        using var box = new Form
        {
            Text = "Profile name", Font = Font, BackColor = Ui.Inspector, ForeColor = Ui.Ink, Icon = AppIcon.Value,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(340, 110),
            AutoScaleDimensions = new SizeF(96f, 96f), AutoScaleMode = AutoScaleMode.Dpi,
        };
        var name = new TextBox { Text = current, BackColor = Ui.Raised, ForeColor = Ui.Ink, BorderStyle = BorderStyle.FixedSingle };
        name.SetBounds(20, 20, 300, 28);
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Ui.Raised, ForeColor = Ui.Ink };
        ok.SetBounds(140, 62, 84, 32);
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Ui.Raised, ForeColor = Ui.Ink };
        cancel.SetBounds(236, 62, 84, 32);
        box.Controls.AddRange([name, ok, cancel]);
        box.AcceptButton = ok;
        box.CancelButton = cancel;
        return box.ShowDialog(this) == DialogResult.OK ? name.Text.Trim() : null;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Windows 11: a title bar in the app's own colour, instead of a white strip on a dark window.
        int dark = 1, caption = ColorRef(Ui.Back), border = ColorRef(Ui.Line), text = ColorRef(Ui.Ink);
        // Older Windows ignores these; nothing to do if it says no.
        _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, 35, ref caption, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, 36, ref text, sizeof(int));
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closing this window quits XrShift completely, as people expect. (Minimise it to keep XrShift running.)
        if (HideOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            QuitRequested?.Invoke();
        }
        base.OnFormClosing(e);
    }

    static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

/// <summary>A page with the aurora as its backdrop. Cards and labels on it show the aurora around their corners.</summary>
internal sealed class AuroraPanel : System.Windows.Forms.Panel
{
    public AuroraPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Back;
    }

    protected override void OnPaintBackground(PaintEventArgs e) => Ui.PaintAurora(e.Graphics, ClientRectangle);
}
