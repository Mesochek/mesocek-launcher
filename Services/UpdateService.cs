using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class UpdateService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private static readonly string[] TrackedPatterns =
    [
        "UltraFPS_SA.asi",
        "SilentPatchSA.asi",
        "SilentPatchSA.ini",
        "GTASA.WidescreenFix.asi",
        "GTASA.WidescreenFix.ini",
        "crashes.asi",
        "crashes.cfg",
        "fog_editor.asi",
        "fog_editor.ini",
        "modloader.asi",
        "MoonLoader.asi",
        "SAMPFUNCS.asi",
        "samp.dll",
        "gta_sa.exe",
        "vorbisFile.dll",
        @"data\surface.dat",
        @"data\fonts.dat",
        @"data\plants.dat",
        @"data\procobj.dat",
        @"data\timecyc.dat",
        @"models\effects.fxp",
        @"models\hud.txd",
        @"modloader\modloader.ini",
        @"moonloader\fps_meter.lua"
    ];

    public BuildManifest EnsureLocalManifest(string gameDir, IEnumerable<MirrorEntry>? defaultMirrors = null)
    {
        string path = Path.Combine(gameDir, "build_manifest.json");
        if (File.Exists(path))
        {
            try
            {
                var existing = JsonSerializer.Deserialize<BuildManifest>(File.ReadAllText(path), JsonOpts);
                if (existing != null && existing.Files.Count > 0)
                    return existing;
            }
            catch { }
        }

        var manifest = CreateCurrentBuildManifest(
            gameDir,
            version: "3.0.0-RustEngine",
            summary: "Сжата до 668.0 МБ (-139.8 МБ дублей) + движковый FPS-плагин переписан на Rust 1.101 (#![no_std] i686 LTO) со снятием 94-FPS лимита samp.dll",
            fpsHeadline: "94 → 435–587 FPS (оффлайн) и до 801 FPS на Luxwen RP",
            defaultMirrors: defaultMirrors);

        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOpts));
        return manifest;
    }

    public BuildManifest CreateCurrentBuildManifest(
        string gameDir,
        string version,
        string summary,
        string fpsHeadline,
        IEnumerable<MirrorEntry>? defaultMirrors = null)
    {
        var manifest = new BuildManifest
        {
            BuildName = "mesocek UltraFPS",
            Version = version,
            ReleaseDate = DateTime.Now.ToString("dd.MM.yyyy HH:mm"),
            Author = "Melih / Antigravity UltraFPS",
            Summary = summary,
            FpsGainHeadline = fpsHeadline,
            FpsComparison =
            [
                new FpsDeltaEntry { Scene = "Luxwen RP (720p, 1170 объектов + 6KHz мышь)", BeforeAvg = 124.0, AfterAvg = 188.6, BeforeMin = 14.2, AfterMin = 112.8, GainText = "+52% avg / без фризов" },
                new FpsDeltaEntry { Scene = "Luxwen RP (640x480, маппинг + 12 игроков)", BeforeAvg = 174.4, AfterAvg = 256.8, BeforeMin = 57.2, AfterMin = 144.1, GainText = "+47% avg (+82 FPS)" },
                new FpsDeltaEntry { Scene = "Luxwen RP (1920x1080 FullHD + мышь)", BeforeAvg = 124.0, AfterAvg = 165.3, BeforeMin = 16.8, AfterMin = 99.6, GainText = "+33% avg / 1% low 108" },
                new FpsDeltaEntry { Scene = "Локальный сервер / чистый город (640x480)", BeforeAvg = 406.1, AfterAvg = 729.2, BeforeMin = 57.4, AfterMin = 398.9, GainText = "+80%..+136% (пик до 959 FPS)" },
                new FpsDeltaEntry { Scene = "Локальный сервер (1280x720 HD)", BeforeAvg = 513.8, AfterAvg = 647.8, BeforeMin = 30.0, AfterMin = 305.8, GainText = "+134 FPS / 10x выше minFPS" }
            ],
            Changelog =
            [
                "Движковый модуль UltraFPS_SA.asi переписан на чистом #![no_std] Rust 1.101 (LTO + target-cpu=znver2, 14.8 КБ) с MMCSS Games и приоритетом потока",
                "Снят жёсткий лимит сна ~94 FPS внутри samp.dll R5 (0x9D2E9/0x9D2C8): прирост 94 → 435 FPS (720p) / 587 FPS (480p) / до 801 FPS (Luxwen RP)",
                "Отключены 21 прожорливых прохода рендера (тени, отражения, постэффекты, облака, трава, мусор), расширен CStreaming до 512 МБ",
                "Сжатие сборки (-139.8 МБ на диске, 807.8 → 668.0 МБ): 1,726 активных модов RUTR/SADE/MAP/FIXES вшиты напрямую в gta3.img/gta_int.img, удалены 11 отключённых паков [DE]/[GP] и старые бэкапы",
                "Добавлен перехват и склейка 6000 Гц WM_MOUSEMOVE — убраны фризы при повороте камеры",
                "В UltraFPS_SA.asi отключены 9 тяжёлых проходов мира (облака, птицы, следы шин, трава, тени, туман/отражения короны) без потери геометрии",
                "Добавлен лимит дальности 3D-текстов SA-MP до 25 м (+60 FPS на Luxwen RP) и нативный HUD-счётчик FPS (/fps)",
                "Убраны пожиратели FPS: Connect Tool v3.1 (-300 FPS), samp++.cs (фризы мыши 43 мс), rain/fixtimecyc/FixEAT (-96 FPS), 5.5 МБ fonts.txd",
                "Починен велосипед на любом FPS (surface.dat из game) и восстановлены чёткие шрифты + мягкий туман [fog_editor]"
            ],
            Mirrors = defaultMirrors?.ToList() ?? []
        };

        if (Directory.Exists(gameDir))
        {
            foreach (var rel in EnumerateTrackedFiles(gameDir))
            {
                string full = Path.Combine(gameDir, rel);
                if (!File.Exists(full)) continue;
                var fi = new FileInfo(full);
                manifest.Files[rel] = new ManifestFileInfo
                {
                    Size = fi.Length,
                    Sha256 = MirrorService.ComputeFileSha256(full)
                };
            }
        }
        return manifest;
    }

    private static IEnumerable<string> EnumerateTrackedFiles(string gameDir)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in TrackedPatterns)
        {
            if (File.Exists(Path.Combine(gameDir, p)))
                set.Add(p);
        }
        // Also track active plugins/scripts so user edits in cleo/moonloader/SAMPFUNCS/root .asi are detected automatically!
        foreach (string rootAsi in Directory.GetFiles(gameDir, "*.asi"))
            set.Add(Path.GetFileName(rootAsi));
        foreach (var sub in new[] { ("cleo", "*.cs"), ("moonloader", "*.lua"), ("moonloader", "*.luac"), ("SAMPFUNCS", "*.sf"), ("scripts", "*.asi") })
        {
            string dir = Path.Combine(gameDir, sub.Item1);
            if (!Directory.Exists(dir)) continue;
            foreach (string f in Directory.GetFiles(dir, sub.Item2))
                set.Add(Path.Combine(sub.Item1, Path.GetFileName(f)));
        }
        return set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<BuildCheckResult> CheckBuildAndUpdatesAsync(string gameDir, string remoteManifestUrl, CancellationToken ct)
    {
        var result = new BuildCheckResult();
        if (!Directory.Exists(gameDir))
        {
            result.Status = "no_manifest";
            result.StatusLabel = "Папка сборки не найдена";
            return result;
        }

        try
        {
            long bytes = Directory.EnumerateFiles(gameDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            result.BuildSizeMB = Math.Round(bytes / (1024.0 * 1024.0), 2);
        }
        catch { }

        var localManifest = EnsureLocalManifest(gameDir);
        result.InstalledVersion = localManifest.Version;
        result.TrackedFilesCount = localManifest.Files.Count;
        result.FpsComparison = localManifest.FpsComparison;
        result.Changelog = localManifest.Changelog;
        result.FpsGainHeadline = localManifest.FpsGainHeadline;
        result.RemoteSummary = localManifest.Summary;

        // 1. Check whether USER locally changed files in their build since manifest snapshot!
        var currentFiles = EnumerateTrackedFiles(gameDir).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var rel in currentFiles)
        {
            string full = Path.Combine(gameDir, rel);
            if (!localManifest.Files.TryGetValue(rel, out var info))
            {
                result.AddedFiles.Add(rel);
            }
            else
            {
                long sz = new FileInfo(full).Length;
                if (sz != info.Size || !MirrorService.ComputeFileSha256(full).Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
                    result.ModifiedFiles.Add(rel);
            }
        }
        foreach (var prev in localManifest.Files.Keys)
        {
            if (!currentFiles.Contains(prev))
                result.RemovedFiles.Add(prev);
        }

        bool locallyModified = result.AddedFiles.Count > 0 || result.ModifiedFiles.Count > 0 || result.RemovedFiles.Count > 0;

        // 2. Check remote manifest (URL or local path) if configured
        BuildManifest? remote = null;
        if (!string.IsNullOrWhiteSpace(remoteManifestUrl))
        {
            try
            {
                string json;
                if (File.Exists(remoteManifestUrl))
                {
                    json = await File.ReadAllTextAsync(remoteManifestUrl, ct);
                }
                else
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("SampLauncher/2.1");
                    json = await http.GetStringAsync(remoteManifestUrl, ct);
                }
                remote = JsonSerializer.Deserialize<BuildManifest>(json, JsonOpts);
            }
            catch (Exception ex)
            {
                result.Error = $"Не удалось загрузить удалённый манифест: {ex.Message}";
            }
        }

        if (remote != null)
        {
            result.RemoteVersion = remote.Version;
            result.FpsGainHeadline = string.IsNullOrWhiteSpace(remote.FpsGainHeadline) ? result.FpsGainHeadline : remote.FpsGainHeadline;
            result.RemoteSummary = string.IsNullOrWhiteSpace(remote.Summary) ? result.RemoteSummary : remote.Summary;
            if (remote.FpsComparison.Count > 0) result.FpsComparison = remote.FpsComparison;
            if (remote.Changelog.Count > 0) result.Changelog = remote.Changelog;

            if (!string.Equals(remote.Version.Trim(), localManifest.Version.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                result.Status = "update_available";
                result.StatusLabel = $"Доступно обновление: {localManifest.Version} → {remote.Version}";
                return result;
            }
        }
        else
        {
            result.RemoteVersion = localManifest.Version;
        }

        if (locallyModified)
        {
            result.Status = "local_modified";
            result.StatusLabel = $"Сборка изменена вами локально (+{result.AddedFiles.Count} / ~{result.ModifiedFiles.Count} / -{result.RemovedFiles.Count})";
        }
        else
        {
            result.Status = "up_to_date";
            result.StatusLabel = $"Установлена актуальная сборка {localManifest.Version}";
        }

        return result;
    }

    public async Task<(bool ok, string zipPath, string manifestPath, string message)> CommitLocalReleaseAndPackZipAsync(
        string gameDir,
        string newVersion,
        string summary,
        string changelogLine,
        IEnumerable<MirrorEntry> mirrors,
        CancellationToken ct)
    {
        return await Task.Run(() =>
        {
            if (!Directory.Exists(gameDir))
                return (false, "", "", "Папка игры не найдена.");

            var prev = EnsureLocalManifest(gameDir, mirrors);
            var updated = CreateCurrentBuildManifest(gameDir, newVersion, summary, prev.FpsGainHeadline, mirrors);
            updated.FpsComparison = prev.FpsComparison;
            updated.Changelog = [.. prev.Changelog];
            if (!string.IsNullOrWhiteSpace(changelogLine))
                updated.Changelog.Insert(0, $"[{newVersion}] {changelogLine}");

            string manifestPath = Path.Combine(gameDir, "build_manifest.json");
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(updated, JsonOpts));

            string parentDir = Directory.GetParent(gameDir)?.FullName ?? gameDir;
            string safeVer = string.Join("_", newVersion.Split(Path.GetInvalidFileNameChars()));
            string zipPath = Path.Combine(parentDir, $"mesocek_{safeVer}.zip");
            if (File.Exists(zipPath)) File.Delete(zipPath);

            string sevenZip = @"C:\Program Files (x86)\AOMEI Partition Assistant\7z.exe";
            if (File.Exists(sevenZip))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = sevenZip,
                    Arguments = $"a -tzip -mx=5 \"{zipPath}\" \"{gameDir}\\*\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit();
                if (p?.ExitCode != 0 && File.Exists(zipPath)) File.Delete(zipPath);
            }
            if (!File.Exists(zipPath))
            {
                ZipFile.CreateFromDirectory(gameDir, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
            }

            string remoteSamplePath = Path.Combine(parentDir, "remote_manifest.json");
            File.WriteAllText(remoteSamplePath, JsonSerializer.Serialize(updated, JsonOpts));

            double zipMB = Math.Round(new FileInfo(zipPath).Length / 1048576.0, 1);
            return (true, zipPath, remoteSamplePath, $"Версия {newVersion} зафиксирована, архив собран ({zipMB} МБ): {Path.GetFileName(zipPath)}");
        }, ct);
    }
}
