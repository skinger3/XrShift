using System.Drawing.Drawing2D;
using System.Numerics;
using XrShift.Scene;

namespace XrShift.App;

/// <summary>
/// Stationary mode's arranger: the flat picture the glasses hold still in front of you (16:9, or 32:9 in their
/// UltraWide mode) drawn to scale, with your screens on it as they appear in the glasses. Drag a screen to move it
/// (it snaps to the middle, the edges and beside the others; hold Alt to place freely), drag a corner or scroll to
/// resize, double-click to make it fill the picture. Hidden screens wait as chips underneath; click one to bring
/// it back. Every change shows in the glasses at once.
/// </summary>
internal sealed class CanvasView : Control
{
    const float SnapPixels = 28f; // on the held picture

    IReadOnlyList<SpatialScreen> _screens = [];
    string? _selected;
    DisplayOptics _canvas = DisplayOptics.HeldCanvas(1920, 1080, 50.7f);
    float _glassesInches = 171f;

    // Dragging: which screen, moving or resizing, and where it was when the drag began.
    string? _dragId;
    bool _resizing, _snapped;
    PointF _grabMouse;
    CanvasLayout.Box _grabBox;
    readonly List<(string Id, RectangleF Box)> _chips = [];

    /// <summary>A screen was clicked.</summary>
    public event Action<string>? Picked;
    /// <summary>A screen was moved or resized: id, yaw (+ = left), pitch (+ = up), scale.</summary>
    public event Action<string, float, float, float>? Placed;
    /// <summary>A hidden screen's chip was clicked: show it again.</summary>
    public event Action<string>? ShowRequested;
    public event Action<string>? HintWanted;

