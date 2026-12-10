using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace XrShift.App;

/// <summary>
/// Notices a game or a video that goes full screen on the glasses, so XrShift can step aside (Plain screen) and
/// the glasses show it exactly as they would without XrShift running: their own UltraWide picture included.
/// </summary>
internal static class FullScreenWatch
{
    /// <summary>The window in front, if it belongs to another program and covers the whole of 'area'.</summary>
    public static IntPtr Covering(Rectangle area)
    {
        IntPtr window = GetForegroundWindow();
        return window != IntPtr.Zero && Covers(window, area) ? window : IntPtr.Zero;
    }

    /// <summary>True while 'window' is still there, shown, and covers the whole of 'area'.</summary>
    public static bool Covers(IntPtr window, Rectangle area)
    {
        if (!IsWindow(window) || !IsWindowVisible(window) || IsIconic(window)) return false;
        _ = GetWindowThreadProcessId(window, out uint process);
        if (process == (uint)Environment.ProcessId) return false;
        var name = new StringBuilder(64);
        _ = GetClassName(window, name, name.Capacity);
        string kind = name.ToString();
        if (kind is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow") return false;
        if (!GetWindowRect(window, out Rect r)) return false;
        const int slack = 2;
        return r.Left <= area.Left + slack && r.Top <= area.Top + slack && r.Right >= area.Right - slack && r.Bottom >= area.Bottom - slack
            && r.Right - r.Left < area.Width * 3; // a window stretched over every monitor is not a full-screen one
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool GetWindowRect(IntPtr window, out Rect rect);
}
