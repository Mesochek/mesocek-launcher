using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class LauncherSelfUpdateService
{
    public const string DefaultRepo = "Mesochek/mesocek-launcher";
    public const string CurrentLauncherVersion = "0.5.0";

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"mesocek-launcher/{CurrentLauncherVersion}");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static (Version Ver, bool IsPre) ParseSemVer(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return (new Version(0, 0, 0), false);
        var m = Regex.Match(tag, @"(\d+)\.(\d+)(?:\.(\d+))?");
        if (!m.Success) return (new Version(0, 0, 0), false);
        int maj = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int min = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        int pat = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        bool isPre = tag.Contains('-', StringComparison.Ordinal) || tag.Contains("beta", StringComparison.OrdinalIgnoreCase);
        return (new Version(maj, min, pat), isPre);
    }

    public static bool IsNewerVersion(string remoteTag, string localVer)
    {
        var (rv, rPre) = ParseSemVer(remoteTag);
        var (lv, lPre) = ParseSemVer(localVer);
        if (rv != lv) return rv > lv;
        return lPre && !rPre;
    }

    public string GetRunningVersion()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plus = info.IndexOf('+');
            return plus > 0 ? info[..plus] : info;
        }
        return CurrentLauncherVersion;
    }

    public async Task<LauncherUpdateCheckResult> CheckGitHubReleaseAsync(string repoSlug, CancellationToken ct)
    {
        string repo = string.IsNullOrWhiteSpace(repoSlug) ? DefaultRepo : repoSlug.Trim().Trim('/');
        if (repo.Contains("github.com/", StringComparison.OrdinalIgnoreCase))
        {
            var idx = repo.IndexOf("github.com/", StringComparison.OrdinalIgnoreCase);
            repo = repo[(idx + 11)..].Trim('/');
            var parts = repo.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2) repo = $"{parts[0]}/{parts[1]}";
        }

        string currentVer = GetRunningVersion();
        var res = new LauncherUpdateCheckResult
        {
            CurrentVersion = currentVer,
            HtmlUrl = $"https://github.com/{repo}"
        };

        try
        {
            using var http = CreateClient();
            string? json = null;
            using (var resp = await http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest", ct))
            {
                if (resp.IsSuccessStatusCode)
                    json = await resp.Content.ReadAsStringAsync(ct);
            }

            // Fallback to /releases list so beta pre-releases (e.g. v0.1.0-beta) are detected cleanly
            if (json == null)
            {
                using var relListResp = await http.GetAsync($"https://api.github.com/repos/{repo}/releases?per_page=1", ct);
                if (relListResp.IsSuccessStatusCode)
                {
                    string arrJson = await relListResp.Content.ReadAsStringAsync(ct);
                    using var arrDoc = JsonDocument.Parse(arrJson);
                    if (arrDoc.RootElement.ValueKind == JsonValueKind.Array && arrDoc.RootElement.GetArrayLength() > 0)
                        json = arrDoc.RootElement[0].GetRawText();
                }
            }

            if (json == null)
            {
                using var repoResp = await http.GetAsync($"https://api.github.com/repos/{repo}", ct);
                if (repoResp.IsSuccessStatusCode)
                {
                    res.RepoReachable = true;
                    res.LatestVersion = currentVer;
                    res.StatusText = $"Репозиторий {repo} подключён (опубликованных релизов пока нет, установлена v{currentVer}).";
                    return res;
                }
                res.StatusText = $"Репозиторий github.com/{repo} не найден или пока приватный/пустой.";
                return res;
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tn) ? (tn.GetString() ?? "") : "";
            string title = root.TryGetProperty("name", out var nm) ? (nm.GetString() ?? tag) : tag;
            string body = root.TryGetProperty("body", out var bd) ? (bd.GetString() ?? "") : "";
            string pub = root.TryGetProperty("published_at", out var pa) ? (pa.GetString() ?? "") : "";
            string html = root.TryGetProperty("html_url", out var hu) ? (hu.GetString() ?? res.HtmlUrl) : res.HtmlUrl;

            res.RepoReachable = true;
            res.LatestVersion = tag.TrimStart('v', 'V');
            res.ReleaseTitle = title;
            res.ReleaseNotes = string.IsNullOrWhiteSpace(body) ? "Обновление mesocek Launcher." : body.Trim();
            res.HtmlUrl = html;
            if (DateTime.TryParse(pub, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
                res.PublishedAt = dt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                var candidates = new List<GitHubReleaseAsset>();
                foreach (var a in assetsEl.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var an) ? (an.GetString() ?? "") : "";
                    string url = a.TryGetProperty("browser_download_url", out var du) ? (du.GetString() ?? "") : "";
                    long sz = a.TryGetProperty("size", out var asz) ? asz.GetInt64() : 0;
                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(url))
                        candidates.Add(new GitHubReleaseAsset { Name = name, Size = sz, DownloadUrl = url });
                }
                // Pick launcher-only binary/archive (prefer SampLauncher.exe or non-setup .exe/.zip, never installer Setup.exe or game builds)
                res.BestAsset = candidates.FirstOrDefault(x => x.Name.Equals("SampLauncher.exe", StringComparison.OrdinalIgnoreCase))
                             ?? candidates.FirstOrDefault(x => x.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                                            && !x.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                             ?? candidates.FirstOrDefault(x => x.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            }

            res.UpdateAvailable = IsNewerVersion(tag, currentVer);
            res.StatusText = res.UpdateAvailable
                ? $"Доступно обновление лаунчера на GitHub: v{currentVer} → v{res.LatestVersion}"
                : $"Установлена актуальная версия лаунчера v{currentVer} (GitHub: v{res.LatestVersion})";
        }
        catch (Exception ex)
        {
            res.StatusText = $"Ошибка проверки GitHub: {ex.Message}";
        }

        return res;
    }

    public async Task<(bool ok, string message)> DownloadAndApplyLauncherUpdateAsync(
        GitHubReleaseAsset asset,
        Action<double, string> onProgress,
        CancellationToken ct)
    {
        string appDir = AppDomain.CurrentDomain.BaseDirectory;
        string currentExe = Environment.ProcessPath is { Length: > 0 } ep && ep.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? ep
            : Path.Combine(appDir, "SampLauncher.exe");
        string realAppDir = Path.GetDirectoryName(currentExe) ?? appDir;
        string stageDir = Path.Combine(Path.GetTempPath(), "MesocekLauncherUpdate");
        Directory.CreateDirectory(stageDir);
        string stagedFile = Path.Combine(stageDir, asset.Name);

        try
        {
            onProgress(5, $"Загрузка {asset.Name} с GitHub Releases...");
            using var http = CreateClient();
            http.Timeout = TimeSpan.FromMinutes(3);
            using var resp = await http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? asset.Size;

            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = new FileStream(stagedFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
            {
                byte[] buf = new byte[65536];
                long readTot = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    readTot += n;
                    if (total > 0)
                    {
                        double pct = Math.Clamp(5 + (readTot * 85.0 / total), 5, 90);
                        onProgress(pct, $"Загрузка с GitHub: {readTot / 1048576.0:F1} / {total / 1048576.0:F1} МБ");
                    }
                }
            }

            string newExeSource = stagedFile;
            if (asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                onProgress(92, "Распаковка обновления лаунчера...");
                string extractDir = Path.Combine(stageDir, "unpacked");
                if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                System.IO.Compression.ZipFile.ExtractToDirectory(stagedFile, extractDir, true);
                newExeSource = Directory.GetFiles(extractDir, "SampLauncher.exe", SearchOption.AllDirectories).FirstOrDefault() ?? "";
                if (string.IsNullOrEmpty(newExeSource))
                    return (false, "В архиве релиза не найден SampLauncher.exe");
            }

            bool dirWritable = CanWriteDirectory(realAppDir);
            string batPath = Path.Combine(stageDir, "apply_update.cmd");
            int pid = Environment.ProcessId;
            string bat = $@"@echo off
chcp 65001 >nul
:waitloop
tasklist /FI ""PID eq {pid}"" 2>nul | find ""{pid}"" >nul
if not errorlevel 1 (
    timeout /t 1 /nobreak >nul
    goto waitloop
)
set /a tries=0
:copyloop
copy /Y ""{newExeSource}"" ""{currentExe}"" >nul 2>&1
if errorlevel 1 (
    set /a tries+=1
    if %tries% LSS 10 (
        timeout /t 1 /nobreak >nul
        goto copyloop
    )
)
start """" ""{currentExe}""
del ""%~f0""
";
            File.WriteAllText(batPath, bat, new System.Text.UTF8Encoding(false));
            onProgress(100, "Перезапуск с новой версией лаунчера...");
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                CreateNoWindow = true,
                WindowStyle = dirWritable ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,
                Verb = dirWritable ? "" : "runas",
                UseShellExecute = !dirWritable
            });
            return (true, "Обновление загружено, лаунчер перезапускается...");
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось обновить лаунчер: {ex.Message}");
        }
    }

    private static bool CanWriteDirectory(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, $".upd_probe_{Guid.NewGuid():N}");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

