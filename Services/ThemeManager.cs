using System.Windows;
using System.Windows.Media;
using SampLauncher.Models;

namespace SampLauncher.Services;

public static class ThemeManager
{
    public static readonly (string Name, string Accent, string Bg, string Card)[] ColorGamuts =
    [
        ("Синий неон", "#3B82F6", "#0B0E14", "#151C29"),
        ("Изумрудный", "#10B981", "#08120E", "#12211B"),
        ("Малиновый", "#EC4899", "#130A11", "#241521"),
        ("Янтарь", "#F59E0B", "#120F09", "#231D12"),
        ("Фиолет MD3", "#A855F7", "#0F0C18", "#1C162B"),
        ("Коралловый", "#F43F5E", "#140A0E", "#24141A"),
    ];

    public static void ApplyDesignAndColors(Window wnd, LauncherUiSettings ui)
    {
        var r = Application.Current.Resources;
        Color accent = ParseColor(ui.AccentHex, Color.FromRgb(59, 130, 246));
        Color winCol = ParseColor(ui.SurfaceBgHex, Color.FromRgb(11, 14, 20));
        Color cardCol = ParseColor(ui.CardBgHex, Color.FromRgb(21, 28, 41));

        bool darkFrame = true;
        BackdropMode backdrop = BackdropMode.None;
        uint abgrTint = 0x4810141E;

        // Default neutral chrome resources (overridden explicitly by Crystal Glass, Blur, WinXP, Win7)
        SetSolid(r, "BtnHoverBorderBrush", accent);
        SetSolid(r, "BtnInnerRimBrush", Colors.Transparent);
        SetSolid(r, "BtnHoverInnerRimBrush", Colors.Transparent);
        SetSolid(r, "TopGlossBrush", Colors.Transparent);
        SetSolid(r, "TabTopAccentBrush", Colors.Transparent);
        SetSolid(r, "PlayHoverBgBrush", Lighten(accent, 22));
        SetSolid(r, "PlayBorderBrush", Color.FromArgb(170, accent.R, accent.G, accent.B));
        SetSolid(r, "CloseHoverBgBrush", Color.FromRgb(220, 38, 38));
        SetSolid(r, "CloseFgBrush", Color.FromRgb(245, 246, 250));
        r["GlassSheenOpacity"] = 0.0;
        r["LiquidGlassLayerOpacity"] = 0.0;
        r["LiquidLensScale"] = 1.0;
        SetSolid(r, "LiquidCausticBrush", Colors.Transparent);
        SetSolid(r, "LiquidCaustic2Brush", Colors.Transparent);
        SetSolid(r, "LiquidCaustic3Brush", Colors.Transparent);
        SetSolid(r, "LiquidInnerBezelBrush", Colors.Transparent);

        // Default ToggleSwitch metrics & brushes (overridden cleanly for iOS 26 Liquid Glass)
        r["ToggleTrackWidth"] = 38.0;
        r["ToggleTrackHeight"] = 21.0;
        r["ToggleTrackCorner"] = new CornerRadius(10.5);
        r["ToggleThumbWidth"] = 15.0;
        r["ToggleThumbHeight"] = 15.0;
        r["ToggleThumbCorner"] = new CornerRadius(7.5);
        SetSolid(r, "ToggleTrackOffBrush", Color.FromRgb(74, 85, 104));
        SetSolid(r, "ToggleTrackOnBrush", accent);
        SetSolid(r, "ToggleTrackBorderBrush", Color.FromArgb(110, 255, 255, 255));
        SetSolid(r, "ToggleThumbBrush", Colors.White);
        SetSolid(r, "ToggleThumbLensBrush", Colors.White);
        SetSolid(r, "ToggleThumbBorderBrush", Colors.Transparent);

        // Default theme-adaptive slider geometry & brushes (customized per theme below)
        SetSliderMetrics(r, trackH: 4.5, trackCorner: 2.5, thumbW: 16.0, thumbH: 16.0, thumbCorner: 8.0);
        SetSolid(r, "SliderTrackBgBrush", Color.FromArgb(95, 110, 120, 140));
        SetSolid(r, "SliderTrackBorderBrush", Colors.Transparent);
        SetSolid(r, "SliderFillBrush", accent);
        SetSolid(r, "SliderThumbBgBrush", Colors.White);
        SetSolid(r, "SliderThumbHoverBgBrush", Color.FromRgb(236, 244, 255));
        SetSolid(r, "SliderThumbLensBrush", Color.FromRgb(236, 244, 255));
        SetSolid(r, "SliderThumbBorderBrush", accent);
        SetSolid(r, "SliderThumbHoverBorderBrush", Lighten(accent, 30));
        SetSolid(r, "SliderThumbDotBrush", Colors.Transparent);
        SetSolid(r, "SliderThumbTipBrush", Colors.Transparent);

        switch (ui.DesignStyle)
        {
            case LauncherDesignStyle.Glass:
                // Authentic Apple iOS 26 Liquid Glass: luminous milky-clear quartz panels over atmospheric plum-indigo refraction,
                // crisp specular rim catchlights, capsule pills, wide iPhone toggles (#34C759 + 32x20 white oval), & optical lens sliders.
                darkFrame = true;
                backdrop = BackdropMode.CrystalGlass;
                Color plumBase = Blend(Color.FromRgb(26, 24, 52), accent, 0.14);
                Color lavenderIce = Blend(Color.FromRgb(210, 206, 255), accent, 0.18);
                Color roseMist = Blend(Color.FromRgb(186, 142, 232), accent, 0.30);
                Color accLight = Lighten(accent, 42);
                Color accMid = Lighten(accent, 28);
                Color accDark = Darken(accent, 16);
                abgrTint = PackAbgr(78, plumBase);

                SetGradStopsDiag(r, "WindowBgBrush",
                    (WithAlpha(92, Blend(Color.FromRgb(64, 54, 108), roseMist, 0.25)), 0.0),
                    (WithAlpha(86, plumBase), 0.50),
                    (WithAlpha(96, Blend(Color.FromRgb(32, 30, 68), accent, 0.16)), 1.0));

                // Milky-clear translucent frosted iOS 26 panels (bright pearlescent white mist so atmospheric color & desktop blur gleam through!)
                SetGradStops(r, "SidebarBgBrush",
                    (Color.FromArgb(88, 255, 255, 255), 0.0),
                    (Color.FromArgb(42, 224, 226, 252), 0.18),
                    (Color.FromArgb(30, 198, 204, 244), 0.80),
                    (Color.FromArgb(58, 240, 244, 255), 1.0));
                SetGradStopsDiag(r, "HeaderBgBrush",
                    (Color.FromArgb(92, 255, 255, 255), 0.0),
                    (Color.FromArgb(44, 224, 228, 255), 0.52),
                    (WithAlpha(64, Blend(lavenderIce, accent, 0.22)), 1.0));
                SetSolid(r, "HeaderTextBrush", Colors.White);
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(236, 241, 255));

                SetGradStops(r, "CardBgBrush",
                    (Color.FromArgb(82, 255, 255, 255), 0.0),
                    (Color.FromArgb(44, 230, 232, 255), 0.14),
                    (Color.FromArgb(32, 206, 212, 248), 0.82),
                    (Color.FromArgb(56, 242, 246, 255), 1.0));
                SetGradStops(r, "CardAltBrush",
                    (Color.FromArgb(72, 255, 255, 255), 0.0),
                    (Color.FromArgb(38, 222, 228, 255), 0.55),
                    (Color.FromArgb(56, 240, 244, 255), 1.0));
                SetSolid(r, "InputBgBrush", Color.FromArgb(78, 16, 16, 34));

                // Sculpted iOS 26 Milky Frosted Capsule Pills
                SetGradStops(r, "ButtonBgBrush",
                    (Color.FromArgb(94, 255, 255, 255), 0.0),
                    (Color.FromArgb(52, 230, 235, 255), 0.48),
                    (Color.FromArgb(72, 244, 248, 255), 1.0));
                SetGradStops(r, "BtnHoverBgBrush",
                    (Color.FromArgb(132, 255, 255, 255), 0.0),
                    (Color.FromArgb(84, 236, 242, 255), 0.55),
                    (Color.FromArgb(108, 250, 252, 255), 1.0));
                SetSolid(r, "BtnPressedBgBrush", Color.FromArgb(95, 210, 220, 250));

                // Signature iOS 26 4-point specular rim catchlight (brightest top-left & soft bottom-right bounce light)
                SetGradStopsDiag(r, "BtnBorderBrush",
                    (Color.FromArgb(204, 255, 255, 255), 0.0),
                    (Color.FromArgb(78, 232, 238, 255), 0.28),
                    (Color.FromArgb(38, 255, 255, 255), 0.68),
                    (Color.FromArgb(136, 255, 255, 255), 1.0));
                SetGradStopsDiag(r, "BtnHoverBorderBrush",
                    (Color.FromArgb(245, 255, 255, 255), 0.0),
                    (Color.FromArgb(145, 228, 238, 255), 0.48),
                    (Color.FromArgb(210, 255, 255, 255), 1.0));
                SetGradStopsDiag(r, "BtnInnerRimBrush",
                    (Color.FromArgb(95, 255, 255, 255), 0.0),
                    (Color.FromArgb(14, 255, 255, 255), 0.48),
                    (Color.FromArgb(62, 255, 255, 255), 1.0));
                SetGradStopsDiag(r, "BtnHoverInnerRimBrush",
                    (Color.FromArgb(185, 255, 255, 255), 0.0),
                    (Color.FromArgb(45, 255, 255, 255), 0.50),
                    (Color.FromArgb(120, 255, 255, 255), 1.0));
                SetGradStops(r, "TopGlossBrush",
                    (Color.FromArgb(58, 255, 255, 255), 0.0),
                    (Color.FromArgb(14, 255, 255, 255), 0.26),
                    (Color.FromArgb(0, 255, 255, 255), 0.52),
                    (Color.FromArgb(12, 255, 255, 255), 1.0));

                // Prominent Tinted Liquid Glass CTA buttons
                SetGradStops(r, "PlayBtnBrush",
                    (WithAlpha(220, accLight), 0.0),
                    (WithAlpha(196, accent), 0.48),
                    (WithAlpha(206, accDark), 1.0));
                SetGradStops(r, "PlayHoverBgBrush",
                    (WithAlpha(242, Lighten(accent, 58)), 0.0),
                    (WithAlpha(222, Lighten(accent, 18)), 0.55),
                    (WithAlpha(226, accent), 1.0));
                SetGradStopsDiag(r, "PlayBorderBrush",
                    (Color.FromArgb(242, 255, 255, 255), 0.0),
                    (WithAlpha(145, Lighten(accent, 45)), 0.48),
                    (Color.FromArgb(178, 255, 255, 255), 1.0));

                SetGradStops(r, "CloseBtnBrush",
                    (Color.FromArgb(90, 255, 255, 255), 0.0),
                    (Color.FromArgb(50, 224, 230, 255), 1.0));
                SetGradStopsDiag(r, "CloseBorderBrush",
                    (Color.FromArgb(204, 255, 255, 255), 0.0),
                    (Color.FromArgb(55, 255, 255, 255), 0.55),
                    (Color.FromArgb(130, 255, 255, 255), 1.0));

                // Active pills match iOS 26 luminous frosted white quartz capsules ("Прозрач..." / "Светлые" look!)
                SetGradStopsDiag(r, "TabActiveBgBrush",
                    (Color.FromArgb(132, 255, 255, 255), 0.0),
                    (Color.FromArgb(84, 232, 238, 255), 0.52),
                    (WithAlpha(110, Blend(Colors.White, accent, 0.25)), 1.0));
                SetSolid(r, "TabActiveTextBrush", Colors.White);

                SetGradStopsDiag(r, "BorderSoftBrush",
                    (Color.FromArgb(196, 255, 255, 255), 0.0),
                    (Color.FromArgb(72, 226, 232, 255), 0.28),
                    (Color.FromArgb(36, 255, 255, 255), 0.68),
                    (Color.FromArgb(128, 255, 255, 255), 1.0));
                SetGradStopsDiag(r, "AccentSoftBrush",
                    (Color.FromArgb(118, 255, 255, 255), 0.0),
                    (WithAlpha(68, Blend(Color.FromRgb(220, 228, 255), accent, 0.35)), 0.54),
                    (Color.FromArgb(92, 240, 244, 255), 1.0));
                SetGradStopsDiag(r, "AccentBorderBrush",
                    (Color.FromArgb(236, 255, 255, 255), 0.0),
                    (Color.FromArgb(148, 228, 236, 255), 0.46),
                    (Color.FromArgb(172, 255, 255, 255), 1.0));

                SetSolid(r, "TextPrimaryBrush", Colors.White);
                SetSolid(r, "TextMutedBrush", Color.FromRgb(226, 232, 248));
                SetRadii(r, 9, 20, 15);
                r["GlassSheenOpacity"] = 0.28;
                r["LiquidGlassLayerOpacity"] = 1.0;
                r["LiquidLensScale"] = 1.16;

                // Soft dreamy iOS 26 atmospheric backdrop caustics gleaming behind milky frosted cards
                SetRadialCaustic(r, "LiquidCausticBrush",
                    Color.FromArgb(128, 146, 178, 255),
                    Color.FromArgb(78, 118, 148, 246),
                    Color.FromArgb(0, 96, 125, 240),
                    new Point(0.25, 0.25));
                SetRadialCaustic(r, "LiquidCaustic2Brush",
                    WithAlpha(122, Blend(Color.FromRgb(176, 120, 238), accent, 0.32)),
                    Color.FromArgb(72, 134, 96, 212),
                    Color.FromArgb(0, 92, 62, 168),
                    new Point(0.72, 0.72));
                SetRadialCaustic(r, "LiquidCaustic3Brush",
                    Color.FromArgb(110, 198, 148, 228),
                    Color.FromArgb(56, 142, 158, 242),
                    Color.FromArgb(0, 100, 120, 210),
                    new Point(0.50, 0.50));
                SetGradStopsDiag(r, "LiquidInnerBezelBrush",
                    (Color.FromArgb(112, 255, 255, 255), 0.0),
                    (Color.FromArgb(18, 255, 255, 255), 0.45),
                    (Color.FromArgb(74, 255, 255, 255), 1.0));

                // iOS 26 Standard Linear Pill Slider: white 32x20 oval capsule at rest -> clear refracting lens when dragged!
                SetSliderMetrics(r, trackH: 6.0, trackCorner: 3.0, thumbW: 32.0, thumbH: 20.0, thumbCorner: 10.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromArgb(78, 142, 142, 154));
                SetGradStopsDiag(r, "SliderTrackBorderBrush",
                    (Color.FromArgb(95, 255, 255, 255), 0.0),
                    (Color.FromArgb(40, 255, 255, 255), 1.0));
                SetGrad(r, "SliderFillBrush", WithAlpha(242, accMid), WithAlpha(232, accent), true);
                SetGradStops(r, "SliderThumbBgBrush",
                    (Colors.White, 0.0),
                    (Color.FromRgb(244, 247, 252), 1.0));
                SetSolid(r, "SliderThumbHoverBgBrush", Colors.White);
                SetGradStops(r, "SliderThumbLensBrush",
                    (Color.FromArgb(92, 255, 255, 255), 0.0),
                    (Color.FromArgb(24, 220, 238, 255), 0.50),
                    (Color.FromArgb(74, 255, 255, 255), 1.0));
                SetSolid(r, "SliderThumbBorderBrush", Color.FromArgb(215, 235, 240, 250));
                SetSolid(r, "SliderThumbHoverBorderBrush", Colors.White);
                SetSolid(r, "SliderThumbDotBrush", Colors.Transparent);

                // iOS 26 iPhone Settings Capsule ToggleSwitch (#34C759 ON + wide 32x20 white oval pill -> Liquid Glass lens on press!)
                r["ToggleTrackWidth"] = 54.0;
                r["ToggleTrackHeight"] = 26.0;
                r["ToggleTrackCorner"] = new CornerRadius(13.0);
                r["ToggleThumbWidth"] = 32.0;
                r["ToggleThumbHeight"] = 20.0;
                r["ToggleThumbCorner"] = new CornerRadius(10.0);
                SetGradStops(r, "ToggleTrackOffBrush",
                    (Color.FromArgb(115, 118, 120, 132), 0.0),
                    (Color.FromArgb(95, 86, 88, 98), 1.0));
                SetGrad(r, "ToggleTrackOnBrush", Color.FromRgb(56, 214, 98), Color.FromRgb(42, 188, 80), true);
                SetGradStopsDiag(r, "ToggleTrackBorderBrush",
                    (Color.FromArgb(150, 255, 255, 255), 0.0),
                    (Color.FromArgb(65, 255, 255, 255), 1.0));
                SetGradStops(r, "ToggleThumbBrush",
                    (Colors.White, 0.0),
                    (Color.FromRgb(244, 246, 252), 1.0));
                SetGradStops(r, "ToggleThumbLensBrush",
                    (Color.FromArgb(95, 255, 255, 255), 0.0),
                    (Color.FromArgb(28, 255, 255, 255), 0.50),
                    (Color.FromArgb(78, 255, 255, 255), 1.0));
                SetSolid(r, "ToggleThumbBorderBrush", Color.FromArgb(220, 255, 255, 255));
                break;

            case LauncherDesignStyle.Material3:
                darkFrame = true;
                backdrop = BackdropMode.None;
                Color mdBg = Blend(Color.FromRgb(18, 18, 22), accent, 0.08);
                Color mdSide = Blend(Color.FromRgb(26, 25, 32), accent, 0.12);
                Color mdCard = Blend(Color.FromRgb(33, 31, 41), accent, 0.14);
                Color mdAlt = Blend(Color.FromRgb(44, 42, 56), accent, 0.20);
                SetSolid(r, "WindowBgBrush", mdBg);
                SetSolid(r, "SidebarBgBrush", mdSide);
                SetSolid(r, "HeaderBgBrush", mdCard);
                SetSolid(r, "HeaderTextBrush", Color.FromRgb(243, 240, 252));
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(188, 182, 206));
                SetSolid(r, "CardBgBrush", mdCard);
                SetSolid(r, "CardAltBrush", mdAlt);
                SetSolid(r, "InputBgBrush", mdBg);
                SetSolid(r, "ButtonBgBrush", mdAlt);
                SetSolid(r, "BtnHoverBgBrush", Blend(mdAlt, accent, 0.25));
                SetSolid(r, "BtnPressedBgBrush", mdCard);
                SetSolid(r, "BtnBorderBrush", Color.FromArgb(75, accent.R, accent.G, accent.B));
                SetSolid(r, "PlayBtnBrush", accent);
                SetSolid(r, "CloseBtnBrush", mdAlt);
                SetSolid(r, "CloseBorderBrush", Color.FromArgb(75, accent.R, accent.G, accent.B));
                SetSolid(r, "TabActiveBgBrush", accent);
                SetSolid(r, "TabActiveTextBrush", Colors.White);
                SetSolid(r, "BorderSoftBrush", Color.FromArgb(65, accent.R, accent.G, accent.B));
                SetSolid(r, "TextPrimaryBrush", Color.FromRgb(242, 239, 250));
                SetSolid(r, "TextMutedBrush", Color.FromRgb(176, 170, 196));
                SetRadii(r, 24, 22, 16);
                // Material Design 3 Slider: thick pill track + signature vertical handle!
                SetSliderMetrics(r, trackH: 8.0, trackCorner: 4.0, thumbW: 8.0, thumbH: 22.0, thumbCorner: 4.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromArgb(80, accent.R, accent.G, accent.B));
                SetSolid(r, "SliderFillBrush", accent);
                SetSolid(r, "SliderThumbBgBrush", Lighten(accent, 20));
                SetSolid(r, "SliderThumbHoverBgBrush", Colors.White);
                SetSolid(r, "SliderThumbBorderBrush", mdCard);
                SetSolid(r, "SliderThumbHoverBorderBrush", accent);
                break;

