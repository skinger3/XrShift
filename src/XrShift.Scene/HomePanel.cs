using System.Numerics;

namespace XrShift.Scene;

/// <summary>What a tile on the home panel does.</summary>
public enum HomeTileKind { Window, Screen, Recentre, HideAll, Leave, App }

/// <summary>A tile on the home panel: what it is, which item (window or screen number), and where, in picture pixels.</summary>
public readonly record struct HomeTile(HomeTileKind Kind, int Index, float X, float Y, float Width, float Height)
{
    public bool Contains(Vector2 p) => p.X >= X && p.X < X + Width && p.Y >= Y && p.Y < Y + Height;
}

/// <summary>
/// XR Home's launcher: one light panel standing in the room, like the home screen of XR glasses' own devices.
/// A row of round icons for the windows open now (pick one to bring it into the room), two rows of installed
/// apps (pick one to open it, and its window comes into the room), the screens already here as chips to show or
/// hide, and a row of actions. This class is the panel's geometry: where it is, its tiles, and which tile a
/// direction points at.
/// </summary>
public sealed class HomePanel
{
    public const int PictureWidth = 1600, PictureHeight = 1080;
    public const float Distance = 1.5f, WidthDeg = 40f;
    public static readonly float HeightDeg = 2f * MathF.Atan(MathF.Tan(WidthDeg / 2f * MathF.PI / 180f) * PictureHeight / PictureWidth) * 180f / MathF.PI;
    public const int MaxWindows = 8, MaxScreens = 6, MaxApps = 16;
    /// <summary>Where the rows start (picture pixels): open windows, apps, screens; each icon cell's size.</summary>
    public const float WindowsTop = 156, AppsTop = 382, ScreensTop = 792, CellHeight = 170, Margin = 60;
    public const float CellWidth = (PictureWidth - 2 * Margin) / 8f;

    /// <summary>Which way the panel stands, room degrees (yaw + = left, pitch + = up).</summary>
    public float YawDeg { get; init; }
    public float PitchDeg { get; init; }
    public IReadOnlyList<HomeTile> Tiles { get; }

    public HomePanel(int windows, int screens, float yawDeg = 0, float pitchDeg = 0, int apps = 0)
    {
        YawDeg = yawDeg;
        PitchDeg = pitchDeg;
        var tiles = new List<HomeTile>();
        // Open windows: one row of eight round icons, each with its name under it.
        for (int i = 0; i < Math.Min(windows, MaxWindows); i++)
            tiles.Add(new HomeTile(HomeTileKind.Window, i, Margin + i * CellWidth, WindowsTop, CellWidth, CellHeight));
        // Installed apps: two rows of eight.
        for (int i = 0; i < Math.Min(apps, MaxApps); i++)
            tiles.Add(new HomeTile(HomeTileKind.App, i, Margin + (i % 8) * CellWidth, AppsTop + (i / 8) * (CellHeight + 10), CellWidth, CellHeight));
        // Screens here: a row of chips.
        const float gap = 16;
        float chipW = (PictureWidth - 2 * Margin - 5 * gap) / 6f;
        for (int i = 0; i < Math.Min(screens, MaxScreens); i++)
            tiles.Add(new HomeTile(HomeTileKind.Screen, i, Margin + i * (chipW + gap), ScreensTop, chipW, 68));
        // Actions along the bottom.
        float actionsTop = PictureHeight - 112, actionW = 280;
        tiles.Add(new HomeTile(HomeTileKind.Recentre, 0, Margin, actionsTop, actionW, 72));
        tiles.Add(new HomeTile(HomeTileKind.HideAll, 0, Margin + actionW + 20, actionsTop, actionW, 72));
        tiles.Add(new HomeTile(HomeTileKind.Leave, 0, PictureWidth - Margin - 380, actionsTop, 380, 72));
        Tiles = tiles;
    }

    public Quaternion Rotation => Quaternion.CreateFromYawPitchRoll(YawDeg * MathF.PI / 180f, PitchDeg * MathF.PI / 180f, 0);

    /// <summary>Where a direction from the eyes meets the panel, in picture pixels, or null if it misses.</summary>
    public Vector2? PictureSpot(Vector3 eyeDirection)
    {
        Vector3 local = Vector3.Transform(eyeDirection, Quaternion.Conjugate(Rotation));
        if (local.Z >= -1e-4f) return null;
        float halfW = MathF.Tan(WidthDeg / 2f * MathF.PI / 180f), halfH = MathF.Tan(HeightDeg / 2f * MathF.PI / 180f);
        float x = local.X / -local.Z, y = local.Y / -local.Z;
        if (MathF.Abs(x) > halfW || MathF.Abs(y) > halfH) return null;
        return new Vector2((x / halfW + 1) / 2 * PictureWidth, (1 - y / halfH) / 2 * PictureHeight);
    }

    /// <summary>The tile a direction from the eyes points at, or null.</summary>
    public HomeTile? TileAt(Vector3 eyeDirection) =>
        PictureSpot(eyeDirection) is { } spot ? Tiles.Cast<HomeTile?>().FirstOrDefault(t => t!.Value.Contains(spot)) : null;

    /// <summary>The direction from the eyes to a spot of the picture (for drawing a ray's end on it).</summary>
    public Vector3 DirectionTo(Vector2 spot)
    {
        float halfW = MathF.Tan(WidthDeg / 2f * MathF.PI / 180f), halfH = MathF.Tan(HeightDeg / 2f * MathF.PI / 180f);
        var local = Vector3.Normalize(new Vector3((spot.X / PictureWidth * 2 - 1) * halfW, (1 - spot.Y / PictureHeight * 2) * halfH, -1));
        return Vector3.Transform(local, Rotation);
    }
}
