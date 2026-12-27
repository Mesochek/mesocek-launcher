using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class MirrorService
{
    private readonly HttpClient _http;

    public MirrorService()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) SampLauncher/2.1");
    }

    public async Task<(bool ok, string directUrl, string error)> ResolveDownloadUrlAsync(MirrorEntry mirror, CancellationToken ct)
    {
        string url = mirror.Url.Trim();
        if (string.IsNullOrWhiteSpace(url))
            return (false, "", "Ссылка не указана");

        try
        {
            string prov = DetectProvider(mirror.Provider, url);
            return prov switch
            {
                "yandex" => await ResolveYandexDiskAsync(url, ct),
                "mailru" => await ResolveMailRuAsync(url, ct),
                "gdrive" => await ResolveGoogleDriveAsync(url, ct),
                _ => (true, url, "")
            };
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }

    private static string DetectProvider(string declared, string url)
    {
        string u = url.ToLowerInvariant();
        if (u.Contains("disk.yandex.") || u.Contains("yadi.sk")) return "yandex";
        if (u.Contains("cloud.mail.ru")) return "mailru";
        if (u.Contains("drive.google.com") || u.Contains("drive.usercontent.google.com")) return "gdrive";
        return string.IsNullOrWhiteSpace(declared) ? "http" : declared.ToLowerInvariant();
    }

    private async Task<(bool, string, string)> ResolveYandexDiskAsync(string publicUrl, CancellationToken ct)
    {
        string api = $"https://cloud-api.yandex.net/v1/disk/public/resources/download?public_key={Uri.EscapeDataString(publicUrl)}";
        using var resp = await _http.GetAsync(api, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            return (false, "", $"Яндекс.Диск API {(int)resp.StatusCode}");

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("href", out var hrefProp))
        {
            string? href = hrefProp.GetString();
            if (!string.IsNullOrWhiteSpace(href))
                return (true, href, "");
        }
        return (false, "", "Яндекс.Диск не вернул прямую ссылку href");
    }

    private async Task<(bool, string, string)> ResolveMailRuAsync(string publicUrl, CancellationToken ct)
    {
        var mWeb = Regex.Match(publicUrl, @"cloud\.mail\.ru/public/([^?\s#]+)", RegexOptions.IgnoreCase);
        if (!mWeb.Success)
            return (false, "", "Некорректная ссылка cloud.mail.ru/public/...");
        string weblink = mWeb.Groups[1].Value.Trim('/');

        using var resp = await _http.GetAsync(publicUrl, ct);
        string html = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            return (false, "", $"Mail.ru HTTP {(int)resp.StatusCode}");

        // Parse Mail.ru dispatcher weblink_get CDN base URL
        var m = Regex.Match(html, "\"weblink_get\"\\s*:\\s*\\[\\s*\\{[^}]*?\"url\"\\s*:\\s*\"(https:[^\"]+)\"", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            string baseUrl = m.Groups[1].Value.Replace("\\/", "/").TrimEnd('/');
            return (true, $"{baseUrl}/{weblink}", "");
        }

        // Fallback: API dispatcher
        using var dispResp = await _http.GetAsync("https://cloud.mail.ru/api/v2/dispatcher", ct);
        if (dispResp.IsSuccessStatusCode)
        {
            string dJson = await dispResp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(dJson);
            if (doc.RootElement.TryGetProperty("body", out var bodyEl) &&
                bodyEl.TryGetProperty("weblink_get", out var wg) &&
                wg.GetArrayLength() > 0 &&
                wg[0].TryGetProperty("url", out var urlEl))
            {
                string? cdn = urlEl.GetString();
                if (!string.IsNullOrWhiteSpace(cdn))
                    return (true, $"{cdn.TrimEnd('/')}/{weblink}", "");
            }
        }
        return (false, "", "Не удалось извлечь CDN Mail.ru");
    }

    private async Task<(bool, string, string)> ResolveGoogleDriveAsync(string urlOrId, CancellationToken ct)
    {
        string id = ExtractGoogleDriveId(urlOrId);
        if (string.IsNullOrEmpty(id))
            return (false, "", "Не найден Google Drive File ID");

        string direct = $"https://drive.usercontent.google.com/download?id={id}&export=download&confirm=t";
        using var req = new HttpRequestMessage(HttpMethod.Get, direct);
        req.Headers.Range = new RangeHeaderValue(0, 1023);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        string finalUri = resp.RequestMessage?.RequestUri?.ToString() ?? direct;

        if (finalUri.Contains("accounts.google.com", StringComparison.OrdinalIgnoreCase))
            return (false, "", "Google Drive: файл приватный (нужен доступ 'Все, у кого есть ссылка')");

        string? ctType = resp.Content.Headers.ContentType?.MediaType;
        if (ctType != null && ctType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            string html = await resp.Content.ReadAsStringAsync(ct);
            var mUuid = Regex.Match(html, "name=\"uuid\"\\s+value=\"([^\"]+)\"");
            var mConf = Regex.Match(html, "name=\"confirm\"\\s+value=\"([^\"]+)\"");
            if (mUuid.Success)
            {
                string conf = mConf.Success ? mConf.Groups[1].Value : "t";
                return (true, $"https://drive.usercontent.google.com/download?id={id}&export=download&confirm={conf}&uuid={mUuid.Groups[1].Value}", "");
            }
            if (html.Contains("Sign in", StringComparison.OrdinalIgnoreCase) || html.Contains("Войти", StringComparison.OrdinalIgnoreCase))
                return (false, "", "Google Drive: файл закрыт для публичного скачивания");
        }
        return (true, direct, "");
    }

    public static string ExtractGoogleDriveId(string input)
    {
        var m1 = Regex.Match(input, @"/file/d/([a-zA-Z0-9_-]{15,})");
        if (m1.Success) return m1.Groups[1].Value;
        var m2 = Regex.Match(input, @"[?&]id=([a-zA-Z0-9_-]{15,})");
        if (m2.Success) return m2.Groups[1].Value;
        if (Regex.IsMatch(input.Trim(), @"^[a-zA-Z0-9_-]{20,60}$")) return input.Trim();
        return "";
    }

    public async Task<List<MirrorProbeResult>> RaceMirrorsAsync(IEnumerable<MirrorEntry> mirrors, CancellationToken ct)
    {
        var list = mirrors.Where(m => m.Enabled && !string.IsNullOrWhiteSpace(m.Url)).ToList();
        var tasks = list.Select(m => ProbeSingleMirrorAsync(m, ct)).ToArray();
        var results = (await Task.WhenAll(tasks)).ToList();

        var winner = results
            .Where(r => r.IsAlive)
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.PingMs)
            .FirstOrDefault();

        if (winner != null)
            winner.IsWinner = true;

        return results.OrderByDescending(r => r.IsWinner).ThenByDescending(r => r.IsAlive).ThenByDescending(r => r.SpeedMBps).ToList();
    }

    private async Task<MirrorProbeResult> ProbeSingleMirrorAsync(MirrorEntry mirror, CancellationToken ct)
    {
        var res = new MirrorProbeResult
        {
            Id = mirror.Id,
            Name = mirror.Name,
            Provider = DetectProvider(mirror.Provider, mirror.Url),
            SourceUrl = mirror.Url
        };

        var swResolve = Stopwatch.StartNew();
        var (ok, directUrl, err) = await ResolveDownloadUrlAsync(mirror, ct);
        swResolve.Stop();
        res.ResolveMs = (int)swResolve.ElapsedMilliseconds;

        if (!ok || string.IsNullOrWhiteSpace(directUrl))
        {
            res.Status = string.IsNullOrEmpty(err) ? "Ошибка ссылки" : err;
            return res;
        }

        res.ResolvedUrl = directUrl;
        if (!Uri.TryCreate(directUrl, UriKind.Absolute, out var uri))
        {
            res.Status = "Неверный URL";
            return res;
        }
        res.Host = uri.Host;

        // 1. Measure real TCP latency (PingMs) to resolved CDN host
        res.PingMs = await MeasureTcpPingMsAsync(uri.Host, uri.Port > 0 ? uri.Port : (uri.Scheme == "https" ? 443 : 80), ct);

        // 2. Measure download speed via 512 KB timed range probe (max 3s)
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, directUrl);
            req.Headers.Range = new RangeHeaderValue(0, 524287); // 512 KB probe
            using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            probeCts.CancelAfter(TimeSpan.FromSeconds(4));

            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, probeCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                res.Status = $"HTTP {(int)resp.StatusCode}";
                return res;
            }

            string? ctype = resp.Content.Headers.ContentType?.MediaType;
            if (ctype != null && ctype.Contains("text/html", StringComparison.OrdinalIgnoreCase))
            {
                res.Status = "HTML вместо архива (проверьте доступ)";
                return res;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(probeCts.Token);
            byte[] buf = new byte[32768];
            long totalRead = 0;
            var swDl = Stopwatch.StartNew();
            while (totalRead < 524288 && swDl.Elapsed.TotalSeconds < 2.8)
            {
                int r = await stream.ReadAsync(buf, probeCts.Token);
                if (r <= 0) break;
                totalRead += r;
            }
            swDl.Stop();

            res.BytesProbed = totalRead;
            double sec = Math.Max(0.02, swDl.Elapsed.TotalSeconds);
            res.SpeedMBps = Math.Round((totalRead / (1024.0 * 1024.0)) / sec, 2);
            res.IsAlive = totalRead > 0;
            // Prioritize speed while rewarding lower ping
            res.Score = res.SpeedMBps * 100.0 - Math.Max(0, res.PingMs) * 0.08;
            res.Status = res.IsAlive ? "Готово к загрузке" : "Пустой ответ";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            res.Status = "Таймаут канала";
        }
        catch (Exception ex)
        {
            res.Status = ex.Message;
        }

        return res;
    }

    private static async Task<int> MeasureTcpPingMsAsync(string host, int port, CancellationToken ct)
    {
        int best = int.MaxValue;
        for (int i = 0; i < 2; i++)
        {
            try
            {
                using var tcp = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(2000);
                var sw = Stopwatch.StartNew();
                await tcp.ConnectAsync(host, port, cts.Token);
                sw.Stop();
                int ms = Math.Max(1, (int)sw.ElapsedMilliseconds);
                if (ms < best) best = ms;
            }
            catch { }
        }
        return best == int.MaxValue ? -1 : best;
    }

    public async Task<(bool ok, string message)> DownloadAndInstallZipAsync(
        IReadOnlyList<MirrorProbeResult> orderedMirrors,
        string targetGameDir,
        string? expectedSha256,
        Action<double, double, string> onProgress,
        CancellationToken ct)
    {
        var alive = orderedMirrors.Where(m => m.IsAlive && !string.IsNullOrWhiteSpace(m.ResolvedUrl)).ToList();
        if (alive.Count == 0)
            return (false, "Нет доступных зеркал для загрузки.");

        string tempZip = Path.Combine(Path.GetTempPath(), $"samp_update_{Guid.NewGuid():N}.zip");
        try
        {
            foreach (var mirror in alive)
            {
                try
                {
                    onProgress(0, mirror.SpeedMBps, $"Подключение к {mirror.Name} ({mirror.Host}, {mirror.PingMs} мс)...");
                    using var dlClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true })
                    {
                        Timeout = TimeSpan.FromMinutes(30)
                    };
                    dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 SampLauncher/2.1");

                    using var resp = await dlClient.GetAsync(mirror.ResolvedUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? -1;

                    await using (var src = await resp.Content.ReadAsStreamAsync(ct))
                    await using (var dst = File.Create(tempZip))
                    {
                        byte[] buf = new byte[65536];
                        long readTotal = 0;
                        var sw = Stopwatch.StartNew();
                        long lastTickBytes = 0;
                        double lastTickSec = 0;

                        while (true)
                        {
                            int n = await src.ReadAsync(buf, ct);
                            if (n <= 0) break;
                            await dst.WriteAsync(buf.AsMemory(0, n), ct);
                            readTotal += n;

                            double nowSec = sw.Elapsed.TotalSeconds;
                            if (nowSec - lastTickSec >= 0.25 || readTotal == total)
                            {
                                double instSpeed = (readTotal - lastTickBytes) / Math.Max(0.05, nowSec - lastTickSec) / (1024.0 * 1024.0);
                                lastTickBytes = readTotal;
                                lastTickSec = nowSec;
                                double pct = total > 0 ? (readTotal * 100.0 / total) : 0;
                                string mbText = total > 0
                                    ? $"{readTotal / 1048576.0:F1} / {total / 1048576.0:F1} МБ"
                                    : $"{readTotal / 1048576.0:F1} МБ";
                                onProgress(pct, Math.Round(instSpeed, 2), $"[{mirror.Name}] {mbText} ({instSpeed:F1} МБ/с)");
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(expectedSha256))
                    {
                        onProgress(99, 0, "Проверка SHA-256 целостности архива...");
                        string actual = ComputeFileSha256(tempZip);
                        if (!actual.Equals(expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"SHA-256 не совпал ({actual} != {expectedSha256})");
                    }

                    onProgress(99, 0, "Распаковка обновления в папку игры...");
                    Directory.CreateDirectory(targetGameDir);
                    ZipFile.ExtractToDirectory(tempZip, targetGameDir, overwriteFiles: true);
                    onProgress(100, 0, $"Установлено с зеркала {mirror.Name}!");
                    return (true, $"Сборка успешно загружена и распакована с {mirror.Name} ({mirror.PingMs} мс, тест {mirror.SpeedMBps:F2} МБ/с).");
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    onProgress(0, 0, $"Сбой {mirror.Name}: {ex.Message}. Переключаюсь на следующее зеркало...");
                }
            }
            return (false, "Ни одно из зеркал не завершило загрузку.");
        }
        finally
        {
            if (File.Exists(tempZip))
            {
                try { File.Delete(tempZip); } catch { }
            }
        }
    }

    public static string ComputeFileSha256(string path)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexStringLower(sha.ComputeHash(fs));
    }
}