            case LauncherDesignStyle.Blur:
                // Heavy Frosted Acrylic Blur: ultra-low alpha so desktop & windows behind blur visibly shine through!
                darkFrame = true;
                backdrop = BackdropMode.AcrylicBlur;
                abgrTint = PackAbgr(38, winCol);
                SetSolid(r, "WindowBgBrush", Color.FromArgb(32, winCol.R, winCol.G, winCol.B));
                SetSolid(r, "SidebarBgBrush", Color.FromArgb(62, 12, 17, 28));
                SetSolid(r, "HeaderBgBrush", Color.FromArgb(68, 16, 22, 34));
                SetSolid(r, "HeaderTextBrush", Colors.White);
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(200, 214, 238));
                SetSolid(r, "CardBgBrush", Color.FromArgb(84, cardCol.R, cardCol.G, cardCol.B));
                SetSolid(r, "CardAltBrush", Color.FromArgb(102, Lighten(cardCol, 12).R, Lighten(cardCol, 12).G, Lighten(cardCol, 12).B));
                SetSolid(r, "InputBgBrush", Color.FromArgb(135, 10, 14, 22));
                SetSolid(r, "ButtonBgBrush", Color.FromArgb(118, 34, 45, 65));
                SetSolid(r, "BtnHoverBgBrush", Color.FromArgb(158, 52, 68, 96));
                SetSolid(r, "BtnPressedBgBrush", Color.FromArgb(145, 22, 30, 44));
                SetSolid(r, "BtnBorderBrush", Color.FromArgb(90, 255, 255, 255));
                SetSolid(r, "PlayBtnBrush", Color.FromArgb(220, accent.R, accent.G, accent.B));
                SetSolid(r, "CloseBtnBrush", Color.FromArgb(118, 34, 45, 65));
                SetSolid(r, "CloseBorderBrush", Color.FromArgb(90, 255, 255, 255));
                SetSolid(r, "TabActiveBgBrush", Color.FromArgb(215, accent.R, accent.G, accent.B));
                SetSolid(r, "TabActiveTextBrush", Colors.White);
                SetSolid(r, "BorderSoftBrush", Color.FromArgb(88, 255, 255, 255));
                SetSolid(r, "TextPrimaryBrush", Color.FromRgb(246, 248, 255));
                SetSolid(r, "TextMutedBrush", Color.FromRgb(185, 198, 222));
                SetRadii(r, 14, 14, 10);
                r["GlassSheenOpacity"] = 0.16;
                // Frosted Blur Slider: frosted smoky pill orb + soft frosted track
                SetSliderMetrics(r, trackH: 6.0, trackCorner: 3.0, thumbW: 16.0, thumbH: 16.0, thumbCorner: 8.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromArgb(72, 255, 255, 255));
                SetSolid(r, "SliderTrackBorderBrush", Color.FromArgb(70, 255, 255, 255));
                SetSolid(r, "SliderFillBrush", Color.FromArgb(215, accent.R, accent.G, accent.B));
                SetSolid(r, "SliderThumbBgBrush", Color.FromArgb(220, 32, 42, 60));
                SetSolid(r, "SliderThumbHoverBgBrush", Color.FromArgb(245, 52, 68, 96));
                SetSolid(r, "SliderThumbBorderBrush", Color.FromArgb(200, 255, 255, 255));
                SetSolid(r, "SliderThumbDotBrush", accent);
                break;

            case LauncherDesignStyle.Minimal:
                darkFrame = true;
                backdrop = BackdropMode.None;
                SetSolid(r, "WindowBgBrush", Color.FromRgb(9, 10, 13));
                SetSolid(r, "SidebarBgBrush", Color.FromRgb(13, 15, 19));
                SetSolid(r, "HeaderBgBrush", Color.FromRgb(13, 15, 19));
                SetSolid(r, "HeaderTextBrush", Color.FromRgb(240, 242, 246));
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(130, 138, 154));
                SetSolid(r, "CardBgBrush", Color.FromRgb(16, 18, 23));
                SetSolid(r, "CardAltBrush", Color.FromRgb(24, 27, 34));
                SetSolid(r, "InputBgBrush", Color.FromRgb(9, 10, 13));
                SetSolid(r, "ButtonBgBrush", Color.FromRgb(24, 27, 34));
                SetSolid(r, "BtnHoverBgBrush", Color.FromRgb(36, 40, 50));
                SetSolid(r, "BtnPressedBgBrush", Color.FromRgb(18, 20, 26));
                SetSolid(r, "BtnBorderBrush", Color.FromRgb(42, 46, 58));
                SetSolid(r, "PlayBtnBrush", accent);
                SetSolid(r, "CloseBtnBrush", Color.FromRgb(24, 27, 34));
                SetSolid(r, "CloseBorderBrush", Color.FromRgb(42, 46, 58));
                SetSolid(r, "TabActiveBgBrush", accent);
                SetSolid(r, "TabActiveTextBrush", Colors.White);
                SetSolid(r, "BorderSoftBrush", Color.FromRgb(38, 42, 52));
                SetSolid(r, "TextPrimaryBrush", Color.FromRgb(240, 242, 246));
                SetSolid(r, "TextMutedBrush", Color.FromRgb(136, 145, 162));
                SetRadii(r, 6, 6, 5);
                // Minimalist Slider: razor-thin 2px line + crisp 11x11 square thumb
                SetSliderMetrics(r, trackH: 2.0, trackCorner: 1.0, thumbW: 11.0, thumbH: 11.0, thumbCorner: 2.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromRgb(44, 48, 60));
                SetSolid(r, "SliderThumbBgBrush", Color.FromRgb(240, 242, 246));
                SetSolid(r, "SliderThumbHoverBgBrush", Colors.White);
                SetSolid(r, "SliderThumbBorderBrush", accent);
                break;

            case LauncherDesignStyle.Win11:
                darkFrame = true;
                backdrop = BackdropMode.Mica;
                SetSolid(r, "WindowBgBrush", Color.FromArgb(196, 28, 29, 34));
                SetSolid(r, "SidebarBgBrush", Color.FromArgb(228, 36, 37, 42));
                SetSolid(r, "HeaderBgBrush", Color.FromArgb(232, 38, 40, 46));
                SetSolid(r, "HeaderTextBrush", Color.FromRgb(245, 246, 250));
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(160, 166, 180));
                SetSolid(r, "CardBgBrush", Color.FromRgb(42, 44, 51));
                SetSolid(r, "CardAltBrush", Color.FromRgb(52, 55, 64));
                SetSolid(r, "InputBgBrush", Color.FromRgb(28, 29, 34));
                SetSolid(r, "ButtonBgBrush", Color.FromRgb(56, 59, 68));
                SetSolid(r, "BtnHoverBgBrush", Color.FromRgb(68, 72, 84));
                SetSolid(r, "BtnPressedBgBrush", Color.FromRgb(45, 48, 56));
                SetSolid(r, "BtnBorderBrush", Color.FromRgb(74, 78, 92));
                SetSolid(r, "PlayBtnBrush", accent);
                SetSolid(r, "CloseBtnBrush", Color.FromRgb(56, 59, 68));
                SetSolid(r, "CloseBorderBrush", Color.FromRgb(74, 78, 92));
                SetSolid(r, "TabActiveBgBrush", accent);
                SetSolid(r, "TabActiveTextBrush", Colors.White);
                SetSolid(r, "BorderSoftBrush", Color.FromRgb(68, 72, 84));
                SetSolid(r, "TextPrimaryBrush", Color.FromRgb(246, 247, 251));
                SetSolid(r, "TextMutedBrush", Color.FromRgb(166, 173, 188));
                SetRadii(r, 12, 8, 6);
                // Windows 11 Fluent Slider: 4px track + round 18x18 outer ring with Accent inner circle
                SetSliderMetrics(r, trackH: 4.0, trackCorner: 2.0, thumbW: 18.0, thumbH: 18.0, thumbCorner: 9.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromRgb(74, 78, 92));
                SetSolid(r, "SliderThumbBgBrush", Color.FromRgb(68, 72, 84));
                SetSolid(r, "SliderThumbHoverBgBrush", Color.FromRgb(82, 86, 100));
                SetSolid(r, "SliderThumbBorderBrush", Color.FromRgb(130, 136, 152));
                SetSolid(r, "SliderThumbDotBrush", accent);
                break;

            case LauncherDesignStyle.WinXP:
                // Authentic Windows XP Luna (3D cream bevel buttons, orange hover glow, Start-green CTA, royal blue glossy header)
                darkFrame = false;
                backdrop = BackdropMode.None;
                accent = Color.FromRgb(0, 84, 227); // Royal Luna Blue
                SetSolid(r, "WindowBgBrush", Color.FromRgb(236, 233, 216)); // #ECE9D8 Classic Luna Beige
                SetGrad(r, "SidebarBgBrush", Color.FromRgb(123, 162, 231), Color.FromRgb(99, 117, 214), false); // XP Common Tasks blue pane
                SetGradStops(r, "HeaderBgBrush",
                    (Color.FromRgb(61, 149, 255), 0.0),
                    (Color.FromRgb(0, 88, 238), 0.14),
                    (Color.FromRgb(0, 74, 214), 0.84),
                    (Color.FromRgb(0, 53, 168), 1.0)); // Authentic 4-stop XP Luna titlebar gloss!
                SetSolid(r, "HeaderTextBrush", Colors.White);
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(222, 234, 255));
                SetSolid(r, "CardBgBrush", Colors.White);
                SetSolid(r, "CardAltBrush", Color.FromRgb(243, 241, 230));
                SetSolid(r, "InputBgBrush", Colors.White);

                // Signature XP 3D ivory/cream glossy buttons with crisp #003C74 border & golden hover border/inner ring!
                SetGradStops(r, "ButtonBgBrush",
                    (Color.FromRgb(255, 255, 255), 0.0),
                    (Color.FromRgb(246, 245, 240), 0.55),
                    (Color.FromRgb(233, 230, 217), 0.88),
                    (Color.FromRgb(214, 208, 192), 1.0));
                SetGradStops(r, "BtnHoverBgBrush",
                    (Color.FromRgb(255, 254, 249), 0.0),
                    (Color.FromRgb(252, 247, 234), 0.55),
                    (Color.FromRgb(244, 234, 206), 0.90),
                    (Color.FromRgb(232, 214, 166), 1.0));
                SetGrad(r, "BtnPressedBgBrush", Color.FromRgb(215, 211, 198), Color.FromRgb(241, 239, 230), false);
                SetSolid(r, "BtnBorderBrush", Color.FromRgb(0, 60, 116));        // Classic XP #003C74 navy outline
                SetSolid(r, "BtnHoverBorderBrush", Color.FromRgb(0, 60, 116));
                SetSolid(r, "BtnInnerRimBrush", Color.FromArgb(140, 255, 255, 255));
                SetSolid(r, "BtnHoverInnerRimBrush", Color.FromRgb(248, 179, 48)); // Signature XP orange-gold hover halo!
                SetGrad(r, "TopGlossBrush", Color.FromArgb(95, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), false);

                // XP Green glossy "Start" CTA button
                SetGradStops(r, "PlayBtnBrush",
                    (Color.FromRgb(118, 218, 106), 0.0),
                    (Color.FromRgb(63, 182, 54), 0.25),
                    (Color.FromRgb(42, 148, 34), 0.82),
                    (Color.FromRgb(30, 118, 24), 1.0));
                SetGradStops(r, "PlayHoverBgBrush",
                    (Color.FromRgb(142, 232, 130), 0.0),
                    (Color.FromRgb(78, 198, 68), 0.30),
                    (Color.FromRgb(50, 166, 40), 0.85),
                    (Color.FromRgb(34, 132, 28), 1.0));
                SetSolid(r, "PlayBorderBrush", Color.FromRgb(20, 88, 18));

                // XP Square Glossy Red Close "X" button
                SetGradStops(r, "CloseBtnBrush",
                    (Color.FromRgb(242, 152, 131), 0.0),
                    (Color.FromRgb(226, 79, 46), 0.28),
                    (Color.FromRgb(205, 48, 16), 0.82),
                    (Color.FromRgb(176, 28, 6), 1.0));
                SetGrad(r, "CloseHoverBgBrush", Color.FromRgb(250, 128, 104), Color.FromRgb(218, 42, 14), false);
                SetSolid(r, "CloseBorderBrush", Color.FromRgb(255, 255, 255));
                SetSolid(r, "CloseFgBrush", Colors.White);

                // XP Property-Sheet Tabs (white active tab with bright orange top highlight bar!)
                SetSolid(r, "TabActiveBgBrush", Colors.White);
                SetSolid(r, "TabActiveTextBrush", Color.FromRgb(17, 17, 17));
                SetSolid(r, "TabTopAccentBrush", Color.FromRgb(245, 158, 11));

                SetSolid(r, "BorderSoftBrush", Color.FromRgb(127, 157, 185));
                SetSolid(r, "TextPrimaryBrush", Color.FromRgb(17, 17, 17));
                SetSolid(r, "TextMutedBrush", Color.FromRgb(64, 72, 86));
                SetRadii(r, 8, 5, 3);
                // Windows XP Slider: 3D vertical cream bevel tab + green bottom tip + amber hover + sunken groove!
                SetSliderMetrics(r, trackH: 5.0, trackCorner: 1.5, thumbW: 11.0, thumbH: 20.0, thumbCorner: 2.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromRgb(216, 212, 198));
                SetSolid(r, "SliderTrackBorderBrush", Color.FromRgb(156, 152, 136));
                SetGrad(r, "SliderFillBrush", Color.FromRgb(82, 196, 68), Color.FromRgb(42, 148, 34), false);
                SetGradStops(r, "SliderThumbBgBrush", (Colors.White, 0.0), (Color.FromRgb(242, 240, 232), 0.7), (Color.FromRgb(214, 210, 196), 1.0));
                SetGrad(r, "SliderThumbHoverBgBrush", Color.FromRgb(255, 250, 235), Color.FromRgb(245, 220, 150), false);
                SetSolid(r, "SliderThumbBorderBrush", Color.FromRgb(0, 60, 116));
                SetSolid(r, "SliderThumbHoverBorderBrush", Color.FromRgb(230, 150, 18));
                SetSolid(r, "SliderThumbTipBrush", Color.FromRgb(56, 178, 48));
                break;

            case LauncherDesignStyle.Win7:
                // Authentic Windows 7 Aero Glass: icy frosted Acrylic frame, 50/50 split-shine Aero buttons, ruby Close X, diagonal streaks
                darkFrame = false;
                backdrop = BackdropMode.AcrylicBlur;
                abgrTint = PackAbgr(80, Color.FromRgb(180, 215, 245));
                accent = Color.FromRgb(30, 120, 200);
                SetGrad(r, "WindowBgBrush", Color.FromArgb(95, 198, 224, 246), Color.FromArgb(125, 225, 238, 250), false);
                SetGrad(r, "SidebarBgBrush", Color.FromArgb(195, 236, 244, 252), Color.FromArgb(175, 212, 229, 246), false);
                SetGrad(r, "HeaderBgBrush", Color.FromArgb(175, 182, 215, 245), Color.FromArgb(135, 146, 190, 232), false);
                SetSolid(r, "HeaderTextBrush", Color.FromRgb(10, 28, 52));
                SetSolid(r, "HeaderSubTextBrush", Color.FromRgb(32, 58, 92));
                SetSolid(r, "CardBgBrush", Color.FromArgb(245, 252, 254, 255));
                SetSolid(r, "CardAltBrush", Color.FromRgb(236, 244, 252));
                SetSolid(r, "InputBgBrush", Colors.White);

                // Signature Win7 Aero split-half glossy buttons! (Bright icy top half + cool silver-blue lower half)
                SetGradStops(r, "ButtonBgBrush",
                    (Color.FromRgb(248, 251, 254), 0.0),
                    (Color.FromRgb(232, 240, 248), 0.49),
                    (Color.FromRgb(210, 226, 242), 0.50),
                    (Color.FromRgb(226, 238, 249), 1.0));
                SetGradStops(r, "BtnHoverBgBrush",
                    (Color.FromRgb(236, 248, 255), 0.0),
                    (Color.FromRgb(214, 239, 254), 0.49),
                    (Color.FromRgb(168, 218, 247), 0.50),
                    (Color.FromRgb(200, 233, 252), 1.0));
                SetGrad(r, "BtnPressedBgBrush", Color.FromRgb(190, 223, 245), Color.FromRgb(155, 202, 236), false);
                SetSolid(r, "BtnBorderBrush", Color.FromRgb(112, 134, 158));      // Classic Win7 #707070 Aero slate border
                SetSolid(r, "BtnHoverBorderBrush", Color.FromRgb(60, 127, 177));  // Classic Win7 #3C7FB1 Aero cyan-blue hover!
                SetSolid(r, "BtnInnerRimBrush", Color.FromArgb(215, 255, 255, 255)); // White inner glass bevel
                SetSolid(r, "BtnHoverInnerRimBrush", Color.FromArgb(245, 255, 255, 255));
                SetGrad(r, "TopGlossBrush", Color.FromArgb(145, 255, 255, 255), Color.FromArgb(45, 255, 255, 255), false);

                // Win7 Aero Glossy Sky-Blue CTA button (split gloss)
                SetGradStops(r, "PlayBtnBrush",
                    (Color.FromRgb(138, 202, 252), 0.0),
                    (Color.FromRgb(88, 172, 242), 0.49),
                    (Color.FromRgb(24, 122, 212), 0.50),
                    (Color.FromRgb(48, 148, 232), 1.0));
                SetGradStops(r, "PlayHoverBgBrush",
                    (Color.FromRgb(164, 216, 255), 0.0),
                    (Color.FromRgb(108, 188, 250), 0.49),
                    (Color.FromRgb(38, 138, 228), 0.50),
                    (Color.FromRgb(68, 166, 246), 1.0));
                SetSolid(r, "PlayBorderBrush", Color.FromRgb(24, 88, 148));

                // Win7 Ruby Aero Glossy Close "X" button
                SetGradStops(r, "CloseBtnBrush",
                    (Color.FromRgb(248, 172, 166), 0.0),
                    (Color.FromRgb(234, 110, 102), 0.49),
                    (Color.FromRgb(204, 34, 24), 0.50),
                    (Color.FromRgb(220, 62, 50), 1.0));
                SetGradStops(r, "CloseHoverBgBrush",
                    (Color.FromRgb(255, 192, 186), 0.0),
                    (Color.FromRgb(244, 124, 116), 0.49),
                    (Color.FromRgb(220, 42, 30), 0.50),
                    (Color.FromRgb(236, 78, 64), 1.0));
                SetSolid(r, "CloseBorderBrush", Color.FromRgb(138, 34, 28));
                SetSolid(r, "CloseFgBrush", Colors.White);

                // Win7 Explorer Aero active tab
                SetGradStops(r, "TabActiveBgBrush",
                    (Color.FromRgb(236, 247, 255), 0.0),
                    (Color.FromRgb(210, 236, 253), 0.49),
                    (Color.FromRgb(170, 218, 248), 0.50),
                    (Color.FromRgb(202, 232, 252), 1.0));
                SetSolid(r, "TabActiveTextBrush", Color.FromRgb(10, 38, 72));

                SetSolid(r, "BorderSoftBrush", Color.FromRgb(138, 172, 206));
                SetSolid(r, "TextPrimaryBrush", Color.FromRgb(15, 28, 46));
                SetSolid(r, "TextMutedBrush", Color.FromRgb(68, 88, 116));
                SetRadii(r, 10, 7, 4);
                r["GlassSheenOpacity"] = 0.72;
                // Windows 7 Aero Slider: split-gloss icy vertical tab + glowing cyan hover + glassy sky fill!
                SetSliderMetrics(r, trackH: 5.0, trackCorner: 2.0, thumbW: 11.0, thumbH: 20.0, thumbCorner: 2.0);
                SetSolid(r, "SliderTrackBgBrush", Color.FromRgb(214, 228, 244));
                SetSolid(r, "SliderTrackBorderBrush", Color.FromRgb(142, 174, 206));
                SetGrad(r, "SliderFillBrush", Color.FromRgb(118, 192, 250), Color.FromRgb(28, 126, 214), false);
                SetGradStops(r, "SliderThumbBgBrush", (Color.FromRgb(250, 252, 255), 0.0), (Color.FromRgb(232, 241, 250), 0.49), (Color.FromRgb(198, 220, 242), 0.50), (Color.FromRgb(220, 236, 250), 1.0));
                SetGradStops(r, "SliderThumbHoverBgBrush", (Color.FromRgb(236, 248, 255), 0.0), (Color.FromRgb(202, 234, 254), 0.49), (Color.FromRgb(145, 208, 248), 0.50), (Color.FromRgb(186, 226, 252), 1.0));
                SetSolid(r, "SliderThumbBorderBrush", Color.FromRgb(112, 134, 158));
                SetSolid(r, "SliderThumbHoverBorderBrush", Color.FromRgb(60, 127, 177));
                SetSolid(r, "SliderThumbTipBrush", Color.FromRgb(54, 152, 236));
                break;
        }

        SetSolid(r, "AccentBrush", accent);
        if (ui.DesignStyle != LauncherDesignStyle.Glass)
        {
            SetSolid(r, "AccentSoftBrush", ui.DesignStyle == LauncherDesignStyle.WinXP
                ? Color.FromRgb(255, 255, 255)
                : (ui.DesignStyle == LauncherDesignStyle.Win7
                    ? Color.FromArgb(175, 212, 236, 254)
                    : Color.FromArgb(48, accent.R, accent.G, accent.B)));
            SetSolid(r, "AccentBorderBrush", ui.DesignStyle == LauncherDesignStyle.Win7
                ? Color.FromRgb(60, 127, 177)
                : Color.FromArgb(155, accent.R, accent.G, accent.B));
        }

        Color cardSolid = (r["CardBgBrush"] as SolidColorBrush)?.Color
            ?? ((r["CardBgBrush"] as LinearGradientBrush)?.GradientStops.FirstOrDefault()?.Color
                ?? Color.FromRgb(24, 30, 44));
        if (ui.DesignStyle == LauncherDesignStyle.Glass)
        {
            SetGradStopsDiag(r, "PopupBgBrush",
                (Color.FromArgb(235, 34, 48, 74), 0.0),
                (Color.FromArgb(228, 16, 24, 40), 0.55),
                (Color.FromArgb(234, 24, 36, 58), 1.0));
        }
        else
        {
            SetSolid(r, "PopupBgBrush", darkFrame
                ? Color.FromArgb(247, cardSolid.R, cardSolid.G, cardSolid.B)
                : Color.FromArgb(252, 255, 255, 255));
        }

        if (ui.DesignStyle == LauncherDesignStyle.WinXP)
        {
            SetSolid(r, "NavTextBrush", Colors.White);
            SetSolid(r, "NavActiveTextBrush", Color.FromRgb(0, 64, 168));
            SetSolid(r, "BtnTextBrush", Color.FromRgb(17, 17, 17));
            SetSolid(r, "InputTextBrush", Color.FromRgb(17, 17, 17));
        }
        else if (ui.DesignStyle == LauncherDesignStyle.Win7)
        {
            SetSolid(r, "NavTextBrush", Color.FromRgb(18, 38, 66));
            SetSolid(r, "NavActiveTextBrush", Color.FromRgb(10, 44, 92));
            SetSolid(r, "BtnTextBrush", Color.FromRgb(15, 28, 46));
            SetSolid(r, "InputTextBrush", Color.FromRgb(15, 28, 46));
        }
        else
        {
            SetSolid(r, "NavTextBrush", (r["TextMutedBrush"] as SolidColorBrush)?.Color ?? Colors.Gray);
            SetSolid(r, "NavActiveTextBrush", (r["TextPrimaryBrush"] as SolidColorBrush)?.Color ?? Colors.White);
            SetSolid(r, "BtnTextBrush", (r["TextPrimaryBrush"] as SolidColorBrush)?.Color ?? Colors.White);
            SetSolid(r, "InputTextBrush", (r["TextPrimaryBrush"] as SolidColorBrush)?.Color ?? Colors.White);
        }

        WindowBlurHelper.ApplyBackdrop(wnd, darkFrame, backdrop, abgrTint);
    }

    public static Color ParseColor(string hex, Color fallback)
    {
        try { if (ColorConverter.ConvertFromString(hex) is Color c) return c; } catch { }
        return fallback;
    }

    private static Color Blend(Color a, Color b, double t)
        => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Color Lighten(Color c, byte delta)
        => Color.FromRgb((byte)Math.Min(255, c.R + delta), (byte)Math.Min(255, c.G + delta), (byte)Math.Min(255, c.B + delta));

    private static Color Darken(Color c, byte delta)
        => Color.FromRgb((byte)Math.Max(0, c.R - delta), (byte)Math.Max(0, c.G - delta), (byte)Math.Max(0, c.B - delta));

    private static Color WithAlpha(byte a, Color c) => Color.FromArgb(a, c.R, c.G, c.B);

    private static uint PackAbgr(byte a, Color c) => ((uint)a << 24) | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;

    private static void SetSolid(ResourceDictionary r, string key, Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        r[key] = b;
    }

    private static void SetGrad(ResourceDictionary r, string key, Color c1, Color c2, bool horizontal)
    {
        var g = new LinearGradientBrush(c1, c2, new Point(0, 0), horizontal ? new Point(1, 0) : new Point(0, 1));
        g.Freeze();
        r[key] = g;
    }

    private static void SetGradStops(ResourceDictionary r, string key, params (Color Col, double Offset)[] stops)
    {
        var col = new GradientStopCollection();
        foreach (var (c, off) in stops)
            col.Add(new GradientStop(c, off));
        var g = new LinearGradientBrush(col, new Point(0, 0), new Point(0, 1));
        g.Freeze();
        r[key] = g;
    }

    private static void SetGradStopsDiag(ResourceDictionary r, string key, params (Color Col, double Offset)[] stops)
    {
        var col = new GradientStopCollection();
        foreach (var (c, off) in stops)
            col.Add(new GradientStop(c, off));
        var g = new LinearGradientBrush(col, new Point(0, 0), new Point(1, 1));
        g.Freeze();
        r[key] = g;
    }

    private static void SetRadialCaustic(ResourceDictionary r, string key, Color c0, Color c1, Color c2, Point origin)
    {
        var col = new GradientStopCollection
        {
            new(c0, 0.0),
            new(c1, 0.45),
            new(c2, 1.0)
        };
        var rg = new RadialGradientBrush(col)
        {
            GradientOrigin = origin,
            Center = new Point(0.5, 0.5),
            RadiusX = 0.52,
            RadiusY = 0.52
        };
        rg.Freeze();
        r[key] = rg;
    }

    private static void SetSliderMetrics(ResourceDictionary r, double trackH, double trackCorner, double thumbW, double thumbH, double thumbCorner)
    {
        r["SliderTrackHeight"] = trackH;
        r["SliderTrackCorner"] = new CornerRadius(trackCorner);
        r["SliderThumbWidth"] = thumbW;
        r["SliderThumbHeight"] = thumbH;
        r["SliderThumbCorner"] = new CornerRadius(thumbCorner);
    }

    private static void SetRadii(ResourceDictionary r, double win, double card, double btn)
    {
        r["RadiusWin"] = new CornerRadius(win);
        r["RadiusCard"] = new CornerRadius(card);
        r["RadiusBtn"] = new CornerRadius(btn);
    }
}
