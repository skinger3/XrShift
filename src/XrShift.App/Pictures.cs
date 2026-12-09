using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace XrShift.App;

/// <summary>Pictures the app draws itself: stand-in screens, the horizon ruler, the crosshair and the status line.</summary>
internal static class Pictures
{
    public static readonly Color Accent = Color.FromArgb(90, 209, 200);
    public static readonly Color Ink = Color.FromArgb(240, 243, 250);
    public const int StatusWidth = 1280, StatusHeight = 64;
    public const int RulerWidth = 8192, RulerHeight = 128;

    public const int HandsWidth = 320, HandsHeight = 240;
    public const int MenuWidth = 1400, MenuHeight = 200;
    public const int EdgesWidth = 1280, EdgesHeight = 720;

    /// <summary>
    /// Arrows just inside the edges of the view, each pointing the way to a screen that is out of sight, with its
    /// name. Black is see-through in the glasses. Angles: 0 = right, 90 = up.
    /// </summary>
    public static Bitmap Edges(IReadOnlyList<(float AngleDeg, string Name)> hints)
    {
        Bitmap picture = NewPicture(EdgesWidth, EdgesHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent); // only the arrows are drawn: screens behind stay visible
            var accent = Color.FromArgb(94, 234, 212);
            using var font = new Font("Bahnschrift", 24f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var fill = new SolidBrush(accent);
            using var ink = new SolidBrush(Color.FromArgb(225, 232, 255));
            var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            float cx = EdgesWidth / 2f, cy = EdgesHeight / 2f, rx = cx - 70, ry = cy - 60;
            var labels = new List<RectangleF>(); // names already written, so two never overlap
            var arrows = new List<PointF>();     // arrow tips already drawn
            foreach ((float angle, string name) in hints.OrderBy(h => h.AngleDeg))
            {
                float a = angle * MathF.PI / 180f;
                float dx = MathF.Cos(a), dy = -MathF.Sin(a);
                // Where the line from the middle in that direction meets an ellipse just inside the edge.
                float k = 1f / MathF.Sqrt(dx * dx / (rx * rx) + dy * dy / (ry * ry));
                var tip = new PointF(cx + dx * k, cy + dy * k);
                var back = new PointF(tip.X - dx * 34, tip.Y - dy * 34);
                var side = new PointF(-dy * 18, dx * 18);
                var label = new PointF(tip.X - dx * 150, tip.Y - dy * 58);
                SizeF size = g.MeasureString(name, font);
                var box = new RectangleF(label.X - size.Width / 2 - 6, label.Y - 18, size.Width + 12, 36);
                while (labels.Any(l => l.IntersectsWith(box))) box.Offset(0, 36);
                labels.Add(box);
                g.DrawString(name, font, ink, box, centred);
                // Two screens the same way share one arrow.
                if (arrows.Any(a2 => MathF.Abs(a2.X - tip.X) + MathF.Abs(a2.Y - tip.Y) < 50)) continue;
                arrows.Add(tip);
                g.FillPolygon(fill, [tip, new PointF(back.X + side.X, back.Y + side.Y), new PointF(back.X - side.X, back.Y - side.Y)]);
            }
        }
        return picture;
    }

