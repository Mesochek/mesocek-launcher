using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SampLauncher.Services;

public enum BackdropMode
{
    None,
    Mica,
    AcrylicBlur,
    CrystalGlass
}

public static class WindowBlurHelper
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int L, R, T, B; }

    private enum AccentState
    {
        ACCENT_DISABLED = 0,
        ACCENT_ENABLE_BLURBEHIND = 3,
        ACCENT_ENABLE_ACRYLICBLURBEHIND = 4
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public uint AccentFlags;
        public uint GradientColor;
        public uint AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    public static void ApplyBackdrop(Window wnd, bool darkFrame, BackdropMode mode, uint abgrTint)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(wnd).Handle;
        if (hwnd == IntPtr.Zero) return;

        var margins = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
        _ = DwmExtendFrameIntoClientArea(hwnd, ref margins);

        int dark = darkFrame ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
        int corner = 2; // DWMWCP_ROUND
        _ = DwmSetWindowAttribute(hwnd, 33, ref corner, 4);

        // Windows 11 22H2+ native DWMWA_SYSTEMBACKDROP_TYPE (attr 38):
        // 1=None, 2=Mica, 3=Acrylic (TransientWindow). Do NOT overwrite with SetWindowCompositionAttribute if DWM accepts attr 38!
        int dwmType = mode switch
        {
            BackdropMode.Mica => 2,
            BackdropMode.AcrylicBlur => 3,
            BackdropMode.CrystalGlass => 3,
            _ => 1
        };
        int hr = DwmSetWindowAttribute(hwnd, 38, ref dwmType, 4);

        // Fallback for Windows 10 (where DWMWA_SYSTEMBACKDROP_TYPE returns non-zero):
        if (hr != 0)
        {
            bool enableBlur = mode is BackdropMode.AcrylicBlur or BackdropMode.CrystalGlass;
            var accent = new AccentPolicy
            {
                AccentState = enableBlur ? AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND : AccentState.ACCENT_DISABLED,
                AccentFlags = enableBlur ? 2u : 0u,
                GradientColor = enableBlur ? abgrTint : 0u,
                AnimationId = 0
            };
            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
                _ = SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }
}

/// <summary>
/// Provides both Slide-In transition (for modern themes) and deterministic-grid randomized Pixel Reveal (for WinXP / Win7).
/// </summary>
public sealed class TransitionController
{
    private const int GridCols = 24;
    private const int GridRows = 14;
    private const int CellPx = 18; // Compact WriteableBitmap 432x252 (~425 KB peak, freed right after transition)
    private DispatcherTimer? _pixelTimer;

    public static bool UsesPixelTransition(SampLauncher.Models.LauncherDesignStyle style, SampLauncher.Models.LauncherTransitionType mode = SampLauncher.Models.LauncherTransitionType.Auto)
        => mode == SampLauncher.Models.LauncherTransitionType.PixelGrid
        || (mode == SampLauncher.Models.LauncherTransitionType.Auto
            && (style == SampLauncher.Models.LauncherDesignStyle.WinXP || style == SampLauncher.Models.LauncherDesignStyle.Win7));

    public void AnimateContainer(
        FrameworkElement container,
        FrameworkElement hostToSnapshot,
        Image pixelOverlay,
        SampLauncher.Models.LauncherDesignStyle style,
        double speedMultiplier,
        int directionSign, // +1 next/forward, -1 back
        Action switchContent,
        SampLauncher.Models.LauncherTransitionType transitionType = SampLauncher.Models.LauncherTransitionType.Auto)
    {
        double speed = Math.Clamp(speedMultiplier, 0.25, 3.0);
        int durationMs = Math.Clamp((int)(280.0 / speed), 75, 800);

        var eff = transitionType == SampLauncher.Models.LauncherTransitionType.Auto
            ? (style is SampLauncher.Models.LauncherDesignStyle.WinXP or SampLauncher.Models.LauncherDesignStyle.Win7
                ? SampLauncher.Models.LauncherTransitionType.PixelGrid
                : SampLauncher.Models.LauncherTransitionType.Slide)
            : transitionType;

        switch (eff)
        {
            case SampLauncher.Models.LauncherTransitionType.None:
                _pixelTimer?.Stop();
                pixelOverlay.Visibility = Visibility.Collapsed;
                switchContent();
                container.Opacity = 1.0;
                break;
            case SampLauncher.Models.LauncherTransitionType.PixelGrid:
                RunPixelGridTransition(hostToSnapshot, pixelOverlay, durationMs, switchContent);
                break;
            case SampLauncher.Models.LauncherTransitionType.Fade:
                RunFadeTransition(container, durationMs, switchContent);
                break;
            default:
                RunSlideTransition(container, durationMs, directionSign, switchContent);
                break;
        }
    }

