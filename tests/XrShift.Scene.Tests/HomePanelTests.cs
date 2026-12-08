using System.Numerics;
using XrShift.Scene;

namespace XrShift.Scene.Tests;

public class HomePanelTests
{
    [Fact]
    public void LookingStraightAtThePanelLandsInItsMiddle()
    {
        var panel = new HomePanel(3, 2, yawDeg: 30, pitchDeg: -5);
        Vector2 spot = panel.PictureSpot(panel.DirectionTo(new Vector2(800, 500)))!.Value;
        Assert.InRange(spot.X, 799f, 801f);
        Assert.InRange(spot.Y, 499f, 501f);
        Assert.Null(panel.PictureSpot(-Vector3.UnitZ)); // 30 degrees to the left: looking ahead misses it
        Assert.Null(panel.PictureSpot(Vector3.UnitZ)); // behind
    }

    [Fact]
    public void EveryTileCanBePointedAt()
    {
        var panel = new HomePanel(HomePanel.MaxWindows + 3, HomePanel.MaxScreens + 1, yawDeg: -20, pitchDeg: 10, apps: HomePanel.MaxApps + 5);
        Assert.Equal(HomePanel.MaxWindows + HomePanel.MaxApps + HomePanel.MaxScreens + 3, panel.Tiles.Count); // capped, plus three actions
        foreach (HomeTile tile in panel.Tiles)
        {
            Vector3 at = panel.DirectionTo(new Vector2(tile.X + tile.Width / 2, tile.Y + tile.Height / 2));
            Assert.Equal(tile, panel.TileAt(at));
        }
    }

    [Fact]
    public void TilesDoNotOverlapAndStayOnThePicture()
    {
        var panel = new HomePanel(HomePanel.MaxWindows, HomePanel.MaxScreens, apps: HomePanel.MaxApps);
        foreach (HomeTile a in panel.Tiles)
        {
            Assert.True(a.X >= 0 && a.Y >= 0 && a.X + a.Width <= HomePanel.PictureWidth && a.Y + a.Height <= HomePanel.PictureHeight);
            foreach (HomeTile b in panel.Tiles)
                if (!a.Equals(b))
                    Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a} overlaps {b}");
        }
    }

    [Fact]
    public void ThePanelIsWiderThanTallAndFitsTheView()
    {
        Assert.InRange(HomePanel.HeightDeg, 25f, HomePanel.WidthDeg);
        Assert.True(HomePanel.WidthDeg <= DisplayOptics.OnePro.HorizontalFovDeg);
    }
}
