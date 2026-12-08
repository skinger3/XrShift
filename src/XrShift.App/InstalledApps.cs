using System.Globalization;
using System.Diagnostics;
using System.Reflection;

namespace XrShift.App;

/// <summary>
/// The apps installed on this PC, for XR Home: the Start menu's shortcuts, the ones pinned to the taskbar first.
/// Read once in the background (reading a hundred shortcuts takes a moment) and again every few minutes.
/// </summary>
internal static class InstalledApps
{
    /// <summary>An app: its name, the shortcut that opens it, and the program it runs.</summary>
    internal sealed record App(string Name, string Shortcut, string Target)
    {
        /// <summary>The program's name as its windows report it (no folder, no ".exe").</summary>
        public string Program => Path.GetFileNameWithoutExtension(Target);
    }

    static volatile IReadOnlyList<App> s_apps = [];
    static DateTime s_readAt = DateTime.MinValue;
    static int s_reading;
    static readonly Dictionary<string, Bitmap?> s_icons = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What was found so far (empty until the first reading is done); starts a new reading when stale.</summary>
    public static IReadOnlyList<App> Current
    {
        get
        {
            if (DateTime.UtcNow - s_readAt > TimeSpan.FromMinutes(5) && Interlocked.Exchange(ref s_reading, 1) == 0)
            {
                // The shortcut reader is a COM object of the single-threaded kind.
                var thread = new Thread(() =>
                {
                    try { s_apps = Read(); }
                    catch (Exception e) { Log.Line("XR Home: could not read the installed apps: " + e.Message); }
                    finally { s_readAt = DateTime.UtcNow; s_reading = 0; }
                }) { IsBackground = true, Name = "XrShift apps" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            }
            return s_apps;
        }
    }

    /// <summary>The app's icon at 128 pixels, or null.</summary>
    public static Bitmap? Icon(App app)
    {
        lock (s_icons)
        {
            if (s_icons.TryGetValue(app.Target, out Bitmap? known)) return known;
            Bitmap? icon = null;
            try { using Icon? big = System.Drawing.Icon.ExtractIcon(app.Target, 0, 128); icon = big?.ToBitmap(); } catch (Exception) { }
            return s_icons[app.Target] = icon;
        }
    }

    /// <summary>Opens the app as the Start menu would.</summary>
    public static bool Open(App app)
    {
        try
        {
            using Process? _ = Process.Start(new ProcessStartInfo(app.Shortcut) { UseShellExecute = true });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Log.Line("XR Home: could not open " + app.Name + ": " + e.Message);
            return false;
        }
    }

    // Not apps one opens to use: tools of Windows itself, uninstallers, read-me files and web links.
    static readonly string[] SkipWords = ["uninstall", "readme", "read me", "help", "documentation", "manual", "license", "licence", "release notes", "website", "web site", "support", "setup", "repair", "debug", "safe mode", "configuration", "migration"];
    static readonly string[] SkipFolders = ["Windows Tools", "Administrative Tools", "Accessibility", "System Tools", "Windows PowerShell", "Startup", "Maintenance", "Windows Kits", "Visual Studio Installer"];
    static readonly string[] SkipPrograms = ["cmd", "powershell", "pwsh", "msiexec", "rundll32", "control", "mmc", "regedit", "XrShift", "unins000", "Uninstall", "dotnet", "python", "pythonw", "py", "wsl"];
    // A few everyday apps go first when there are no taskbar pins to go by.
    static readonly string[] Everyday = ["msedge", "chrome", "firefox", "explorer", "spotify", "discord", "steam", "vlc", "horizon-client", "Teams", "ms-teams", "OUTLOOK", "WINWORD", "EXCEL", "Code", "obs64", "Notepad"];

    static List<App> Read()
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return [];
        object shell = Activator.CreateInstance(shellType)!;
        string? TargetOf(string lnk)
        {
            try
            {
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [lnk], CultureInfo.InvariantCulture)!;
                return shellType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null, CultureInfo.InvariantCulture) as string
                    ?? link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null, CultureInfo.InvariantCulture) as string;
            }
            catch (Exception) { return null; }
        }

        var found = new List<(App App, int Rank)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string lnk, int rank)
        {
            string name = Path.GetFileNameWithoutExtension(lnk).Trim();
            string lower = name.ToLowerInvariant();
            if (name.Length == 0 || SkipWords.Any(lower.Contains)) return;
            if (TargetOf(lnk) is not { Length: > 0 } target || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) return;
            string program = Path.GetFileNameWithoutExtension(target);
            if (SkipPrograms.Contains(program, StringComparer.OrdinalIgnoreCase) || program.StartsWith("unins", StringComparison.OrdinalIgnoreCase)) return;
            if (!seen.Add(target) || !seen.Add("name:" + name)) return;
            int everyday = Array.FindIndex(Everyday, e => string.Equals(e, program, StringComparison.OrdinalIgnoreCase));
            found.Add((new App(name, lnk, target), rank == 0 ? 0 : everyday >= 0 ? 1 : 2));
        }

        string pins = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        if (Directory.Exists(pins))
            foreach (string lnk in Directory.EnumerateFiles(pins, "*.lnk")) Add(lnk, 0);
        foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
        {
            if (!Directory.Exists(root)) continue;
            foreach (string lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
            {
                string folder = Path.GetRelativePath(root, Path.GetDirectoryName(lnk) ?? root);
                if (SkipFolders.Any(f => folder.Contains(f, StringComparison.OrdinalIgnoreCase))) continue;
                Add(lnk, 1);
            }
        }
        List<App> apps = found.OrderBy(f => f.Rank).ThenBy(f => f.Rank == 1 ? Array.FindIndex(Everyday, e => string.Equals(e, f.App.Program, StringComparison.OrdinalIgnoreCase)) : 0)
            .ThenBy(f => f.App.Name, StringComparer.CurrentCultureIgnoreCase).Select(f => f.App).ToList();
        Log.Line($"XR Home: {apps.Count} installed apps found.");
        return apps;
    }
}
