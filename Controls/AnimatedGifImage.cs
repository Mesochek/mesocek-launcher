using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SampLauncher.Controls;

/// <summary>
/// Zero-churn WPF animated GIF and static icon player with full alpha transparency (Pbgra32) support.
/// </summary>
public sealed class AnimatedGifImage : Image
{
    private readonly List<byte[]> _framePixels = [];
    private readonly List<TimeSpan> _delays = [];
    private readonly DispatcherTimer _timer;
    private WriteableBitmap? _wb;
    private int _pw;
    private int _ph;
    private int _stride;
    private int _index;

    public static readonly DependencyProperty GifSourceUriProperty = DependencyProperty.Register(
        nameof(GifSourceUri), typeof(string), typeof(AnimatedGifImage),
        new PropertyMetadata(null, OnSourceChanged));

    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(AnimatedGifImage),
        new PropertyMetadata(true, OnPlayChanged));

    public string? GifSourceUri
    {
        get => (string?)GetValue(GifSourceUriProperty);
        set => SetValue(GifSourceUriProperty, value);
    }

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public AnimatedGifImage()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick += OnTick;
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((AnimatedGifImage)d).LoadMedia(e.NewValue as string);

    private static void OnPlayChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((AnimatedGifImage)d).UpdateTimer();

    private void LoadMedia(string? uriText)
    {
        _timer.Stop();
        _framePixels.Clear();
        _delays.Clear();
        _wb = null;
        _index = 0;

        if (string.IsNullOrWhiteSpace(uriText))
        {
            Source = null;
            return;
        }

        try
        {
            byte[]? rawBytes = null;
            if (File.Exists(uriText))
            {
                rawBytes = File.ReadAllBytes(uriText);
            }
            else
            {
                var uri = new Uri(uriText, UriKind.RelativeOrAbsolute);
                var streamInfo = Application.GetResourceStream(uri);
                if (streamInfo?.Stream != null)
                {
                    using var rs = streamInfo.Stream;
                    using var msCopy = new MemoryStream();
                    rs.CopyTo(msCopy);
                    rawBytes = msCopy.ToArray();
                }
            }
            if (rawBytes == null || rawBytes.Length == 0) return;

            bool isGif = uriText.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
                      || (rawBytes.Length >= 6 && rawBytes[0] == 'G' && rawBytes[1] == 'I' && rawBytes[2] == 'F');

            if (!isGif)
            {
                using var msImg = new MemoryStream(rawBytes);
                var frame = BitmapFrame.Create(msImg, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                frame.Freeze();
                Source = frame;
                return;
            }

            using var ms = new MemoryStream(rawBytes);
            var decoder = new GifBitmapDecoder(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return;

            // Logical screen size (full canvas) from decoder metadata if present, else frame 0 bounds
            _pw = decoder.Frames[0].PixelWidth;
            _ph = decoder.Frames[0].PixelHeight;
            if (decoder.Metadata is BitmapMetadata gMeta)
            {
                if (gMeta.ContainsQuery("/logscrdesc/Width") && gMeta.GetQuery("/logscrdesc/Width") is ushort gw && gw > 0) _pw = gw;
                if (gMeta.ContainsQuery("/logscrdesc/Height") && gMeta.GetQuery("/logscrdesc/Height") is ushort gh && gh > 0) _ph = gh;
            }
            _stride = _pw * 4;
            int bufSize = _stride * _ph;
            byte[] canvas = new byte[bufSize];
            byte[]? prevCanvas = null;

            foreach (var raw in decoder.Frames)
            {
                int left = 0, top = 0, disposal = 0, delayMs = 70;
                if (raw.Metadata is BitmapMetadata meta)
                {
                    if (meta.ContainsQuery("/imgdesc/Left") && meta.GetQuery("/imgdesc/Left") is ushort lv) left = lv;
                    if (meta.ContainsQuery("/imgdesc/Top") && meta.GetQuery("/imgdesc/Top") is ushort tv) top = tv;
                    if (meta.ContainsQuery("/grctlext/Disposal") && meta.GetQuery("/grctlext/Disposal") is byte disp) disposal = disp;
                    if (meta.ContainsQuery("/grctlext/Delay") && meta.GetQuery("/grctlext/Delay") is ushort dVal && dVal > 1)
                        delayMs = dVal * 10;
                }

                if (disposal == 3)
                    prevCanvas = (byte[])canvas.Clone();

                BitmapSource src = raw.Format == PixelFormats.Pbgra32
                    ? raw
                    : new FormatConvertedBitmap(raw, PixelFormats.Pbgra32, null, 0);

                int fw = src.PixelWidth;
                int fh = src.PixelHeight;
                int fStride = fw * 4;
                byte[] fpx = new byte[fStride * fh];
                src.CopyPixels(fpx, fStride, 0);

                // Alpha-composite frame pixels onto transparent canvas
                for (int y = 0; y < fh; y++)
                {
                    int cy = top + y;
                    if (cy < 0 || cy >= _ph) continue;
                    for (int x = 0; x < fw; x++)
                    {
                        int cx = left + x;
                        if (cx < 0 || cx >= _pw) continue;
                        int si = y * fStride + x * 4;
                        byte a = fpx[si + 3];
                        if (a == 0) continue;

                        int di = cy * _stride + cx * 4;
                        if (a == 255)
                        {
                            canvas[di] = fpx[si];
                            canvas[di + 1] = fpx[si + 1];
                            canvas[di + 2] = fpx[si + 2];
                            canvas[di + 3] = 255;
                        }
                        else
                        {
                            int invA = 255 - a;
                            canvas[di] = (byte)Math.Min(255, fpx[si] + (canvas[di] * invA) / 255);
                            canvas[di + 1] = (byte)Math.Min(255, fpx[si + 1] + (canvas[di + 1] * invA) / 255);
                            canvas[di + 2] = (byte)Math.Min(255, fpx[si + 2] + (canvas[di + 2] * invA) / 255);
                            canvas[di + 3] = (byte)Math.Min(255, a + (canvas[di + 3] * invA) / 255);
                        }
                    }
                }

                _framePixels.Add((byte[])canvas.Clone());
                _delays.Add(TimeSpan.FromMilliseconds(Math.Clamp(delayMs, 40, 500)));

                if (disposal == 2)
                {
                    // Clear only this frame's rect back to transparent
                    for (int y = 0; y < fh; y++)
                    {
                        int cy = top + y;
                        if (cy < 0 || cy >= _ph) continue;
                        for (int x = 0; x < fw; x++)
                        {
                            int cx = left + x;
                            if (cx < 0 || cx >= _pw) continue;
                            int di = cy * _stride + cx * 4;
                            canvas[di] = canvas[di + 1] = canvas[di + 2] = canvas[di + 3] = 0;
                        }
                    }
                }
                else if (disposal == 3 && prevCanvas != null)
                {
                    canvas = prevCanvas;
                }
            }

            _wb = new WriteableBitmap(_pw, _ph, 96, 96, PixelFormats.Pbgra32, null);
            _wb.WritePixels(new Int32Rect(0, 0, _pw, _ph), _framePixels[0], _stride, 0);
            Source = _wb;
            UpdateTimer();
        }
        catch { }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_wb == null || _framePixels.Count <= 1 || !IsPlaying || !IsVisible)
        {
            _timer.Stop();
            return;
        }
        _index = (_index + 1) % _framePixels.Count;
        _wb.WritePixels(new Int32Rect(0, 0, _pw, _ph), _framePixels[_index], _stride, 0);
        _timer.Interval = _delays[_index];
    }

    private void UpdateTimer()
    {
        if (_wb != null && _framePixels.Count > 1 && IsPlaying && IsVisible)
        {
            _timer.Interval = _delays[_index];
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }
}