    public CanvasView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.RoomFloor;
    }

    public void Show(IReadOnlyList<SpatialScreen> screens, string? selected, DisplayOptics canvas, float glassesInches)
    {
        _screens = screens;
        _selected = selected;
        _canvas = canvas;
        _glassesInches = glassesInches;
        Invalidate();
    }

    float Dpi => DeviceDpi / 96f;

    /// <summary>The held picture on this control, in control pixels, and control pixels per picture pixel.</summary>
    (RectangleF Frame, float Scale) Frame()
    {
        float d = Dpi;
        float top = 64 * d, bottom = 58 * d, side = 28 * d;
        float w = Width - 2 * side, h = Height - top - bottom;
        float scale = MathF.Min(w / _canvas.Width, h / _canvas.Height);
        float fw = _canvas.Width * scale, fh = _canvas.Height * scale;
        return (new RectangleF((Width - fw) / 2f, top + (h - fh) / 2f, fw, fh), scale);
    }

    RectangleF ToControl(CanvasLayout.Box b)
    {
        (RectangleF frame, float scale) = Frame();
        float cx = frame.X + frame.Width / 2f, cy = frame.Y + frame.Height / 2f;
        return new RectangleF(cx + b.Left * scale, cy - b.Top * scale, b.W * scale, b.H * scale);
    }

    Vector2 ToCanvas(PointF p)
    {
        (RectangleF frame, float scale) = Frame();
        return new Vector2((p.X - frame.X - frame.Width / 2f) / scale, -(p.Y - frame.Y - frame.Height / 2f) / scale);
    }

    IEnumerable<SpatialScreen> OnPicture => _screens.Where(s => s.Spec.Visible && !s.Spec.FollowsMe && !s.Missing);

    CanvasLayout.Box BoxOf(SpatialScreen s) => CanvasLayout.BoxOf(s.Spec, s.PixelWidth, s.PixelHeight, _canvas);

    /// <summary>How big a screen looks, as the glasses' own menu counts it: the whole picture is their Screen Size.</summary>
    float InchesOf(CanvasLayout.Box b)
    {
        float whole = MathF.Sqrt(_canvas.Width * (float)_canvas.Width + _canvas.Height * (float)_canvas.Height);
        return _glassesInches * MathF.Sqrt(b.W * b.W + b.H * b.H) / whole;
    }

    // ---- drawing -----------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Ui.Smooth(g);
        float d = Dpi;
        using (var back = new LinearGradientBrush(new PointF(0, 0), new PointF(0, Height + 1), Ui.RoomTop, Ui.RoomFloor))
            g.FillRectangle(back, ClientRectangle);

        (RectangleF frame, float scale) = Frame();
        bool wide = _canvas.Width >= _canvas.Height * 3;
        using (Font title = Ui.Text(10.5f, bold: true))
        using (Font small = Ui.Text(9f))
        using (var ink = new SolidBrush(Ui.Ink))
        using (var muted = new SolidBrush(Ui.Muted))
        {
            g.DrawString(wide ? "Your glasses' UltraWide picture (32:9)" : "The picture your glasses hold still", title, ink, frame.X, 16 * d);
            g.DrawString(wide
                    ? "Room for two full screens side by side. Drag to arrange; the glasses show it at once."
                    : "Drag screens to arrange them; drag a corner or scroll to resize. Turn on UltraWide in the glasses for twice the room.",
                small, muted, frame.X, 38 * d);
        }

        // The held picture: black like the glasses' own background, a soft glow round it, thirds marked faintly.
        using (GraphicsPath glow = Ui.Rounded(RectangleF.Inflate(frame, 6 * d, 6 * d), 14 * d))
        using (var halo = new SolidBrush(Ui.Fade(Ui.Accent, 18)))
            g.FillPath(halo, glow);
        using (GraphicsPath picture = Ui.Rounded(frame, 10 * d))
        {
            using (var black = new SolidBrush(Color.FromArgb(4, 6, 14))) g.FillPath(black, picture);
            using var rim = new Pen(Ui.Fade(Ui.Accent, 110), 1.2f * d);
            g.DrawPath(rim, picture);
        }
        using (var guide = new Pen(Ui.Fade(Ui.Rim, 70), 1f) { DashStyle = DashStyle.Dot })
        {
            float cx = frame.X + frame.Width / 2f, cy = frame.Y + frame.Height / 2f;
            g.DrawLine(guide, cx, frame.Top + 6 * d, cx, frame.Bottom - 6 * d);
            g.DrawLine(guide, frame.Left + 6 * d, cy, frame.Right - 6 * d, cy);
        }

        // The screens, the selected one last so it is on top.
        foreach (SpatialScreen s in OnPicture.OrderBy(s => s.Spec.Id == _selected))
            DrawScreen(g, s, s.Spec.Id == _selected);

        if (!OnPicture.Any())
        {
            using Font f = Ui.Text(11f);
            using var faint = new SolidBrush(Ui.Faint);
            var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("No screen is shown. Pick a layout below, or click a hidden screen.", f, faint, frame, centred);
        }

        // Hidden screens, as chips under the picture.
        _chips.Clear();
        List<SpatialScreen> hidden = _screens.Where(s => !s.Spec.Visible && !s.Spec.FollowsMe).ToList();
        if (hidden.Count > 0)
        {
            using Font f = Ui.Text(9f);
            using var muted = new SolidBrush(Ui.Muted);
            float x = frame.X, y = frame.Bottom + 16 * d;
            g.DrawString("Hidden:", f, muted, x, y + 5 * d);
            x += g.MeasureString("Hidden:", f).Width + 8 * d;
            foreach (SpatialScreen s in hidden)
            {
                string text = "+  " + s.Spec.Name;
                float w = g.MeasureString(text, f).Width + 18 * d;
                if (x + w > Width - 16 * d) break;
                var chip = new RectangleF(x, y, w, 26 * d);
                using (GraphicsPath p = Ui.Rounded(chip, 13 * d))
                {
                    using (var fill = new SolidBrush(Ui.Raised)) g.FillPath(fill, p);
                    using var edge = new Pen(Ui.Line);
                    g.DrawPath(edge, p);
                }
                using (var ink = new SolidBrush(Ui.Ink))
                    g.DrawString(text, f, ink, chip, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                _chips.Add((s.Spec.Id, chip));
                x += w + 8 * d;
            }
        }
    }

    void DrawScreen(Graphics g, SpatialScreen s, bool selected)
    {
        float d = Dpi;
        CanvasLayout.Box box = BoxOf(s);
        RectangleF r = ToControl(box);
        using (GraphicsPath shape = Ui.Rounded(r, 6 * d))
        {
            using (var fill = new LinearGradientBrush(r, Color.FromArgb(40, 52, 128), Color.FromArgb(22, 28, 74), 90f))
                g.FillPath(fill, shape);
            using var edge = new Pen(selected ? Ui.Accent : Ui.Rim, (selected ? 2.2f : 1f) * d);
            g.DrawPath(edge, shape);
        }
        var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        float big = Math.Clamp(r.Height / 9f / d, 8f, 15f);
        using (Font name = Ui.Text(big, bold: true))
        using (Font info = Ui.Mono(Math.Clamp(big * 0.7f, 7.5f, 10f)))
        using (var ink = new SolidBrush(Ui.Ink))
        using (var muted = new SolidBrush(Ui.Muted))
        {
            var top = new RectangleF(r.X + 6 * d, r.Y, r.Width - 12 * d, r.Height / 2f + 4 * d);
            var bottom = new RectangleF(r.X + 6 * d, r.Y + r.Height / 2f + 4 * d, r.Width - 12 * d, r.Height / 2f - 8 * d);
            g.DrawString(s.Spec.Name, name, ink, top, new StringFormat(centred) { LineAlignment = StringAlignment.Far });
            string size = string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{InchesOf(box):F0} in  ·  {s.PixelWidth}x{s.PixelHeight}");
            if (r.Height > 54 * d) g.DrawString($"{s.Kind}\n{size}", info, muted, bottom, new StringFormat(centred) { LineAlignment = StringAlignment.Near });
        }
        if (!selected) return;
        using var handle = new SolidBrush(Ui.Accent);
        foreach (PointF c in Corners(r))
            g.FillEllipse(handle, c.X - 5 * d, c.Y - 5 * d, 10 * d, 10 * d);
        if (_dragId == s.Spec.Id && _snapped)
        {
            using var line = new Pen(Ui.Fade(Ui.Accent, 150), 1f) { DashStyle = DashStyle.Dash };
            (RectangleF frame, _) = Frame();
            g.DrawLine(line, r.X + r.Width / 2f, frame.Top, r.X + r.Width / 2f, frame.Bottom);
        }
    }

    static PointF[] Corners(RectangleF r) => [new(r.Left, r.Top), new(r.Right, r.Top), new(r.Left, r.Bottom), new(r.Right, r.Bottom)];

    // ---- the mouse ---------------------------------------------------------------------------------

    (SpatialScreen Screen, bool Corner)? HitTest(Point p)
    {
        float reach = 9 * Dpi;
        if (_selected is { } id && OnPicture.FirstOrDefault(s => s.Spec.Id == id) is { } chosen
            && Corners(ToControl(BoxOf(chosen))).Any(c => MathF.Abs(c.X - p.X) <= reach && MathF.Abs(c.Y - p.Y) <= reach))
            return (chosen, true);
        // Topmost first: the selected one is drawn last.
        foreach (SpatialScreen s in OnPicture.OrderByDescending(s => s.Spec.Id == _selected))
            if (ToControl(BoxOf(s)).Contains(p)) return (s, false);
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        foreach ((string id, RectangleF chip) in _chips)
            if (chip.Contains(e.Location)) { ShowRequested?.Invoke(id); return; }
        if (HitTest(e.Location) is not { } hit) return;
        _selected = hit.Screen.Spec.Id;
        Picked?.Invoke(_selected);
        _dragId = _selected;
        _resizing = hit.Corner;
        _grabMouse = e.Location;
        _grabBox = BoxOf(hit.Screen);
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragId is null || _screens.FirstOrDefault(s => s.Spec.Id == _dragId) is not { } s)
        {
            Cursor = HitTest(e.Location) switch { { Corner: true } => Cursors.SizeNWSE, { } => Cursors.SizeAll, _ => Cursors.Default };
            HintWanted?.Invoke(HitTest(e.Location) is null
                ? "The picture your glasses hold still. Drag a screen to move it, drag a corner or scroll to resize, double-click to fill the picture."
                : "Drag to move (snaps to the middle, the edges and beside other screens; hold Alt to place freely). Corner or scroll: size. Double-click: fill.");
            return;
        }
        (_, float scale) = Frame();
        Vector2 start = ToCanvas(_grabMouse), now = ToCanvas(e.Location);
        CanvasLayout.Box whole = CanvasLayout.Whole(_canvas);
        CanvasLayout.Box box = _grabBox;
        if (_resizing)
        {
            // From the middle, keeping the shape: like the corner handles of a window in a headset.
            float across = MathF.Max(MathF.Abs(now.X - box.X) / (box.W / 2f), MathF.Abs(now.Y - box.Y) / (box.H / 2f));
            float grow = Math.Clamp(across, 0.1f, MathF.Min(whole.W / box.W, whole.H / box.H));
            box = box with { W = box.W * grow, H = box.H * grow };
            _snapped = false;
        }
        else
        {
            box = box with { X = box.X + now.X - start.X, Y = box.Y + now.Y - start.Y };
            if ((ModifierKeys & Keys.Alt) == 0)
            {
                IEnumerable<CanvasLayout.Box> others = OnPicture.Where(o => o.Spec.Id != _dragId).Select(BoxOf);
                Vector2 snapped = CanvasLayout.Snap(box, others, _canvas, SnapPixels, out _snapped);
                box = box with { X = snapped.X, Y = snapped.Y };
            }
            else _snapped = false;
        }
        // Wholly on the picture: the glasses show nothing beyond it.
        box = box with
        {
            X = Math.Clamp(box.X, whole.Left + box.W / 2f, MathF.Max(whole.Left + box.W / 2f, whole.Right - box.W / 2f)),
            Y = Math.Clamp(box.Y, whole.Bottom + box.H / 2f, MathF.Max(whole.Bottom + box.H / 2f, whole.Top - box.H / 2f)),
        };
        Place(s, box);
    }

    void Place(SpatialScreen s, CanvasLayout.Box box)
    {
        (float yaw, float pitch) = CanvasLayout.AnglesOf(new Vector2(box.X, box.Y), _canvas);
        float newScale = box.W / Math.Max(s.PixelWidth, 1);
        Placed?.Invoke(s.Spec.Id, yaw, pitch, Math.Clamp(newScale, 0.2f, 3f));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragId = null;
        _snapped = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (HitTest(e.Location) is not { } hit) return;
        SpatialScreen s = hit.Screen;
        CanvasLayout.Box whole = CanvasLayout.Whole(_canvas);
        float fit = MathF.Min(whole.W / s.PixelWidth, whole.H / s.PixelHeight);
        Place(s, new CanvasLayout.Box(0, 0, s.PixelWidth * fit, s.PixelHeight * fit));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (HitTest(e.Location) is not { } hit) return;
        SpatialScreen s = hit.Screen;
        CanvasLayout.Box box = BoxOf(s), whole = CanvasLayout.Whole(_canvas);
        float grow = e.Delta > 0 ? 1.06f : 1f / 1.06f;
        grow = MathF.Min(grow, MathF.Min(whole.W / box.W, whole.H / box.H));
        box = box with { W = box.W * grow, H = box.H * grow };
        box = box with
        {
            X = Math.Clamp(box.X, whole.Left + box.W / 2f, MathF.Max(whole.Left + box.W / 2f, whole.Right - box.W / 2f)),
            Y = Math.Clamp(box.Y, whole.Bottom + box.H / 2f, MathF.Max(whole.Bottom + box.H / 2f, whole.Top - box.H / 2f)),
        };
        if (_selected != s.Spec.Id) { _selected = s.Spec.Id; Picked?.Invoke(_selected); }
        Place(s, box);
    }
}
