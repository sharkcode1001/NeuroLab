using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeuroLab.Services;

/// <summary>
/// Captures frames from a WPF Visual at a fixed frame rate and encodes them
/// into a looping animated GIF89a file.
/// </summary>
public sealed class GifRecorder : IDisposable
{
    private readonly List<BitmapSource> _frames = new();
    private readonly DispatcherTimer _captureTimer;
    private FrameworkElement? _target;
    private readonly int _maxWidth;
    private readonly int _maxFrames;
    private readonly ushort _delayCentiseconds;

    public bool IsRecording { get; private set; }
    public int FrameCount => _frames.Count;
    public event Action<int>? FrameCaptured;

    public GifRecorder(int fps = 8, int maxWidth = 1280, int maxSeconds = 15)
    {
        if (fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));
        _maxWidth = maxWidth;
        _maxFrames = fps * maxSeconds;
        _delayCentiseconds = (ushort)Math.Max(2, (int)Math.Round(100.0 / fps));

        _captureTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / fps)
        };
        _captureTimer.Tick += OnCaptureTick;
    }

    public void Start(FrameworkElement target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (IsRecording) return;

        _target = target;
        _frames.Clear();
        IsRecording = true;

        CaptureSingleFrame();
        _captureTimer.Start();
    }

    public Task<byte[]> StopAndEncodeAsync()
    {
        _captureTimer.Stop();
        IsRecording = false;
        _target = null;

        var captured = _frames.ToArray();
        _frames.Clear();

        if (captured.Length == 0)
            return Task.FromResult(Array.Empty<byte>());

        ushort delay = _delayCentiseconds;
        return Task.Run(() => EncodeAnimatedGif(captured, delay));
    }

    private void OnCaptureTick(object? sender, EventArgs e)
    {
        if (!IsRecording) return;
        if (_frames.Count >= _maxFrames)
        {
            _captureTimer.Stop();
            return;
        }
        CaptureSingleFrame();
    }

    private void CaptureSingleFrame()
    {
        if (_target == null) return;
        double width = _target.ActualWidth;
        double height = _target.ActualHeight;
        if (width < 2 || height < 2) return;

        double scale = width > _maxWidth ? _maxWidth / width : 1.0;
        int pixelW = Math.Max(2, (int)Math.Round(width * scale));
        int pixelH = Math.Max(2, (int)Math.Round(height * scale));

        var rtb = new RenderTargetBitmap(pixelW, pixelH, 96, 96, PixelFormats.Pbgra32);
        if (scale >= 0.999)
        {
            rtb.Render(_target);
        }
        else
        {
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
            {
                var brush = new VisualBrush(_target) { Stretch = Stretch.Fill };
                dc.DrawRectangle(brush, null, new Rect(0, 0, pixelW, pixelH));
            }
            rtb.Render(dv);
        }
        rtb.Freeze();

        _frames.Add(rtb);
        FrameCaptured?.Invoke(_frames.Count);
    }

    public static byte[] EncodeAnimatedGif(IReadOnlyList<BitmapSource> frames, ushort delayCentiseconds = 12)
    {
        if (frames == null || frames.Count == 0)
            throw new ArgumentException("At least one frame is required.", nameof(frames));

        // Quantize all frames to a single shared 256-color palette derived from the first frame
        // to preserve crisp anti-aliased UI text while keeping LZW compression efficient.
        var sharedPalette = new BitmapPalette(frames[0], 256);

        var encoder = new GifBitmapEncoder();
        foreach (var frame in frames)
        {
            var indexed = new FormatConvertedBitmap(frame, PixelFormats.Indexed8, sharedPalette, 0.0);
            encoder.Frames.Add(BitmapFrame.Create(indexed));
        }

        using var rawStream = new MemoryStream();
        encoder.Save(rawStream);
        return InjectLoopAndDelay(rawStream.ToArray(), delayCentiseconds);
    }

    internal static byte[] InjectLoopAndDelay(byte[] gifBytes, ushort delayCentiseconds)
    {
        if (gifBytes.Length < 14)
            throw new InvalidDataException("Invalid GIF stream.");

        using var output = new MemoryStream(gifBytes.Length + 256);

        // Force GIF89a header
        output.Write("GIF89a"u8);

        // Logical Screen Descriptor (bytes 6..12)
        output.Write(gifBytes, 6, 7);
        int pos = 13;

        byte lsdPacked = gifBytes[10];
        if ((lsdPacked & 0x80) != 0)
        {
            int gctSize = 3 * (1 << ((lsdPacked & 0x07) + 1));
            output.Write(gifBytes, pos, gctSize);
            pos += gctSize;
        }

        // NETSCAPE2.0 Application Extension for infinite looping
        output.Write(new byte[]
        {
            0x21, 0xFF, 0x0B,
            (byte)'N', (byte)'E', (byte)'T', (byte)'S', (byte)'C', (byte)'A', (byte)'P', (byte)'E',
            (byte)'2', (byte)'.', (byte)'0',
            0x03, 0x01, 0x00, 0x00, 0x00
        });

        byte delayLo = (byte)(delayCentiseconds & 0xFF);
        byte delayHi = (byte)((delayCentiseconds >> 8) & 0xFF);

        while (pos < gifBytes.Length)
        {
            byte introducer = gifBytes[pos];
            if (introducer == 0x3B) // Trailer
            {
                output.WriteByte(0x3B);
                break;
            }

            if (introducer == 0x21) // Extension block
            {
                int extStart = pos;
                byte label = gifBytes[pos + 1];
                pos += 2;
                while (pos < gifBytes.Length)
                {
                    int blockLen = gifBytes[pos++];
                    if (blockLen == 0) break;
                    pos += blockLen;
                }

                // Skip existing Graphic Control Extensions so we write our own per frame
                if (label != 0xF9)
                {
                    output.Write(gifBytes, extStart, pos - extStart);
                }
            }
            else if (introducer == 0x2C) // Image Descriptor
            {
                // Graphic Control Extension: disposal = 1 (keep), no transparency, delay in 1/100s
                output.Write(new byte[]
                {
                    0x21, 0xF9, 0x04, 0x04, delayLo, delayHi, 0x00, 0x00
                });

                int imgStart = pos;
                byte imgPacked = gifBytes[pos + 9];
                pos += 10;

                if ((imgPacked & 0x80) != 0)
                {
                    int lctSize = 3 * (1 << ((imgPacked & 0x07) + 1));
                    pos += lctSize;
                }

                // LZW minimum code size + image data sub-blocks
                pos++;
                while (pos < gifBytes.Length)
                {
                    int blockLen = gifBytes[pos++];
                    if (blockLen == 0) break;
                    pos += blockLen;
                }

                output.Write(gifBytes, imgStart, pos - imgStart);
            }
            else
            {
                break;
            }
        }

        return output.ToArray();
    }

    public void Dispose()
    {
        _captureTimer.Stop();
        IsRecording = false;
        _frames.Clear();
    }
}
