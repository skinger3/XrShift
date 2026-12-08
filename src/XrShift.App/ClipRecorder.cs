using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

namespace XrShift.App;

/// <summary>
/// Records what the glasses show to an MP4 file: a clip to show people what XrShift looks like from inside. Frames
/// are copied off the graphics card a few frames late (so drawing never waits for them) at up to 60 a second, and
/// Windows' own H.264 encoder (on the graphics card where there is one) turns them into a video. Nothing is
/// recorded unless the wearer starts it, and the file stays on this PC.
/// </summary>
internal sealed class ClipRecorder : IDisposable
{
    public const int Fps = 60, MaxSeconds = 60;
    const int Ring = 4;
    /// <summary>Recording starts this long after it is asked for, so the notice saying so is not in the clip.</summary>
    public const double LeadSeconds = 2; // frames in flight between the copy and reading it back

    readonly int _width, _height;
    readonly ID3D11Texture2D[] _staging = new ID3D11Texture2D[Ring];
    readonly long[] _stamps = new long[Ring];
    readonly bool[] _filled = new bool[Ring];
    readonly BlockingCollection<(byte[] Pixels, long Ticks)> _frames = new(boundedCapacity: 12);
    readonly ConcurrentBag<byte[]> _spare = [];
    readonly long _startTicks = Stopwatch.GetTimestamp();
    readonly Task _encoding;
    long _lastGrab;
    int _next, _dropped, _written;
    volatile bool _stopping;

    /// <summary>The file being written.</summary>
    public string FilePath { get; }

    /// <summary>When the clip is finished: the file, or null and why not. Raised on a worker thread.</summary>
    public event Action<string?, string>? Finished;

    public double Seconds => (Stopwatch.GetTimestamp() - _startTicks) / (double)Stopwatch.Frequency;
    public bool Stopping => _stopping;

    public ClipRecorder(ID3D11Device device, int width, int height, string filePath)
    {
        _width = width & ~1; // the encoder wants even sizes
        _height = height & ~1;
        FilePath = filePath;
        for (int i = 0; i < Ring; i++)
            _staging[i] = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1,
                BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        _encoding = Task.Run(Encode);
    }

    /// <summary>Default place for clips: Videos\XrShift.</summary>
    public static string NewFilePath()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "XrShift");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, $"XrShift clip {DateTime.Now:yyyy-MM-dd HH-mm-ss}.mp4");
    }

    /// <summary>On the drawing thread, after a frame is finished: keeps it if it is time for the next one.</summary>
    public void Grab(ID3D11DeviceContext context, ID3D11Texture2D frame)
    {
        if (_stopping) return;
        if (Seconds >= MaxSeconds + LeadSeconds) { Stop(); return; }
        if (Seconds < LeadSeconds) return; // the "recording" notice is gone from the glasses by then
        long now = Stopwatch.GetTimestamp();
        if (now - _lastGrab < Stopwatch.Frequency / (Fps + 4)) return;
        _lastGrab = now;

        int slot = _next;
        _next = (_next + 1) % Ring;
        // The oldest copy in the ring is several frames old by now, so reading it does not stall the graphics card.
        if (_filled[slot]) ReadBack(context, slot);
        context.CopyResource(_staging[slot], frame);
        _stamps[slot] = now;
        _filled[slot] = true;
    }

    void ReadBack(ID3D11DeviceContext context, int slot)
    {
        _filled[slot] = false;
        byte[] pixels = _spare.TryTake(out byte[]? reuse) ? reuse : new byte[_width * _height * 4];
        MappedSubresource map = context.Map(_staging[slot], 0, MapMode.Read);
        try
        {
            // Windows' encoder takes uncompressed pictures bottom row first.
            int row = _width * 4;
            for (int y = 0; y < _height; y++)
                System.Runtime.InteropServices.Marshal.Copy(map.DataPointer + (nint)(y * map.RowPitch), pixels, (_height - 1 - y) * row, row);
        }
        finally
        {
            context.Unmap(_staging[slot], 0);
        }
        if (!_frames.TryAdd((pixels, _stamps[slot] - _startTicks - (long)(LeadSeconds * Stopwatch.Frequency))))
        {
            _dropped++; // the encoder is behind: better a skipped frame than a stutter in the glasses
            _spare.Add(pixels);
        }
    }

    /// <summary>Ends the clip; the file is finished shortly after, then <see cref="Finished"/> is raised.</summary>
    public void Stop()
    {
        if (_stopping) return;
        _stopping = true;
        _frames.CompleteAdding();
    }

    async Task Encode()
    {
        string? error = null;
        try
        {
            var video = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)_width, (uint)_height);
            video.FrameRate.Numerator = Fps;
            video.FrameRate.Denominator = 1;
            var source = new MediaStreamSource(new VideoStreamDescriptor(video)) { BufferTime = TimeSpan.Zero, CanSeek = false };
            source.Starting += (_, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
            source.SampleRequested += (_, e) =>
            {
                if (!_frames.TryTake(out (byte[] Pixels, long Ticks) f, Timeout.Infinite))
                {
                    e.Request.Sample = null; // no more frames: the video ends here
                    return;
                }
                var sample = MediaStreamSample.CreateFromBuffer(f.Pixels.AsBuffer(), TimeSpan.FromSeconds(f.Ticks / (double)Stopwatch.Frequency));
                sample.Duration = TimeSpan.FromSeconds(1.0 / Fps);
                sample.Processed += (_, _) => _spare.Add(f.Pixels);
                e.Request.Sample = sample;
                _written++;
            };

            MediaEncodingProfile profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
            profile.Audio = null;
            profile.Video.Width = (uint)_width;
            profile.Video.Height = (uint)_height;
            profile.Video.FrameRate.Numerator = Fps;
            profile.Video.FrameRate.Denominator = 1;
            profile.Video.Bitrate = 16_000_000;

            await using var file = new FileStream(FilePath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
            PrepareTranscodeResult prepared = await transcoder.PrepareMediaStreamSourceTranscodeAsync(source, file.AsRandomAccessStream(), profile);
            if (!prepared.CanTranscode) error = "Windows could not make the video (" + prepared.FailureReason + ").";
            else await prepared.TranscodeAsync();
        }
        catch (Exception e)
        {
            error = "The video could not be made: " + e.Message;
        }
        if (error is not null || _written == 0)
        {
            try { File.Delete(FilePath); } catch (IOException) { }
            Finished?.Invoke(null, error ?? "No frames were recorded.");
        }
        else
        {
            Finished?.Invoke(FilePath, $"{_written} frames, {_dropped} skipped");
        }
    }

    public void Dispose()
    {
        Stop();
        try { _encoding.Wait(15000); } catch (Exception) { }
        foreach (ID3D11Texture2D t in _staging) t?.Dispose();
        _frames.Dispose();
    }
}
