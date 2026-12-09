namespace XrShift.App;

/// <summary>
/// Every way to command XrShift, in one list: the Commands page in the app and the commands box in the glasses
/// (Ctrl+Alt+/, "Shift, commands", or the quick menu) both read from here, so they never disagree.
/// </summary>
internal static class Commands
{
    /// <summary>One command: what to press or say, what it does, and whether it is an everyday one (shown in the glasses).</summary>
    public sealed record Entry(string Trigger, string Does, bool Everyday = true);

    public sealed record Group(string Title, string Hint, IReadOnlyList<Entry> Entries);

    public static IReadOnlyList<Group> All(string recentreKey = "Ctrl+Alt+0") =>
    [
        new("Keys", "Hold Ctrl and Alt, then press the key. They work from any program.",
        [
            new(Short(recentreKey), "Screens in front of you"),
            new("P", "Move a screen: look at it, press, look, press"),
            new("T", "Next layout: one, side by side, three..."),
            new("F", "Focus: one screen fills the view; again undoes"),
            new("B", "Hide or show all screens"),
            new("I", "Heads-up display on or off"),
            new("/", "This list of commands"),
            new("S", "Settings window"),
            new("G", "Game mode: the glasses as a plain monitor"),
            new("Enter", "XR Home: open windows and apps"),
            new("1 to 4", "Switch profile"),
            new("PgUp  PgDn", "Everything bigger or smaller"),
            new("A", "Arrows to screens out of view"),
            new("W", "Throw your window to where you look"),
            new("Q", "Quit XrShift"),
            new("M", "Mouse to where you look", false),
            new("L", "Mouse follows your gaze, on or off", false),
            new("D", "Look to click, on or off", false),
            new("K", "Hand gestures on or off", false),
            new("R", "Record a clip", false),
            new("V", "VR mode (SteamVR)", false),
            new("H", "Status line", false),
            new("[  ]", "Glasses delay down, up", false),
            new("-  =", "View angle down, up", false),
        ]),
        new("Voice", "Say \"Shift\" first, then the command. Turn on in the HUD page. Works offline.",
        [
            new("recenter", "Screens in front of you"),
            new("hide  /  show", "Hide or show all screens"),
            new("move  /  put it here", "Move the screen you look at"),
            new("side by side  /  one screen", "Lay the screens out"),
            new("next layout  /  focus", "Next layout, one screen big"),
            new("bigger  /  smaller", "Everything bigger or smaller"),
            new("heads up", "HUD on or off"),
            new("commands", "This list (\"close\" hides it)"),
            new("status report", "Time, battery, system"),
            new("what time is it", "The time", false),
            new("battery", "Battery level", false),
            new("system status", "Processor, graphics, fps"),
            new("what's playing", "The song or video playing"),
            new("pause  /  play", "Media playback"),
            new("next track  /  previous track", "Skip media"),
            new("timer five minutes", "Timer in the HUD (1 to 90 min)"),
            new("cancel timer", "Stops the timer"),
            new("game mode", "Plain monitor on or off", false),
            new("home  /  settings", "XR Home, settings window", false),
            new("next profile  /  record", "Next profile, record a clip", false),
        ]),
        new("Hands", "Stationary mode, with the Eye camera. Hand gestures on in the Hands page.",
        [
            new("Point, pinch", "Click where the ring is"),
            new("Pinch and move", "Drag"),
            new("Pinch and hold", "Right click"),
            new("Thumb to middle, move", "Scroll"),
            new("Pinch a screen's edge", "Move that screen"),
            new("Both hands pinch, pull", "Resize a screen"),
            new("Thumb up", "Quick menu"),
            new("Open palm, hold still", "Recentre"),
            new("Fist", "Hide all; again to show"),
        ]),
        new("Controller", "Any Xbox-style game controller.",
        [
            new("View + Menu", "Quick menu"),
            new("D-pad or stick", "Move in the menu"),
            new("A  /  B", "Pick  /  close"),
        ]),
    ];

    static string Short(string key) => key.StartsWith("Ctrl+Alt+", StringComparison.Ordinal) ? key["Ctrl+Alt+".Length..] : key;
}
