using System.Globalization;
using XrShift.Scene;
using XrShift.Tracking;

namespace XrShift.App;

/// <summary>What the wearer has tuned by eye, kept between runs in the settings folder.</summary>
internal sealed record ViewSettings
{
    /// <summary>
    /// The delay may go below zero: the user turned it down to 0 and may want less prediction still
    /// than the app's own measured delay. The total never goes below no prediction at all.
    /// </summary>
    public const float MinDelayMs = -10, MaxDelayMs = 60, MinFovDeg = 30, MaxFovDeg = 70, MaxLevelDeg = 15, MaxRollDeg = 8;

    /// <summary>
    /// The user was happy with 25 ms of prediction when the app's own share measured 8.3 ms (one
    /// 120 Hz refresh), which leaves this much for the glasses.
    /// </summary>
    public const float DefaultDelayMs = 16.5f;

    /// <summary>
    /// How long the glasses take to show a frame once the PC starts sending it. The app measures its
    /// own share of the delay and adds this to know how far ahead to predict the head.
    /// </summary>
    public float DelayMs { get; init; } = DefaultDelayMs;
    /// <summary>How wide the picture is in the glasses, in degrees.</summary>
    public float FovDeg { get; init; } = DisplayOptics.OnePro.HorizontalFovDeg;
    /// <summary>
    /// Corrects the angle between the motion sensor and the display, which was only measured through
    /// posture. + moves everything up. When it is wrong, screens tilt and rise as the head turns away.
    /// </summary>
    public float LevelDeg { get; init; }
    /// <summary>The same for sideways lean: + turns everything clockwise.</summary>
    public float RollDeg { get; init; }
    public bool Ruler { get; init; }
    /// <summary>The mouse pointer jumps to the screen the wearer turns to look at.</summary>
    public bool LookPointer { get; init; }
    /// <summary>With <see cref="LookPointer"/>: the window looked at also gets the keyboard.</summary>
    public bool LookFocus { get; init; }
    /// <summary>
    /// With <see cref="LookPointer"/>: the pointer rides the middle of the view all the time (aim with the head,
    /// click with the mouse) instead of jumping once to each screen looked at.
    /// </summary>
    public bool LookFollow { get; init; }
    /// <summary>The screens drift after the head when it turns far away, and settle in front again.</summary>
    public bool Follow { get; init; }
    /// <summary>Gesture mode: hands seen by the glasses' camera (in Anchor mode) steer the pointer and pinch to click.</summary>
    public bool Hands { get; init; }
    /// <summary>A reminder in the glasses to rest the eyes every so many minutes. 0 = never.</summary>
    public int BreakMinutes { get; init; }
    /// <summary>All screens bigger or smaller together, 1 = as arranged.</summary>
    public float Zoom { get; init; } = 1f;
    public const float MinZoom = 0.5f, MaxZoom = 1.6f;
    /// <summary>Screens the wearer is not looking at are shown darker.</summary>
    public bool Dim { get; init; }
    /// <summary>
    /// Stationary mode: how wide the picture the glasses hold still is, in degrees. It matches the screen size set
    /// in the glasses' own menu; bigger leaves room for screens further to the sides, at the cost of sharpness.
    /// </summary>
    /// <summary>The screen size and distance set in the glasses' own menu (Spatial Screen), for stationary mode.
    /// The One Pro starts at 171 inches at 4 m: the whole view, about 50.7 degrees across.</summary>
    public float GlassesInches { get; init; } = 171f;
    public float GlassesMeters { get; init; } = 4f;
    public const float MinGlassesInches = 40, MaxGlassesInches = 400, MinGlassesMeters = 1, MaxGlassesMeters = 10;
    /// <summary>How wide the picture the glasses hold still is, from their menu's size and distance (16:9).</summary>
    public float HeldFovDeg => HeldAngle(GlassesInches, GlassesMeters);
    /// <summary>The same for a picture of another shape: 32:9 in the glasses' UltraWide mode.</summary>
    public float HeldFovFor(float aspect) => HeldAngle(GlassesInches, GlassesMeters, aspect);
    public static float HeldAngle(float inches, float meters, float aspect = 16f / 9f)
    {
        float wide = inches * 0.0254f * aspect / MathF.Sqrt(aspect * aspect + 1f); // the picture's width from its diagonal
        return Math.Clamp(2f * MathF.Atan(wide / 2f / MathF.Max(meters, 0.5f)) * 180f / MathF.PI, 20f, 150f);
    }
    /// <summary>
    /// Follow mode anti-shake: head movements up to about this many degrees are smoothed away so screens sit still.
    /// 0 is off. The glasses' own Stabilizer does this in their Anchor mode; this is XrShift's for Follow.
    /// </summary>
    public float SteadyDeg { get; init; } = 0.4f;
    /// <summary>A game or video that goes full screen on the glasses gets them to itself (Plain screen) until it closes.</summary>
    public bool AutoPlain { get; init; } = true;
    /// <summary>
    /// Stationary: how much bigger a pixel of the glasses' held picture looks than XrShift draws it, from the size
    /// and distance in the glasses' menu (1 at their default). Only lines up looking and pointing with the picture.
    /// </summary>
    public float CanvasGain => (960f / XrShift.Scene.CanvasLayout.NominalFocal) / MathF.Tan(HeldFovDeg * MathF.PI / 360f);
    public static readonly (string Name, float Degrees)[] SteadyLevels = [("Off", 0f), ("Light", 0.2f), ("Medium", 0.4f), ("Strong", 0.8f)];
    /// <summary>Arrows at the edges of the view point the way to screens that are out of sight.</summary>
    public bool EdgeArrows { get; init; } = true;
    /// <summary>Reading without glasses or contacts: 0 = off, 1 = strongest sharpening and contrast.</summary>
    public float EasyReading { get; init; }
    /// <summary>Follow mode: looking down past the screens fades them out, so you can see the keyboard and desk.
    /// Off by default: it only helps with the glasses' own dimming set to clear, which XrShift cannot change.</summary>
    public bool PeekDown { get; init; }
    /// <summary>Hand gestures: point with a ray from the hand and pinch to click (true), or steer like a touchpad (false).</summary>
    public bool HandAim { get; init; } = true;
    /// <summary>How wide the glasses' camera sees, degrees: lines the hand's ray up with what it points at.</summary>
    public float CameraFovDeg { get; init; } = 70f;
    /// <summary>How far the pointer travels for a hand movement: 1 is a plain ray from the shoulder, higher needs less arm.</summary>
    public float HandReach { get; init; } = 1.6f;
    public const float MinHandReach = 1f, MaxHandReach = 2.5f;
    public const float MinCameraFovDeg = 40, MaxCameraFovDeg = 120;
    /// <summary>The camera picture arrives upside down.</summary>
    public bool CameraFlipped { get; init; }
    /// <summary>Look to click: rest your gaze on something until the rings fill to click it, no hands needed.</summary>
    public bool LookClick { get; init; }
    /// <summary>Look just below a screen and its controls appear there (move, size, turn, hide, play and volume).</summary>
    public bool ScreenControls { get; init; } = true;
    /// <summary>Screens stay where they are: hands and the controls cannot move or resize them.</summary>
    public bool LockScreens { get; init; }
    /// <summary>Help for the hand camera in poor light: 0 off, 1 lift dark pictures, 2 strong.</summary>
    public int HandLight { get; init; } = 1;
    /// <summary>
    /// VR games run at half the glasses' refresh (60 frames a second on 120 Hz), each frame shown twice: half the
    /// work for the graphics card, so the game keeps up instead of skipping frames.
    /// </summary>
    public bool VrSteady { get; init; } = true;
    /// <summary>Heads-up strip at the top of the view: time, battery, what is playing, how busy the PC is.</summary>
    public bool Hud { get; init; }
    /// <summary>Which parts of the heads-up display show (<see cref="HudParts"/> flags).</summary>
    public int HudParts { get; init; } = App.HudParts.All;
    /// <summary>The voice assistant answers out loud, as well as in the heads-up display.</summary>
    public bool VoiceReplies { get; init; } = true;
    /// <summary>Spoken commands through Windows' own offline speech recognition ("screens, recentre").</summary>
    public bool Voice { get; init; }
    /// <summary>A game controller can drive XrShift: View + Menu together opens the quick menu in the glasses.</summary>
    public bool Gamepad { get; init; } = true;
    /// <summary>The first-run tour in the glasses has been seen.</summary>
    public bool TourDone { get; init; }
    /// <summary>
    /// When the glasses show a desktop twice as wide (3840x1080), it is their 3D mode: draw a picture per eye. Off for
    /// glasses whose 3840x1080 is a flat ultrawide picture.
    /// </summary>
    public bool Wide3D { get; init; } = true;

