using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace XrShift.App;

/// <summary>One hand as the helper saw it: 21 points across the camera picture (x right, y down, 0..1).</summary>
internal sealed record TrackedHand(string Side, float Score, Vector3[] Points);

/// <summary>What the helper reported last.</summary>
internal sealed record HandFrame(double At, bool Camera, IReadOnlyList<TrackedHand> Hands);

/// <summary>
/// Hand tracking for gesture mode. Runs the helper (Google's MediaPipe in its own Python environment in
/// %LOCALAPPDATA%\XrShift\hands, set up by scripts\hands\setup.ps1), which reads the glasses' camera while the
/// glasses are in Anchor mode and sends hand points here over UDP on this PC only.
/// Nothing in this class or the helper ever sends anything to the glasses.
/// </summary>
internal sealed class HandInput : IDisposable
{
    public const int Port = 52411;

    static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XrShift", "hands");
    static string Python => Path.Combine(Home, "venv", "Scripts", "python.exe");
    static string Model => Path.Combine(Home, "hand_landmarker.task");

    /// <summary>
    /// Asks the helper to save the next 10 seconds of camera pictures as recording.bin in its folder, for tuning
    /// the hand tracking on real pictures. They stay on this PC.
    /// </summary>
    public static void RequestRecording()
    {
        try
        {
            Directory.CreateDirectory(Home);
            File.WriteAllText(Path.Combine(Home, "record-request"), "");
            Log.Line("Hands: recording 10 s of camera pictures for tuning (recording.bin in the hands folder).");
        }
        catch (IOException e) { Log.Line("Hands: could not ask for a recording: " + e.Message); }
    }
    static string Script => Path.Combine(AppContext.BaseDirectory, "hands", "handserver.py");

    /// <summary>The helper's Python environment, model and script are all there.</summary>
    public static bool Installed => File.Exists(Python) && File.Exists(Model) && File.Exists(Script);

    readonly Stopwatch _clock = Stopwatch.StartNew();
    UdpClient? _udp;
    Thread? _listener;
    Process? _helper;
    volatile HandFrame? _latest;
    // Finger mix-ups of a picture or two (index and little finger swapped in a dim room) are held back.
    readonly XrShift.Scene.HandGlitches _glitches = new();
    /// <summary>Finger mix-ups held back so far.</summary>
    public int GlitchesHeld => _glitches.Held;
    volatile bool _running;
    string _lastError = "";

    volatile byte[]? _preview;
    int _previewCount;

    /// <summary>The latest small picture of what the camera sees, hands drawn on (JPEG), and a count that goes up
    /// with each new one. Kept in memory only.</summary>
    public (byte[]? Jpeg, int Count) Preview => (_preview, Volatile.Read(ref _previewCount));

    double _lightSum;
    int _lightCount;

    /// <summary>How bright the camera picture is, 0..255, over the last moment; -1 if unknown.</summary>
    public double Light { get; private set; } = -1;

    public bool Running => _running;
    public HandFrame? Latest => _latest;
    public double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>The glasses are sending camera frames (they are in Anchor mode) and the helper is getting them.</summary>
    public bool CameraLive => _latest is { Camera: true } f && Now - f.At < 0.6;

    /// <summary>A short word for the settings window and the status line.</summary>
    public string Status =>
        !Installed ? "not set up"
        : !_running ? "off"
        : _helper is { HasExited: true } ? "helper stopped" + (_lastError.Length > 0 ? ": " + _lastError : "")
        : _latest is null ? "starting"
        : !CameraLive ? "switch the glasses to stationary"
        : _latest.Hands.Count == 0 ? "no hand in view"
        : "hand in view";

