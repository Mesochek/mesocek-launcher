namespace SampLauncher.Models;

public sealed class ServerEntry
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 7777;
    public bool IsOnline { get; set; }
    public int Players { get; set; }
    public int MaxPlayers { get; set; }
    public string Hostname { get; set; } = "";
    public string GameMode { get; set; } = "";
    public string Language { get; set; } = "";
    public int PingMs { get; set; } = -1;
    public bool IsPinned { get; set; }
    public int PinOrder { get; set; }
    public long LastPlayedTicks { get; set; }
}

public sealed class MirrorEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Provider { get; set; } = "http";
    public string Url { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

public sealed class MirrorProbeResult
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Provider { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string ResolvedUrl { get; set; } = "";
    public string Host { get; set; } = "";
    public int ResolveMs { get; set; } = -1;
    public int PingMs { get; set; } = -1;
    public double SpeedMBps { get; set; }
    public long BytesProbed { get; set; }
    public string Status { get; set; } = "Ожидание";
    public bool IsAlive { get; set; }
    public bool IsWinner { get; set; }
    public double Score { get; set; }
}

public sealed class FpsDeltaEntry
{
    public string Scene { get; set; } = "";
    public double BeforeAvg { get; set; }
    public double AfterAvg { get; set; }
    public double BeforeMin { get; set; }
    public double AfterMin { get; set; }
    public string GainText { get; set; } = "";
}

public sealed class ManifestFileInfo
{
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
}

public sealed class BuildManifest
{
    public string BuildName { get; set; } = "mesocek UltraFPS";
    public string Version { get; set; } = "3.0.0-RustEngine";
    public string ReleaseDate { get; set; } = "";
    public string Author { get; set; } = "";
    public string Summary { get; set; } = "";
    public string FpsGainHeadline { get; set; } = "";
    public List<FpsDeltaEntry> FpsComparison { get; set; } = [];
    public List<string> Changelog { get; set; } = [];
    public List<MirrorEntry> Mirrors { get; set; } = [];
    public Dictionary<string, ManifestFileInfo> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class BuildCheckResult
{
    public string Status { get; set; } = "unknown";
    public string StatusLabel { get; set; } = "";
    public string InstalledVersion { get; set; } = "Неизвестно";
    public string RemoteVersion { get; set; } = "—";
    public string FpsGainHeadline { get; set; } = "";
    public string RemoteSummary { get; set; } = "";
    public List<FpsDeltaEntry> FpsComparison { get; set; } = [];
    public List<string> Changelog { get; set; } = [];
    public List<string> AddedFiles { get; set; } = [];
    public List<string> ModifiedFiles { get; set; } = [];
    public List<string> RemovedFiles { get; set; } = [];
    public int TrackedFilesCount { get; set; }
    public double BuildSizeMB { get; set; }
    public string Error { get; set; } = "";
}

public sealed class HardwareReport
{
    public string CpuName { get; set; } = "";
    public int CpuCores { get; set; }
    public int CpuThreads { get; set; }
    public int CpuMaxMhz { get; set; }
    public string GpuName { get; set; } = "";
    public long GpuVramMB { get; set; }
    public bool GpuIsIntegrated { get; set; }
    public string GpuDriver { get; set; } = "";
    public double RamTotalGB { get; set; }
    public int RamSpeedMhz { get; set; }
    public int RamDimmsUsed { get; set; }
    public int RamChannels { get; set; }
    public string DiskModel { get; set; } = "";
    public bool DiskIsSsd { get; set; }
    public string PowerPlan { get; set; } = "";
    public bool GameDvrEnabled { get; set; }
    public string OsName { get; set; } = "";
    public string DisplayInfo { get; set; } = "";
}

public sealed class PcMicroBenchResult
{
    public double CpuSingleScore { get; set; }
    public double CpuMultiScore { get; set; }
    public double RamBandwidthGBps { get; set; }
    public double DurationSec { get; set; }
    public string Timestamp { get; set; } = "";
}

public sealed class GameBenchResult
{
    public int Frames { get; set; }
    public int DurationMs { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double AvgFPS { get; set; }
    public double OnePctLowFPS { get; set; }
    public double MinFPS { get; set; }
    public double MaxFrameMs { get; set; }
    public string SceneLabel { get; set; } = "";
    public string Timestamp { get; set; } = "";
}

public sealed class BottleneckDiagnosis
{
    public string PrimaryBottleneck { get; set; } = "";
    public string Severity { get; set; } = "ok";
    public string VerdictTitle { get; set; } = "";
    public string VerdictSummary { get; set; } = "";
    public int CpuTierScore { get; set; }
    public int GpuTierScore { get; set; }
    public int RamTierScore { get; set; }
    public List<string> Findings { get; set; } = [];
    public List<string> Recommendations { get; set; } = [];
    public double? ScalingRatio640ToHd { get; set; }
}

public sealed class VideoModeOption
{
    public int Index { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string Label => $"{Width}x{Height}";
    public override string ToString() => Label;
}

public sealed class GameSettingsState
{
    public string Nickname { get; set; } = "MeliF_Brooklen";
    public string GameDir { get; set; } = "";
    public bool GameExists { get; set; }
    public double BuildSizeMB { get; set; }

    // Display & Core (gta_sa.set)
    public int VideoMode { get; set; } = 5;
    public string ResolutionLabel { get; set; } = "1280x720";
    public List<VideoModeOption> AvailableModes { get; set; } = [];
    public float DrawDistance { get; set; } = 0.45f;
    public int Brightness { get; set; } = 256;
    public int AntiAliasing { get; set; } = 0; // 0=Off, 1=2x, 2=3x (offset 0xB41)
    public bool Mipmap { get; set; } = true;    // offset 0xB42
    public bool FrameLimiter { get; set; } = false; // offset 0xB35
    public bool Widescreen { get; set; } = false;   // offset 0xB34
    public bool Subtitles { get; set; } = false;    // offset 0xB33
    public int VisualFxQuality { get; set; } = 0;   // offset 0xB2A (0..3)
    public float MouseSensitivity { get; set; } = 0.0025f; // offset 0xB14
    public int SfxVolume { get; set; } = 64;        // offset 0xB1B
    public int RadioVolume { get; set; } = 64;      // offset 0xB1C

    // UltraFPS_SA.ini [FPS]
    public bool ShowFps { get; set; } = true;
    public int LabelMaxDist { get; set; } = 25;
    public bool MultithreadPin { get; set; } = true;
    public bool SamplerCache { get; set; } = true;
    public bool MouseFix { get; set; } = true;
    public bool UncapSamp94 { get; set; } = true;
    public int StreamMemMB { get; set; } = 512;

    // UltraFPS_SA.ini [World]
    public bool WorldShadows { get; set; } = false;
    public bool WorldClouds { get; set; } = false;
    public bool WorldPlants { get; set; } = false;
    public bool WorldPostEffects { get; set; } = false;
    public bool WorldReflections { get; set; } = false;
    public bool WorldBirds { get; set; } = false;
    public bool WorldSkidmarks { get; set; } = false;
    public bool WorldRainStreaks { get; set; } = false;
    public bool WorldFogEffect { get; set; } = false;
    public bool WorldWaterCannons { get; set; } = false;
    public bool WorldMovingThings { get; set; } = false;

    // UltraFPS_SA.ini [Particles]
    public int ParticlesQuality { get; set; } = 0; // 0=Low..3=Ultra
    public bool ParticlesRender { get; set; } = true;
    public bool BloodParticles { get; set; } = true;
    public bool BulletImpacts { get; set; } = true;
    public bool BulletTraces { get; set; } = true;

    // fog_editor.ini
    public float FogDistance { get; set; } = 240.0f;
    public float FogStart { get; set; } = 20.0f;

    // crashes.cfg
    public bool CrashesFlashes { get; set; } = false;
    public bool CrashesHeatHaze { get; set; } = false;
    public bool CrashesVehLighting { get; set; } = false;
    public bool CrashesSpecVeh { get; set; } = false;
    public bool CrashesFixBlackRoads { get; set; } = true;
    public bool CrashesInteriorRefl { get; set; } = false;

    // GTASA.WidescreenFix.ini
    public float WsHudScale { get; set; } = 0.8f;
    public bool WsSmaa { get; set; } = false;
    public bool WsDisableWhiteDot { get; set; } = false;
    public bool WsAltTab { get; set; } = false;

    // CLEO\samp++.ini & fixtimecyc.ini
    public bool ConstTime { get; set; } = true;
    public int GameTime { get; set; } = 12;
    public bool ConstWeather { get; set; } = true;
    public int GameWeather { get; set; } = 11;
    public bool SampPlusNoRadio { get; set; } = false;
    public bool SampPlusHitSound { get; set; } = false;
    public bool SampPlus160Hp { get; set; } = false;
    public float AllAmbient { get; set; } = 0.915f;
    public float ObjAmbient { get; set; } = 0.85f;
}

public sealed class ModEntryInfo
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = ""; // Движок ASI | Скрипты MoonLoader | CLEO / SAMPFUNCS | Отладка
    public string Description { get; set; } = "";
    public string ActivePath { get; set; } = "";
    public string OffPath { get; set; } = "";
    public bool IsEnabled { get; set; }
    public bool IsCore { get; set; }
    public double SizeKB { get; set; }
}

public enum GameLaunchBehavior
{
    CloseOnLaunch = 0,
    SleepAndTrim = 1,
    MinimizeOnly = 2
}

public enum LauncherDesignStyle
{
    Glass = 0,
    Material3 = 1,
    Blur = 2,
    Minimal = 3,
    Win11 = 4,
    WinXP = 5,
    Win7 = 6
}

public enum LauncherTransitionType
{
    Auto = 0,
    Slide = 1,
    PixelGrid = 2,
    Fade = 3,
    None = 4
}

public sealed class LauncherUiSettings
{
    public LauncherDesignStyle DesignStyle { get; set; } = LauncherDesignStyle.Win11;
    public LauncherTransitionType TransitionType { get; set; } = LauncherTransitionType.Auto;
    public string ThemeId { get; set; } = "midnight_blue";
    public string AccentHex { get; set; } = "#3B82F6";
    public string SurfaceBgHex { get; set; } = "#0D1017";
    public string CardBgHex { get; set; } = "#141923";
    public int CornerRadius { get; set; } = 14;
    public double AnimationSpeed { get; set; } = 1.0; // 0.3 (slow) .. 2.5 (fast)
    public bool FirstRunCompleted { get; set; } = false;
    public bool ShowHeaderLogo { get; set; } = true;
    public string CustomLogoPath { get; set; } = "";
    public bool PlayGifLogo { get; set; } = true;
    public GameLaunchBehavior LaunchBehavior { get; set; } = GameLaunchBehavior.CloseOnLaunch;
    public bool PrioritizeGameHigh { get; set; } = true;
    public string GitHubRepo { get; set; } = "Mesochek/mesocek-launcher";
    public string ActivePresetId { get; set; } = "custom";
}

public sealed class GitHubReleaseAsset
{
    public string Name { get; set; } = "";
    public long Size { get; set; }
    public string DownloadUrl { get; set; } = "";
}

public sealed class LauncherUpdateCheckResult
{
    public string CurrentVersion { get; set; } = "0.5.0";
    public string LatestVersion { get; set; } = "—";
    public string ReleaseTitle { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string PublishedAt { get; set; } = "";
    public string HtmlUrl { get; set; } = "https://github.com/Mesochek/mesocek-launcher";
    public bool UpdateAvailable { get; set; }
    public bool RepoReachable { get; set; }
    public string StatusText { get; set; } = "Ожидание проверки GitHub...";
    public GitHubReleaseAsset? BestAsset { get; set; }
}

public sealed class LauncherConfig
{
    public string Nickname { get; set; } = "MeliF_Brooklen";
    public string GameDir { get; set; } = "";
    public string RemoteManifestUrl { get; set; } = "";
    public string SelectedServerKey { get; set; } = "37.230.137.111:7777";
    public string LastPlayedServerKey { get; set; } = "";
    public LauncherUiSettings Ui { get; set; } = new();
    public List<ServerEntry> Servers { get; set; } = [];
    public List<MirrorEntry> Mirrors { get; set; } = [];
    public PcMicroBenchResult? LastPcBench { get; set; }
    public GameBenchResult? LastGameBench640 { get; set; }
    public GameBenchResult? LastGameBenchHd { get; set; }
}