    public static ViewSettings Default { get; } = new();

    static string FilePath => Path.Combine(TrackingConfig.Folder, "view.txt");

    public static ViewSettings Load()
    {
        try
        {
            if (File.Exists(FilePath) && TryParse(File.ReadAllText(FilePath), out ViewSettings settings))
                return settings;
        }
        catch (IOException) { }
        return Default;
    }

    public void Save()
    {
        Directory.CreateDirectory(TrackingConfig.Folder);
        File.WriteAllText(FilePath, ToText());
    }

    public string ToText() => string.Create(CultureInfo.InvariantCulture,
        $"delay={DelayMs:F1};fov={FovDeg:F2};level={LevelDeg:F2};roll={RollDeg:F2};ruler={(Ruler ? 1 : 0)};look={(LookPointer ? (LookFollow ? 2 : 1) : 0)};focus={(LookFocus ? 1 : 0)};zoom={Zoom:F2};dim={(Dim ? 1 : 0)};drift={(Follow ? 1 : 0)};break={BreakMinutes};hands={(Hands ? 1 : 0)};gin={GlassesInches:F0};gm={GlassesMeters:F1};arrows={(EdgeArrows ? 1 : 0)};easy={EasyReading:F2};peek={(PeekDown ? 1 : 0)};aim={(HandAim ? 1 : 0)};camfov={CameraFovDeg:F1};camflip={(CameraFlipped ? 1 : 0)};lookclick={(LookClick ? 1 : 0)};bar={(ScreenControls ? 1 : 0)};lock={(LockScreens ? 1 : 0)};light={HandLight};vrsteady={(VrSteady ? 1 : 0)};hud={(Hud ? 1 : 0)};voice={(Voice ? 1 : 0)};pad={(Gamepad ? 1 : 0)};tour={(TourDone ? 1 : 0)};wide3d={(Wide3D ? 1 : 0)};reach={HandReach:F2};hudparts={HudParts};replies={(VoiceReplies ? 1 : 0)};steady={SteadyDeg:F2};autoplain={(AutoPlain ? 1 : 0)}");

