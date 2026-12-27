using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SampLauncher.Controls;
using SampLauncher.Models;
using SampLauncher.Services;

namespace SampLauncher;

public sealed class ServerDisplayRow
{
    private static readonly Brush s_goodPing = CreateFrozenBrush(Color.FromRgb(74, 222, 128));
    private static readonly Brush s_midPing = CreateFrozenBrush(Color.FromRgb(251, 191, 36));
    private static readonly Brush s_badPing = CreateFrozenBrush(Color.FromRgb(253, 130, 148));
    private static Brush CreateFrozenBrush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public required ServerEntry Raw { get; init; }
    public string Key => $"{Raw.Host}:{Raw.Port}";
    public string DisplayTitle => !string.IsNullOrWhiteSpace(Raw.Name)
        ? Raw.Name
        : (!string.IsNullOrWhiteSpace(Raw.Hostname) ? Raw.Hostname : Key);
    public string AddressText => $"{Raw.Host}:{Raw.Port}";
    public bool IsOnline => Raw.IsOnline;
    public bool IsPinned => Raw.IsPinned;
    public string PingText => Raw.IsOnline && Raw.PingMs >= 0 ? $"{Raw.PingMs} ms" : "—";
    public Brush PingColor => !Raw.IsOnline
        ? s_badPing
        : (Raw.PingMs < 70 ? s_goodPing : (Raw.PingMs < 140 ? s_midPing : s_badPing));
    public string PlayersText => Raw.IsOnline ? $"{Raw.Players} / {Raw.MaxPlayers}" : "Оффлайн";
    public string ServerLiveInfo => string.Join(" · ", new[] { Raw.GameMode, Raw.Language }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string ModeLangText => !string.IsNullOrWhiteSpace(Raw.Description)
        ? Raw.Description
        : (!string.IsNullOrWhiteSpace(ServerLiveInfo) ? ServerLiveInfo : (Raw.IsOnline ? "SA-MP Сервер" : "Нет ответа UDP"));
    public string StatusDetailText => Raw.IsOnline
        ? (!string.IsNullOrWhiteSpace(Raw.Description) && !string.IsNullOrWhiteSpace(ServerLiveInfo)
            ? ServerLiveInfo
            : (!string.IsNullOrWhiteSpace(Raw.Hostname) && Raw.Hostname != DisplayTitle ? Raw.Hostname : "Сервер онлайн"))
        : "Проверьте адрес или сервер перезагружается";
}

public partial class MainWindow : Window
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    [DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr min, IntPtr max);

    private readonly string _appDir;
    private readonly string _configPath;
    private LauncherConfig _config = new();
    private GameSettingsState _settings = new();
    private HardwareReport _hwReport = new();
    private LauncherUpdateCheckResult? _lastGhCheck;
    private HudConfigState _hud = new();
    private string _pendingFistImgPath = "";
    private BitmapSource? _pendingFistPreview;
    private string _fistBorderHex = "#3B82F6";
    private string _activeColorKey = "";
    private bool _suppressPickerEvents;

    private readonly GameSettingsService _settingsSvc = new();
    private readonly GameBenchmarkService _gameBenchSvc = new();
    private readonly HardwareService _hwSvc = new();
    private readonly LauncherSelfUpdateService _selfUpdateSvc = new();
    private readonly TransitionController _transitions = new();

    private readonly ObservableCollection<ServerDisplayRow> _serverRows = [];
    private readonly DispatcherTimer _ramTimer;
    private CancellationTokenSource? _opCts;
    private bool _suppressUiEvents;
    private bool _userPickedServerExplicitly;
    private int _wizardStep = 1;
    private int _lastNavIdx = 0;
    private int _lastSubIdx = 0;
    private ServerEntry? _editingServer;

    public MainWindow()
    {
        InitializeComponent();
        _appDir = AppDomain.CurrentDomain.BaseDirectory;
        _configPath = Path.Combine(_appDir, "launcher_config.json");

        double maxW = SystemParameters.WorkArea.Width - 24;
        double maxH = SystemParameters.WorkArea.Height - 24;
        if (Width > maxW) Width = maxW;
        if (Height > maxH) Height = maxH;

        LstServers.ItemsSource = _serverRows;

        LoadConfig();

        _ramTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
        _ramTimer.Tick += (_, _) => UpdateRamTelemetry();

        SettingMeta.HoveredChanged += OnSettingHovered;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnWindowLoaded;
        StateChanged += OnWindowStateChanged;
        Closing += (_, _) => { SettingMeta.HoveredChanged -= OnSettingHovered; _opCts?.Cancel(); _ramTimer.Stop(); SaveConfig(); };
    }

    private void OnSettingHovered(SettingHoverInfo? info)
    {
        if (info == null || string.IsNullOrWhiteSpace(info.Title)) return;
        var (bg, brd, _) = SettingMeta.ResolveImpactColors(info.ImpactKind);
        var bgBrush = new SolidColorBrush(bg);
        var brdBrush = new SolidColorBrush(brd);

        void Apply(TextBlock tbTitle, Border bdg, TextBlock tbBadge, TextBlock tbDesc, TextBlock tbFps)
        {
            tbTitle.Text = info.Title;
            bdg.Background = bgBrush;
            bdg.BorderBrush = brdBrush;
            tbBadge.Text = string.IsNullOrWhiteSpace(info.FpsTag) ? "Настройка" : info.FpsTag;
            tbDesc.Text = info.Description;
            if (!string.IsNullOrWhiteSpace(info.FpsImpact))
            {
                tbFps.Text = $"FPS: {info.FpsImpact}";
                tbFps.Visibility = Visibility.Visible;
            }
            else
            {
                tbFps.Text = "";
                tbFps.Visibility = Visibility.Collapsed;
            }
        }

        if (PanelGraphicsAndMods.Visibility == Visibility.Visible)
            Apply(TxtGfxHoverTitle, BdgGfxHoverImpact, TxtGfxHoverBadge, TxtGfxHoverDesc, TxtGfxHoverFps);
        else if (PanelLauncherSettings.Visibility == Visibility.Visible)
            Apply(TxtLauncherHoverTitle, BdgLauncherHoverImpact, TxtLauncherHoverBadge, TxtLauncherHoverDesc, TxtLauncherHoverFps);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        var src = HwndSource.FromHwnd(hwnd);
        if (src?.CompositionTarget != null)
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
        ApplyThemeNow();
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        ApplyThemeNow();
        LoadStateIntoUi();

        if (!_config.Ui.FirstRunCompleted)
        {
            EnterWizard(1);
        }
        else
        {
            WizardHost.Visibility = Visibility.Collapsed;
            MainShell.Visibility = Visibility.Visible;
            WizLogoGif.IsPlaying = false;
        }

        UpdateRamTelemetry();
        _ramTimer.Start();

        _ = RefreshServersAsync();
        await LoadHardwareAndBuildAsync();
        _ = CheckGitHubUpdatesAsync(silent: true);
        TrimUnusedMemory();
        UpdateRamTelemetry();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        bool minimized = WindowState == WindowState.Minimized;
        ApplyLogoSettings();
        if (minimized) _ramTimer.Stop();
        else _ramTimer.Start();
    }

    private void ApplyLogoSettings()
    {
        bool show = _config.Ui.ShowHeaderLogo;
        Visibility vis = show ? Visibility.Visible : Visibility.Collapsed;
        LogoBox.Visibility = vis;
        WizLogoBox.Visibility = vis;

        string src = (!string.IsNullOrWhiteSpace(_config.Ui.CustomLogoPath) && File.Exists(_config.Ui.CustomLogoPath))
            ? _config.Ui.CustomLogoPath
            : "pack://application:,,,/Assets/logo.gif";

        if (!string.Equals(LogoGif.GifSourceUri, src, StringComparison.Ordinal))
            LogoGif.GifSourceUri = src;
        if (!string.Equals(WizLogoGif.GifSourceUri, src, StringComparison.Ordinal))
            WizLogoGif.GifSourceUri = src;

        bool isCustom = !src.StartsWith("pack://", StringComparison.Ordinal);
        TxtCustomLogoStatus.Text = isCustom
            ? $"Своя: {Path.GetFileName(src)}"
            : "Встроенная GIF (без фона)";
        BtnResetCustomLogo.IsEnabled = isCustom;

        bool inWizard = WizardHost.Visibility == Visibility.Visible;
        bool playing = show && _config.Ui.PlayGifLogo && WindowState != WindowState.Minimized;
        LogoGif.IsPlaying = playing && !inWizard;
        WizLogoGif.IsPlaying = playing && inWizard;
    }

    private static void TrimUnusedMemory()
    {
        try
        {
            GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
            using var p = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(p.Handle, new IntPtr(-1), new IntPtr(-1));
        }
        catch { }
    }

