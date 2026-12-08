using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Numerics;
using Microsoft.Win32;
using XrShift.Tracking;

namespace XrShift.App;

/// <summary>
/// VR mode: the glasses become a seated, rotation-only SteamVR headset. XrShift keeps tracking the head; this
/// class hands the head's direction to XrShift's SteamVR driver through a small block of shared memory, tells
/// the driver where the glasses are, registers the driver with SteamVR and starts SteamVR. SteamVR's finished
/// frames come back through a second block and XrShift's <see cref="VrWindow"/> shows them on the glasses; that
/// window never takes the focus from the game. The driver itself is src/XrShift.SteamVR
/// (C++, built by its build.ps1).
/// </summary>
internal sealed class VrBridge : IDisposable
{
    // Layout shared with driver.cpp: sequence (odd while writing), magic, w, x, y, z, written (QPC ticks).
    const int Size = 64;
    const int Magic = 0x56535258; // 'XRSV'
    readonly MemoryMappedFile _file, _frameFile;
    readonly MemoryMappedViewAccessor _view, _frameView;
    int _sequence;
    readonly object _gate = new();

    // Layout shared with driver.cpp (SharedFrame): sequence, magic 'XRSF', width, height, view format, latest,
    // three texture handles, frame id, written (QPC), vsync (QPC, written here), generation.
    const int FrameSize = 128;
    const int FrameMagic = 0x46535258;

    public VrBridge()
    {
        _file = MemoryMappedFile.CreateOrOpen(@"Local\XrShift.VrPose", Size, MemoryMappedFileAccess.ReadWrite);
        _view = _file.CreateViewAccessor(0, Size);
        _view.Write(4, Magic);
        _frameFile = MemoryMappedFile.CreateOrOpen(@"Local\XrShift.VrFrame", FrameSize, MemoryMappedFileAccess.ReadWrite);
        _frameView = _frameFile.CreateViewAccessor(0, FrameSize);
    }

    /// <summary>The newest frame SteamVR handed over, as the driver describes it.</summary>
    public readonly record struct FrameInfo(int Width, int Height, int ViewFormat, int Latest, long Handle0, long Handle1, long Handle2, long Written, int Generation);