    /// <summary>Reads the saved text. Settings added in later versions may be missing; the two original ones may not.</summary>
    public static bool TryParse(string text, out ViewSettings settings)
    {
        settings = Default;
        float? delay = null, fov = null;
        float level = 0, roll = 0, ruler = 0, look = 0, focus = 0, zoom = 1, dimmed = 0, drift = 0, rest = 0, hands = 0, held = 0, gin = 0, gm = 0, arrows = 1, easy = 0, peek = 0, aim = 1, camfov = 70, camflip = 0, lookclick = 0, bar = 1, locked = 0, light = 1, vrsteady = 1, hud = 0, voice = 0, pad = 1, tour = 0, wide3d = 1, reach = 1.6f, hudparts = App.HudParts.All, replies = 1, steady = 0.4f, autoplain = 1;
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] kv = part.Split('=');
            if (kv.Length != 2 || !float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                return false;
            switch (kv[0].Trim().ToLowerInvariant())
            {
                case "delay": delay = value; break;
                case "fov": fov = value; break;
                case "level": level = value; break;
                case "roll": roll = value; break;
                case "ruler": ruler = value; break;
                case "look": look = value; break;
                case "focus": focus = value; break;
                case "zoom": zoom = value; break;
                case "dim": dimmed = value; break;
                case "drift": drift = value; break;
                case "break": rest = value; break;
                case "hands": hands = value; break;
                case "held": held = value; break;
                case "gin": gin = value; break;
                case "gm": gm = value; break;
                case "arrows": arrows = value; break;
                case "easy": easy = value; break;
                case "peek": peek = value; break;
                case "aim": aim = value; break;
                case "camfov": camfov = value; break;
                case "reach": reach = value; break;
                case "hudparts": hudparts = value; break;
                case "replies": replies = value; break;
                case "steady": steady = value; break;
                case "autoplain": autoplain = value; break;
                case "camflip": camflip = value; break;
                case "lookclick": lookclick = value; break;
                case "bar": bar = value; break;
                case "lock": locked = value; break;
                case "light": light = value; break;
                case "vrsteady": vrsteady = value; break;
                case "hud": hud = value; break;
                case "voice": voice = value; break;
                case "pad": pad = value; break;
                case "tour": tour = value; break;
                case "wide3d": wide3d = value; break;
                default: return false;
            }
        }
        if (delay is not { } d || fov is not { } f) return false;
        if (d < MinDelayMs || d > MaxDelayMs || f < MinFovDeg || f > MaxFovDeg) return false;
        settings = new ViewSettings
        {
            DelayMs = d,
            FovDeg = f,
            LevelDeg = Math.Clamp(level, -MaxLevelDeg, MaxLevelDeg),
            RollDeg = Math.Clamp(roll, -MaxRollDeg, MaxRollDeg),
            Ruler = ruler != 0,
            LookPointer = look != 0,
            LookFollow = look >= 2,
            Follow = drift != 0,
            BreakMinutes = (int)Math.Clamp(rest, 0, 240),
            Hands = hands != 0,
            LookFocus = focus != 0,
            Zoom = Math.Clamp(zoom, MinZoom, MaxZoom),
            Dim = dimmed != 0,
            // Older files kept an angle ("held"); a sensible one becomes the size at 4 m, anything else the default.
            GlassesMeters = gm > 0 ? Math.Clamp(gm, MinGlassesMeters, MaxGlassesMeters) : 4f,
            GlassesInches = gin > 0 ? Math.Clamp(gin, MinGlassesInches, MaxGlassesInches)
                : held is >= 30 and <= 70 ? MathF.Round(2f * 4f * MathF.Tan(held / 2f * MathF.PI / 180f) / (0.0254f * 16f / MathF.Sqrt(337f)))
                : 171f,
            EdgeArrows = arrows != 0,
            EasyReading = Math.Clamp(easy, 0f, 1f),
            PeekDown = peek != 0,
            HandAim = aim != 0,
            CameraFovDeg = Math.Clamp(camfov, MinCameraFovDeg, MaxCameraFovDeg),
            HandReach = Math.Clamp(reach, MinHandReach, MaxHandReach),
            HudParts = (int)hudparts & App.HudParts.All,
            VoiceReplies = replies != 0,
            SteadyDeg = Math.Clamp(steady, 0f, 1.5f),
            AutoPlain = autoplain > 0.5f,
            CameraFlipped = camflip != 0,
            LookClick = lookclick != 0,
            ScreenControls = bar != 0,
            LockScreens = locked != 0,
            HandLight = (int)Math.Clamp(light, 0, 2),
            VrSteady = vrsteady != 0,
            Hud = hud != 0,
            Voice = voice != 0,
            Gamepad = pad != 0,
            TourDone = tour != 0,
            Wide3D = wide3d != 0,
        };
        return true;
    }
}