    /// <param name="light">Help for poor light: 0 off, 1 lift dark pictures, 2 strong (see handserver.py).</param>
    public bool Start(int light = 1)
    {
        if (_running) return true;
        if (!Installed) return false;
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, Port));
            _running = true;
            _listener = new Thread(Listen) { IsBackground = true, Name = "XrShift hands" };
            _listener.Start();

            var start = new ProcessStartInfo(Python)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                WorkingDirectory = Home,
            };
            start.ArgumentList.Add(Script);
            start.ArgumentList.Add("--model");
            start.ArgumentList.Add(Model);
            start.ArgumentList.Add("--port");
            start.ArgumentList.Add(Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // The camera comes through XrShift's own relay, so the glasses have a single listener.
            start.ArgumentList.Add("--host");
            start.ArgumentList.Add("127.0.0.1");
            start.ArgumentList.Add("--camera-port");
            start.ArgumentList.Add(GlassesCamera.RelayPort.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add("--light");
            start.ArgumentList.Add(Math.Clamp(light, 0, 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
            _helper = Process.Start(start);
            if (_helper is not null)
            {
                // MediaPipe chats on stderr; keep only real errors, and never let a full pipe stall the helper.
                _helper.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data is { } line && (line.Contains("Error", StringComparison.Ordinal) || line.Contains("Traceback", StringComparison.Ordinal)))
                        _lastError = line.Length > 160 ? line[..160] : line;
                };
                _helper.OutputDataReceived += (_, _) => { };
                _helper.EnableRaisingEvents = true;
                _helper.Exited += (_, _) =>
                {
                    if (_running) Log.Line("Hand helper stopped by itself" + (_lastError.Length > 0 ? ": " + _lastError : "."));
                };
                _helper.BeginErrorReadLine();
                _helper.BeginOutputReadLine();
            }
            Log.Line("Hand tracking started.");
            return true;
        }
        catch (Exception e) when (e is SocketException or System.ComponentModel.Win32Exception or IOException)
        {
            Log.Line($"Hand tracking could not start: {e.Message}");
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        bool was = _running;
        _running = false;
        try { _udp?.Dispose(); } catch (Exception) { }
        _udp = null;
        try
        {
            if (_helper is { HasExited: false }) _helper.Kill(entireProcessTree: true);
        }
        catch (Exception) { }
        if (_helper is { HasExited: true } && _lastError.Length > 0) Log.Line($"Hand helper: {_lastError}");
        _helper?.Dispose();
        _helper = null;
        _latest = null;
        _preview = null;
        if (was) Log.Line("Hand tracking stopped.");
    }

    void Listen()
    {
        var any = new IPEndPoint(IPAddress.Any, 0);
        // Every 10 seconds a line in the log: what the helper saw, so a "hands do nothing" report can be traced.
        double since = Now, started = Now;
        int messages = 0, pictures = 0, withHand = 0;
        double light = 0, contrast = 0;
        bool heard = false;
        if (_udp is { } u) u.Client.ReceiveTimeout = 2000;
        while (_running && _udp is { } udp)
        {
            if (Now - since >= 10)
            {
                if (heard)
                    Log.Line($"Hands, last 10 s: {pictures} camera pictures, a hand in {withHand}" +
                             (pictures == 0 ? " (no pictures: the glasses send them only in stationary mode)."
                                 : $", light {light / pictures:F0} of 255, contrast {contrast / pictures:F0}."));
                else if (Now - started >= 20)
                    Log.Line("Hands: the helper has not answered yet" + (_lastError.Length > 0 ? ": " + _lastError : "."));
                since = Now;
                messages = pictures = withHand = 0;
                light = contrast = 0;
            }
            try
            {
                byte[] data = udp.Receive(ref any);
                if (data.Length > 4 && data[0] == (byte)'X' && data[1] == (byte)'R' && data[2] == (byte)'P' && data[3] == (byte)'V')
                {
                    _preview = data[4..];
                    Interlocked.Increment(ref _previewCount);
                    continue;
                }
                if (Parse(data, Now, out double lum, out double sd) is { } parsed)
                {
                    IReadOnlyList<Vector3[]> kept = _glitches.Step(parsed.Hands.Select(h => h.Points).ToList(), parsed.At);
                    HandFrame frame = parsed with { Hands = parsed.Hands.Select((h, i) => h with { Points = kept[i] }).ToList() };
                    _latest = frame;
                    heard = true;
                    messages++;
                    if (frame.Camera)
                    {
                        pictures++; light += lum; contrast += sd;
                        _lightSum += lum;
                        if (++_lightCount >= 15) { Light = _lightSum / _lightCount; _lightSum = 0; _lightCount = 0; }
                    }
                    if (frame.Hands.Count > 0) withHand++;
                }
            }
            catch (SocketException) when (_running)
            {
                // Nothing for 2 seconds: go round and maybe write the summary.
            }
            catch (Exception) when (!_running)
            {
                return;
            }
            catch (Exception)
            {
                // A message that does not parse is skipped.
            }
        }
    }

    static HandFrame? Parse(byte[] data, double at, out double lum, out double sd)
    {
        using JsonDocument doc = JsonDocument.Parse(data);
        JsonElement root = doc.RootElement;
        lum = root.TryGetProperty("lum", out JsonElement l) && l.ValueKind == JsonValueKind.Number ? l.GetDouble() : 0;
        sd = root.TryGetProperty("sd", out JsonElement d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0;
        bool camera = root.TryGetProperty("camera", out JsonElement c) && c.ValueKind == JsonValueKind.True;
        var hands = new List<TrackedHand>();
        if (camera && root.TryGetProperty("hands", out JsonElement list))
        {
            foreach (JsonElement hand in list.EnumerateArray())
            {
                JsonElement points = hand.GetProperty("points");
                if (points.GetArrayLength() < 21) continue;
                var p = new Vector3[21];
                int i = 0;
                foreach (JsonElement point in points.EnumerateArray())
                {
                    if (i >= 21) break;
                    p[i++] = new Vector3(point[0].GetSingle(), point[1].GetSingle(), point[2].GetSingle());
                }
                hands.Add(new TrackedHand(
                    hand.TryGetProperty("side", out JsonElement side) ? side.GetString() ?? "" : "",
                    hand.TryGetProperty("score", out JsonElement score) ? score.GetSingle() : 0f,
                    p));
            }
        }
        return new HandFrame(at, camera, hands);
    }

    public void Dispose() => Stop();

    // ---- the mouse ----------------------------------------------------------------------------------

    public static void MoveMouse(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        Point at = Cursor.Position;
        Cursor.Position = new Point(at.X + dx, at.Y + dy);
    }

    public static void MouseButton(bool down) => mouse_event(down ? 0x0002u : 0x0004u, 0, 0, 0, UIntPtr.Zero);

    public static void RightClick()
    {
        mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero);
        mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero);
    }

    /// <summary>Turns the mouse wheel: + scrolls up, one step per notch.</summary>
    /// <summary>Presses a media key (play/pause 0xB3, volume down 0xAE, volume up 0xAF): Windows hands it to whatever is playing.</summary>
    public static void MediaKey(byte key)
    {
        keybd_event(key, 0, 0x0001 /* extended */, UIntPtr.Zero);
        keybd_event(key, 0, 0x0001 | 0x0002 /* up */, UIntPtr.Zero);
    }

    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    public static void Wheel(int notches) => mouse_event(0x0800, 0, 0, unchecked((uint)(notches * 120)), UIntPtr.Zero);

    [DllImport("user32.dll")]
    static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
}
