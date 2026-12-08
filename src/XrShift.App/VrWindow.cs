using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Size = System.Drawing.Size;
using Color = System.Drawing.Color;

namespace XrShift.App;

/// <summary>
/// VR mode's picture: a borderless window over the glasses that shows SteamVR's finished frames, handed over by
/// XrShift's SteamVR driver (see <see cref="VrBridge"/>). It draws with the graphics card the game uses, whichever
/// card the glasses' port is wired to (Windows passes the picture across when they differ, as for any game on a
/// laptop screen), and it never takes the keyboard focus, so the game keeps it and the controller works.
/// </summary>
internal sealed class VrWindow : Form
{
    readonly VrBridge _bridge;
    readonly long _luid;
    Thread? _thread;
    volatile bool _running;

    public VrWindow(Rectangle area, VrBridge bridge, long luid)
    {
        _bridge = bridge;
        _luid = luid;
        Text = "XrShift VR";
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        ShowInTaskbar = false;
        Bounds = area;
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x08000000 /* never activated */ | 0x00000080 /* not in the taskbar or Alt+Tab */;
            return p;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { } // Direct3D owns every pixel

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        IntPtr handle = Handle;
        Size size = ClientSize;
        _running = true;
        _thread = new Thread(() => Run(handle, size)) { IsBackground = true, Name = "XrShift VR picture", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _running = false;
        _thread?.Join(2000);
        base.OnFormClosed(e);
    }

    void Run(IntPtr window, Size size)
    {
        ID3D11Device? device = null;
        ID3D11DeviceContext? context = null;
        IDXGISwapChain1? chain = null;
        var textures = new ID3D11Texture2D?[3];
        try
        {
            using (IDXGIFactory1 factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>())
            {
                IDXGIAdapter1? chosen = null;
                for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1? adapter).Success && adapter is not null; a++)
                {
                    var id = adapter.Description1.Luid;
                    if ((((long)id.HighPart << 32) | id.LowPart) == _luid) { chosen = adapter; break; }
                    adapter.Dispose();
                }
                FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];
                if (chosen is not null)
                {
                    D3D11.D3D11CreateDevice(chosen, DriverType.Unknown, DeviceCreationFlags.BgraSupport, levels, out device, out context).CheckError();
                    chosen.Dispose();
                }
                else D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, levels, out device, out context).CheckError();
            }

            using (IDXGIDevice dxgiDevice = device!.QueryInterface<IDXGIDevice>())
            using (IDXGIAdapter adapter = dxgiDevice.GetAdapter())
            using (IDXGIFactory2 factory2 = adapter.GetParent<IDXGIFactory2>())
            {
                Log.Line($"VR mode: the picture window draws on {adapter.Description.Description}.");
                var description = new SwapChainDescription1((uint)size.Width, (uint)size.Height, Format.B8G8R8A8_UNorm,
                    flags: SwapChainFlags.FrameLatencyWaitableObject);
                description.SwapEffect = SwapEffect.FlipDiscard;
                description.BufferCount = 2;
                chain = factory2.CreateSwapChainForHwnd(device, window, description);
                factory2.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAll);
            }
            IntPtr frameReady;
            using (IDXGISwapChain2 chain2 = chain.QueryInterface<IDXGISwapChain2>())
            {
                chain2.MaximumFrameLatency = 1;
                frameReady = chain2.FrameLatencyWaitableObject;
            }

            Format chainFormat = Format.B8G8R8A8_UNorm;
            int generation = -1;
            bool opened = false, saidFirst = false, saidFormat = false;
            long shown = 0;
            while (_running)
            {
                _ = WaitForSingleObject(frameReady, 100);
                bool fresh = _bridge.ReadFrame(out VrBridge.FrameInfo f) && f.Latest is >= 0 and <= 2
                    && Stopwatch.GetTimestamp() - f.Written < Stopwatch.Frequency;
                if (fresh && f.Generation != generation)
                {
                    generation = f.Generation;
                    for (int i = 0; i < 3; i++) { textures[i]?.Dispose(); textures[i] = null; }
                    opened = false;
                    try
                    {
                        long[] handles = [f.Handle0, f.Handle1, f.Handle2];
                        for (int i = 0; i < 3; i++) textures[i] = device.OpenSharedResource<ID3D11Texture2D>(new IntPtr(handles[i]));
                        opened = true;
                        var want = (Format)f.ViewFormat;
                        if (want != chainFormat && want is Format.R8G8B8A8_UNorm or Format.B8G8R8A8_UNorm or Format.R10G10B10A2_UNorm)
                        {
                            chain.ResizeBuffers(2, (uint)size.Width, (uint)size.Height, want, SwapChainFlags.FrameLatencyWaitableObject).CheckError();
                            chainFormat = want;
                        }
                        Log.Line($"VR mode: showing SteamVR's frames, {f.Width}x{f.Height}, format {want}.");
                    }
                    catch (SharpGen.Runtime.SharpGenException e)
                    {
                        Log.Line("VR mode: could not open SteamVR's frames (" + e.Message.Split('\n')[0].Trim() + ").");
                    }
                }

                using (ID3D11Texture2D back = chain.GetBuffer<ID3D11Texture2D>(0))
                {
                    if (fresh && opened && textures[f.Latest] is { } frame && SameFamily((Format)f.ViewFormat, chainFormat))
                    {
                        uint w = (uint)Math.Min(f.Width, size.Width), h = (uint)Math.Min(f.Height, size.Height);
                        context!.CopySubresourceRegion(back, 0, 0, 0, 0, frame, 0, new Box(0, 0, 0, (int)w, (int)h, 1));
                        if (!saidFirst) { saidFirst = true; Log.Line("VR mode: first frame from SteamVR on the glasses."); }
                        shown++;
                        // For diagnosis: is the frame itself dark, and is this window what is in front on the glasses?
                        if (shown is 2 or 600 or 1800 or 3600) Inspect(device, context, frame, (Format)f.ViewFormat, window, shown == 1800);
                    }
                    else
                    {
                        if (fresh && opened && !saidFormat && !SameFamily((Format)f.ViewFormat, chainFormat))
                        {
                            saidFormat = true;
                            Log.Line($"VR mode: SteamVR's frames are in {(Format)f.ViewFormat}, which this window cannot show.");
                        }
                        using ID3D11RenderTargetView target = device.CreateRenderTargetView(back);
                        context!.ClearRenderTargetView(target, new Color4(0, 0, 0, 1));
                    }
                }
                chain.Present(1).CheckError();
                if (chain.GetFrameStatistics(out FrameStatistics stats).Success && stats.SyncQPCTime != 0) _bridge.WriteVsync(stats.SyncQPCTime);
            }
            Log.Line($"VR mode: the picture window showed {shown} frames from SteamVR.");
        }
        catch (Exception e)
        {
            Log.Line("VR mode: the picture window stopped: " + e.Message);
        }
        finally
        {
            foreach (ID3D11Texture2D? t in textures) t?.Dispose();
            chain?.Dispose();
            context?.ClearState();
            context?.Dispose();
            device?.Dispose();
        }
    }

    /// <summary>
    /// Logs how bright SteamVR's frame is (average red, green, blue and alpha out of 255), whether this window is
    /// shown, and which program's window is in front at the middle of the glasses. Once, saves a small copy of the
    /// frame as vr-frame.png next to the log.
    /// </summary>
    static void Inspect(ID3D11Device device, ID3D11DeviceContext context, ID3D11Texture2D frame, Format format, IntPtr window, bool save)
    {
        try
        {
            Texture2DDescription d = frame.Description;
            var staging = new Texture2DDescription(format, d.Width, d.Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read);
            using ID3D11Texture2D copy = device.CreateTexture2D(in staging);
            context.CopyResource(copy, frame);
            MappedSubresource map = context.Map(copy, 0, MapMode.Read);
            const int step = 4;
            int w = (int)d.Width / step, h = (int)d.Height / step;
            long r = 0, g = 0, b = 0, a = 0, n = 0;
            using var picture = save ? new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb) : null;
            bool bgr = format == Format.B8G8R8A8_UNorm;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int px = Marshal.ReadInt32(map.DataPointer + y * step * (int)map.RowPitch + x * step * 4);
                    int c0 = px & 0xFF, c1 = (px >> 8) & 0xFF, c2 = (px >> 16) & 0xFF, c3 = (px >> 24) & 0xFF;
                    int red = bgr ? c2 : c0, blue = bgr ? c0 : c2;
                    r += red; g += c1; b += blue; a += c3; n++;
                    picture?.SetPixel(x, y, Color.FromArgb(red, c1, blue));
                }
            context.Unmap(copy, 0);
            Rectangle area = WindowBounds(window);
            IntPtr front = WindowFromPoint(new POINT { X = area.X + area.Width / 2, Y = area.Y + area.Height / 2 });
            IntPtr frontTop = GetAncestor(front, 2 /* root */);
            _ = GetWindowThreadProcessId(frontTop, out uint pid);
            string program;
            try { using var p = Process.GetProcessById((int)pid); program = p.ProcessName; } catch (ArgumentException) { program = "?"; }
            Log.Line($"VR mode: frame average r {r / n} g {g / n} b {b / n} alpha {a / n}; window shown {IsWindowVisible(window)} at {area}; "
                + $"in front at the glasses' middle: {(frontTop == window ? "this window" : program)}.");
            if (picture is not null)
            {
                string file = Path.Combine(XrShift.Tracking.TrackingConfig.Folder, "vr-frame.png");
                picture.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                Log.Line("VR mode: saved a small copy of a frame as vr-frame.png.");
            }
        }
        catch (Exception e)
        {
            Log.Line("VR mode: could not inspect a frame: " + e.Message);
        }
    }

    static Rectangle WindowBounds(IntPtr window) =>
        GetWindowRect(window, out RECT r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);

    static bool SameFamily(Format a, Format b) => a == b
        || (a is Format.R8G8B8A8_UNorm && b is Format.R8G8B8A8_UNorm)
        || (a is Format.B8G8R8A8_UNorm && b is Format.B8G8R8A8_UNorm);

    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
}