/// <summary>Where the arrangement of screens is kept between runs.</summary>
internal static class LayoutStore
{
    // Follow mode keeps the original file; stationary mode (the glasses holding their picture still) has its own,
    // and so does each other shape of the held picture: UltraWide 32:9 (two screens side by side), 21:9, 16:18.
    static string FilePath(bool stationary) => Path.Combine(TrackingConfig.Folder,
        !stationary ? "layout.json" : Shape.Length == 0 ? "layout-stationary.json" : $"layout-{Shape}.json");

    /// <summary>The shape of the glasses' held picture, for stationary screens: "" for 16:9, "ultrawide" for 32:9, else WxH.</summary>
    public static string Shape { get; set; } = "";

    public static string ShapeOf(int width, int height) =>
        width == 1920 && height == 1080 ? "" : width >= height * 3 ? "ultrawide" : string.Create(CultureInfo.InvariantCulture, $"{width}x{height}");

    public static Workspace? Load(bool stationary = false)
    {
        try
        {
            string path = FilePath(stationary);
            return File.Exists(path) && Workspace.TryParse(File.ReadAllText(path), out Workspace workspace) ? workspace : null;
        }
        catch (IOException) { return null; }
    }

    public static void Save(Workspace workspace, bool stationary = false)
    {
        Directory.CreateDirectory(TrackingConfig.Folder);
        File.WriteAllText(FilePath(stationary), workspace.ToJson());
    }