    /// <summary>Reads which shared texture holds SteamVR's newest frame. False while the driver has not shared any.</summary>
    public bool ReadFrame(out FrameInfo frame)
    {
        frame = default;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int before = _frameView.ReadInt32(0);
            if ((before & 1) != 0) { Thread.SpinWait(20); continue; }
            Thread.MemoryBarrier();
            if (_frameView.ReadInt32(4) != FrameMagic) return false;
            var read = new FrameInfo(_frameView.ReadInt32(8), _frameView.ReadInt32(12), _frameView.ReadInt32(16), _frameView.ReadInt32(20),
                _frameView.ReadInt64(24), _frameView.ReadInt64(32), _frameView.ReadInt64(40), _frameView.ReadInt64(56), _frameView.ReadInt32(72));
            Thread.MemoryBarrier();
            if (_frameView.ReadInt32(0) != before) continue;
            frame = read;
            return true;
        }
        return false;
    }

    /// <summary>When XrShift's last frame reached the glasses (Stopwatch ticks): SteamVR times its frames to it.</summary>
    public void WriteVsync(long ticks)
    {
        if (ticks != 0) _frameView.Write(64, ticks);
    }

    /// <summary>Hands the latest head direction to the driver. Called for every motion-sensor reading.</summary>
    public void Publish(Quaternion q)
    {
        lock (_gate)
        {
            _view.Write(0, ++_sequence); // odd: being written
            Thread.MemoryBarrier();
            _view.Write(8, (double)q.W);
            _view.Write(16, (double)q.X);
            _view.Write(24, (double)q.Y);
            _view.Write(32, (double)q.Z);
            _view.Write(40, Stopwatch.GetTimestamp());
            Thread.MemoryBarrier();
            _view.Write(0, ++_sequence); // even: done
        }
    }

    public void Dispose()
    {
        _view.Dispose();
        _file.Dispose();
        _frameView.Dispose();
        _frameFile.Dispose();
    }

    /// <summary>Folder holding the driver as SteamVR wants it (driver.vrdrivermanifest, bin\win64\driver_xrshift.dll).</summary>
    public static string DriverFolder => Path.Combine(AppContext.BaseDirectory, "steamvr", "xrshift");

    /// <summary>The driver was built and shipped with this copy of XrShift.</summary>
    public static bool DriverPresent => File.Exists(Path.Combine(DriverFolder, "bin", "win64", "driver_xrshift.dll"));

    /// <summary>Where SteamVR is installed, or null.</summary>
    public static string? SteamVrFolder()
    {
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam is null) return null;
        var libraries = new List<string> { steam };
        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdf))
                foreach (string line in File.ReadAllLines(vdf))
                {
                    string t = line.Trim();
                    if (!t.StartsWith("\"path\"", StringComparison.Ordinal)) continue;
                    string[] parts = t.Split('"', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3) libraries.Add(parts[^1].Replace(@"\\", @"\"));
                }
        }
        catch (IOException) { }
        return libraries.Select(l => Path.Combine(l, "steamapps", "common", "SteamVR"))
            .FirstOrDefault(p => File.Exists(Path.Combine(p, "bin", "win64", "vrpathreg.exe")));
    }

    /// <summary>
    /// The window of the game SteamVR is showing, found from SteamVR's own log ("StartSceneApplicationTransitionFromProcess(pid, ...)"),
    /// or zero. SteamVR's own tools (Room Setup and the like) do not count.
    /// </summary>
    public static IntPtr SceneWindow()
    {
        try
        {
            if (SteamVrFolder() is not { } steamVr) return IntPtr.Zero;
            string log = Path.GetFullPath(Path.Combine(steamVr, "..", "..", "..", "logs", "vrserver.txt"));
            if (!File.Exists(log)) return IntPtr.Zero;
            string tail;
            using (var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Seek(Math.Max(0, stream.Length - 256 * 1024), SeekOrigin.Begin);
                using var reader = new StreamReader(stream);
                tail = reader.ReadToEnd();
            }
            const string marker = "StartSceneApplicationTransitionFromProcess(";
            for (int at = tail.LastIndexOf(marker, StringComparison.Ordinal); at >= 0; at = at == 0 ? -1 : tail.LastIndexOf(marker, at - 1, StringComparison.Ordinal))
            {
                int start = at + marker.Length, comma = tail.IndexOf(',', start), end = tail.IndexOf('\n', start);
                if (comma < 0 || !int.TryParse(tail.AsSpan(start, comma - start).Trim(), out int pid)) continue;
                string line = end > comma ? tail[comma..end] : tail[comma..];
                if (line.Contains("SteamVR", StringComparison.OrdinalIgnoreCase)) continue; // Room Setup, the dashboard
                // ", <path of the game's program>, steam.app.<id>)": the program, to be sure the number still belongs to it.
                string[] fields = line.Split(',', StringSplitOptions.TrimEntries);
                string program = fields.Length > 1 ? Path.GetFileNameWithoutExtension(fields[1]) : "";
                try
                {
                    using var process = System.Diagnostics.Process.GetProcessById(pid);
                    if (process.HasExited || !string.Equals(process.ProcessName, program, StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
                    return process.MainWindowHandle;
                }
                catch (ArgumentException) { return IntPtr.Zero; } // that game has closed
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Writes what the driver needs to know (the glasses' place on the desktop, side-by-side 3D or not, refresh
    /// and view angle), registers the driver with SteamVR and starts SteamVR. Returns a reason if it could not.
    /// </summary>
    /// <param name="pictureLuid">
    /// The graphics card fit for games, when the frames should come back to XrShift's VR window; null for SteamVR's
    /// own window on the glasses.
    /// </param>
    public static string? Start(Rectangle glasses, double hz, float fovDeg, long? pictureLuid = null)
    {
        if (!DriverPresent) return "the VR driver is not built into this copy of XrShift";
        string? steamVr = SteamVrFolder();
        if (steamVr is null) return "SteamVR is not installed (install it from Steam)";

        // The glasses' own 3D mode shows as a desktop twice as wide (3840x1080): one half per eye.
        bool stereo = glasses.Width >= glasses.Height * 3;
        Directory.CreateDirectory(TrackingConfig.Folder);
        File.WriteAllText(Path.Combine(TrackingConfig.Folder, "vr.txt"), string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{glasses.X},{glasses.Y},{glasses.Width},{glasses.Height},{(stereo ? 1 : 0)},{Math.Round(hz)},{fovDeg:F1},{(pictureLuid is null ? 0 : 1)},{pictureLuid ?? 0:x}"));

        try
        {
            var register = new ProcessStartInfo(Path.Combine(steamVr, "bin", "win64", "vrpathreg.exe")) { UseShellExecute = false, CreateNoWindow = true };
            register.ArgumentList.Add("adddriver");
            register.ArgumentList.Add(DriverFolder);
            using (Process? p = Process.Start(register)) p?.WaitForExit(10000);
            Process.Start(new ProcessStartInfo("steam://rungameid/250820") { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return "could not start SteamVR: " + e.Message;
        }
        Log.Line($"VR mode: glasses at {glasses}, {(stereo ? "side-by-side 3D" : "flat (switch the glasses to 3D for depth)")}, {hz:F0} Hz, "
            + (pictureLuid is null ? "picture in SteamVR's own window" : "picture through XrShift") + "; SteamVR starting.");
        return null;
    }
}
