using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class HardwareService
{
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);

    public HardwareReport CollectHardwareReport(string gameDir)
    {
        var r = new HardwareReport();

        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor");
            foreach (ManagementObject o in s.Get())
            {
                r.CpuName = (o["Name"]?.ToString() ?? "").Trim();
                r.CpuCores = Convert.ToInt32(o["NumberOfCores"] ?? 0);
                r.CpuThreads = Convert.ToInt32(o["NumberOfLogicalProcessors"] ?? 0);
                r.CpuMaxMhz = Convert.ToInt32(o["MaxClockSpeed"] ?? 0);
                break;
            }
        }
        catch { }

        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, AdapterRAM, DriverVersion, VideoProcessor FROM Win32_VideoController");
            foreach (ManagementObject o in s.Get())
            {
                string name = o["Name"]?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(name)) continue;
                // Prefer discrete GPU over virtual/basic adapters if multiple exist
                bool isBasic = name.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase);
                if (string.IsNullOrEmpty(r.GpuName) || !isBasic)
                {
                    r.GpuName = name;
                    r.GpuDriver = o["DriverVersion"]?.ToString() ?? "";
                    long wmiRam = Convert.ToInt64(o["AdapterRAM"] ?? 0L) / (1024 * 1024);
                    long regRam = ReadTrueGpuVramMB(name);
                    r.GpuVramMB = Math.Max(wmiRam, regRam);
                    string low = name.ToLowerInvariant();
                    r.GpuIsIntegrated = low.Contains("vega") || low.Contains("uhd") || low.Contains("hd graphics")
                                        || low.Contains("iris") || low.Contains("radeon(tm) graphics")
                                        || (low.Contains("radeon graphics") && !low.Contains("rx "));
                }
            }
        }
        catch { }

        try
        {
            long totalBytes = 0;
            int dimms = 0;
            int speed = 0;
            using var s = new ManagementObjectSearcher("SELECT Capacity, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory");
            foreach (ManagementObject o in s.Get())
            {
                long cap = Convert.ToInt64(o["Capacity"] ?? 0L);
                if (cap > 0)
                {
                    totalBytes += cap;
                    dimms++;
                    int sp = Convert.ToInt32(o["ConfiguredClockSpeed"] ?? o["Speed"] ?? 0);
                    if (sp > speed) speed = sp;
                }
            }
            r.RamTotalGB = Math.Round(totalBytes / (1024.0 * 1024.0 * 1024.0), 1);
            r.RamDimmsUsed = dimms;
            r.RamSpeedMhz = speed;
            r.RamChannels = dimms <= 1 ? 1 : 2;
        }
        catch { }

        try
        {
            using var storageSearcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk");
            foreach (ManagementObject o in storageSearcher.Get())
            {
                int bus = Convert.ToInt32(o["BusType"] ?? 0);
                if (bus == 7) continue; // skip USB flash drives
                int mt = Convert.ToInt32(o["MediaType"] ?? 0);
                r.DiskModel = (o["FriendlyName"]?.ToString() ?? "").Trim();
                r.DiskIsSsd = (mt == 4 || mt == 5 || bus == 17); // 4=SSD, 5=SCM, 17=NVMe
                if (!string.IsNullOrEmpty(r.DiskModel)) break;
            }
        }
        catch { }

        if (string.IsNullOrEmpty(r.DiskModel))
        {
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Model, MediaType, InterfaceType FROM Win32_DiskDrive");
                foreach (ManagementObject o in s.Get())
                {
                    r.DiskModel = (o["Model"]?.ToString() ?? "").Trim();
                    string mt = (o["MediaType"]?.ToString() ?? "").ToLowerInvariant();
                    string md = r.DiskModel.ToLowerInvariant();
                    r.DiskIsSsd = md.Contains("nvme") || md.Contains("ssd") || md.Contains("mzvl") || mt.Contains("solid") || mt.Contains("ssd");
                    break;
                }
            }
            catch { }
        }

        try
        {
            using var s = new ManagementObjectSearcher("SELECT Caption, BuildNumber FROM Win32_OperatingSystem");
            foreach (ManagementObject o in s.Get())
            {
                r.OsName = $"{o["Caption"]} (Build {o["BuildNumber"]})";
                break;
            }
        }
        catch { }

        r.PowerPlan = ReadActivePowerPlan();
        r.GameDvrEnabled = ReadGameDvrEnabled();
        r.DisplayInfo = $"{GetSystemMetrics(0)}x{GetSystemMetrics(1)}";
        return r;
    }

    private static long ReadTrueGpuVramMB(string gpuName)
    {
        try
        {
            using var baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (baseKey == null) return 0;
            foreach (string sub in baseKey.GetSubKeyNames())
            {
                if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                using var sk = baseKey.OpenSubKey(sub);
                string desc = sk?.GetValue("DriverDesc")?.ToString() ?? "";
                if (!desc.Equals(gpuName, StringComparison.OrdinalIgnoreCase)) continue;
                if (sk?.GetValue("HardwareInformation.qwMemorySize") is long qw)
                    return qw / (1024 * 1024);
                if (sk?.GetValue("HardwareInformation.MemorySize") is int dw)
                    return ((uint)dw) / (1024 * 1024);
            }
        }
        catch { }
        return 0;
    }

    private static string ReadActivePowerPlan()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var oemEnc = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var psi = new ProcessStartInfo("powercfg", "/getactivescheme")
            {
                RedirectStandardOutput = true,
                StandardOutputEncoding = oemEnc,
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            string outStr = p?.StandardOutput.ReadToEnd() ?? "";
            p?.WaitForExit(1500);
            var m = Regex.Match(outStr, @"\(([^)]+)\)");
            return m.Success ? m.Groups[1].Value : outStr.Trim();
        }
        catch { return "Неизвестно"; }
    }

    private static bool ReadGameDvrEnabled()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore");
            if (k?.GetValue("GameDVR_Enabled") is int v) return v != 0;
        }
        catch { }
        return false;
    }

    public async Task<PcMicroBenchResult> RunPcMicroBenchAsync(CancellationToken ct)
    {
        return await Task.Run(() =>
        {
            var swTotal = Stopwatch.StartNew();

            // 1. Single-thread integer/float mix (models GTA SA single-thread simulation & draw loop)
            var sw1 = Stopwatch.StartNew();
            long singleOps = 0;
            double acc = 1.0001;
            uint s = 0x12345678;
            while (sw1.ElapsedMilliseconds < 950)
            {
                for (int i = 0; i < 4096; i++)
                {
                    s = s * 1664525u + 1013904223u;
                    acc = acc * 1.000001 + (s & 255) * 0.0001;
                    if (acc > 1e6) acc *= 0.001;
                }
                singleOps += 4096;
            }
            sw1.Stop();
            GC.KeepAlive(acc);
            double singleScore = Math.Round(singleOps / sw1.Elapsed.TotalMilliseconds / 1000.0, 1);

            ct.ThrowIfCancellationRequested();

            // 2. Multi-thread CPU score
            int threads = Environment.ProcessorCount;
            var swM = Stopwatch.StartNew();
            long multiOps = 0;
            Parallel.For(0, threads, () => 0L, (idx, _, local) =>
            {
                var swT = Stopwatch.StartNew();
                double a = 1.0 + idx * 0.01;
                uint st = (uint)(0x9E3779B9u + idx);
                while (swT.ElapsedMilliseconds < 900)
                {
                    for (int i = 0; i < 4096; i++)
                    {
                        st ^= st << 13; st ^= st >> 17; st ^= st << 5;
                        a = a * 0.999999 + (st & 127) * 0.0002;
                    }
                    local += 4096;
                }
                GC.KeepAlive(a);
                return local;
            }, partial => Interlocked.Add(ref multiOps, partial));
            swM.Stop();
            double multiScore = Math.Round(multiOps / swM.Elapsed.TotalMilliseconds / 1000.0, 1);

            ct.ThrowIfCancellationRequested();

            // 3. RAM sequential copy bandwidth (64 MB buffer, defeats L3 cache)
            int bufSize = 64 * 1024 * 1024;
            byte[] src = new byte[bufSize];
            byte[] dst = new byte[bufSize];
            Array.Fill<byte>(src, 0x5A);
            Buffer.BlockCopy(src, 0, dst, 0, bufSize); // warmup
            var swRam = Stopwatch.StartNew();
            int passes = 0;
            while (swRam.ElapsedMilliseconds < 950)
            {
                Buffer.BlockCopy(src, 0, dst, 0, bufSize);
                passes++;
            }
            swRam.Stop();
            // Read + write = 2x buffer per copy
            double ramGBps = Math.Round((passes * 2.0 * (bufSize / 1073741824.0)) / swRam.Elapsed.TotalSeconds, 2);

            swTotal.Stop();
            return new PcMicroBenchResult
            {
                CpuSingleScore = singleScore,
                CpuMultiScore = multiScore,
                RamBandwidthGBps = ramGBps,
                DurationSec = Math.Round(swTotal.Elapsed.TotalSeconds, 2),
                Timestamp = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")
            };
        }, ct);
    }

    public BottleneckDiagnosis AnalyzeBottleneck(
        HardwareReport hw,
        PcMicroBenchResult? pcBench,
        GameBenchResult? bench640,
        GameBenchResult? benchHd)
    {
        var d = new BottleneckDiagnosis();

        // Heuristic scoring 0..100 for GTA SA / SA-MP
        int cpuScore = 50;
        if (hw.CpuThreads >= 12) cpuScore += 20;
        else if (hw.CpuThreads >= 6) cpuScore += 10;
        else if (hw.CpuThreads <= 2) cpuScore -= 25;

        if (hw.CpuMaxMhz >= 4000) cpuScore += 20;
        else if (hw.CpuMaxMhz >= 3000) cpuScore += 10;
        else if (hw.CpuMaxMhz > 0 && hw.CpuMaxMhz < 2200) cpuScore -= 20;

        string cpuLow = hw.CpuName.ToLowerInvariant();
        if (cpuLow.Contains("ryzen 7") || cpuLow.Contains("ryzen 5 5") || cpuLow.Contains("ryzen 5 7") || cpuLow.Contains("i7-1") || cpuLow.Contains("i5-12") || cpuLow.Contains("i5-13") || cpuLow.Contains("i5-14"))
            cpuScore += 12;
        else if (cpuLow.Contains("celeron") || cpuLow.Contains("pentium") || cpuLow.Contains("athlon") || cpuLow.Contains("a4-") || cpuLow.Contains("a6-"))
            cpuScore -= 30;

        if (pcBench != null)
        {
            if (pcBench.CpuSingleScore >= 180) cpuScore = Math.Max(cpuScore, 82);
            else if (pcBench.CpuSingleScore < 80) cpuScore = Math.Min(cpuScore, 35);
        }
        d.CpuTierScore = Math.Clamp(cpuScore, 10, 100);

        int gpuScore = hw.GpuIsIntegrated ? 38 : 78;
        string gpuLow = hw.GpuName.ToLowerInvariant();
        if (gpuLow.Contains("rtx") || gpuLow.Contains("rx 6") || gpuLow.Contains("rx 7") || gpuLow.Contains("gtx 16") || gpuLow.Contains("gtx 10"))
            gpuScore = 92;
        else if (gpuLow.Contains("vega 7") || gpuLow.Contains("vega 8") || gpuLow.Contains("iris xe") || gpuLow.Contains("780m"))
            gpuScore = 48;
        else if (gpuLow.Contains("uhd") || gpuLow.Contains("hd graphics") || hw.GpuVramMB < 1024)
            gpuScore = 26;
        if (hw.RamChannels == 1 && hw.GpuIsIntegrated)
            gpuScore = Math.Max(15, gpuScore - 14);
        d.GpuTierScore = Math.Clamp(gpuScore, 10, 100);

        int ramScore = hw.RamTotalGB >= 16 ? 78 : (hw.RamTotalGB >= 8 ? 58 : 30);
        if (hw.RamChannels == 1) ramScore -= 25;
        if (hw.RamSpeedMhz >= 3000) ramScore += 10;
        d.RamTierScore = Math.Clamp(ramScore, 10, 100);

        // Hardware findings
        if (hw.RamChannels == 1 && hw.RamDimmsUsed == 1)
            d.Findings.Add($"Обнаружен ОДНОКАНАЛЬНЫЙ режим ОЗУ (1 планка {hw.RamTotalGB:0.#} ГБ @ {hw.RamSpeedMhz} МГц): пропускная способность памяти урезана вдвое.");
        else
            d.Findings.Add($"ОЗУ работает в многоканале ({hw.RamDimmsUsed} модул. / {hw.RamTotalGB:0.#} ГБ @ {hw.RamSpeedMhz} МГц).");

        if (hw.GpuIsIntegrated)
            d.Findings.Add($"Используется встроенная графика ({hw.GpuName}, {hw.GpuVramMB} МБ) — она делит пропускную способность с ОЗУ.");
        else
            d.Findings.Add($"Дискретная видеокарта: {hw.GpuName} ({hw.GpuVramMB} МБ).");

        if (!hw.DiskIsSsd)
            d.Findings.Add("Игра/система на HDD: возможны микрофризы при подгрузке текстур и объектов ModLoader.");
        if (!hw.PowerPlan.Contains("High", StringComparison.OrdinalIgnoreCase) && !hw.PowerPlan.Contains("Высок", StringComparison.OrdinalIgnoreCase) && !hw.PowerPlan.Contains("Максим", StringComparison.OrdinalIgnoreCase))
            d.Findings.Add($"Схема питания «{hw.PowerPlan}» может сбрасывать турбо-частоту CPU — для макс. FPS лучше «Высокая производительность».");
        if (hw.GameDvrEnabled)
            d.Findings.Add("Включён Xbox Game DVR (`GameDVR_Enabled=1`), что иногда добавляет оверлейный оверхед в старом DX9.");

        // Game scaling empirical check (640x480 vs HD/1080p)
        if (bench640 != null && benchHd != null && bench640.AvgFPS > 10)
        {
            double ratio = benchHd.AvgFPS / bench640.AvgFPS;
            d.ScalingRatio640ToHd = Math.Round(ratio, 2);
            d.Findings.Add($"Игровой тест: 640×480 = {bench640.AvgFPS:F0} FPS vs {benchHd.Width}×{benchHd.Height} = {benchHd.AvgFPS:F0} FPS (сохраняется {ratio * 100:F0}% FPS).");

            if (ratio < 0.65)
            {
                d.PrimaryBottleneck = hw.RamChannels == 1 && hw.GpuIsIntegrated ? "RAM_CHANNEL" : "GPU";
                d.Severity = "warn";
                d.VerdictTitle = hw.GpuIsIntegrated
                    ? "Упор в видеоподсистему / слабая встройка (пора менять видеокарту или ставить 2-канал ОЗУ)"
                    : "Упор в видеокарту — пора заменить видеокарту для 1080p+";
                d.VerdictSummary = $"При переходе с 640×480 на {benchHd.Width}×{benchHd.Height} FPS проседает на {(1.0 - ratio) * 100:F0}% ({bench640.AvgFPS:F0} → {benchHd.AvgFPS:F0}). Процессор способен на большее, но заполнение пикселей упирается в GPU/память.";
            }
            else if (bench640.AvgFPS < 260)
            {
                if (d.CpuTierScore >= 65 && pcBench != null && pcBench.CpuSingleScore >= 450)
                {
                    d.PrimaryBottleneck = "ENGINE";
                    d.Severity = "warn";
                    d.VerdictTitle = $"FPS упёрся в потолок ~{bench640.AvgFPS:F0} FPS (при сильном CPU — возможен лимит драйвера/энергосбережения)";
                    d.VerdictSummary = $"На 640×480 и {benchHd.Width}×{benchHd.Height} получено почти одинаково ({bench640.AvgFPS:F0} → {benchHd.AvgFPS:F0} FPS), хотя однопоток CPU высокий ({pcBench.CpuSingleScore:F0} Mops). Проверьте питание от сети, Radeon Chill / лимит FPS в драйвере или сверните фоновые нагрузки.";
                }
                else
                {
                    d.PrimaryBottleneck = "CPU";
                    d.Severity = "critical";
                    d.VerdictTitle = "Слабый процессор (упор в производительность 1 ядра CPU)";
                    d.VerdictSummary = $"Даже на минимальных 640×480 игра выдаёт {bench640.AvgFPS:F0} FPS — упор в однопоток процессора. Смена видеокарты почти не даст FPS; нужен CPU с более высоким IPC/частотой.";
                }
            }
            else
            {
                d.PrimaryBottleneck = hw.RamChannels == 1 ? "RAM_CHANNEL" : "ENGINE";
                d.Severity = hw.RamChannels == 1 ? "warn" : "ok";
                d.VerdictTitle = hw.RamChannels == 1
                    ? "Сильный CPU, но упор в одноканальную ОЗУ и встройку в высоком разрешении"
                    : "Сбалансированный ПК (потолок упирается только в однопоток движка GTA SA / маппинг SA-MP)";
                d.VerdictSummary = $"В 640×480 игра уверенно держит {bench640.AvgFPS:F0} FPS, а на {benchHd.Width}×{benchHd.Height} — {benchHd.AvgFPS:F0} FPS. Процессор и видеокарта работают без критического узкого места.";
            }
        }
        else
        {
            // Hardware-only heuristic diagnosis before running 2-pass game benchmark
            if (d.CpuTierScore < 45 && d.GpuTierScore >= 60)
            {
                d.PrimaryBottleneck = "CPU";
                d.Severity = "critical";
                d.VerdictTitle = "Вероятный упор в слабый процессор";
                d.VerdictSummary = $"{hw.CpuName} отстаёт по однопотоку относительно видеокарты {hw.GpuName}. Запустите 2-этапный игровой бенчмарк для точной проверки.";
            }
            else if (hw.RamChannels == 1 && hw.GpuIsIntegrated)
            {
                d.PrimaryBottleneck = "RAM_CHANNEL";
                d.Severity = "warn";
                d.VerdictTitle = "Упор в одноканальную ОЗУ и встроенную видеокарту";
                d.VerdictSummary = $"Процессор ({hw.CpuCores}C/{hw.CpuThreads}T) сильный, но {hw.GpuName} работает через 1 планку ОЗУ ({hw.RamTotalGB:0.#} ГБ). Для 1080p+ не хватает пропускной способности и видеокарты.";
            }
            else if (d.GpuTierScore < 45 && d.CpuTierScore >= 60)
            {
                d.PrimaryBottleneck = "GPU";
                d.Severity = "warn";
                d.VerdictTitle = "Слабая видеокарта (пора обновлять GPU для FullHD)";
                d.VerdictSummary = $"CPU справляется, но {hw.GpuName} ограничивает FPS при росте разрешения.";
            }
            else
            {
                d.PrimaryBottleneck = "BALANCED";
                d.Severity = "ok";
                d.VerdictTitle = "Конфигурация сбалансирована для SA-MP";
                d.VerdictSummary = "Для точного соотношения CPU/GPU нажмите «2-этапный бенчмарк 640p vs HD».";
            }
        }

        // Actionable recommendations
        if (hw.RamChannels == 1)
            d.Recommendations.Add("Добавить вторую такую же планку ОЗУ для двухканального режима — даст +20..40% FPS встройке и уберёт просадки в городе.");
        if (hw.GpuIsIntegrated)
            d.Recommendations.Add("В плотных местах (Pershing Square, 1080p) играть в 1280×720 с выкл. AA (уже настроено лаунчером) — это даёт идеальный баланс чёткости и FPS.");
        if (d.PrimaryBottleneck == "CPU")
            d.Recommendations.Add("Оставьте ограничение дальности 3D-текстов ≤ 20–25 м и DrawDistance ≈ 0.40–0.45, чтобы разгрузить 1 поток CPU.");
        d.Recommendations.Add("Если нужна максимальная цифра FPS (700–950+ FPS на пустых локациях), переключите разрешение на 640×480 или 800×600.");

        return d;
    }
}