    /// <summary>
    /// Makes sure every connected monitor (other than the glasses) has a screen. New ones are placed
    /// beside what is already there. Returns the same object when nothing needed adding.
    /// </summary>
    public static Layout WithScreensFor(Layout layout, IEnumerable<DisplayInfo> sources, DisplayOptics optics)
    {
        layout = Reconnect(layout, sources.ToList());
        // Screens of the virtual display driver are dropped once the driver is gone: nothing can bring them back.
        if (!VirtualMonitors.Installed)
        {
            List<ScreenSpec> stale = layout.Screens.Where(s => s.DisplayName is { } id && id.Contains("#MTT1337#", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (ScreenSpec s in stale) layout = layout.Remove(s.Id);
        }
        // A monitor Windows lists without a hardware id is one passing through while monitors are rebuilt (seen
        // as DISPLAY9 to 11, without one, when game mode removed the extra monitors). Its name means nothing later, so it
        // gets no screen, and screens left over from one are dropped once it is gone.
        bool idsKnown = sources.Any(d => d.Id.Contains('#')); // on a PC where Windows gives none, every monitor counts
        bool Passing(string id) => idsKnown && !id.Contains('#');
        var connected = sources.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (ScreenSpec ghost in layout.Screens.Where(s => s.DisplayName is { } id && Passing(id) && !connected.Contains(id)).ToList())
            layout = layout.Remove(ghost.Id);
        foreach (DisplayInfo display in sources.OrderByDescending(d => d.Primary))
        {
            if (layout.Shows(display.Id) || Passing(display.Id)) continue;
            // Friendly names: people know "Laptop screen", not the panel's model number.
            string name = display.Primary && !display.IsGlasses ? "Laptop screen"
                : VirtualMonitors.IsVirtual(display) ? $"Extra monitor {layout.Screens.Count(s => VirtualMonitors.IsVirtualId(s.DisplayName)) + 1}"
                : display.MonitorNames.Length > 0 ? display.MonitorNames[0] : $"Monitor {layout.Screens.Count + 1}";
            layout = layout.Add(layout.PlaceNew(name, ScreenSpec.DisplaySource(display.Id), display.Bounds.Width, display.Bounds.Height, optics));
        }
        return layout;
    }

    /// <summary>
    /// A monitor's Windows path changes when it moves to another graphics card (the laptop panel does with
    /// Advanced Optimus). A screen whose monitor is missing is pointed at the connected monitor with the same
    /// hardware id, so it keeps its place instead of showing "not connected" beside a new copy.
    /// </summary>
    static Layout Reconnect(Layout layout, List<DisplayInfo> sources)
    {
        static string? Hardware(string id)
        {
            string[] parts = id.Split('#');
            return parts.Length > 2 ? parts[1] : null;
        }
        foreach (ScreenSpec spec in layout.Screens.ToList())
        {
            if (spec.DisplayName is not { } id || sources.Any(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase))) continue;
            if (Hardware(id) is not { } hardware) continue;
            DisplayInfo? same = sources.FirstOrDefault(d => string.Equals(Hardware(d.Id), hardware, StringComparison.OrdinalIgnoreCase) && !layout.Shows(d.Id));
            if (same is not null) layout = layout.With(spec with { Source = ScreenSpec.DisplaySource(same.Id) });
        }
        return layout;
    }
}