    private void UpdateRamTelemetry()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            double mb = p.WorkingSet64 / (1024.0 * 1024.0);
            string mode = _config.Ui.LaunchBehavior == GameLaunchBehavior.CloseOnLaunch
                ? "0 МБ в игре"
                : (_config.Ui.LaunchBehavior == GameLaunchBehavior.SleepAndTrim ? "сон в игре" : "свёрнут");
            TxtRamTelemetry.Text = $"RAM: {mb:0} МБ · {mode}";
        }
        catch { }
    }

    private void LoadConfig()
    {
        if (File.Exists(_configPath))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(_configPath), JsonOpts);
                if (loaded != null) _config = loaded;
            }
            catch { }
        }

        if (string.IsNullOrWhiteSpace(_config.GameDir) || !Directory.Exists(_config.GameDir))
        {
            _config.GameDir = "";
            try
            {
                string? sampExe = Microsoft.Win32.Registry.CurrentUser
                    .OpenSubKey(@"Software\SAMP")?.GetValue("gta_sa_exe") as string;
                string? regDir = !string.IsNullOrWhiteSpace(sampExe) ? Path.GetDirectoryName(sampExe) : null;
                if (!string.IsNullOrWhiteSpace(regDir) && Directory.Exists(regDir))
                    _config.GameDir = regDir;
            }
            catch { }
        }

        if (string.IsNullOrWhiteSpace(_config.Ui.GitHubRepo))
            _config.Ui.GitHubRepo = LauncherSelfUpdateService.DefaultRepo;

        if (_config.Ui.AnimationSpeed < 0.25 || _config.Ui.AnimationSpeed > 3.0)
            _config.Ui.AnimationSpeed = 1.0;

        if (_config.Servers.Count == 0)
        {
            _config.Servers =
            [
                new ServerEntry { Name = "LUXWEN RP | БОНУСЫ В НАЧАЛЕ", Host = "37.230.137.111", Port = 7777 },
                new ServerEntry { Name = "SA-MP Freeroam (Локальный)", Host = "192.168.0.103", Port = 7777 }
            ];
        }
        SortServers();
        if (!string.IsNullOrWhiteSpace(_config.LastPlayedServerKey)
            && _config.Servers.Any(s => $"{s.Host}:{s.Port}" == _config.LastPlayedServerKey))
        {
            _config.SelectedServerKey = _config.LastPlayedServerKey;
        }
        else if (string.IsNullOrWhiteSpace(_config.SelectedServerKey) && _config.Servers.Count > 0)
        {
            _config.SelectedServerKey = $"{_config.Servers[0].Host}:{_config.Servers[0].Port}";
        }

        SaveConfig();
    }

    private void SaveConfig()
    {
        try { File.WriteAllText(_configPath, JsonSerializer.Serialize(_config, JsonOpts)); } catch { }
    }

    private void ApplyThemeNow()
    {
        ThemeManager.ApplyDesignAndColors(this, _config.Ui);
        bool isRetroStyle = _config.Ui.DesignStyle is LauncherDesignStyle.WinXP or LauncherDesignStyle.Win7;
        bool effPixel = TransitionController.UsesPixelTransition(_config.Ui.DesignStyle, _config.Ui.TransitionType);

        CardSettingsColorGamut.Visibility = isRetroStyle ? Visibility.Collapsed : Visibility.Visible;
        CardClassicPaletteNotice.Visibility = isRetroStyle ? Visibility.Visible : Visibility.Collapsed;
        WizColorGamutBox.Visibility = isRetroStyle ? Visibility.Collapsed : Visibility.Visible;
        WizRetroNotice.Visibility = isRetroStyle ? Visibility.Visible : Visibility.Collapsed;

        int ms = Math.Clamp((int)(280.0 / Math.Clamp(_config.Ui.AnimationSpeed, 0.3, 2.5)), 75, 800);
        string animDesc = _config.Ui.TransitionType switch
        {
            LauncherTransitionType.Slide => $"смах в сторону (~{ms} мс)",
            LauncherTransitionType.PixelGrid => $"пиксельная сетка (~{ms} мс)",
            LauncherTransitionType.Fade => $"плавное затухание (~{ms} мс)",
            LauncherTransitionType.None => "без анимации (0 мс)",
            _ => effPixel ? $"пиксельная сетка по теме (~{ms} мс)" : $"смах в сторону по теме (~{ms} мс)"
        };
        TxtStyleAnimNote.Text = isRetroStyle
            ? $"Стиль {StyleFriendlyName(_config.Ui.DesignStyle)}: ретро-палитра, переход: {animDesc}."
            : $"Стиль {StyleFriendlyName(_config.Ui.DesignStyle)}: переход: {animDesc}.";

        ApplyLogoSettings();
        TxtGhRepoLabel.Text = $"Репозиторий: github.com/{_config.Ui.GitHubRepo}";
        TxtBugRepoSubtitle.Text = $"Issue откроется в репозитории github.com/{_config.Ui.GitHubRepo} с готовым шаблоном";
    }

    private static string StyleFriendlyName(LauncherDesignStyle s) => s switch
    {
        LauncherDesignStyle.Glass => "Стекло",
        LauncherDesignStyle.Material3 => "Material Design 3",
        LauncherDesignStyle.Blur => "Блюр",
        LauncherDesignStyle.Minimal => "Минималистичный",
        LauncherDesignStyle.Win11 => "Windows 11",
        LauncherDesignStyle.WinXP => "Windows XP",
        LauncherDesignStyle.Win7 => "Windows 7",
        _ => "Windows 11"
    };

    private void LoadStateIntoUi()
    {
        _suppressUiEvents = true;
        try
        {
            _settings = _settingsSvc.LoadState(_config.GameDir);
            _config.Nickname = _settings.Nickname;
            TxtNickname.Text = _settings.Nickname;
            TxtGameDir.Text = _config.GameDir;
            TxtBuildPathBadge.Text = _settings.GameExists
                ? $"GTA SA: {_config.GameDir}"
                : "Путь к GTA SA: выберите папку в настройках";
            TxtGitHubRepo.Text = _config.Ui.GitHubRepo;

            string curVer = _selfUpdateSvc.GetRunningVersion();
            TxtVersionBadge.Text = $"Лаунчер v{curVer} · GitHub";
            TxtFooterBuildInfo.Text = $"mesocek Launcher v{curVer} · {(_settings.GameExists ? "GTA SA готов" : "Папка игры не выбрана")}";

            var acc = ThemeManager.ParseColor(_config.Ui.AccentHex, Color.FromRgb(59, 130, 246));
            SldAccentR.Value = acc.R; TxtAccentR.Text = acc.R.ToString();
            SldAccentG.Value = acc.G; TxtAccentG.Text = acc.G.ToString();
            SldAccentB.Value = acc.B; TxtAccentB.Text = acc.B.ToString();
            SldAnimSpeed.Value = Math.Clamp(_config.Ui.AnimationSpeed, 0.30, 2.50);
            UpdateAnimSpeedLabel();
            SyncAnimTypeCombo();
            SyncColorGamutCombo();

            RadLaunchClose.IsChecked = _config.Ui.LaunchBehavior == GameLaunchBehavior.CloseOnLaunch;
            RadLaunchSleep.IsChecked = _config.Ui.LaunchBehavior == GameLaunchBehavior.SleepAndTrim;
            RadLaunchMin.IsChecked = _config.Ui.LaunchBehavior == GameLaunchBehavior.MinimizeOnly;
            ChkPrioritizeHigh.IsChecked = _config.Ui.PrioritizeGameHigh;
            ChkShowHeaderLogo.IsChecked = _config.Ui.ShowHeaderLogo;
            ChkPlayGifLogo.IsChecked = _config.Ui.PlayGifLogo;
            ApplyLogoSettings();

            CmbResolution.ItemsSource = _settings.AvailableModes;
            CmbResolution.DisplayMemberPath = "Label";
            CmbResolution.SelectedItem = _settings.AvailableModes.FirstOrDefault(m => m.Index == _settings.VideoMode) ?? _settings.AvailableModes.FirstOrDefault();
            CmbAA.SelectedIndex = Math.Clamp(_settings.AntiAliasing, 0, 2);

            SldStreamMem.Value = _settings.StreamMemMB;
            SldDrawDist.Value = _settings.DrawDistance;
            SldBrightness.Value = _settings.Brightness;
            SldMouseSens.Value = _settings.MouseSensitivity;
            SldLabelDist.Value = _settings.LabelMaxDist;
            SldSfxVol.Value = _settings.SfxVolume;
            SldRadioVol.Value = _settings.RadioVolume;
            SldFogDist.Value = _settings.FogDistance;
            SldFogStart.Value = _settings.FogStart;
            SldParticleQuality.Value = _settings.ParticlesQuality;
            SldGameTime.Value = _settings.GameTime;
            SldGameWeather.Value = _settings.GameWeather;
            SldAllAmbient.Value = _settings.AllAmbient;
            SldObjAmbient.Value = _settings.ObjAmbient;
            SldHudScale.Value = _settings.WsHudScale;

            ChkShowFps.IsChecked = _settings.ShowFps;
            ChkUncap94.IsChecked = _settings.UncapSamp94;
            ChkMultithreadPin.IsChecked = _settings.MultithreadPin;
            ChkSamplerCache.IsChecked = _settings.SamplerCache;
            ChkMouseFix.IsChecked = _settings.MouseFix;
            ChkMipmap.IsChecked = _settings.Mipmap;
            ChkFrameLimiter.IsChecked = _settings.FrameLimiter;
            ChkWidescreen.IsChecked = _settings.Widescreen;
            ChkSubtitles.IsChecked = _settings.Subtitles;

            ChkParticlesRender.IsChecked = _settings.ParticlesRender;
            ChkBloodParticles.IsChecked = _settings.BloodParticles;
            ChkBulletImpacts.IsChecked = _settings.BulletImpacts;
            ChkBulletTraces.IsChecked = _settings.BulletTraces;
            ChkCrashesFlashes.IsChecked = _settings.CrashesFlashes;
            ChkCrashesHeatHaze.IsChecked = _settings.CrashesHeatHaze;
            ChkCrashesVehLight.IsChecked = _settings.CrashesVehLighting;
            ChkCrashesSpecVeh.IsChecked = _settings.CrashesSpecVeh;
            ChkCrashesFixRoads.IsChecked = _settings.CrashesFixBlackRoads;
            ChkCrashesIntRefl.IsChecked = _settings.CrashesInteriorRefl;

            ChkWorldShadows.IsChecked = _settings.WorldShadows;
            ChkWorldClouds.IsChecked = _settings.WorldClouds;
            ChkWorldPlants.IsChecked = _settings.WorldPlants;
            ChkWorldPostFx.IsChecked = _settings.WorldPostEffects;
            ChkWorldReflections.IsChecked = _settings.WorldReflections;
            ChkWorldSkidmarks.IsChecked = _settings.WorldSkidmarks;
            ChkWorldRain.IsChecked = _settings.WorldRainStreaks;
            ChkWorldBirds.IsChecked = _settings.WorldBirds;
            ChkWorldFogEffect.IsChecked = _settings.WorldFogEffect;
            ChkWorldMoving.IsChecked = _settings.WorldMovingThings;
            ChkWorldWater.IsChecked = _settings.WorldWaterCannons;

            ChkConstTime.IsChecked = _settings.ConstTime;
            ChkConstWeather.IsChecked = _settings.ConstWeather;
            ChkWsSmaa.IsChecked = _settings.WsSmaa;
            ChkWsNoDot.IsChecked = _settings.WsDisableWhiteDot;
            ChkWsAltTab.IsChecked = _settings.WsAltTab;
            ChkSppNoRadio.IsChecked = _settings.SampPlusNoRadio;

            UpdateSliderReadouts();
            HighlightActivePresetButton(_config.Ui.ActivePresetId);
            RebuildServerList(_config.Servers);
            LoadHudIntoUi();
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void SyncAnimTypeCombo()
    {
        string targetTag = _config.Ui.TransitionType.ToString();
        foreach (ComboBoxItem item in CmbAnimType.Items)
        {
            if (item.Tag as string == targetTag)
            {
                CmbAnimType.SelectedItem = item;
                return;
            }
        }
        CmbAnimType.SelectedIndex = 0;
    }

    private void SyncColorGamutCombo()
    {
        foreach (ComboBoxItem item in CmbColorGamut.Items)
        {
            if (item.Tag is string spec && spec != "custom")
            {
                string prefix = spec.Split('|')[0];
                if (string.Equals(prefix, _config.Ui.AccentHex, StringComparison.OrdinalIgnoreCase))
                {
                    CmbColorGamut.SelectedItem = item;
                    PanelCustomRgbSliders.Visibility = Visibility.Collapsed;
                    return;
                }
            }
        }
        CmbColorGamut.SelectedIndex = CmbColorGamut.Items.Count - 1; // "Свой цвет (RGB-ползунки)"
        PanelCustomRgbSliders.Visibility = Visibility.Visible;
    }

    private void UpdateAnimSpeedLabel()
    {
        double sp = Math.Clamp(_config.Ui.AnimationSpeed, 0.30, 2.50);
        int ms = Math.Clamp((int)(280.0 / sp), 80, 900);
        ValAnimSpeed.Text = $"{sp:0.00}x ({ms} мс)";
    }

    private void UpdateSliderReadouts()
    {
        ValStreamMem.Text = $"{(int)SldStreamMem.Value} МБ";
        ValDrawDist.Text = $"{SldDrawDist.Value:0.00}x";
        ValBrightness.Text = $"{(int)SldBrightness.Value}";
        ValMouseSens.Text = $"{(SldMouseSens.Value / 0.0025):0.00}x";
        ValLabelDist.Text = $"{(int)SldLabelDist.Value} м";
        ValSfxVol.Text = $"{(int)SldSfxVol.Value}/64";
        ValRadioVol.Text = $"{(int)SldRadioVol.Value}/64";
        ValFogDist.Text = $"{(int)SldFogDist.Value} м";
        ValFogStart.Text = $"{(int)SldFogStart.Value} м";
        ValGameTime.Text = $"{(int)SldGameTime.Value:00}:00";
        ValGameWeather.Text = $"ID {(int)SldGameWeather.Value}";
        ValAllAmbient.Text = $"{SldAllAmbient.Value:0.00}";
        ValObjAmbient.Text = $"{SldObjAmbient.Value:0.00}";
        ValHudScale.Text = $"{SldHudScale.Value:0.00}";

        int pq = (int)SldParticleQuality.Value;
        ValParticleQuality.Text = pq switch
        {
            0 => "0 · Низкое (FPS)",
            1 => "1 · Среднее",
            2 => "2 · Высокое",
            _ => "3 · Очень высокое"
        };
    }

    private GameSettingsState ReadUiIntoSettings()
    {
        _settings.Nickname = string.IsNullOrWhiteSpace(TxtNickname.Text) ? "MeliF_Brooklen" : TxtNickname.Text.Trim();
        _settings.GameDir = _config.GameDir;
        if (CmbResolution.SelectedItem is VideoModeOption vm)
        {
            _settings.VideoMode = vm.Index;
            _settings.ResolutionLabel = vm.Label;
        }
        _settings.AntiAliasing = Math.Clamp(CmbAA.SelectedIndex, 0, 2);
        _settings.StreamMemMB = (int)SldStreamMem.Value;
        _settings.DrawDistance = (float)SldDrawDist.Value;
        _settings.Brightness = (int)SldBrightness.Value;
        _settings.MouseSensitivity = (float)SldMouseSens.Value;
        _settings.LabelMaxDist = (int)SldLabelDist.Value;
        _settings.SfxVolume = (int)SldSfxVol.Value;
        _settings.RadioVolume = (int)SldRadioVol.Value;
        _settings.FogDistance = (float)SldFogDist.Value;
        _settings.FogStart = (float)SldFogStart.Value;

        _settings.ShowFps = ChkShowFps.IsChecked == true;
        _settings.UncapSamp94 = ChkUncap94.IsChecked == true;
        _settings.MultithreadPin = ChkMultithreadPin.IsChecked == true;
        _settings.SamplerCache = ChkSamplerCache.IsChecked == true;
        _settings.MouseFix = ChkMouseFix.IsChecked == true;
        _settings.Mipmap = ChkMipmap.IsChecked == true;
        _settings.FrameLimiter = ChkFrameLimiter.IsChecked == true;
        _settings.Widescreen = ChkWidescreen.IsChecked == true;
        _settings.Subtitles = ChkSubtitles.IsChecked == true;

        _settings.ParticlesQuality = (int)SldParticleQuality.Value;
        _settings.VisualFxQuality = _settings.ParticlesQuality;
        _settings.ParticlesRender = ChkParticlesRender.IsChecked == true;
        _settings.BloodParticles = ChkBloodParticles.IsChecked == true;
        _settings.BulletImpacts = ChkBulletImpacts.IsChecked == true;
        _settings.BulletTraces = ChkBulletTraces.IsChecked == true;

        _settings.CrashesFlashes = ChkCrashesFlashes.IsChecked == true;
        _settings.CrashesHeatHaze = ChkCrashesHeatHaze.IsChecked == true;
        _settings.CrashesVehLighting = ChkCrashesVehLight.IsChecked == true;
        _settings.CrashesSpecVeh = ChkCrashesSpecVeh.IsChecked == true;
        _settings.CrashesFixBlackRoads = ChkCrashesFixRoads.IsChecked == true;
        _settings.CrashesInteriorRefl = ChkCrashesIntRefl.IsChecked == true;

        _settings.WorldShadows = ChkWorldShadows.IsChecked == true;
        _settings.WorldClouds = ChkWorldClouds.IsChecked == true;
        _settings.WorldPlants = ChkWorldPlants.IsChecked == true;
        _settings.WorldPostEffects = ChkWorldPostFx.IsChecked == true;
        _settings.WorldReflections = ChkWorldReflections.IsChecked == true;
        _settings.WorldSkidmarks = ChkWorldSkidmarks.IsChecked == true;
        _settings.WorldRainStreaks = ChkWorldRain.IsChecked == true;
        _settings.WorldBirds = ChkWorldBirds.IsChecked == true;
        _settings.WorldFogEffect = ChkWorldFogEffect.IsChecked == true;
        _settings.WorldMovingThings = ChkWorldMoving.IsChecked == true;
        _settings.WorldWaterCannons = ChkWorldWater.IsChecked == true;

        _settings.ConstTime = ChkConstTime.IsChecked == true;
        _settings.GameTime = (int)SldGameTime.Value;
        _settings.ConstWeather = ChkConstWeather.IsChecked == true;
        _settings.GameWeather = (int)SldGameWeather.Value;
        _settings.AllAmbient = (float)SldAllAmbient.Value;
        _settings.ObjAmbient = (float)SldObjAmbient.Value;
        _settings.WsHudScale = (float)SldHudScale.Value;
        _settings.WsSmaa = ChkWsSmaa.IsChecked == true;
        _settings.WsDisableWhiteDot = ChkWsNoDot.IsChecked == true;
        _settings.WsAltTab = ChkWsAltTab.IsChecked == true;
        _settings.SampPlusNoRadio = ChkSppNoRadio.IsChecked == true;

        return _settings;
    }

    // ==================== FIRST-RUN ONBOARDING WIZARD ====================
    private void EnterWizard(int step)
    {
        _wizardStep = step;
        MainShell.Visibility = Visibility.Collapsed;
        WizardHost.Visibility = Visibility.Visible;
        TxtWizNick.Text = _config.Nickname;
        TxtWizGameDir.Text = _config.GameDir;
        UpdateWizDirLabel(_config.GameDir);
        ApplyWizardStepVisibility();
        ApplyThemeNow();
    }

    private void UpdateWizDirLabel(string dir)
    {
        bool ok = Directory.Exists(dir) && File.Exists(Path.Combine(dir, "gta_sa.exe"));
        TxtWizDirStatus.Text = ok
            ? $"✓ GTA San Andreas найдена (gta_sa.exe на месте): {dir}"
            : "⚠ В этой папке нет gta_sa.exe (можно поменять сейчас или потом в настройках)";
    }

    private void ApplyWizardStepVisibility()
    {
        WizSlide1.Visibility = _wizardStep == 1 ? Visibility.Visible : Visibility.Collapsed;
        WizSlide2.Visibility = _wizardStep == 2 ? Visibility.Visible : Visibility.Collapsed;
        WizSlide3.Visibility = _wizardStep == 3 ? Visibility.Visible : Visibility.Collapsed;
        TxtWizStepBadge.Text = _wizardStep switch
        {
            1 => "Шаг 1 из 3 · Как вас звать?",
            2 => "Шаг 2 из 3 · Папка GTA San Andreas",
            _ => "Шаг 3 из 3 · Стиль и тема лаунчера"
        };
    }

    private void OnWizBrowseClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Выберите папку с установленной GTA San Andreas / SA-MP",
            InitialDirectory = Directory.Exists(TxtWizGameDir.Text) ? TxtWizGameDir.Text : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dlg.ShowDialog(this) == true)
        {
            TxtWizGameDir.Text = dlg.FolderName;
            _config.GameDir = dlg.FolderName;
            UpdateWizDirLabel(dlg.FolderName);
        }
    }

    private void OnWizNextClick(object sender, RoutedEventArgs e)
    {
        if (_wizardStep == 1)
        {
            string nick = string.IsNullOrWhiteSpace(TxtWizNick.Text) ? "MeliF_Brooklen" : TxtWizNick.Text.Trim();
            _config.Nickname = nick;
            _settings.Nickname = nick;
            TxtNickname.Text = nick;
            SaveConfig();
            _transitions.AnimateContainer(WizardSlideAnimatedHost, RootVisualHost, PixelTransitionOverlay,
                _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, +1, () =>
                {
                    _wizardStep = 2;
                    ApplyWizardStepVisibility();
                }, _config.Ui.TransitionType);
        }
        else if (_wizardStep == 2)
        {
            if (!string.IsNullOrWhiteSpace(TxtWizGameDir.Text))
                _config.GameDir = TxtWizGameDir.Text.Trim();
            SaveConfig();
            _transitions.AnimateContainer(WizardSlideAnimatedHost, RootVisualHost, PixelTransitionOverlay,
                _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, +1, () =>
                {
                    _wizardStep = 3;
                    ApplyWizardStepVisibility();
                }, _config.Ui.TransitionType);
        }
        else
        {
            _config.Ui.FirstRunCompleted = true;
            _settingsSvc.SaveSettings(_settings);
            SaveConfig();
            LoadStateIntoUi();
            _transitions.AnimateContainer(MainShell, RootVisualHost, PixelTransitionOverlay,
                _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, +1, () =>
                {
                    WizardHost.Visibility = Visibility.Collapsed;
                    MainShell.Visibility = Visibility.Visible;
                    ApplyThemeNow();
                }, _config.Ui.TransitionType);
            _ = LoadHardwareAndBuildAsync();
            TrimUnusedMemory();
        }
    }

    private void OnWizBackClick(object sender, RoutedEventArgs e)
    {
        if (_wizardStep <= 1) return;
        int prev = _wizardStep - 1;
        _transitions.AnimateContainer(WizardSlideAnimatedHost, RootVisualHost, PixelTransitionOverlay,
            _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, -1, () =>
            {
                _wizardStep = prev;
                ApplyWizardStepVisibility();
            }, _config.Ui.TransitionType);
    }

    private void OnReopenWizardClick(object sender, RoutedEventArgs e)
    {
        _transitions.AnimateContainer(WizardHost, RootVisualHost, PixelTransitionOverlay,
            _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, -1, () => EnterWizard(1), _config.Ui.TransitionType);
    }

    // ==================== NAVIGATION WITH SLIDE OR PIXEL-GRID TRANSITION ====================
    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        int nextIdx = NavHome.IsChecked == true ? 0
            : (NavSettings.IsChecked == true ? 1
            : (NavUiHud.IsChecked == true ? 2 : 3));
        int dir = nextIdx >= _lastNavIdx ? +1 : -1;
        _lastNavIdx = nextIdx;

        _transitions.AnimateContainer(MainPageAnimatedHost, MainContentContainer, PixelTransitionOverlay,
            _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, dir, () =>
            {
                ViewHome.Visibility = nextIdx == 0 ? Visibility.Visible : Visibility.Collapsed;
                ViewSubPages.Visibility = nextIdx == 1 ? Visibility.Visible : Visibility.Collapsed;
                ViewUiHud.Visibility = nextIdx == 2 ? Visibility.Visible : Visibility.Collapsed;
                ViewBugReport.Visibility = nextIdx == 3 ? Visibility.Visible : Visibility.Collapsed;
                if (nextIdx == 1)
                {
                    SettingsSubTabBar.Visibility = Visibility.Visible;
                    ShowSettingsSubTab();
                }
            }, _config.Ui.TransitionType);
    }

    private void OnSubTabClick(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        int nextSub = SubTabLauncher.IsChecked == true ? 0 : (SubTabGraphics.IsChecked == true ? 1 : (SubTabHardware.IsChecked == true ? 2 : 3));
        int dir = nextSub >= _lastSubIdx ? +1 : -1;
        _lastSubIdx = nextSub;

        _transitions.AnimateContainer(SubTabAnimatedHost, ViewSubPages, PixelTransitionOverlay,
            _config.Ui.DesignStyle, _config.Ui.AnimationSpeed, dir, ShowSettingsSubTab, _config.Ui.TransitionType);
    }

    private void ShowSettingsSubTab()
    {
        PanelLauncherSettings.Visibility = SubTabLauncher.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelGraphicsAndMods.Visibility = SubTabGraphics.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelHardwareBench.Visibility = SubTabHardware.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelUpdatesAbout.Visibility = SubTabUpdates.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void OnWinMin(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnWinMax(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnWinClose(object sender, RoutedEventArgs e) => Close();

    // ==================== DESIGN STYLE, COLORS & ANIM SPEED ====================
    private void OnDesignStyleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string tag) return;
        if (Enum.TryParse<LauncherDesignStyle>(tag, out var parsed))
        {
            _config.Ui.DesignStyle = parsed;
            ApplyThemeNow();
            SaveConfig();
            SetStatus($"Применён дизайн лаунчера: {StyleFriendlyName(parsed)}");
        }
    }

    private void OnAnimTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        if (CmbAnimType.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<LauncherTransitionType>(tag, out var parsed))
        {
            _config.Ui.TransitionType = parsed;
            ApplyThemeNow();
            SaveConfig();
            SetStatus($"Анимация переходов: {item.Content}");
        }
    }

    private void OnAnimSpeedChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        _config.Ui.AnimationSpeed = Math.Clamp(SldAnimSpeed.Value, 0.30, 2.50);
        UpdateAnimSpeedLabel();
        ApplyThemeNow();
        SaveConfig();
    }

    private void OnColorGamutSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        if (CmbColorGamut.SelectedItem is not ComboBoxItem item || item.Tag is not string spec) return;

        if (spec == "custom")
        {
            PanelCustomRgbSliders.Visibility = Visibility.Visible;
            SetStatus("Выбрана ручная настройка RGB-цвета.");
            return;
        }

        PanelCustomRgbSliders.Visibility = Visibility.Collapsed;
        var parts = spec.Split('|');
        if (parts.Length < 3) return;
        _config.Ui.AccentHex = parts[0];
        _config.Ui.SurfaceBgHex = parts[1];
        _config.Ui.CardBgHex = parts[2];

        var acc = ThemeManager.ParseColor(parts[0], Color.FromRgb(59, 130, 246));
        _suppressUiEvents = true;
        SldAccentR.Value = acc.R; TxtAccentR.Text = acc.R.ToString();
        SldAccentG.Value = acc.G; TxtAccentG.Text = acc.G.ToString();
        SldAccentB.Value = acc.B; TxtAccentB.Text = acc.B.ToString();
        _suppressUiEvents = false;

        ApplyThemeNow();
        SaveConfig();
        SetStatus($"Цветовая гамма обновлена: {item.Content}");
    }

    private void OnThemePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string spec) return;
        var parts = spec.Split('|');
        if (parts.Length < 3) return;
        _config.Ui.AccentHex = parts[0];
        _config.Ui.SurfaceBgHex = parts[1];
        _config.Ui.CardBgHex = parts[2];

        var acc = ThemeManager.ParseColor(parts[0], Color.FromRgb(59, 130, 246));
        _suppressUiEvents = true;
        SldAccentR.Value = acc.R; TxtAccentR.Text = acc.R.ToString();
        SldAccentG.Value = acc.G; TxtAccentG.Text = acc.G.ToString();
        SldAccentB.Value = acc.B; TxtAccentB.Text = acc.B.ToString();
        SyncColorGamutCombo();
        _suppressUiEvents = false;

        ApplyThemeNow();
        SaveConfig();
        SetStatus($"Цветовая гамма обновлена: {b.Content}");
    }

    private void OnAccentRgbChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        byte r = (byte)SldAccentR.Value, g = (byte)SldAccentG.Value, b = (byte)SldAccentB.Value;
        TxtAccentR.Text = r.ToString();
        TxtAccentG.Text = g.ToString();
        TxtAccentB.Text = b.ToString();
        _config.Ui.AccentHex = $"#{r:X2}{g:X2}{b:X2}";
        ApplyThemeNow();
        SaveConfig();
    }

    private void OnLauncherOptChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        _config.Ui.LaunchBehavior = RadLaunchClose.IsChecked == true
            ? GameLaunchBehavior.CloseOnLaunch
            : (RadLaunchSleep.IsChecked == true ? GameLaunchBehavior.SleepAndTrim : GameLaunchBehavior.MinimizeOnly);
        _config.Ui.PrioritizeGameHigh = ChkPrioritizeHigh.IsChecked == true;
        _config.Ui.ShowHeaderLogo = ChkShowHeaderLogo.IsChecked == true;
        _config.Ui.PlayGifLogo = ChkPlayGifLogo.IsChecked == true;
        ApplyThemeNow();
        UpdateRamTelemetry();
        SaveConfig();
        SetStatus("Настройки оптимизации лаунчера сохранены.");
    }

    private void OnBrowseCustomLogoClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите иконку для шапки лаунчера (GIF, PNG, JPG, ICO)",
            Filter = "Изображения и GIF (*.gif;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico)|*.gif;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico|Все файлы (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _config.Ui.CustomLogoPath = dlg.FileName;
            _config.Ui.ShowHeaderLogo = true;
            _suppressUiEvents = true;
            ChkShowHeaderLogo.IsChecked = true;
            _suppressUiEvents = false;
            ApplyLogoSettings();
            SaveConfig();
            SetStatus($"Установлена своя иконка: {Path.GetFileName(dlg.FileName)}");
        }
    }

    private void OnResetCustomLogoClick(object sender, RoutedEventArgs e)
    {
        _config.Ui.CustomLogoPath = "";
        ApplyLogoSettings();
        SaveConfig();
        SetStatus("Возвращена встроенная анимированная иконка без фона.");
    }

    private void OnSaveLauncherUiClick(object sender, RoutedEventArgs e)
    {
        _config.Ui.GitHubRepo = string.IsNullOrWhiteSpace(TxtGitHubRepo.Text)
            ? LauncherSelfUpdateService.DefaultRepo
            : TxtGitHubRepo.Text.Trim();
        ApplyThemeNow();
        SaveConfig();
        _ = CheckGitHubUpdatesAsync(silent: false);
    }

    private void OnBrowseGameDir(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Выберите папку с установленной GTA San Andreas / SA-MP",
            InitialDirectory = Directory.Exists(_config.GameDir) ? _config.GameDir : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dlg.ShowDialog(this) == true)
        {
            _config.GameDir = dlg.FolderName;
            SaveConfig();
            LoadStateIntoUi();
            _ = LoadHardwareAndBuildAsync();
        }
    }

    // ==================== NICKNAME, SERVERS & LAUNCH ====================
    private void SaveNickNow()
    {
        string nick = string.IsNullOrWhiteSpace(TxtNickname.Text) ? "MeliF_Brooklen" : TxtNickname.Text.Trim();
        TxtNickname.Text = nick;
        _config.Nickname = nick;
        _settings.Nickname = nick;
        SaveConfig();
        _settingsSvc.SaveSettings(_settings);
        SetStatus($"Ник сохранён: {nick}");
    }

    private void OnNickLostFocus(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(TxtNickname.Text) && TxtNickname.Text.Trim() != _config.Nickname)
            SaveNickNow();
    }

    private void OnNickKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SaveNickNow(); Keyboard.ClearFocus(); }
    }

    private void OnSaveNickClick(object sender, RoutedEventArgs e) => SaveNickNow();

    private void SortServers()
    {
        if (_config.Servers.Count <= 1) return;

        int nextPin = _config.Servers.Where(s => s.IsPinned && s.PinOrder > 0).Select(s => s.PinOrder).DefaultIfEmpty(0).Max() + 1;
        foreach (var s in _config.Servers.Where(s => s.IsPinned && s.PinOrder <= 0))
            s.PinOrder = nextPin++;

        var indexed = _config.Servers.Select((s, idx) => (Server: s, Index: idx)).ToList();
        indexed.Sort((a, b) =>
        {
            if (a.Server.IsPinned != b.Server.IsPinned)
                return a.Server.IsPinned ? -1 : 1;

            if (a.Server.IsPinned)
            {
                int pinCmp = a.Server.PinOrder.CompareTo(b.Server.PinOrder);
                return pinCmp != 0 ? pinCmp : a.Index.CompareTo(b.Index);
            }

            int lastCmp = b.Server.LastPlayedTicks.CompareTo(a.Server.LastPlayedTicks);
            return lastCmp != 0 ? lastCmp : a.Index.CompareTo(b.Index);
        });

        _config.Servers = [.. indexed.Select(x => x.Server)];
    }

    private void RebuildServerList(List<ServerEntry> entries)
    {
        _suppressUiEvents = true;
        try
        {
            SortServers();
            _serverRows.Clear();
            foreach (var s in _config.Servers) _serverRows.Add(new ServerDisplayRow { Raw = s });
            var sel = _serverRows.FirstOrDefault(r => r.Key == _config.SelectedServerKey) ?? _serverRows.FirstOrDefault();
            if (sel != null) LstServers.SelectedItem = sel;
            UpdatePlayButtonText();
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void UpdatePlayButtonText()
    {
        if (LstServers.SelectedItem is ServerDisplayRow row)
        {
            string shortName = row.DisplayTitle.Length > 20 ? row.DisplayTitle[..20] + "…" : row.DisplayTitle;
            BtnPlayMain.Content = _userPickedServerExplicitly
                ? $"▶ ИГРАТЬ · {shortName}"
                : $"▶ ИГРАТЬ · ПОСЛЕДНИЙ ({row.AddressText})";
        }
        else
        {
            BtnPlayMain.Content = "▶ ИГРАТЬ · ПОСЛЕДНИЙ";
        }
    }

    private async Task RefreshServersAsync()
    {
        BtnRefreshServers.IsEnabled = false;
        SetStatus("Опрос серверов SA-MP по UDP...");
        try
        {
            var results = await Task.WhenAll(_config.Servers.Select(s => SampQueryService.QueryServerAsync(s)));
            _config.Servers = [.. results];
            SortServers();
            SaveConfig();
            RebuildServerList(_config.Servers);
            int online = results.Count(x => x.IsOnline);
            SetStatus($"Список серверов обновлён: онлайн {online} из {results.Length}.");
        }
        finally
        {
            BtnRefreshServers.IsEnabled = true;
        }
    }

    private void OnRefreshServersClick(object sender, RoutedEventArgs e) => _ = RefreshServersAsync();

    private void OnServerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (LstServers.SelectedItem is ServerDisplayRow row)
        {
            _userPickedServerExplicitly = true;
            _config.SelectedServerKey = row.Key;
            SaveConfig();
            UpdatePlayButtonText();
            SetStatus($"Выбран сервер: {row.DisplayTitle} ({row.AddressText})");
        }
    }

    private void OnServerDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstServers.SelectedItem is ServerDisplayRow row)
            LaunchServerAndOptimizeLauncher(row.Raw.Host, row.Raw.Port);
    }

    private void OnPlayMainClick(object sender, RoutedEventArgs e)
    {
        var row = LstServers.SelectedItem as ServerDisplayRow ?? _serverRows.FirstOrDefault();
        LaunchServerAndOptimizeLauncher(row?.Raw.Host ?? "37.230.137.111", row?.Raw.Port ?? 7777);
    }

    private void LaunchServerAndOptimizeLauncher(string host, int port)
    {
        var st = ReadUiIntoSettings();
        _config.Nickname = st.Nickname;
        SaveConfig();

        var (ok, msg) = _settingsSvc.LaunchGame(st, host, port, _config.Ui.PrioritizeGameHigh);
        SetStatus(msg);
        if (!ok)
        {
            MessageBox.Show(msg, "Ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string key = $"{host}:{port}";
        _config.LastPlayedServerKey = key;
        _config.SelectedServerKey = key;
        var launchedEntry = _config.Servers.FirstOrDefault(s =>
            string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase) && s.Port == port);
        if (launchedEntry != null)
            launchedEntry.LastPlayedTicks = DateTime.UtcNow.Ticks;
        SortServers();
        RebuildServerList(_config.Servers);
        SaveConfig();

        switch (_config.Ui.LaunchBehavior)
        {
            case GameLaunchBehavior.CloseOnLaunch:
                SaveConfig();
                Application.Current.Shutdown();
                break;

            case GameLaunchBehavior.SleepAndTrim:
                LogoGif.IsPlaying = false;
                _ramTimer.Stop();
                WindowState = WindowState.Minimized;
                try
                {
                    using var proc = Process.GetCurrentProcess();
                    proc.PriorityClass = ProcessPriorityClass.Idle;
                    SetProcessWorkingSetSize(proc.Handle, new IntPtr(-1), new IntPtr(-1));
                }
                catch { }
                break;

            case GameLaunchBehavior.MinimizeOnly:
                WindowState = WindowState.Minimized;
                break;
        }
    }

    private void OnServerItemRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem item)
            item.IsSelected = true;
    }

    private void OnServerContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        DependencyObject? cur = e.OriginalSource as DependencyObject;
        while (cur != null && cur != LstServers)
        {
            if (cur is ListBoxItem)
            {
                if (LstServers.SelectedItem is ServerDisplayRow row)
                    MenuPinServer.Header = row.IsPinned ? "📌 Открепить" : "📌 Закрепить сверху";
                return;
            }
            cur = VisualTreeHelper.GetParent(cur);
        }
        e.Handled = true;
    }

    private void OnCtxTogglePinServer(object sender, RoutedEventArgs e)
    {
        if (LstServers.SelectedItem is not ServerDisplayRow row) return;
        if (row.Raw.IsPinned)
        {
            row.Raw.IsPinned = false;
            row.Raw.PinOrder = 0;
            SetStatus($"Сервер {row.DisplayTitle} откреплён.");
        }
        else
        {
            int maxPin = _config.Servers.Where(s => s.IsPinned && s != row.Raw).Select(s => s.PinOrder).DefaultIfEmpty(0).Max();
            row.Raw.IsPinned = true;
            row.Raw.PinOrder = maxPin + 1;
            SetStatus($"Сервер {row.DisplayTitle} закреплён сверху.");
        }
        _config.SelectedServerKey = row.Key;
        SortServers();
        SaveConfig();
        RebuildServerList(_config.Servers);
    }

    private void OnCtxPlayServer(object sender, RoutedEventArgs e)
    {
        if (LstServers.SelectedItem is ServerDisplayRow row)
            LaunchServerAndOptimizeLauncher(row.Raw.Host, row.Raw.Port);
    }

    private void OnCtxEditServer(object sender, RoutedEventArgs e)
    {
        if (LstServers.SelectedItem is not ServerDisplayRow row) return;
        _editingServer = row.Raw;
        TxtSrvModalTitle.Text = "Изменить сервер SA-MP";
        BtnConfirmServerModal.Content = "Сохранить";
        TxtAddSrvName.Text = row.Raw.Name;
        TxtAddSrvDesc.Text = row.Raw.Description;
        TxtAddSrvAddr.Text = $"{row.Raw.Host}:{row.Raw.Port}";
        OverlayAddServer.Visibility = Visibility.Visible;
        TxtAddSrvName.Focus();
    }

    private void OnCtxRemoveServer(object sender, RoutedEventArgs e) => OnRemoveSelectedServer(sender, e);

    private void OnOpenAddServer(object sender, RoutedEventArgs e)
    {
        _editingServer = null;
        TxtSrvModalTitle.Text = "Добавить сервер SA-MP";
        BtnConfirmServerModal.Content = "Добавить сервер";
        TxtAddSrvName.Text = "";
        TxtAddSrvDesc.Text = "";
        TxtAddSrvAddr.Text = "";
        OverlayAddServer.Visibility = Visibility.Visible;
        TxtAddSrvAddr.Focus();
    }

    private void OnCloseAddServer(object sender, RoutedEventArgs e)
    {
        _editingServer = null;
        OverlayAddServer.Visibility = Visibility.Collapsed;
    }

    private void OnConfirmAddServer(object sender, RoutedEventArgs e)
    {
        string rawAddr = TxtAddSrvAddr.Text.Trim();
        if (string.IsNullOrWhiteSpace(rawAddr)) { SetStatus("Введите IP сервера!"); return; }

        string host = rawAddr;
        int port = 7777;
        if (rawAddr.Contains(':'))
        {
            var p = rawAddr.Split(':', 2);
            host = p[0].Trim();
            if (int.TryParse(p[1].Trim(), out int parsed)) port = Math.Clamp(parsed, 1, 65535);
        }
        if (string.IsNullOrWhiteSpace(host)) { SetStatus("Некорректный IP!"); return; }

        // Keep empty strings when left blank so UDP query fills Name/Description dynamically from server!
        string name = TxtAddSrvName.Text.Trim();
        string desc = TxtAddSrvDesc.Text.Trim();

        if (_editingServer != null)
        {
            bool addrChanged = !string.Equals(_editingServer.Host, host, StringComparison.OrdinalIgnoreCase) || _editingServer.Port != port;
            _editingServer.Name = name;
            _editingServer.Description = desc;
            _editingServer.Host = host;
            _editingServer.Port = port;
            if (addrChanged)
            {
                _editingServer.Hostname = "";
                _editingServer.GameMode = "";
                _editingServer.Language = "";
                _editingServer.IsOnline = false;
            }
            _config.SelectedServerKey = $"{host}:{port}";
            _userPickedServerExplicitly = true;
            SetStatus("Сервер обновлён, подтягиваем данные по UDP...");
        }
        else
        {
            var entry = new ServerEntry { Name = name, Description = desc, Host = host, Port = port };
            _config.Servers.Add(entry);
            _config.SelectedServerKey = $"{host}:{port}";
            _userPickedServerExplicitly = true;
            SetStatus("Сервер добавлен, подтягиваем данные по UDP...");
        }

        _editingServer = null;
        SaveConfig();
        OverlayAddServer.Visibility = Visibility.Collapsed;
        _ = RefreshServersAsync();
    }

    private void OnRemoveSelectedServer(object sender, RoutedEventArgs e)
    {
        if (LstServers.SelectedItem is not ServerDisplayRow row) return;
        _config.Servers.RemoveAll(s => s.Host == row.Raw.Host && s.Port == row.Raw.Port);
        if (_config.Servers.Count > 0) _config.SelectedServerKey = $"{_config.Servers[0].Host}:{_config.Servers[0].Port}";
        SaveConfig();
        RebuildServerList(_config.Servers);
        SetStatus($"Сервер {row.AddressText} удалён.");
    }

    // ==================== PRESETS (HOME & GRAPHICS PHOTO CARDS) ====================
    private void OnPresetCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string presetId)
            ApplyNamedPreset(presetId);
    }

    private void OnVisualPresetCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string presetId)
            ApplyNamedPreset(presetId);
    }

    private void ApplyNamedPreset(string presetId)
    {
        var st = ReadUiIntoSettings();
        GameSettingsService.ApplyPreset(st, presetId);
        _config.Ui.ActivePresetId = presetId;
        _settingsSvc.SaveSettings(st);
        SaveConfig();
        LoadStateIntoUi();
        SetStatus($"Применён пресет: {PresetFriendlyName(presetId)} (настройки графики и эффектов обновлены).");
    }

    private static string PresetFriendlyName(string id) => id switch
    {
        "low" => "Низкий (Макс. FPS)",
        "medium" => "Средний (Баланс)",
        "high" => "Высокий (Красота)",
        "shootout" => "Для перестрелок (Капт / ДМ)",
        "anarchy" => "Обычный SA-MP / Анархия / RP",
        "ultrafps" => "Ультра-FPS",
        "quality" => "Красивая картинка",
        _ => "Ручная настройка"
    };

    private void HighlightActivePresetButton(string id)
    {
        TxtActivePresetLabel.Text = $"· выбран: {PresetFriendlyName(id)}";
        var acc = (Brush)Application.Current.Resources["AccentBrush"];
        var soft = (Brush)Application.Current.Resources["BorderSoftBrush"];

        foreach (var (btn, tag) in new[]
        {
            (BtnPresetShootout, "shootout"),
            (BtnPresetAnarchy, "anarchy"),
            (BtnPresetUltraFps, "ultrafps"),
            (BtnPresetQuality, "quality")
        })
        {
            btn.BorderBrush = tag == id ? acc : soft;
            btn.BorderThickness = tag == id ? new Thickness(2) : new Thickness(1);
        }

        foreach (var (bd, tag) in new[]
        {
            (BdPresetLow, "low"),
            (BdPresetMed, "medium"),
            (BdPresetHigh, "high")
        })
        {
            bd.BorderBrush = tag == id ? acc : soft;
            bd.BorderThickness = tag == id ? new Thickness(3) : new Thickness(1.5);
        }
    }

    // ==================== GRAPHICS & PARTICLES ====================
    private void OnSettingSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_suppressUiEvents && IsLoaded)
            UpdateSliderReadouts();
    }

    private void OnSaveAllGraphicsClick(object sender, RoutedEventArgs e)
    {
        var st = ReadUiIntoSettings();
        _config.Ui.ActivePresetId = "custom";
        _config.Nickname = st.Nickname;
        SaveConfig();
        _settingsSvc.SaveSettings(st);
        HighlightActivePresetButton("custom");
        SetStatus("Все настройки графики и частиц сохранены!");
    }

    // ==================== HARDWARE & BENCHMARKS ====================
    private async Task LoadHardwareAndBuildAsync()
    {
        _hwReport = await Task.Run(() => _hwSvc.CollectHardwareReport(_config.GameDir));
        RenderHardwareReport();
    }

    private void RenderHardwareReport()
    {
        var diag = _hwSvc.AnalyzeBottleneck(_hwReport, _config.LastPcBench, _config.LastGameBench640, _config.LastGameBenchHd);
        TxtSpecCpu.Text = $"{_hwReport.CpuName} ({_hwReport.CpuCores}C/{_hwReport.CpuThreads}T @ {_hwReport.CpuMaxMhz} МГц)";
        TxtSpecGpu.Text = $"{_hwReport.GpuName} ({_hwReport.GpuVramMB} МБ VRAM)";
        TxtSpecRam.Text = $"{_hwReport.RamTotalGB:0.#} ГБ · {_hwReport.RamDimmsUsed} планк. ({_hwReport.RamChannels}-канал, {_hwReport.RamSpeedMhz} МГц)";
        TxtSpecDisk.Text = $"{_hwReport.DiskModel} ({(_hwReport.DiskIsSsd ? "SSD/NVMe" : "HDD")}) · {_hwReport.PowerPlan}";

        TxtHwVerdictTitle.Text = diag.VerdictTitle;
        TxtHwVerdictSummary.Text = diag.VerdictSummary;
        TxtCpuTier.Text = $"{diag.CpuTierScore}/100"; PbCpuTier.Value = diag.CpuTierScore;
        TxtGpuTier.Text = $"{diag.GpuTierScore}/100"; PbGpuTier.Value = diag.GpuTierScore;
        TxtRamTier.Text = $"{diag.RamTierScore}/100"; PbRamTier.Value = diag.RamTierScore;

        if (_config.LastPcBench != null)
            TxtPcBenchRes.Text = $"{_config.LastPcBench.CpuSingleScore:F0} Mops · {_config.LastPcBench.RamBandwidthGBps:F1} ГБ/с";
        if (_config.LastGameBench640 != null)
            TxtBench640Res.Text = $"{_config.LastGameBench640.AvgFPS:F0} FPS (1%: {_config.LastGameBench640.OnePctLowFPS:F0})";
        if (_config.LastGameBenchHd != null)
            TxtBenchHdRes.Text = $"{_config.LastGameBenchHd.AvgFPS:F0} FPS (1%: {_config.LastGameBenchHd.OnePctLowFPS:F0})";

        var lines = diag.Findings.Select(f => "• " + f).Concat(diag.Recommendations.Select(r => "→ Совет: " + r));
        TxtHwRecommendations.Text = string.Join("\n", lines);
    }

    private async void OnRunPcBenchClick(object sender, RoutedEventArgs e)
    {
        _opCts?.Cancel(); _opCts = new CancellationTokenSource();
        BtnPcBench.IsEnabled = false;
        TxtBenchStatus.Text = "Идёт быстрый замер однопотока CPU и пропускной способности ОЗУ...";
        try
        {
            _config.LastPcBench = await _hwSvc.RunPcMicroBenchAsync(_opCts.Token);
            SaveConfig();
            RenderHardwareReport();
            TxtBenchStatus.Text = $"Тест CPU+RAM завершён ({_config.LastPcBench.DurationSec} сек).";
        }
        catch (OperationCanceledException) { TxtBenchStatus.Text = "Отменено."; }
        finally { BtnPcBench.IsEnabled = true; }
    }

    private async void OnRunTwoPassBenchClick(object sender, RoutedEventArgs e)
    {
        _opCts?.Cancel(); _opCts = new CancellationTokenSource();
        var ct = _opCts.Token;
        BtnGameBench2Pass.IsEnabled = false;
        BtnGameBenchCur.IsEnabled = false;
        try
        {
            var st = ReadUiIntoSettings();
            var m640 = st.AvailableModes.FirstOrDefault(m => m.Width == 640 && m.Height == 480) ?? st.AvailableModes[0];
            TxtBenchStatus.Text = "Проход 1/2: замер 640×480 (чистая нагрузка на процессор)...";
            var (ok1, r1, e1) = await _gameBenchSvc.RunSinglePassAsync(_settingsSvc, st, m640.Index, "640x480 (CPU-тест)", false, null, 7777, 3, ct);
            if (!ok1 || r1 == null) { TxtBenchStatus.Text = "Ошибка 640×480: " + e1; return; }
            _config.LastGameBench640 = r1;

            var mHd = st.AvailableModes.FirstOrDefault(m => m.Width == 1920 && m.Height == 1080)
                   ?? st.AvailableModes.FirstOrDefault(m => m.Width == 1280 && m.Height == 720)
                   ?? st.AvailableModes[^1];
            TxtBenchStatus.Text = $"Проход 2/2: замер {mHd.Label} (нагрузка на видеокарту)...";
            var (ok2, r2, e2) = await _gameBenchSvc.RunSinglePassAsync(_settingsSvc, st, mHd.Index, $"{mHd.Label} (GPU-тест)", false, null, 7777, 3, ct);
            if (!ok2 || r2 == null) { TxtBenchStatus.Text = $"Ошибка {mHd.Label}: " + e2; return; }
            _config.LastGameBenchHd = r2;

            SaveConfig();
            RenderHardwareReport();
            TxtBenchStatus.Text = "2-этапный бенчмарк GTA SA завершён! Вердикт обновлён.";
        }
        catch (OperationCanceledException) { TxtBenchStatus.Text = "Бенчмарк отменён."; }
        finally { BtnGameBench2Pass.IsEnabled = true; BtnGameBenchCur.IsEnabled = true; }
    }

    private async void OnRunCurBenchClick(object sender, RoutedEventArgs e)
    {
        _opCts?.Cancel(); _opCts = new CancellationTokenSource();
        var ct = _opCts.Token;
        BtnGameBench2Pass.IsEnabled = false;
        BtnGameBenchCur.IsEnabled = false;
        try
        {
            var st = ReadUiIntoSettings();
            TxtBenchStatus.Text = $"Запуск бенчмарка GTA SA в {st.ResolutionLabel}...";
            var (ok, res, err) = await _gameBenchSvc.RunSinglePassAsync(_settingsSvc, st, st.VideoMode, st.ResolutionLabel, false, null, 7777, 3, ct);
            if (!ok || res == null) { TxtBenchStatus.Text = "Ошибка: " + err; return; }
            if (res.Width <= 800) _config.LastGameBench640 = res;
            else _config.LastGameBenchHd = res;
            SaveConfig();
            RenderHardwareReport();
            TxtBenchStatus.Text = $"Замер {res.Width}×{res.Height}: {res.AvgFPS:F1} avg FPS (1% low: {res.OnePctLowFPS:F1}).";
        }
        catch (OperationCanceledException) { TxtBenchStatus.Text = "Отменено."; }
        finally { BtnGameBench2Pass.IsEnabled = true; BtnGameBenchCur.IsEnabled = true; }
    }

    private void OnCancelOpClick(object sender, RoutedEventArgs e) => _opCts?.Cancel();

    // ==================== GITHUB LAUNCHER UPDATES & BUG REPORT ====================
    private async Task CheckGitHubUpdatesAsync(bool silent)
    {
        BtnCheckGitHub.IsEnabled = false;
        if (!silent) TxtGhStatus.Text = $"Проверка релизов на github.com/{_config.Ui.GitHubRepo}...";
        try
        {
            _lastGhCheck = await _selfUpdateSvc.CheckGitHubReleaseAsync(_config.Ui.GitHubRepo, CancellationToken.None);
            TxtGhStatus.Text = _lastGhCheck.StatusText;
            TxtGhNotes.Text = string.IsNullOrWhiteSpace(_lastGhCheck.ReleaseNotes)
                ? $"Текущая версия лаунчера: v{_lastGhCheck.CurrentVersion}. Здесь скачивается и обновляется только сам лаунчер."
                : $"{_lastGhCheck.ReleaseTitle} ({_lastGhCheck.PublishedAt}):\n{_lastGhCheck.ReleaseNotes}";
            BtnUpdateLauncherGh.IsEnabled = _lastGhCheck.BestAsset != null && _lastGhCheck.UpdateAvailable;
            TxtVersionBadge.Text = _lastGhCheck.RepoReachable
                ? $"Лаунчер v{_lastGhCheck.CurrentVersion} · GitHub v{_lastGhCheck.LatestVersion}"
                : $"Лаунчер v{_lastGhCheck.CurrentVersion} · GitHub";
        }
        finally
        {
            BtnCheckGitHub.IsEnabled = true;
        }
    }

    private void OnCheckGitHubClick(object sender, RoutedEventArgs e) => _ = CheckGitHubUpdatesAsync(silent: false);

    private void OnOpenGitHubClick(object sender, RoutedEventArgs e)
    {
        string url = _lastGhCheck?.HtmlUrl ?? $"https://github.com/{_config.Ui.GitHubRepo}";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void OnOpenGitHubIssuesClick(object sender, RoutedEventArgs e)
    {
        string url = $"https://github.com/{_config.Ui.GitHubRepo}/issues";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private (string title, string body, string issueUrl) BuildBugReportPayload()
    {
        string cat = (CmbBugCategory.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Ошибка";
        string rawTitle = TxtBugTitle.Text.Trim();
        string rawBody = TxtBugBody.Text.Trim();
        string ver = _selfUpdateSvc.GetRunningVersion();

        string issueTitle = string.IsNullOrWhiteSpace(rawTitle)
            ? $"[Bug][{cat}] Отчёт о проблеме в v{ver}"
            : $"[{cat}] {rawTitle}";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"**Категория:** {cat}");
        sb.AppendLine();
        sb.AppendLine("**Описание проблемы:**");
        sb.AppendLine(string.IsNullOrWhiteSpace(rawBody) ? "_Не заполнено_" : rawBody);

        if (ChkBugAttachSys.IsChecked == true)
        {
            sb.AppendLine();
            sb.AppendLine("**Диагностика среды:**");
            sb.AppendLine($"- Лаунчер: mesocek Launcher `v{ver}`");
            sb.AppendLine($"- Оформление: `{StyleFriendlyName(_config.Ui.DesignStyle)}`");
            sb.AppendLine($"- ОС: Windows {Environment.OSVersion.Version}");
            if (!string.IsNullOrWhiteSpace(_hwReport.CpuName))
                sb.AppendLine($"- CPU: {_hwReport.CpuName} ({_hwReport.CpuCores}C/{_hwReport.CpuThreads}T)");
            if (!string.IsNullOrWhiteSpace(_hwReport.GpuName))
                sb.AppendLine($"- GPU: {_hwReport.GpuName}");
            if (_hwReport.RamTotalGB > 0)
                sb.AppendLine($"- RAM: {_hwReport.RamTotalGB:0.#} ГБ ({_hwReport.RamChannels}-канал)");
        }

        string fullBody = sb.ToString().Trim();
        string urlBody = fullBody.Length > 1800 ? fullBody[..1800] + "\n..." : fullBody;
        string url = $"https://github.com/{_config.Ui.GitHubRepo}/issues/new?title={Uri.EscapeDataString(issueTitle)}&body={Uri.EscapeDataString(urlBody)}";
        return (issueTitle, fullBody, url);
    }

    private void OnSendBugReportGitHub(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtBugTitle.Text) && string.IsNullOrWhiteSpace(TxtBugBody.Text))
        {
            TxtBugStatus.Text = "Введите заголовок или описание ошибки.";
            TxtBugTitle.Focus();
            return;
        }
        var (_, _, url) = BuildBugReportPayload();
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            TxtBugStatus.Text = "Открыта форма нового Issue на GitHub!";
            SetStatus("Баг-репорт открыт на GitHub.");
        }
        catch (Exception ex)
        {
            TxtBugStatus.Text = $"Не удалось открыть браузер: {ex.Message}";
        }
    }

    private void OnCopyBugReport(object sender, RoutedEventArgs e)
    {
        var (title, body, _) = BuildBugReportPayload();
        try
        {
            Clipboard.SetText($"# {title}\n\n{body}");
            TxtBugStatus.Text = "Текст баг-репорта скопирован в буфер обмена!";
            SetStatus("Баг-репорт скопирован в буфер обмена.");
        }
        catch (Exception ex)
        {
            TxtBugStatus.Text = $"Ошибка буфера обмена: {ex.Message}";
        }
    }

    private async void OnDownloadLauncherUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_lastGhCheck?.BestAsset == null) return;
        BtnUpdateLauncherGh.IsEnabled = false;
        PbGhUpdate.Visibility = Visibility.Visible;
        PbGhUpdate.Value = 5;
        var (ok, msg) = await _selfUpdateSvc.DownloadAndApplyLauncherUpdateAsync(
            _lastGhCheck.BestAsset,
            (pct, txt) => Dispatcher.Invoke(() => { PbGhUpdate.Value = pct; TxtGhStatus.Text = txt; }),
            CancellationToken.None);
        if (ok)
            Application.Current.Shutdown();
        else
        {
            TxtGhStatus.Text = msg;
            BtnUpdateLauncherGh.IsEnabled = true;
        }
    }

    private void SetStatus(string text) => TxtFooterStatus.Text = text;

    // ==================== НАСТРОЙКИ UI (HUD COLORS & CUSTOM FIST TXD) ====================
    private void LoadHudIntoUi()
    {
        _hud = HudEditorService.Load(_config.GameDir);
        _pendingFistImgPath = "";
        _pendingFistPreview = TxdFistManager.ReadFistFromGameDir(_config.GameDir);

        BtnRestoreFist.IsEnabled = _hud.HasOriginalFistBackup;
        TxtFistStatus.Text = _pendingFistPreview != null
            ? $"Загружен из hud.txd ({_pendingFistPreview.PixelWidth}×{_pendingFistPreview.PixelHeight})"
            : (_hud.HudTxdPresent ? "Текстура fist не найдена" : "models\\hud.txd не найден");

        TxtHudSupportStatus.Text = _hud.HudTxdPresent
            ? (_hud.InterfaceEditorAsiPresent
                ? "InterfaceEditor.ini + models\\hud.txd готовы к сохранению."
                : "InterfaceEditor.ini и models\\hud.txd будут обновлены (для цветов в игре нужен InterfaceEditor.asi).")
            : "Укажите папку с GTA San Andreas в разделе Настройки.";

        ApplyHudStateToControls();
    }

    private void ApplyHudStateToControls()
    {
        bool prev = _suppressUiEvents;
        _suppressUiEvents = true;
        try
        {
            SetHudSwatchControl(SwHealth, TxtColHealth, _hud.HealthHex);
            SetHudSwatchControl(SwArmour, TxtColArmour, _hud.ArmourHex);
            SetHudSwatchControl(SwBreath, TxtColBreath, _hud.BreathHex);
            SetHudSwatchControl(SwMoney, TxtColMoney, _hud.MoneyHex);
            SetHudSwatchControl(SwWanted, TxtColWanted, _hud.WantedHex);
            SetHudSwatchControl(SwClock, TxtColClock, _hud.ClockHex);
            SetHudSwatchControl(SwAmmo, TxtColAmmo, _hud.AmmoHex);
            SetHudSwatchControl(SwFontSA, TxtColFontSA, _hud.FontSaHex);
            SetHudSwatchControl(SwFontGTA3, TxtColFontGTA3, _hud.FontGta3Hex);
            SetHudSwatchControl(SwOutline, TxtColOutline, _hud.OutlineHex);
            SetHudSwatchControl(SwRadarRing, TxtColRadarRing, _hud.RadarRingHex);
            SetHudSwatchControl(SwRadarZ, TxtColRadarZ, _hud.RadarZBarHex);
            BtnFistBorderSwatch.Background = new SolidColorBrush(HudEditorService.ParseRgb(_fistBorderHex, Color.FromRgb(59, 130, 246)));

            SldRadarAlpha.Value = _hud.RadarRingAlpha;
            SldRadarZAlpha.Value = _hud.RadarZBarAlpha;
            SldRadarScaleX.Value = Math.Clamp(_hud.RadarScaleX, 55, 160);
            SldRadarScaleY.Value = Math.Clamp(_hud.RadarScaleY, 50, 140);
            SldStarSpacing.Value = Math.Clamp(_hud.WantedStarSpacing, 10, 34);

            SelectComboByTag(CmbMoneyFmt, _hud.MoneyFormatPositive, 0);
            SelectComboByTag(CmbClockFmt, _hud.ClockFormat, 0);
        }
        finally { _suppressUiEvents = prev; }
        RefreshHudPreview();
    }

    private static void SetHudSwatchControl(Button btn, TextBox tb, string hex)
    {
        Color c = HudEditorService.ParseRgb(hex, Colors.White);
        btn.Background = new SolidColorBrush(c);
        tb.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    private static void SelectComboByTag(ComboBox cb, string tag, int fallbackIdx)
    {
        foreach (ComboBoxItem item in cb.Items)
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.Ordinal))
            {
                cb.SelectedItem = item;
                return;
            }
        }
        cb.SelectedIndex = fallbackIdx;
    }

    private string GetHudColorByKey(string key) => key switch
    {
        "Health" => _hud.HealthHex,
        "Armour" => _hud.ArmourHex,
        "Breath" => _hud.BreathHex,
        "Money" => _hud.MoneyHex,
        "Wanted" => _hud.WantedHex,
        "Clock" => _hud.ClockHex,
        "Ammo" => _hud.AmmoHex,
        "FontSA" => _hud.FontSaHex,
        "FontGTA3" => _hud.FontGta3Hex,
        "Outline" => _hud.OutlineHex,
        "RadarRing" => _hud.RadarRingHex,
        "RadarZBar" => _hud.RadarZBarHex,
        "FistBorder" => _fistBorderHex,
        _ => "#FFFFFF"
    };

    private void SetHudColorByKey(string key, string hex)
    {
        Color c = HudEditorService.ParseRgb(hex, Colors.White);
        string norm = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        switch (key)
        {
            case "Health": _hud.HealthHex = norm; break;
            case "Armour": _hud.ArmourHex = norm; break;
            case "Breath": _hud.BreathHex = norm; break;
            case "Money": _hud.MoneyHex = norm; break;
            case "Wanted": _hud.WantedHex = norm; break;
            case "Clock": _hud.ClockHex = norm; break;
            case "Ammo": _hud.AmmoHex = norm; break;
            case "FontSA": _hud.FontSaHex = norm; break;
            case "FontGTA3": _hud.FontGta3Hex = norm; break;
            case "Outline": _hud.OutlineHex = norm; break;
            case "RadarRing": _hud.RadarRingHex = norm; break;
            case "RadarZBar": _hud.RadarZBarHex = norm; break;
            case "FistBorder": _fistBorderHex = norm; RebuildPendingFistPreview(); break;
        }
    }

    private static string HudKeyTitle(string key) => key switch
    {
        "Health" => "Полоса здоровья (HP)",
        "Armour" => "Полоса брони",
        "Breath" => "Запас воздуха",
        "Money" => "Счётчик денег",
        "Wanted" => "Звёзды розыска",
        "Clock" => "Часы HUD",
        "Ammo" => "Текст патронов",
        "FontSA" => "Основной шрифт SA",
        "FontGTA3" => "Доп. шрифт GTA3",
        "Outline" => "Обводка и тень HUD",
        "RadarRing" => "Рамка радара",
        "RadarZBar" => "Шкала высоты радара",
        "FistBorder" => "Рамка иконки кулака",
        _ => key
    };

    private void RefreshHudPreview()
    {
        ValRadarAlpha.Text = $"{(int)SldRadarAlpha.Value}/255";
        ValRadarZAlpha.Text = $"{(int)SldRadarZAlpha.Value}/255";
        ValRadarW.Text = $"{(int)SldRadarScaleX.Value}";
        ValRadarH.Text = $"{(int)SldRadarScaleY.Value}";
        ValStarSpace.Text = $"{(int)SldStarSpacing.Value} px";

        Color hp = HudEditorService.ParseRgb(_hud.HealthHex, Colors.Crimson);
        Color arm = HudEditorService.ParseRgb(_hud.ArmourHex, Colors.LightGray);
        Color br = HudEditorService.ParseRgb(_hud.BreathHex, Colors.DeepSkyBlue);
        Color mon = HudEditorService.ParseRgb(_hud.MoneyHex, Colors.LimeGreen);
        Color wan = HudEditorService.ParseRgb(_hud.WantedHex, Colors.Yellow);
        Color clk = HudEditorService.ParseRgb(_hud.ClockHex, Colors.Bisque);
        Color amm = HudEditorService.ParseRgb(_hud.AmmoHex, Colors.Bisque);
        Color fsa = HudEditorService.ParseRgb(_hud.FontSaHex, Colors.LightBlue);
        Color fg3 = HudEditorService.ParseRgb(_hud.FontGta3Hex, Colors.Gainsboro);
        Color outl = HudEditorService.ParseRgb(_hud.OutlineHex, Colors.Black);
        Color rad = HudEditorService.ParseRgb(_hud.RadarRingHex, Colors.White);
        Color rzb = HudEditorService.ParseRgb(_hud.RadarZBarHex, Colors.Silver);

        BdPrevHpFill.Background = new SolidColorBrush(hp);
        BdPrevArmorFill.Background = new SolidColorBrush(arm);
        BdPrevBreathFill.Background = new SolidColorBrush(br);
        TxtPrevMoney.Foreground = new SolidColorBrush(mon);
        TxtPrevStars.Foreground = new SolidColorBrush(wan);
        TxtPrevClock.Foreground = new SolidColorBrush(clk);
        TxtPrevAmmo.Foreground = new SolidColorBrush(amm);
        TxtPrevZone.Foreground = new SolidColorBrush(fsa);
        TxtPrevCar.Foreground = new SolidColorBrush(fg3);

        var shadow = new DropShadowEffect { Color = outl, BlurRadius = 2.5, ShadowDepth = 1.5, Opacity = 0.95 };
        TxtPrevClock.Effect = shadow;
        TxtPrevMoney.Effect = shadow;
        TxtPrevStars.Effect = shadow;
        TxtPrevAmmo.Effect = shadow;
        TxtPrevZone.Effect = shadow;
        TxtPrevCar.Effect = shadow;

        rad.A = _hud.RadarRingAlpha;
        rzb.A = _hud.RadarZBarAlpha;
        double rw = Math.Clamp(_hud.RadarScaleX * 0.92, 60, 120);
        double rh = Math.Clamp(_hud.RadarScaleY * 1.12, 60, 102);
        PrevRadarHost.Width = rw;
        PrevRadarHost.Height = rh;
        double innerW = Math.Max(10, rw - 7);
        double innerH = Math.Max(10, rh - 7);
        PrevRadarMapClip.Clip = new EllipseGeometry(new Point(innerW / 2.0, innerH / 2.0), innerW / 2.0, innerH / 2.0);
        BdPrevRadarBorder.BorderBrush = new SolidColorBrush(rad);
        BdPrevRadarZTrack.Height = rh;
        BdPrevRadarZBar.Background = new SolidColorBrush(rzb);
        BdPrevRadarZBar.Height = Math.Clamp(rh * 0.62, 24, 72);

        TxtPrevMoney.Text = _hud.MoneyFormatPositive.Contains('₽') ? "₽420000"
            : (_hud.MoneyFormatPositive == "$%d" ? "$420000" : "$00420000");
        TxtPrevClock.Visibility = string.IsNullOrWhiteSpace(_hud.ClockFormat) ? Visibility.Collapsed : Visibility.Visible;

        if (_pendingFistPreview != null)
        {
            ImgPrevFist.Source = _pendingFistPreview;
            ImgFistCardPreview.Source = _pendingFistPreview;
        }
    }

    private void RebuildPendingFistPreview()
    {
        if (string.IsNullOrWhiteSpace(_pendingFistImgPath) || !File.Exists(_pendingFistImgPath)) return;
        FistShapeMode shape = CmbFistShape.SelectedIndex switch
        {
            1 => FistShapeMode.RoundedSquare,
            2 => FistShapeMode.Circle,
            _ => FistShapeMode.Original
        };
        bool border = ChkFistBorder.IsChecked == true;
        Color bc = HudEditorService.ParseRgb(_fistBorderHex, Color.FromRgb(59, 130, 246));
        _pendingFistPreview = TxdFistManager.BuildProcessedFistPreview(_pendingFistImgPath, shape, border, bc, 256);
        RefreshHudPreview();
    }

    private void OnBrowseFistImageClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите картинку для иконки кулака (PNG, JPG, BMP, ICO)",
            Filter = "Изображения (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico)|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.ico|Все файлы (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _pendingFistImgPath = dlg.FileName;
            RebuildPendingFistPreview();
            TxtFistStatus.Text = $"Подготовлен: {Path.GetFileName(dlg.FileName)} (нажмите Сохранить HUD)";
            SetStatus($"Иконка кулака подготовлена к вшивке: {Path.GetFileName(dlg.FileName)}");
        }
    }

    private void OnFistOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_suppressUiEvents && IsLoaded) RebuildPendingFistPreview();
    }

    private void OnRestoreFistClick(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = TxdFistManager.RestoreOriginalHudTxd(_config.GameDir);
        if (ok)
        {
            _pendingFistImgPath = "";
            _pendingFistPreview = TxdFistManager.ReadFistFromGameDir(_config.GameDir);
            TxtFistStatus.Text = "Восстановлен стандартный кулак";
            RefreshHudPreview();
        }
        SetStatus(msg);
    }

    private void OnHudPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string id) return;
        switch (id)
        {
            case "classic":
                _hud.HealthHex = "#BD1F1F"; _hud.ArmourHex = "#DCDCDC"; _hud.BreathHex = "#4FB0FF";
                _hud.MoneyHex = "#56693C"; _hud.WantedHex = "#FFFF00"; _hud.ClockHex = "#F1CBAC";
                _hud.AmmoHex = "#F1CBAC"; _hud.FontSaHex = "#ACCBF1"; _hud.FontGta3Hex = "#E1E1E1";
                _hud.OutlineHex = "#000000"; _hud.RadarRingHex = "#FFFFFF"; _hud.RadarZBarHex = "#C8C8C8";
                break;
            case "neon":
                _hud.HealthHex = "#FF2E63"; _hud.ArmourHex = "#08D9D6"; _hud.BreathHex = "#38BDF8";
                _hud.MoneyHex = "#00F5D4"; _hud.WantedHex = "#F72585"; _hud.ClockHex = "#A855F7";
                _hud.AmmoHex = "#38BDF8"; _hud.FontSaHex = "#08D9D6"; _hud.FontGta3Hex = "#E2E8F0";
                _hud.OutlineHex = "#0F172A"; _hud.RadarRingHex = "#38BDF8"; _hud.RadarZBarHex = "#A855F7";
                break;
            case "crimson":
                _hud.HealthHex = "#EF4444"; _hud.ArmourHex = "#F8FAFC"; _hud.BreathHex = "#FB7185";
                _hud.MoneyHex = "#FCA5A5"; _hud.WantedHex = "#EF4444"; _hud.ClockHex = "#FECACA";
                _hud.AmmoHex = "#F87171"; _hud.FontSaHex = "#FEE2E2"; _hud.FontGta3Hex = "#FCA5A5";
                _hud.OutlineHex = "#180407"; _hud.RadarRingHex = "#EF4444"; _hud.RadarZBarHex = "#F87171";
                break;
            case "mint":
                _hud.HealthHex = "#10B981"; _hud.ArmourHex = "#E2E8F0"; _hud.BreathHex = "#34D399";
                _hud.MoneyHex = "#6EE7B7"; _hud.WantedHex = "#A7F3D0"; _hud.ClockHex = "#D1FAE5";
                _hud.AmmoHex = "#6EE7B7"; _hud.FontSaHex = "#A7F3D0"; _hud.FontGta3Hex = "#F1F5F9";
                _hud.OutlineHex = "#062019"; _hud.RadarRingHex = "#10B981"; _hud.RadarZBarHex = "#34D399";
                break;
            case "white":
                _hud.HealthHex = "#FFFFFF"; _hud.ArmourHex = "#CBD5E1"; _hud.BreathHex = "#94A3B8";
                _hud.MoneyHex = "#F8FAFC"; _hud.WantedHex = "#F1F5F9"; _hud.ClockHex = "#FFFFFF";
                _hud.AmmoHex = "#E2E8F0"; _hud.FontSaHex = "#FFFFFF"; _hud.FontGta3Hex = "#CBD5E1";
                _hud.OutlineHex = "#090D16"; _hud.RadarRingHex = "#FFFFFF"; _hud.RadarZBarHex = "#E2E8F0";
                break;
            case "gold":
                _hud.HealthHex = "#F59E0B"; _hud.ArmourHex = "#FEF3C7"; _hud.BreathHex = "#FBBF24";
                _hud.MoneyHex = "#FDE047"; _hud.WantedHex = "#F59E0B"; _hud.ClockHex = "#FEF08A";
                _hud.AmmoHex = "#FCD34D"; _hud.FontSaHex = "#FDE68A"; _hud.FontGta3Hex = "#F59E0B";
                _hud.OutlineHex = "#1C1204"; _hud.RadarRingHex = "#FBBF24"; _hud.RadarZBarHex = "#FDE047";
                break;
        }
        ApplyHudStateToControls();
        SetStatus($"Выбран пресет HUD: {b.Content} (нажмите «Сохранить HUD в игру»)");
    }

    private void OnResetHudColorsClick(object sender, RoutedEventArgs e)
    {
        OnHudPresetClick(new Button { Tag = "classic", Content = "Классика SA" }, e);
    }

    private void OnHudHexBoxLostFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || sender is not TextBox tb || tb.Tag is not string key) return;
        SetHudColorByKey(key, tb.Text);
        ApplyHudStateToControls();
    }

    private void OnHudHexBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb && tb.Tag is string key)
        {
            SetHudColorByKey(key, tb.Text);
            ApplyHudStateToControls();
            Keyboard.ClearFocus();
        }
    }

    private void OnHudLayoutChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        _hud.RadarRingAlpha = (byte)Math.Clamp((int)SldRadarAlpha.Value, 0, 255);
        _hud.RadarZBarAlpha = (byte)Math.Clamp((int)SldRadarZAlpha.Value, 0, 255);
        _hud.RadarScaleX = (int)SldRadarScaleX.Value;
        _hud.RadarScaleY = (int)SldRadarScaleY.Value;
        _hud.WantedStarSpacing = (int)SldStarSpacing.Value;
        RefreshHudPreview();
    }

    private void OnHudFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        if (CmbMoneyFmt.SelectedItem is ComboBoxItem mi && mi.Tag is string mf) _hud.MoneyFormatPositive = mf;
        if (CmbClockFmt.SelectedItem is ComboBoxItem ci && ci.Tag is string cf) _hud.ClockFormat = cf;
        RefreshHudPreview();
    }

    private void OnOpenHudColorPickerClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string key) return;
        _activeColorKey = key;
        TxtPickerTitle.Text = $"Цвет: {HudKeyTitle(key)}";
        Color c = HudEditorService.ParseRgb(GetHudColorByKey(key), Colors.White);
        SyncPickerControls(c);
        OverlayHudColorPicker.Visibility = Visibility.Visible;
    }

    private void SyncPickerControls(Color c)
    {
        _suppressPickerEvents = true;
        try
        {
            SldPickR.Value = c.R; ValPickR.Text = c.R.ToString();
            SldPickG.Value = c.G; ValPickG.Text = c.G.ToString();
            SldPickB.Value = c.B; ValPickB.Text = c.B.ToString();
            TxtPickerHex.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            BdPickerPreview.Background = new SolidColorBrush(c);
        }
        finally { _suppressPickerEvents = false; }
    }

    private void OnPickerRgbChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressPickerEvents || !IsLoaded) return;
        var c = Color.FromRgb((byte)SldPickR.Value, (byte)SldPickG.Value, (byte)SldPickB.Value);
        SyncPickerControls(c);
    }

    private void OnPickerHexTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressPickerEvents || !IsLoaded) return;
        if (TxtPickerHex.Text.Trim().Length == 7)
        {
            Color c = HudEditorService.ParseRgb(TxtPickerHex.Text, Colors.Transparent);
            if (c != Colors.Transparent) SyncPickerControls(c);
        }
    }

    private void OnPickerSwatchQuickClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string hex)
            SyncPickerControls(HudEditorService.ParseRgb(hex, Colors.White));
    }

    private void OnCloseHudColorPicker(object sender, RoutedEventArgs e) => OverlayHudColorPicker.Visibility = Visibility.Collapsed;

    private void OnApplyHudColorPicker(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_activeColorKey))
        {
            SetHudColorByKey(_activeColorKey, TxtPickerHex.Text);
            ApplyHudStateToControls();
        }
        OverlayHudColorPicker.Visibility = Visibility.Collapsed;
    }

    private void OnSaveHudUiClick(object sender, RoutedEventArgs e)
    {
        HudEditorService.SaveIni(_config.GameDir, _hud);
        string statusMsg = "Настройки цветов и геометрии HUD записаны в InterfaceEditor.ini.";

        if (!string.IsNullOrWhiteSpace(_pendingFistImgPath) && _pendingFistPreview != null)
        {
            var (ok, msg) = TxdFistManager.PatchFistInGameDir(_config.GameDir, _pendingFistPreview);
            statusMsg = ok
                ? $"HUD сохранён + {msg}"
                : $"Цвета сохранены, но кулак: {msg}";
            if (ok)
            {
                _pendingFistImgPath = "";
                _hud.HasOriginalFistBackup = true;
                BtnRestoreFist.IsEnabled = true;
                TxtFistStatus.Text = "Вшит в models\\hud.txd (256×256)";
            }
        }
        TxtHudSupportStatus.Text = statusMsg;
        SetStatus(statusMsg);
    }
}