    /// <summary>
    /// The hand quick menu: a row of big rounded buttons on black (see-through in the glasses), the lit one filled
    /// with the accent colour, and a line underneath saying how to use it.
    /// </summary>
    public static Bitmap Menu(IReadOnlyList<string> items, int highlight)
    {
        Bitmap picture = NewPicture(MenuWidth, MenuHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent); // the buttons sit over the screens without blacking them out
            var accent = Color.FromArgb(107, 228, 255);
            int n = Math.Max(items.Count, 1), gap = 18;
            float w = (MenuWidth - gap * (n + 1)) / (float)n, h = 118;
            using var face = new Font("Bahnschrift", 30f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var hintFace = new Font("Bahnschrift", 22f, FontStyle.Regular, GraphicsUnit.Pixel);
            var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            for (int i = 0; i < items.Count; i++)
            {
                var box = new RectangleF(gap + i * (w + gap), 10, w, h);
                using GraphicsPath shape = Rounded(box, 28);
                bool lit = i == highlight;
                using (var fill = new SolidBrush(lit ? accent : Color.FromArgb(34, 46, 66))) g.FillPath(fill, shape);
                using (var edge = new Pen(lit ? Color.White : Color.FromArgb(90, 120, 150), lit ? 3 : 2)) g.DrawPath(edge, shape);
                using var ink = new SolidBrush(lit ? Color.FromArgb(3, 20, 28) : Ink);
                g.DrawString(items[i], face, ink, box, centred);
            }
            using var hint = new SolidBrush(Color.FromArgb(170, 190, 210));
            g.DrawString("move your hand to choose  ·  pinch to pick  ·  make a fist to close", hintFace, hint,
                new RectangleF(0, 140, MenuWidth, 50), centred);
        }
        return picture;
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static readonly (int A, int B)[] HandLines =
    [
        (0, 1), (1, 2), (2, 3), (3, 4), (0, 5), (5, 6), (6, 7), (7, 8), (5, 9), (9, 10), (10, 11), (11, 12),
        (9, 13), (13, 14), (14, 15), (15, 16), (13, 17), (17, 18), (18, 19), (19, 20), (0, 17),
    ];

    /// <summary>
    /// The small hand view in the corner of the glasses: what the glasses' camera sees of your hands, as lines of
    /// light on black (black is see-through in the glasses). Thumb and index tips light up while pinching.
    /// </summary>
    public static Bitmap Hands(IReadOnlyList<System.Numerics.Vector3[]> hands, bool pinching, string status)
    {
        Bitmap picture = NewPicture(HandsWidth, HandsHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Black);
            var accent = Color.FromArgb(107, 228, 255);
            using (var frame = new Pen(Color.FromArgb(110, accent), 2f))
                g.DrawRectangle(frame, 1, 1, HandsWidth - 3, HandsHeight - 3);
            using var line = new Pen(accent, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var joint = new SolidBrush(Color.FromArgb(230, 240, 250));
            using var lit = new SolidBrush(Color.FromArgb(255, 200, 80));
            foreach (System.Numerics.Vector3[] hand in hands)
            {
                PointF At(int i) => new(hand[i].X * HandsWidth, hand[i].Y * HandsHeight);
                foreach ((int a, int b) in HandLines) g.DrawLine(line, At(a), At(b));
                for (int i = 0; i < hand.Length; i++)
                {
                    bool tip = i is 4 or 8;
                    float r = tip ? (pinching ? 7f : 5f) : 3f;
                    PointF p = At(i);
                    g.FillEllipse(tip && pinching ? lit : joint, p.X - r, p.Y - r, r * 2, r * 2);
                }
            }
            using Font font = Face(18, FontStyle.Bold);
            using var ink = new SolidBrush(Color.FromArgb(200, accent));
            g.DrawString(status, font, ink, new RectangleF(8, HandsHeight - 30, HandsWidth - 16, 26));
        }
        return picture;
    }

    static Bitmap NewPicture(int width, int height, out Graphics g)
    {
        var picture = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; // grey edges: sub-pixel colour fringes make no sense on a floating screen
        return picture;
    }

    static Font Face(float pixels, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", pixels, style, GraphicsUnit.Pixel);

    /// <summary>A stand-in for a screen that has no live picture: a grid, its name, and a ladder of text sizes.</summary>
    public static Bitmap Screen(string name, string note, int w = 1920, int h = 1080)
    {
        Bitmap picture = NewPicture(w, h, out Graphics g);
        float k = h / 1080f;
        using (g)
        {
            using (var back = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(20, 26, 38), Color.FromArgb(10, 12, 18), 90f))
                g.FillRectangle(back, 0, 0, w, h);

            using var faint = new Pen(Color.FromArgb(30, 255, 255, 255), 1);
            using var mid = new Pen(Color.FromArgb(80, 255, 255, 255), 1);
            float step = 120 * k;
            for (float x = w / 2f % step; x <= w; x += step) g.DrawLine(MathF.Abs(x - w / 2f) < 1 ? mid : faint, x, 0, x, h);
            for (float y = h / 2f % step; y <= h; y += step) g.DrawLine(MathF.Abs(y - h / 2f) < 1 ? mid : faint, 0, y, w, y);
            g.DrawEllipse(mid, w / 2f - 300 * k, h / 2f - 300 * k, 600 * k, 600 * k);

            using (var edge = new Pen(Accent, 6 * k))
                g.DrawRectangle(edge, 3 * k, 3 * k, w - 6 * k, h - 6 * k);

            using var ink = new SolidBrush(Ink);
            using var accent = new SolidBrush(Accent);
            using var dim = new SolidBrush(Color.FromArgb(170, Ink));
            var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

            using (Font title = Face(110 * k, FontStyle.Bold))
                g.DrawString(name, title, ink, new RectangleF(0, h / 2f - 190 * k, w, 160 * k), centred);
            using (Font sub = Face(40 * k))
                g.DrawString(note, sub, accent, new RectangleF(0, h / 2f - 30 * k, w, 70 * k), centred);
            using (Font small = Face(26 * k))
                g.DrawString($"{w} × {h}  ·  stand-in picture", small, dim, new RectangleF(0, h / 2f + 50 * k, w, 44 * k), centred);

            // A ladder of text sizes: how small can it get and still be read through the glasses?
            float y0 = h / 2f + 180 * k;
            foreach (int size in (int[])[30, 24, 20, 16, 13, 11])
            {
                using Font f = Face(size);
                g.DrawString($"{size} px  The quick brown fox jumps over the lazy dog  0123456789", f, ink, 150 * k, y0);
                y0 += size * 1.55f;
            }

            using Font corner = Face(34 * k, FontStyle.Bold);
            var far = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString("top left", corner, accent, 28 * k, 20 * k);
            g.DrawString("top right", corner, accent, new RectangleF(0, 20 * k, w - 28 * k, 50 * k), far);
            g.DrawString("bottom left", corner, accent, 28 * k, h - 70 * k);
            g.DrawString("bottom right", corner, accent, new RectangleF(0, h - 70 * k, w - 28 * k, 50 * k), far);
        }
        return picture;
    }

    /// <summary>A tick every 5°, a label every 15°. Straight ahead is in the middle; the ends meet behind the wearer.</summary>
    public static Bitmap Ruler()
    {
        Bitmap picture = NewPicture(RulerWidth, RulerHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            float perDegree = RulerWidth / 360f;
            float horizon = RulerHeight / 2f;
            using var line = new Pen(Color.FromArgb(120, Ink), 2);
            using var tick = new Pen(Color.FromArgb(200, Ink), 2);
            using var label = new SolidBrush(Accent);
            using Font face = Face(26, FontStyle.Bold);
            var centred = new StringFormat { Alignment = StringAlignment.Center };

            g.DrawLine(line, 0, horizon, RulerWidth, horizon);
            for (int degrees = -180; degrees <= 180; degrees += 5)
            {
                float x = (degrees + 180) * perDegree;
                bool major = degrees % 15 == 0;
                g.DrawLine(tick, x, horizon - (major ? 22 : 10), x, horizon + (major ? 22 : 10));
                if (!major) continue;

                string text = degrees == 0 ? "0"
                    : Math.Abs(degrees) == 180 ? "180"
                    : (degrees < 0 ? "L" : "R") + Math.Abs(degrees);
                g.DrawString(text, face, label, x, horizon + 24, centred);
            }
        }
        return picture;
    }

    /// <summary>
    /// The cursor at the end of a hand's ray: a ring whose middle fills in as thumb and index finger close
    /// (<paramref name="closeness"/> 0..1), so you see a click coming. Over a screen's edge it shows four arrows: pinch there to move the screen.
    /// </summary>
    public static Bitmap Ring(float closeness, bool grab)
    {
        const int size = 128;
        Bitmap picture = NewPicture(size, size, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            float c = size / 2f;
            using var halo = new Pen(Color.FromArgb(120, 0, 0, 0), 14);
            using var pen = new Pen(Color.FromArgb(240, grab ? Ink : Accent), 7);
            float r = 46f - 14f * closeness;
            g.DrawEllipse(halo, c - r, c - r, 2 * r, 2 * r);
            g.DrawEllipse(pen, c - r, c - r, 2 * r, 2 * r);
            float dot = 6f + 26f * closeness;
            using (var fill = new SolidBrush(Color.FromArgb(230, Accent)))
                g.FillEllipse(fill, c - dot, c - dot, 2 * dot, 2 * dot);
            if (grab)
            {
                using var arrow = new SolidBrush(Ink);
                foreach (float a in new[] { 0f, 90f, 180f, 270f })
                {
                    var state = g.Save();
                    g.TranslateTransform(c, c);
                    g.RotateTransform(a);
                    g.FillPolygon(arrow, new PointF[] { new(56, 0), new(46, -8), new(46, 8) });
                    g.Restore(state);
                }
            }
        }
        return picture;
    }

    /// <summary>The ray from a hand: faint near the hand, brighter towards where it lands, with a bright core.</summary>
    public static Bitmap RayStrip()
    {
        const int w = 32, h = 256;
        Bitmap picture = NewPicture(w, h, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            for (int y = 0; y < h; y++)
            {
                int alpha = (int)(30 + 170 * (y / (float)h));
                using var core = new SolidBrush(Color.FromArgb(alpha, Accent));
                using var glow = new SolidBrush(Color.FromArgb(alpha / 4, Accent));
                g.FillRectangle(glow, 4, y, w - 8, 1);
                g.FillRectangle(core, w / 2 - 4, y, 8, 1);
            }
        }
        return picture;
    }

    /// <summary>A bar of buttons (see <see cref="XrShift.Scene.ButtonBar"/>): rounded buttons on a dark panel, the lit one in the accent colour, an optional title.</summary>
    public static Bitmap Bar(XrShift.Scene.ButtonBar bar, int highlight)
    {
        Bitmap picture = NewPicture(bar.PictureWidth, bar.PictureHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            using (var path = Rounded(new RectangleF(2, 2, picture.Width - 4, picture.Height - 4), 26))
            using (var fill = new SolidBrush(Color.FromArgb(255, 14, 18, 48)))
            using (var rim = new Pen(Color.FromArgb(190, 70, 80, 160), 2))
            {
                g.FillPath(fill, path);
                g.DrawPath(rim, path);
            }
            float rowHeight = bar.Buttons.Count > 0 ? bar.Buttons[0].Height : 100;
            using Font face = Face(Math.Min(36f, rowHeight * 0.34f), FontStyle.Bold), titleFace = Face(40, FontStyle.Bold);
            var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            if (bar.Title is { } title)
                using (var ink = new SolidBrush(Ink))
                    g.DrawString(title, titleFace, ink, new RectangleF(0, 12, picture.Width, 58), centre);
            foreach (XrShift.Scene.BarButton b in bar.Buttons)
            {
                var r = new RectangleF(b.X, b.Y, b.Width, b.Height);
                bool lit = b.Index == highlight;
                using GraphicsPath shape = Rounded(r, Math.Min(24f, b.Height / 2.6f));
                using (var fill = new SolidBrush(lit ? Accent : Color.FromArgb(255, 28, 36, 92))) g.FillPath(fill, shape);
                if (lit) using (var edge = new Pen(Color.White, 3)) g.DrawPath(edge, shape);
                using var ink = new SolidBrush(lit ? Color.FromArgb(3, 20, 28) : Ink);
                g.DrawString(b.Label, face, ink, r, centre);
            }
        }
        return picture;
    }

    /// <summary>
    /// Look to click's mark where you look: a small dot, with a ring filling around it, cyan while it arms and
    /// orange while it decides (still: click, move: drag); a dashed orange ring while dragging, filling as it lets go.
    /// </summary>
    public static Bitmap Dwell(XrShift.Scene.LookPhase phase, float progress)
    {
        const int size = 128;
        Bitmap picture = NewPicture(size, size, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            float c = size / 2f, r = 40f;
            Color orange = Color.FromArgb(255, 176, 72);
            bool dragging = phase is XrShift.Scene.LookPhase.Dragging or XrShift.Scene.LookPhase.Releasing;
            using (var halo = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillEllipse(halo, c - 10, c - 10, 20, 20);
            using (var dot = new SolidBrush(Color.FromArgb(235, dragging ? orange : Accent))) g.FillEllipse(dot, c - 6, c - 6, 12, 12);
            if (phase != XrShift.Scene.LookPhase.Idle)
            {
                using (var track = new Pen(Color.FromArgb(110, 0, 0, 0), 13)) g.DrawEllipse(track, c - r, c - r, 2 * r, 2 * r);
                Color colour = phase == XrShift.Scene.LookPhase.Arming ? Accent : orange;
                using var arc = new Pen(Color.FromArgb(245, colour), 8) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                if (phase == XrShift.Scene.LookPhase.Dragging)
                {
                    arc.DashStyle = DashStyle.Dash;
                    g.DrawEllipse(arc, c - r, c - r, 2 * r, 2 * r);
                }
                else if (progress > 0.01f)
                {
                    g.DrawArc(arc, c - r, c - r, 2 * r, 2 * r, -90, 360 * progress);
                }
            }
        }
        return picture;
    }

    /// <summary>One item on the home panel: an icon (may be null), a name and a line under it.</summary>
    public sealed record HomeItem(Bitmap? Icon, string Name, string Detail, bool On = true);

    /// <summary>
    /// XR Home's panel: light frosted glass that sits in the room rather than on top of it, round app icons, dark
    /// text. Tile places come from <see cref="XrShift.Scene.HomePanel"/>, so what is drawn is what can be pointed at.
    /// </summary>
    public static Bitmap Home(XrShift.Scene.HomePanel panel, IReadOnlyList<HomeItem> windows, IReadOnlyList<HomeItem> apps,
        IReadOnlyList<HomeItem> screens, int highlight, string leaveTo, string clock)
    {
        const int W = XrShift.Scene.HomePanel.PictureWidth, H = XrShift.Scene.HomePanel.PictureHeight;
        Bitmap picture = NewPicture(W, H, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Color text = Color.FromArgb(255, 20, 28, 46), soft = Color.FromArgb(255, 88, 100, 124), deep = Color.FromArgb(255, 0, 122, 160);

            // The glass: bright at the top, a little clearer towards the bottom, with a fine white rim.
            var box = new RectangleF(6, 6, W - 12, H - 12);
            using (var path = Rounded(box, 60))
            {
                // Opaque: anything behind showing through made the text hard to read.
                using (var glass = new LinearGradientBrush(box, Color.FromArgb(255, 248, 250, 253), Color.FromArgb(255, 214, 224, 238), 90f))
                    g.FillPath(glass, path);
                g.SetClip(path);
                using (var sheen = new LinearGradientBrush(new RectangleF(box.X, box.Y - 1, box.Width, 260), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(sheen, box.X, box.Y, box.Width, 258);
                g.ResetClip();
                using var rim = new Pen(Color.FromArgb(255, 255, 255, 255), 3);
                g.DrawPath(rim, path);
            }

            using Font title = Face(50, FontStyle.Bold), label = Face(22, FontStyle.Bold), name = Face(23, FontStyle.Bold), small = Face(24), button = Face(27, FontStyle.Bold), mono = new("Consolas", 34, FontStyle.Bold, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(text);
            using var muted = new SolidBrush(soft);
            using var accent = new SolidBrush(deep);
            g.DrawString("Home", title, ink, 62, 38);
            g.DrawString(clock, mono, accent, new RectangleF(0, 50, W - 64, 50), new StringFormat { Alignment = StringAlignment.Far });
            const float m = XrShift.Scene.HomePanel.Margin;
            g.DrawString("OPEN NOW", label, muted, m + 6, XrShift.Scene.HomePanel.WindowsTop - 36);
            g.DrawString("APPS", label, muted, m + 6, XrShift.Scene.HomePanel.AppsTop - 36);
            if (screens.Count > 0) g.DrawString("SCREENS HERE", label, muted, m + 6, XrShift.Scene.HomePanel.ScreensTop - 36);
            if (windows.Count == 0)
                g.DrawString("Nothing open yet. Pick an app below and it opens in front of you.", small, muted, m + 6, XrShift.Scene.HomePanel.WindowsTop + 60);
            if (apps.Count == 0)
                g.DrawString("Looking for your apps...", small, muted, m + 6, XrShift.Scene.HomePanel.AppsTop + 60);

            var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            var under = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            void RoundIcon(RectangleF cell, HomeItem item, bool lit)
            {
                const float d = 108;
                float cx = cell.X + cell.Width / 2, top = cell.Y + 6;
                var circle = new RectangleF(cx - d / 2, top, d, d);
                if (lit)
                    using (var glow = new SolidBrush(Color.FromArgb(70, 0, 150, 200)))
                        g.FillEllipse(glow, RectangleF.Inflate(circle, 12, 12));
                using (var shadow = new SolidBrush(Color.FromArgb(34, 20, 40, 80)))
                    g.FillEllipse(shadow, circle.X - 2, circle.Y + 5, d + 4, d + 4);
                using (var face = new SolidBrush(Color.White))
                    g.FillEllipse(face, circle);
                if (item.Icon is { } icon)
                    g.DrawImage(icon, new RectangleF(cx - d * 0.31f, top + d * 0.19f, d * 0.62f, d * 0.62f));
                else
                {
                    using (var fill = new LinearGradientBrush(circle, Color.FromArgb(255, 40, 170, 205), Color.FromArgb(255, 20, 96, 170), 45f))
                        g.FillEllipse(fill, RectangleF.Inflate(circle, -6, -6));
                    using var letter = Face(46, FontStyle.Bold);
                    using var white = new SolidBrush(Color.White);
                    g.DrawString(item.Name.Length > 0 ? item.Name[..1].ToUpperInvariant() : "?", letter, white, circle, centre);
                }
                if (lit) using (var ring = new Pen(deep, 5)) g.DrawEllipse(ring, RectangleF.Inflate(circle, 5, 5));
                g.DrawString(item.Name, name, lit ? accent : ink, new RectangleF(cell.X + 4, top + d + 12, cell.Width - 8, 32), under);
            }

            void Pill(RectangleF r, string caption, bool lit, bool strong, bool on = true)
            {
                using var shape = Rounded(r, r.Height / 2);
                Color fill = strong ? deep : on ? Color.FromArgb(235, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255);
                using (var b = new SolidBrush(lit && !strong ? Color.FromArgb(255, 214, 240, 250) : fill)) g.FillPath(b, shape);
                using (var edge = new Pen(lit ? deep : Color.FromArgb(strong ? 0 : 60, 40, 60, 100), lit ? 4 : 2)) g.DrawPath(edge, shape);
                using var b2 = new SolidBrush(strong ? Color.White : on ? text : soft);
                g.DrawString(caption, button, b2, r, centre);
            }

            for (int i = 0; i < panel.Tiles.Count; i++)
            {
                XrShift.Scene.HomeTile t = panel.Tiles[i];
                var r = new RectangleF(t.X, t.Y, t.Width, t.Height);
                bool lit = i == highlight;
                switch (t.Kind)
                {
                    case XrShift.Scene.HomeTileKind.Window when t.Index < windows.Count:
                        RoundIcon(r, windows[t.Index], lit);
                        break;
                    case XrShift.Scene.HomeTileKind.App when t.Index < apps.Count:
                        RoundIcon(r, apps[t.Index], lit);
                        break;
                    case XrShift.Scene.HomeTileKind.Screen when t.Index < screens.Count:
                        Pill(r, (screens[t.Index].On ? "\u25CF  " : "\u25CB  ") + screens[t.Index].Name, lit, false, screens[t.Index].On);
                        break;
                    case XrShift.Scene.HomeTileKind.Recentre:
                        Pill(r, "Recentre", lit, false);
                        break;
                    case XrShift.Scene.HomeTileKind.HideAll:
                        Pill(r, "Hide this panel", lit, false);
                        break;
                    case XrShift.Scene.HomeTileKind.Leave:
                        Pill(r, "Back to " + leaveTo, lit, true);
                        break;
                }
            }
        }
        return picture;
    }

    public static Bitmap Crosshair()
    {
        const int size = 64;
        Bitmap picture = NewPicture(size, size, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            using var pen = new Pen(Color.FromArgb(220, Accent), 3);
            float c = size / 2f;
            g.DrawLine(pen, c, 4, c, c - 9);
            g.DrawLine(pen, c, c + 9, c, size - 4);
            g.DrawLine(pen, 4, c, c - 9, c);
            g.DrawLine(pen, c + 9, c, size - 4, c);
        }
        return picture;
    }

    public const int HudWidth = 1920, HudHeight = 1080;

    /// <summary>
    /// The heads-up display: a see-through layer over the whole view with a panel in each corner, drawn only where a
    /// part is switched on (see <see cref="HudParts"/>). Clock top left, system gauges top right, the glasses' state
    /// at the top, what is playing bottom left, the voice assistant bottom right, a timer under the clock.
    /// Black is see-through in the glasses; the dark backing only calms what is behind the text.
    /// </summary>
    public static Bitmap Hud(Hud.Reading r)
    {
        Bitmap picture = NewPicture(HudWidth, HudHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            int parts = r.Parts;
            using var ink = new SolidBrush(Ink);
            using var muted = new SolidBrush(Color.FromArgb(210, 170, 184, 210));
            using var accent = new SolidBrush(Accent);
            var left = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            var centre = new StringFormat(left) { Alignment = StringAlignment.Center };
            var right = new StringFormat(left) { Alignment = StringAlignment.Far };
            const float M = 56; // margin from the edges of the view

            // Clock, with the seconds running round a ring.
            if ((parts & HudParts.Clock) != 0)
            {
                var box = new RectangleF(M, M, 470, 150);
                HudPanel(g, box);
                var ring = new RectangleF(box.X + 26, box.Y + 25, 100, 100);
                Gauge(g, ring, r.Seconds / 60f, Accent, 5);
                using var tick = new SolidBrush(Accent);
                g.FillEllipse(tick, ring.X + ring.Width / 2 - 6, ring.Y + ring.Height / 2 - 6, 12, 12);
                using var big = new Font("Consolas", 66, FontStyle.Bold, GraphicsUnit.Pixel);
                using Font date = Face(28);
                g.DrawString(r.Time, big, ink, new RectangleF(box.X + 146, box.Y + 14, 320, 80), left);
                g.DrawString(r.Date.ToUpperInvariant(), date, accent, new RectangleF(box.X + 150, box.Y + 92, 310, 40), left);
            }

            // Timer, under the clock while one runs.
            if ((parts & HudParts.Timer) != 0 && r.TimerLeft is { } leftTime)
            {
                var box = new RectangleF(M, M + 166, 470, 92);
                bool done = leftTime <= TimeSpan.Zero;
                HudPanel(g, box, done ? Warm : Accent);
                var ring = new RectangleF(box.X + 30, box.Y + 18, 56, 56);
                Gauge(g, ring, r.TimerTotal > 0 ? (float)(leftTime.TotalSeconds / r.TimerTotal) : 0f, done ? Warm : Accent, 5);
                using var label = Face(22, FontStyle.Bold);
                using var mono = new Font("Consolas", 44, FontStyle.Bold, GraphicsUnit.Pixel);
                g.DrawString("TIMER", label, accent, new RectangleF(box.X + 108, box.Y, 110, box.Height), left);
                string text = done ? "DONE" : leftTime.TotalHours >= 1 ? leftTime.ToString(@"h\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture) : leftTime.ToString(@"mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
                using var tb = new SolidBrush(done ? Warm : Ink);
                g.DrawString(text, mono, tb, new RectangleF(box.X + 210, box.Y, 240, box.Height), left);
            }

            // System: processor, graphics and battery as rings.
            if ((parts & HudParts.System) != 0)
            {
                bool battery = r.BatteryPercent is not null;
                int count = battery ? 3 : 2;
                float w = 40 + count * 140;
                var box = new RectangleF(HudWidth - M - w, M, w, 186);
                HudPanel(g, box);
                using var value = new Font("Consolas", 32, FontStyle.Bold, GraphicsUnit.Pixel);
                using Font label = Face(20, FontStyle.Bold);
                void Ring(int i, string name, double percent, bool warn, string? text = null)
                {
                    var ring = new RectangleF(box.X + 32 + i * 140, box.Y + 22, 116, 116);
                    Color c = warn ? Warm : Accent;
                    Gauge(g, ring, (float)Math.Clamp(percent / 100.0, 0, 1), c, 7);
                    using var vb = new SolidBrush(warn ? Warm : Ink);
                    g.DrawString(text ?? $"{percent:F0}", value, vb, ring, centre);
                    g.DrawString(name, label, muted, new RectangleF(ring.X - 10, ring.Bottom + 2, ring.Width + 20, 34), centre);
                }
                Ring(0, "CPU", r.Cpu, r.Cpu > 85);
                Ring(1, "GPU", r.Gpu, r.Gpu > 85);
                if (r.BatteryPercent is { } b) Ring(2, r.Charging ? "CHARGING" : "BATTERY", b, b < 20 && !r.Charging);
            }

            // The glasses: mode, profile, frame rate and delay, small at the top.
            if ((parts & HudParts.Glasses) != 0 && r.Mode.Length > 0)
            {
                string line = r.Fps > 0
                    ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{r.Mode.ToUpperInvariant()}  ·  {r.Profile.ToUpperInvariant()}  ·  {r.Fps:F0} FPS  ·  {r.LatencyMs:F0} MS")
                    : $"{r.Mode.ToUpperInvariant()}  ·  {r.Profile.ToUpperInvariant()}";
                using var mono = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);
                float w = g.MeasureString(line, mono).Width + 60;
                var box = new RectangleF((HudWidth - w) / 2, M, w, 52);
                HudPanel(g, box, Accent, 26);
                g.DrawString(line, mono, accent, box, centre);
            }

            // What is playing.
            if ((parts & HudParts.Media) != 0 && r.Playing.Length > 0)
            {
                var box = new RectangleF(M, HudHeight - M - 120, 640, 120);
                HudPanel(g, box);
                using Font label = Face(20, FontStyle.Bold);
                using Font title = Face(34, FontStyle.Bold);
                // A few level bars, like a meter.
                using (var bar = new SolidBrush(Accent))
                    for (int i = 0; i < 4; i++)
                    {
                        float h = 14 + ((i * 7 + (int)r.Seconds * 3) % 20);
                        g.FillRectangle(bar, box.X + 30 + i * 11, box.Y + 46 - h / 2 + 10, 6, h);
                    }
                g.DrawString("NOW PLAYING", label, accent, new RectangleF(box.X + 90, box.Y + 14, 400, 34), left);
                g.DrawString(r.Playing, title, ink, new RectangleF(box.X + 90, box.Y + 50, box.Width - 116, 52), left);
            }

            // The voice assistant: listening or not, what it heard, and its answer.
            if ((parts & HudParts.Assistant) != 0 && (r.Listening || r.Reply.Length > 0))
            {
                var box = new RectangleF(HudWidth - M - 700, HudHeight - M - 150, 700, 150);
                HudPanel(g, box);
                using Font label = Face(20, FontStyle.Bold);
                using Font reply = Face(32, FontStyle.Bold);
                using var mono = new Font("Consolas", 24, FontStyle.Regular, GraphicsUnit.Pixel);
                Color dot = r.Listening ? Accent : Color.FromArgb(140, 170, 184, 210);
                using (var db = new SolidBrush(dot)) g.FillEllipse(db, box.Right - 46, box.Y + 22, 16, 16);
                using (var halo = new Pen(Color.FromArgb(90, dot), 2)) g.DrawEllipse(halo, box.Right - 52, box.Y + 16, 28, 28);
                g.DrawString(r.Listening ? "LISTENING  ·  SAY \"SHIFT\"" : "VOICE OFF", label, accent, new RectangleF(box.X + 30, box.Y + 12, box.Width - 100, 36), left);
                if (r.Heard.Length > 0) g.DrawString("›  " + r.Heard, mono, muted, new RectangleF(box.X + 30, box.Y + 50, box.Width - 60, 36), left);
                if (r.Reply.Length > 0) g.DrawString(r.Reply, reply, ink, new RectangleF(box.X + 30, box.Y + 90, box.Width - 60, 48), left);
            }
        }
        return picture;
    }

    static readonly Color Warm = Color.FromArgb(255, 255, 170, 90);

    /// <summary>A heads-up panel: dark glass, a thin rim, and brighter corner marks.</summary>
    static void HudPanel(Graphics g, RectangleF box, Color? rim = null, float radius = 20)
    {
        Color c = rim ?? Accent;
        using (GraphicsPath path = Ui.Rounded(box, radius))
        {
            using (var back = new SolidBrush(Color.FromArgb(150, 4, 8, 18))) g.FillPath(back, path);
            using (var pen = new Pen(Color.FromArgb(70, c), 1.5f)) g.DrawPath(pen, path);
        }
        using var mark = new Pen(Color.FromArgb(220, c), 3f);
        float k = 22, x0 = box.Left, y0 = box.Top, x1 = box.Right, y1 = box.Bottom;
        g.DrawLine(mark, x0 + radius, y0, x0 + radius + k, y0);
        g.DrawLine(mark, x1 - radius - k, y1, x1 - radius, y1);
    }

    /// <summary>A ring filled clockwise from the top by <paramref name="amount"/> (0 to 1), with faint ticks.</summary>
    static void Gauge(Graphics g, RectangleF ring, float amount, Color c, float width)
    {
        using (var track = new Pen(Color.FromArgb(50, c), width)) g.DrawEllipse(track, ring);
        if (amount > 0.002f)
            using (var arc = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(arc, ring, -90, 360 * Math.Min(amount, 1f));
        using var tick = new Pen(Color.FromArgb(90, c), 1.5f);
        float cx = ring.X + ring.Width / 2, cy = ring.Y + ring.Height / 2, rOut = ring.Width / 2 + width + 5, rIn = rOut - 6;
        for (int i = 0; i < 12; i++)
        {
            float a = i * MathF.PI / 6;
            g.DrawLine(tick, cx + rIn * MathF.Cos(a), cy + rIn * MathF.Sin(a), cx + rOut * MathF.Cos(a), cy + rOut * MathF.Sin(a));
        }
    }

    public const int CommandsWidth = 1700, CommandsHeight = 1080;

    /// <summary>The commands box in the glasses: the everyday keys, voice phrases, hand signs and controller buttons.</summary>
    public static Bitmap CommandsBox(IReadOnlyList<Commands.Group> groups)
    {
        Bitmap picture = NewPicture(CommandsWidth, CommandsHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            var box = new RectangleF(2, 2, CommandsWidth - 4, CommandsHeight - 4);
            using (GraphicsPath path = Ui.Rounded(box, 30))
            {
                using (var back = new SolidBrush(Color.FromArgb(232, 6, 9, 20))) g.FillPath(back, path);
                using (var rim = new Pen(Color.FromArgb(110, Accent), 2)) g.DrawPath(rim, path);
            }
            using var ink = new SolidBrush(Ink);
            using var muted = new SolidBrush(Color.FromArgb(210, 170, 184, 210));
            using var accent = new SolidBrush(Accent);
            using Font title = Face(44, FontStyle.Bold);
            using Font head = Face(28, FontStyle.Bold);
            using Font does = Face(22);
            using var key = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);
            var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
            g.DrawString("Commands", title, ink, 44, 30);
            g.DrawString("Ctrl+Alt+/  or  \"Shift, close\"  hides this", does, muted, new RectangleF(330, 30, CommandsWidth - 380, 58), one);

            // Three columns: keys, voice, then hands and controller together.
            float colW = (CommandsWidth - 88 - 2 * 30) / 3f, top = 112;
            var columns = new List<List<Commands.Group>> { new(), new(), new() };
            foreach (Commands.Group grp in groups)
                columns[grp.Title switch { "Keys" => 0, "Voice" => 1, _ => 2 }].Add(grp);
            for (int c = 0; c < 3; c++)
            {
                float x = 44 + c * (colW + 30), y = top;
                foreach (Commands.Group grp in columns[c])
                {
                    g.DrawString(grp.Title.ToUpperInvariant(), head, accent, x, y);
                    string prefix = grp.Title switch { "Keys" => "Ctrl+Alt+", "Voice" => "Shift, ", _ => "" };
                    if (prefix.Length > 0) g.DrawString(prefix + "…", does, muted, new RectangleF(x + 150, y + 2, colW - 150, 34), one);
                    y += 46;
                    foreach (Commands.Entry e in grp.Entries.Where(e => e.Everyday))
                    {
                        if (y > CommandsHeight - 66) break;
                        g.DrawString(e.Trigger, key, ink, new RectangleF(x, y, colW, 32), one);
                        g.DrawString(e.Does, does, muted, new RectangleF(x + 14, y + 27, colW - 14, 28), one);
                        y += 56;
                    }
                    y += 16;
                }
                if (c > 0)
                    using (var rule = new Pen(Color.FromArgb(50, Accent), 1.5f))
                        g.DrawLine(rule, x - 16, top, x - 16, CommandsHeight - 50);
            }
        }
        return picture;
    }

    public static Bitmap Status(string text)
    {
        Bitmap picture = NewPicture(StatusWidth, StatusHeight, out Graphics g);
        using (g)
        {
            g.Clear(Color.Transparent);
            if (text.Length == 0) return picture;

            using var path = new GraphicsPath();
            var box = new RectangleF(1, 1, StatusWidth - 2, StatusHeight - 2);
            float r = 22;
            path.AddArc(box.Left, box.Top, r * 2, r * 2, 180, 90);
            path.AddArc(box.Right - r * 2, box.Top, r * 2, r * 2, 270, 90);
            path.AddArc(box.Right - r * 2, box.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(box.Left, box.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using (var back = new SolidBrush(Color.FromArgb(200, 4, 6, 10)))
                g.FillPath(back, path);

            using var ink = new SolidBrush(Ink);
            using Font face = Face(26);
            g.DrawString(text, face, ink, box,
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap });
        }
        return picture;
    }
}