    private void RunFadeTransition(FrameworkElement container, int durationMs, Action switchContent)
    {
        _pixelTimer?.Stop();
        switchContent();
        if (container.RenderTransform is TranslateTransform tt) tt.X = 0;
        var animOp = new DoubleAnimation(0.08, 1.0, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        container.BeginAnimation(UIElement.OpacityProperty, animOp);
    }

    private void RunSlideTransition(FrameworkElement container, int durationMs, int directionSign, Action switchContent)
    {
        _pixelTimer?.Stop();
        switchContent();

        if (container.RenderTransform is not TranslateTransform tt)
        {
            tt = new TranslateTransform();
            container.RenderTransform = tt;
        }

        double offset = directionSign >= 0 ? 58.0 : -58.0;
        var dur = TimeSpan.FromMilliseconds(durationMs);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var animX = new DoubleAnimation(offset, 0, dur) { EasingFunction = ease };
        var animOp = new DoubleAnimation(0.05, 1.0, dur) { EasingFunction = ease };
        tt.BeginAnimation(TranslateTransform.XProperty, animX);
        container.BeginAnimation(UIElement.OpacityProperty, animOp);
    }

    private void RunPixelGridTransition(FrameworkElement host, Image pixelOverlay, int durationMs, Action switchContent)
    {
        _pixelTimer?.Stop();

        int aw = Math.Max(64, (int)host.ActualWidth);
        int ah = Math.Max(64, (int)host.ActualHeight);
        if (aw <= 64 || ah <= 64)
        {
            switchContent();
            return;
        }

        int w = GridCols * CellPx;
        int h = GridRows * CellPx;

        // Snapshot previous visual directly into compact low-RAM scaled bitmap
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var vb = new VisualBrush(host) { Stretch = Stretch.Fill };
            dc.DrawRectangle(vb, null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);

        byte[] px = new byte[w * h * 4];
        rtb.CopyPixels(px, w * 4, 0);

        var wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);

        pixelOverlay.Source = wb;
        pixelOverlay.Stretch = Stretch.Fill;
        pixelOverlay.Visibility = Visibility.Visible;

        // Switch underlying UI immediately behind the frozen snapshot grid
        switchContent();

        // Fixed grid (24x14 = 336 cells), shuffled in random order every transition!
        int totalCells = GridCols * GridRows;
        int[] order = Enumerable.Range(0, totalCells).ToArray();
        Random.Shared.Shuffle(order);

        int steps = Math.Clamp(durationMs / 16, 6, 40);
        int cellsPerTick = Math.Max(1, (int)Math.Ceiling((double)totalCells / steps));
        int cursor = 0;
        byte[] zeroCell = new byte[CellPx * CellPx * 4];

        _pixelTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(Math.Max(12, durationMs / steps))
        };
        _pixelTimer.Tick += (_, _) =>
        {
            int end = Math.Min(totalCells, cursor + cellsPerTick);
            for (int i = cursor; i < end; i++)
            {
                int cell = order[i];
                int cx = (cell % GridCols) * CellPx;
                int cy = (cell / GridCols) * CellPx;
                wb.WritePixels(new Int32Rect(cx, cy, CellPx, CellPx), zeroCell, CellPx * 4, 0);
            }
            cursor = end;
            if (cursor >= totalCells)
            {
                _pixelTimer?.Stop();
                pixelOverlay.Visibility = Visibility.Collapsed;
                pixelOverlay.Source = null;
            }
        };
        _pixelTimer.Start();
    }
}

