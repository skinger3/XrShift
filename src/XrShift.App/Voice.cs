using System.Globalization;
using System.Speech.Recognition;

namespace XrShift.App;

/// <summary>
/// Spoken commands, through the speech recognizer that comes with Windows: it runs on this PC, offline, and only
/// listens for XrShift's own short list of phrases, each starting with "Shift" so ordinary talk never triggers one.
/// Uses Windows' default microphone (the glasses' own, when Windows has it as default).
/// </summary>
internal sealed class Voice : IDisposable
{
    /// <summary>What can be said after "Shift", and the command each means.</summary>
    public static readonly (string Phrase, string Command)[] Phrases =
    [
        ("recenter", "recentre"), ("center", "recentre"), ("front", "recentre"),
        ("hide", "hide"), ("hide screens", "hide"), ("show", "show"), ("show screens", "show"),
        ("move", "move"), ("move screen", "move"), ("put it here", "move"), ("here", "move"),
        ("bigger", "bigger"), ("smaller", "smaller"),
        ("game mode", "game"), ("info", "hud"), ("heads up", "hud"),
        ("home", "home"), ("settings", "settings"), ("next profile", "profile"), ("record", "record"),
    ];

    readonly SpeechRecognitionEngine _engine;

    /// <summary>A command was heard: its name (from <see cref="Phrases"/>). Raised on a background thread.</summary>
    public event Action<string>? Heard;

    Voice(SpeechRecognitionEngine engine)
    {
        _engine = engine;
        var phrases = new Choices(Phrases.Select(p => p.Phrase).Distinct().ToArray());
        var grammar = new GrammarBuilder("shift") { Culture = engine.RecognizerInfo.Culture };
        grammar.Append(phrases);
        _engine.LoadGrammar(new Grammar(grammar) { Name = "XrShift" });
        _engine.SpeechRecognized += (_, e) =>
        {
            if (e.Result.Confidence < 0.6f) return;
            string said = e.Result.Text.Trim();
            string rest = said.Length > 5 ? said[5..].Trim().ToLowerInvariant() : "";
            string? command = Phrases.FirstOrDefault(p => p.Phrase == rest).Command;
            if (command is not null) Heard?.Invoke(command);
        };
        _engine.SetInputToDefaultAudioDevice();
        _engine.RecognizeAsync(RecognizeMode.Multiple);
    }

    /// <summary>Starts listening, or explains why it cannot (no English recognizer, no microphone).</summary>
    public static Voice? TryStart(out string problem)
    {
        problem = "";
        try
        {
            RecognizerInfo? info = SpeechRecognitionEngine.InstalledRecognizers()
                .OrderByDescending(r => r.Culture.Name == CultureInfo.CurrentUICulture.Name)
                .FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
            if (info is null)
            {
                problem = "Windows has no English speech recognizer. Add one in Settings > Time & language > Speech.";
                return null;
            }
            return new Voice(new SpeechRecognitionEngine(info));
        }
        catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            problem = "No microphone to listen with: " + e.Message;
            return null;
        }
    }

    public void Dispose()
    {
        try { _engine.RecognizeAsyncCancel(); } catch (InvalidOperationException) { }
        _engine.Dispose();
    }
}
