using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class GameBenchmarkService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private delegate bool EnumChildProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string title);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr hParent, EnumChildProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static bool TryClickDebugLaunchButton()
    {
        IntPtr hw = FindWindow(null, "SA:MP Debug Launcher");
        if (hw == IntPtr.Zero) return false;
        bool clicked = false;
        EnumChildWindows(hw, (ch, _) =>
        {
            var sb = new StringBuilder(128);
            _ = GetWindowText(ch, sb, 128);
            if (sb.ToString().Contains("Launch Debug", StringComparison.OrdinalIgnoreCase))
            {
                SendMessage(ch, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
                clicked = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return clicked;
    }

    public async Task<(bool ok, GameBenchResult? result, string error)> RunSinglePassAsync(
        GameSettingsService settingsSvc,
        GameSettingsState baseSettings,
        int targetVideoMode,
        string sceneLabel,
        bool useLiveServer,
        string? serverHost,
        int serverPort,
        int benchSeconds,
        CancellationToken ct)
    {
        string gameDir = baseSettings.GameDir;
        string setPath = GameSettingsService.GetGtaSetPath();
        string iniPath = Path.Combine(gameDir, "UltraFPS_SA.ini");
        string jsonPath = Path.Combine(gameDir, "UltraFPS_bench_result.json");

        byte[]? origSet = File.Exists(setPath) ? File.ReadAllBytes(setPath) : null;
        string? origIni = File.Exists(iniPath) ? File.ReadAllText(iniPath) : null;

        try
        {
            foreach (var existing in Process.GetProcessesByName("gta_sa"))
            {
                try { existing.Kill(); existing.WaitForExit(2000); } catch { }
            }
            foreach (var existing in Process.GetProcessesByName("samp_debug"))
            {
                try { existing.Kill(); existing.WaitForExit(1000); } catch { }
            }
            if (File.Exists(jsonPath)) File.Delete(jsonPath);

            // Configure VideoMode cleanly in gta_sa.set
            if (origSet != null && origSet.Length > 0xB45)
            {
                byte[] modified = (byte[])origSet.Clone();
                Array.Copy(BitConverter.GetBytes(targetVideoMode), 0, modified, 0xB36, 4);
                modified[0xB41] = 0; // AntiAliasing=0 (offset 0xB41 verified in gta_sa.exe; never clobber 0xB3C HUD!)
                modified[0xB35] = 0; // FrameLimiter=0
                File.WriteAllBytes(setPath, modified);
            }

            File.WriteAllText(iniPath, $"[FPS]\r\nShowFPS={(baseSettings.ShowFps ? 1 : 0)}\r\nLabelMaxDist={baseSettings.LabelMaxDist}\r\nBenchSeconds={Math.Clamp(benchSeconds, 2, 10)}\r\n");

            string sampDebug = Path.Combine(gameDir, "samp_debug.exe");

            if (useLiveServer && !string.IsNullOrWhiteSpace(serverHost))
            {
                settingsSvc.SaveSettings(baseSettings);
                var (launchOk, _, launchMsg) = SampDirectLauncher.Launch(
                    gameDir,
                    baseSettings.Nickname,
                    serverHost,
                    serverPort,
                    prioritizeHigh: true);
                if (!launchOk)
                    return (false, null, launchMsg);
            }
            else
            {
                if (!File.Exists(sampDebug))
                    return (false, null, "samp_debug.exe не найден для оффлайн-бенчмарка");
                Process.Start(new ProcessStartInfo
                {
                    FileName = sampDebug,
                    WorkingDirectory = gameDir,
                    UseShellExecute = true
                });
                for (int i = 0; i < 30 && !ct.IsCancellationRequested; i++)
                {
                    await Task.Delay(250, ct);
                    if (Process.GetProcessesByName("gta_sa").Length > 0)
                        break;
                    TryClickDebugLaunchButton();
                    await Task.Delay(250, ct);
                    if (Process.GetProcessesByName("gta_sa").Length > 0)
                        break;
                }
            }

            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 32 && !ct.IsCancellationRequested)
            {
                if (File.Exists(jsonPath))
                {
                    await Task.Delay(250, ct);
                    string raw = await File.ReadAllTextAsync(jsonPath, ct);
                    var parsed = JsonSerializer.Deserialize<GameBenchResult>(raw, JsonOpts);
                    if (parsed != null && parsed.Frames > 0)
                    {
                        parsed.SceneLabel = sceneLabel;
                        parsed.Timestamp = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss");
                        return (true, parsed, "");
                    }
                }
                await Task.Delay(150, ct);
            }

            return (false, null, "Таймаут ожидания результата бенчмарка (проверьте, что GTA SA запускается).");
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
        finally
        {
            foreach (var proc in Process.GetProcessesByName("gta_sa"))
            {
                try { proc.Kill(); proc.WaitForExit(2000); } catch { }
            }
            foreach (var proc in Process.GetProcessesByName("samp_debug"))
            {
                try { proc.Kill(); proc.WaitForExit(2000); } catch { }
            }
            if (origSet != null)
            {
                try { File.WriteAllBytes(setPath, origSet); } catch { }
            }
            if (origIni != null)
            {
                try { File.WriteAllText(iniPath, origIni); } catch { }
            }
            else
            {
                try { File.WriteAllText(iniPath, $"[FPS]\r\nShowFPS={(baseSettings.ShowFps ? 1 : 0)}\r\nLabelMaxDist={baseSettings.LabelMaxDist}\r\nBenchSeconds=0\r\n"); } catch { }
            }
            try { if (File.Exists(jsonPath)) File.Delete(jsonPath); } catch { }
        }
    }
}

