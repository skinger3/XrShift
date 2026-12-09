using System.Globalization;
using System.Speech.Recognition;
using System.Speech.Synthesis;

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
        ("game mode", "game"), ("info", "hud"), ("heads up", "hud"), ("hud", "hud"),
        ("home", "home"), ("settings", "settings"), ("next profile", "profile"), ("record", "record"),
        ("next layout", "layout"), ("layout", "layout"), ("tile", "layout"), ("side by side", "sidebyside"),
        ("one screen", "onescreen"), ("three screens", "three"), ("focus", "focus"), ("full screen", "focus"), ("theater", "focus"),
        ("commands", "commands"), ("what can I say", "commands"), ("help", "commands"), ("close", "close"),
        ("status report", "report"), ("good morning", "report"), ("good evening", "report"), ("report", "report"),
        ("what time is it", "time"), ("time", "time"), ("battery", "battery"), ("how is the battery", "battery"),
        ("system status", "system"), ("how is the system", "system"), ("diagnostics", "system"),
        ("what's playing", "playing"), ("what is playing", "playing"), ("what song is this", "playing"),
        ("pause", "pause"), ("play", "play"), ("resume", "play"), ("next track", "next"), ("next song", "next"),
        ("skip", "next"), ("previous track", "previous"), ("previous song", "previous"),
        ("cancel timer", "untimer"), ("stop timer", "untimer"),
        ("thank you", "thanks"), ("thanks", "thanks"), ("are you there", "hello"), ("hello", "hello"),
    ];

    /// <summary>Numbers for "Shift, timer five minutes": the words that can be said and their value.</summary>
    static readonly (string Word, int Minutes)[] Numbers =
    [
        ("one", 1), ("two", 2), ("three", 3), ("four", 4), ("five", 5), ("six", 6), ("seven", 7), ("eight", 8), ("nine", 9),
        ("ten", 10), ("twelve", 12), ("fifteen", 15), ("twenty", 20), ("twenty five", 25), ("thirty", 30), ("forty", 40),
        ("forty five", 45), ("fifty", 50), ("sixty", 60), ("ninety", 90), ("a", 1),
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
        // "Shift, timer five minutes", "Shift, set a timer for twenty minutes".
        var timer = new GrammarBuilder("shift") { Culture = engine.RecognizerInfo.Culture };
        timer.Append(new Choices("timer", "set a timer for", "timer for", "set timer"));
        timer.Append(new Choices(Numbers.Select(n => n.Word).ToArray()));
        timer.Append(new Choices("minute", "minutes"));
        _engine.LoadGrammar(new Grammar(timer) { Name = "Timer" });
        _engine.SpeechRecognized += (_, e) =>
        {
            if (e.Result.Confidence < 0.6f) return;
            string said = e.Result.Text.Trim().ToLowerInvariant();
            string rest = said.Length > 5 ? said[5..].Trim() : "";
            if (e.Result.Grammar?.Name == "Timer")
            {
                string words = rest;
                foreach (string lead in new[] { "set a timer for", "timer for", "set timer", "timer" })
                    if (words.StartsWith(lead, StringComparison.Ordinal)) { words = words[lead.Length..].Trim(); break; }
                words = words.Replace("minutes", "").Replace("minute", "").Trim();
                int minutes = Numbers.FirstOrDefault(n => n.Word == words).Minutes;
                if (minutes > 0) Heard?.Invoke($"timer:{minutes}");
                return;
            }
            string? command = Phrases.FirstOrDefault(p => string.Equals(p.Phrase, rest, StringComparison.OrdinalIgnoreCase)).Command;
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

    SpeechSynthesizer? _voice;

    /// <summary>Says <paramref name="text"/> out loud (through Windows' default speakers: the glasses', when worn), cutting off anything still being said.</summary>
    public void Say(string text)
    {
        try
        {
            if (_voice is null)
            {
                _voice = new SpeechSynthesizer();
                _voice.SetOutputToDefaultAudioDevice();
                // A calm, clear voice: Windows' own English voices, the female one first if there is one.
                var voices = _voice.GetInstalledVoices(CultureInfo.CurrentUICulture);
                if (voices.Count == 0 || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "en") voices = _voice.GetInstalledVoices(new CultureInfo("en-US"));
                InstalledVoice? pick = voices.Where(v => v.Enabled && v.VoiceInfo?.Name is not null)
                    .OrderByDescending(v => v.VoiceInfo.Gender == VoiceGender.Female).FirstOrDefault();
                if (pick?.VoiceInfo?.Name is { } name) _voice.SelectVoice(name);
                _voice.Rate = 1;
            }
            _voice.SpeakAsyncCancelAll();
            _voice.SpeakAsync(text);
        }
        catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            Log.Line("Voice replies: " + e.Message);
        }
    }

    public void Dispose()
    {
        try { _voice?.SpeakAsyncCancelAll(); } catch (InvalidOperationException) { }
        _voice?.Dispose();
        try { _engine.RecognizeAsyncCancel(); } catch (InvalidOperationException) { }
        _engine.Dispose();
    }
}
