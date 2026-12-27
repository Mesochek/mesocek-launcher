using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class GameSettingsService
{
    private const string SampRegKey = @"Software\SAMP";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
    }

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    private static extern bool EnumDisplaySettingsA(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    public static string GetGtaSetPath()
    {
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, "GTA San Andreas User Files", "gta_sa.set");
    }

    public static List<VideoModeOption> GetDisplayModes()
    {
        var list = new List<VideoModeOption>();
        var seen = new HashSet<string>();
        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
        int gtaIdx = 1;
        for (int i = 0; EnumDisplaySettingsA(null, i, ref dm); i++)
        {
            if (dm.dmBitsPerPel == 32 && dm.dmDisplayFrequency == 60 && dm.dmPelsWidth >= 640)
            {
                string key = $"{dm.dmPelsWidth}x{dm.dmPelsHeight}";
                if (seen.Add(key))
                {
                    list.Add(new VideoModeOption { Index = gtaIdx, Width = dm.dmPelsWidth, Height = dm.dmPelsHeight });
                    gtaIdx++;
                }
            }
        }
        if (list.Count == 0)
        {
            list.Add(new VideoModeOption { Index = 1, Width = 640, Height = 480 });
            list.Add(new VideoModeOption { Index = 5, Width = 1280, Height = 720 });
            list.Add(new VideoModeOption { Index = 11, Width = 1920, Height = 1080 });
        }
        return list;
    }

    private static Dictionary<string, string> ReadIniFlat(string path)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return map;
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Split(';', 2)[0].Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('[')) continue;
            var parts = line.Split('=', 2);
            if (parts.Length == 2) map[parts[0].Trim()] = parts[1].Trim();
        }
        return map;
    }

    private static void PatchIniKeys(string path, Dictionary<string, string> updates)
    {
        if (!File.Exists(path)) return;
        var lines = File.ReadAllLines(path).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(';') || trimmed.StartsWith('[')) continue;
            var eq = lines[i].IndexOf('=');
            if (eq <= 0) continue;
            string key = lines[i][..eq].Trim();
            if (!updates.TryGetValue(key, out string? newVal)) continue;

            seen.Add(key);
            int semi = lines[i].IndexOf(';', eq);
            string comment = semi >= 0 ? " " + lines[i][semi..].Trim() : "";
            bool spaced = lines[i].Contains(" = ");
            lines[i] = spaced ? $"{key} = {newVal}{comment}" : $"{key}={newVal}";
        }

        foreach (var kv in updates)
        {
            if (!seen.Contains(kv.Key))
                lines.Add($"{kv.Key}={kv.Value}");
        }
        File.WriteAllLines(path, lines);
    }

    private static float GetF(Dictionary<string, string> m, string k, float def)
        => m.TryGetValue(k, out var s) && float.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : def;

    private static int GetI(Dictionary<string, string> m, string k, int def)
        => m.TryGetValue(k, out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;

    private static bool GetB(Dictionary<string, string> m, string k, bool def)
        => m.TryGetValue(k, out var s) ? (int.TryParse(s, out int v) ? v != 0 : s.Equals("true", StringComparison.OrdinalIgnoreCase)) : def;

    public GameSettingsState LoadState(string gameDir)
    {
        var modes = GetDisplayModes();
        var s = new GameSettingsState
        {
            GameDir = gameDir,
            AvailableModes = modes,
            GameExists = Directory.Exists(gameDir) && File.Exists(Path.Combine(gameDir, "gta_sa.exe"))
        };

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SampRegKey);
            if (key != null)
            {
                if (key.GetValue("PlayerName") is string nick && !string.IsNullOrWhiteSpace(nick))
                    s.Nickname = nick;
                if (string.IsNullOrWhiteSpace(s.GameDir) && key.GetValue("gta_sa_exe") is string exePath && File.Exists(exePath))
                    s.GameDir = Path.GetDirectoryName(exePath) ?? gameDir;
            }
        }
        catch { }

        string setPath = GetGtaSetPath();
        if (File.Exists(setPath))
        {
            try
            {
                byte[] b = File.ReadAllBytes(setPath);
                if (b.Length > 0xB45)
                {
                    s.MouseSensitivity = Math.Clamp(BitConverter.ToSingle(b, 0xB14), 0.0005f, 0.0060f);
                    s.SfxVolume = Math.Clamp((int)b[0xB1B], 0, 64);
                    s.RadioVolume = Math.Clamp((int)b[0xB1C], 0, 64);
                    s.Brightness = Math.Clamp(BitConverter.ToInt32(b, 0xB20), 0, 384);
                    s.VisualFxQuality = Math.Clamp(BitConverter.ToInt32(b, 0xB2A), 0, 3);
                    s.DrawDistance = Math.Clamp(BitConverter.ToSingle(b, 0xB2F), 0.25f, 1.80f);
                    s.Subtitles = b[0xB33] != 0;
                    s.Widescreen = b[0xB34] != 0;
                    s.FrameLimiter = b[0xB35] != 0;
                    s.VideoMode = BitConverter.ToInt32(b, 0xB36);
                    s.AntiAliasing = Math.Clamp((int)b[0xB41], 0, 2);
                    s.Mipmap = b[0xB42] != 0;
                }
            }
            catch { }
        }

        var matchMode = modes.FirstOrDefault(m => m.Index == s.VideoMode) ?? modes.FirstOrDefault(m => m.Index == 5) ?? modes[0];
        s.VideoMode = matchMode.Index;
        s.ResolutionLabel = matchMode.Label;

        var uIni = ReadIniFlat(Path.Combine(gameDir, "UltraFPS_SA.ini"));
        s.ShowFps = GetB(uIni, "ShowFPS", true);
        s.LabelMaxDist = Math.Clamp(GetI(uIni, "LabelMaxDist", 25), 5, 300);
        s.MultithreadPin = GetB(uIni, "MultithreadPin", true);
        s.SamplerCache = GetB(uIni, "SamplerCache", true);
        s.MouseFix = GetB(uIni, "MouseFix", true);
        s.UncapSamp94 = GetB(uIni, "UncapSamp94", true);
        s.StreamMemMB = Math.Clamp(GetI(uIni, "StreamMemMB", 512), 128, 1024);

        s.WorldShadows = GetB(uIni, "Shadows", false);
        s.WorldClouds = GetB(uIni, "Clouds", false);
        s.WorldPlants = GetB(uIni, "Plants", false);
        s.WorldPostEffects = GetB(uIni, "PostEffects", false);
        s.WorldReflections = GetB(uIni, "Reflections", false);
        s.WorldBirds = GetB(uIni, "Birds", false);
        s.WorldSkidmarks = GetB(uIni, "Skidmarks", false);
        s.WorldRainStreaks = GetB(uIni, "RainStreaks", false);
        s.WorldFogEffect = GetB(uIni, "FogEffect", false);
        s.WorldWaterCannons = GetB(uIni, "WaterCannons", false);
        s.WorldMovingThings = GetB(uIni, "MovingThings", false);

        s.ParticlesQuality = Math.Clamp(GetI(uIni, "ParticlesQuality", s.VisualFxQuality), 0, 3);
        s.ParticlesRender = GetB(uIni, "ParticlesRender", true);
        s.BloodParticles = GetB(uIni, "BloodParticles", true);
        s.BulletImpacts = GetB(uIni, "BulletImpacts", true);
        s.BulletTraces = GetB(uIni, "BulletTraces", true);

        var fogIni = ReadIniFlat(Path.Combine(gameDir, "fog_editor.ini"));
        s.FogDistance = Math.Clamp(GetF(fogIni, "fog_distance", 240.0f), 80f, 1200f);
        s.FogStart = Math.Clamp(GetF(fogIni, "fog_start", 20.0f), -50f, 400f);

        string crashesPath = Path.Combine(gameDir, "crashes.cfg");
        if (File.Exists(crashesPath))
        {
            var cr = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(crashesPath))
            {
                var p = Regex.Split(line.Trim(), @"\s+");
                if (p.Length >= 2 && int.TryParse(p[1], out int iv)) cr[p[0]] = iv;
            }
            s.CrashesFlashes = cr.TryGetValue("flashes", out int fl) && fl != 0;
            s.CrashesHeatHaze = cr.TryGetValue("heathaze", out int hh) && hh != 0;
            s.CrashesVehLighting = cr.TryGetValue("vehiclelighting", out int vl) && vl != 0;
            s.CrashesSpecVeh = cr.TryGetValue("specularvehicle", out int sv) && sv != 0;
            s.CrashesFixBlackRoads = !cr.TryGetValue("fixblackroads", out int fbr) || fbr != 0;
            s.CrashesInteriorRefl = cr.TryGetValue("interiorreflections", out int ir) && ir != 0;
        }

        var wsIni = ReadIniFlat(Path.Combine(gameDir, "GTASA.WidescreenFix.ini"));
        s.WsHudScale = Math.Clamp(GetF(wsIni, "HudWidthScale", 0.8f), 0.5f, 1.25f);
        s.WsSmaa = GetB(wsIni, "SMAA", false);
        s.WsDisableWhiteDot = GetB(wsIni, "DisableWhiteCrosshairDot", false);
        s.WsAltTab = GetB(wsIni, "AllowAltTabbingWithoutPausing", false);

        var sppIni = ReadIniFlat(Path.Combine(gameDir, "cleo", "samp++.ini"));
        s.ConstTime = GetB(sppIni, "consttime", true);
        s.GameTime = Math.Clamp(GetI(sppIni, "gametime", 12), 0, 23);
        s.ConstWeather = GetB(sppIni, "constweather", true);
        s.GameWeather = Math.Clamp(GetI(sppIni, "gameweather", 11), 0, 22);
        s.SampPlus160Hp = GetB(sppIni, "160hpbar", false);
        s.SampPlusHitSound = GetB(sppIni, "hitsound", false);
        s.SampPlusNoRadio = GetB(sppIni, "nogameradio", false);

        var ftIni = ReadIniFlat(Path.Combine(gameDir, "cleo", "fixtimecyc.ini"));
        s.AllAmbient = Math.Clamp(GetF(ftIni, "allambient", 0.915f), 0.30f, 1.50f);
        s.ObjAmbient = Math.Clamp(GetF(ftIni, "objambient", 0.85f), 0.30f, 1.50f);

        if (Directory.Exists(gameDir))
        {
            try
            {
                long totalBytes = Directory.EnumerateFiles(gameDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
                s.BuildSizeMB = Math.Round(totalBytes / (1024.0 * 1024.0), 1);
            }
            catch { }
        }
        return s;
    }

    public static void ApplyPreset(GameSettingsState s, string presetId)
    {
        switch (presetId)
        {
            case "low": // Низкий (для максимального FPS)
            case "ultrafps": // Максимум FPS (картошка)
                s.DrawDistance = 0.30f;
                s.FogDistance = 145f;
                s.FogStart = 10f;
                s.AntiAliasing = 0;
                s.FrameLimiter = false;
                s.VisualFxQuality = 0;
                s.ParticlesQuality = 0;
                s.ParticlesRender = presetId == "low";
                s.BloodParticles = false;
                s.BulletImpacts = false;
                s.BulletTraces = false;
                s.WorldShadows = false;
                s.WorldClouds = false;
                s.WorldPlants = false;
                s.WorldPostEffects = false;
                s.WorldReflections = false;
                s.WorldBirds = false;
                s.WorldSkidmarks = false;
                s.WorldRainStreaks = false;
                s.WorldFogEffect = false;
                s.WorldWaterCannons = false;
                s.WorldMovingThings = false;
                s.CrashesFlashes = false;
                s.CrashesHeatHaze = false;
                s.CrashesVehLighting = false;
                s.CrashesSpecVeh = false;
                s.CrashesFixBlackRoads = true;
                s.CrashesInteriorRefl = false;
                s.WsSmaa = false;
                s.LabelMaxDist = 20;
                break;

            case "shootout": // Пресет для перестрелок (капт/ДМ)
                s.DrawDistance = 0.38f;
                s.FogDistance = 190f;
                s.FogStart = 15f;
                s.AntiAliasing = 0;
                s.FrameLimiter = false;
                s.VisualFxQuality = 0;
                s.ParticlesQuality = 0;
                s.ParticlesRender = true;
                s.BloodParticles = false;
                s.BulletImpacts = false;
                s.BulletTraces = true;
                s.WorldShadows = false;
                s.WorldClouds = false;
                s.WorldPlants = false;
                s.WorldPostEffects = false;
                s.WorldReflections = false;
                s.WorldBirds = false;
                s.WorldSkidmarks = false;
                s.WorldRainStreaks = false;
                s.WorldFogEffect = false;
                s.WorldWaterCannons = false;
                s.WorldMovingThings = false;
                s.CrashesFlashes = false;
                s.CrashesHeatHaze = false;
                s.CrashesVehLighting = false;
                s.CrashesSpecVeh = false;
                s.CrashesFixBlackRoads = true;
                s.CrashesInteriorRefl = false;
                s.WsSmaa = false;
                s.LabelMaxDist = 20;
                s.ConstTime = true;
                s.GameTime = 12;
                s.ConstWeather = true;
                s.GameWeather = 1;
                s.AllAmbient = 1.05f;
                break;

            case "medium": // Средний (баланс видимости и FPS)
            case "anarchy": // Пресет для SA-MP обычный / анархия / RP
                s.DrawDistance = 0.55f;
                s.FogDistance = 320f;
                s.FogStart = 30f;
                s.AntiAliasing = 0;
                s.FrameLimiter = false;
                s.VisualFxQuality = 1;
                s.ParticlesQuality = 1;
                s.ParticlesRender = true;
                s.BloodParticles = true;
                s.BulletImpacts = true;
                s.BulletTraces = true;
                s.WorldShadows = false;
                s.WorldClouds = true;
                s.WorldPlants = false;
                s.WorldPostEffects = false;
                s.WorldReflections = false;
                s.WorldBirds = true;
                s.WorldSkidmarks = true;
                s.WorldRainStreaks = false;
                s.WorldFogEffect = false;
                s.WorldWaterCannons = true;
                s.WorldMovingThings = false;
                s.CrashesFlashes = false;
                s.CrashesHeatHaze = false;
                s.CrashesVehLighting = true;
                s.CrashesSpecVeh = false;
                s.CrashesFixBlackRoads = true;
                s.CrashesInteriorRefl = false;
                s.WsSmaa = false;
                s.LabelMaxDist = 30;
                s.ConstTime = true;
                s.GameTime = 14;
                s.ConstWeather = true;
                s.GameWeather = 11;
                s.AllAmbient = 0.915f;
                break;

            case "high": // Высокий (максимум красоты)
            case "quality": // Красивая картинка
                s.DrawDistance = 1.15f;
                s.FogDistance = 620f;
                s.FogStart = 60f;
                s.FrameLimiter = false;
                s.VisualFxQuality = 3;
                s.ParticlesQuality = 3;
                s.ParticlesRender = true;
                s.BloodParticles = true;
                s.BulletImpacts = true;
                s.BulletTraces = true;
                s.WorldShadows = true;
                s.WorldClouds = true;
                s.WorldPlants = true;
                s.WorldPostEffects = true;
                s.WorldReflections = true;
                s.WorldBirds = true;
                s.WorldSkidmarks = true;
                s.WorldRainStreaks = true;
                s.WorldFogEffect = true;
                s.WorldWaterCannons = true;
                s.WorldMovingThings = true;
                s.CrashesFlashes = true;
                s.CrashesHeatHaze = false;
                s.CrashesVehLighting = true;
                s.CrashesSpecVeh = true;
                s.CrashesFixBlackRoads = true;
                s.CrashesInteriorRefl = true;
                s.LabelMaxDist = 45;
                break;
        }
    }

    public void SaveSettings(GameSettingsState s)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(SampRegKey))
        {
            key.SetValue("PlayerName", string.IsNullOrWhiteSpace(s.Nickname) ? "MeliF_Brooklen" : s.Nickname.Trim());
            string exe = Path.Combine(s.GameDir, "gta_sa.exe");
            if (File.Exists(exe))
                key.SetValue("gta_sa_exe", exe);
        }

        string setPath = GetGtaSetPath();
        if (File.Exists(setPath))
        {
            byte[] b = File.ReadAllBytes(setPath);
            if (b.Length > 0xB45)
            {
                Array.Copy(BitConverter.GetBytes(Math.Clamp(s.MouseSensitivity, 0.0005f, 0.0060f)), 0, b, 0xB14, 4);
                b[0xB1B] = (byte)Math.Clamp(s.SfxVolume, 0, 64);
                b[0xB1C] = (byte)Math.Clamp(s.RadioVolume, 0, 64);
                Array.Copy(BitConverter.GetBytes(Math.Clamp(s.Brightness, 0, 384)), 0, b, 0xB20, 4);
                Array.Copy(BitConverter.GetBytes(Math.Clamp(s.ParticlesQuality, 0, 3)), 0, b, 0xB2A, 4);
                Array.Copy(BitConverter.GetBytes(Math.Clamp(s.DrawDistance, 0.25f, 1.80f)), 0, b, 0xB2F, 4);
                b[0xB33] = (byte)(s.Subtitles ? 1 : 0);
                b[0xB34] = (byte)(s.Widescreen ? 1 : 0);
                b[0xB35] = (byte)(s.FrameLimiter ? 1 : 0);
                Array.Copy(BitConverter.GetBytes(s.VideoMode), 0, b, 0xB36, 4);
                b[0xB41] = (byte)Math.Clamp(s.AntiAliasing, 0, 2);
                b[0xB42] = (byte)(s.Mipmap ? 1 : 0);
                File.WriteAllBytes(setPath, b);
            }
        }

        if (!Directory.Exists(s.GameDir)) return;

        string b2i(bool v) => v ? "1" : "0";
        string inv(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        string uPath = Path.Combine(s.GameDir, "UltraFPS_SA.ini");
        File.WriteAllText(uPath,
            "[FPS]\r\n" +
            $"ShowFPS={b2i(s.ShowFps)}\r\n" +
            $"LabelMaxDist={Math.Clamp(s.LabelMaxDist, 5, 300)}\r\n" +
            $"MultithreadPin={b2i(s.MultithreadPin)}\r\n" +
            $"SamplerCache={b2i(s.SamplerCache)}\r\n" +
            $"MouseFix={b2i(s.MouseFix)}\r\n" +
            $"UncapSamp94={b2i(s.UncapSamp94)}\r\n" +
            $"StreamMemMB={Math.Clamp(s.StreamMemMB, 128, 1024)}\r\n" +
            "BenchSeconds=0\r\n" +
            "[World]\r\n" +
            $"Shadows={b2i(s.WorldShadows)}\r\n" +
            $"Clouds={b2i(s.WorldClouds)}\r\n" +
            $"Plants={b2i(s.WorldPlants)}\r\n" +
            $"PostEffects={b2i(s.WorldPostEffects)}\r\n" +
            $"Reflections={b2i(s.WorldReflections)}\r\n" +
            $"Birds={b2i(s.WorldBirds)}\r\n" +
            $"Skidmarks={b2i(s.WorldSkidmarks)}\r\n" +
            $"RainStreaks={b2i(s.WorldRainStreaks)}\r\n" +
            $"FogEffect={b2i(s.WorldFogEffect)}\r\n" +
            $"WaterCannons={b2i(s.WorldWaterCannons)}\r\n" +
            $"MovingThings={b2i(s.WorldMovingThings)}\r\n" +
            "[Particles]\r\n" +
            $"ParticlesQuality={Math.Clamp(s.ParticlesQuality, 0, 3)}\r\n" +
            $"ParticlesRender={b2i(s.ParticlesRender)}\r\n" +
            $"BloodParticles={b2i(s.BloodParticles)}\r\n" +
            $"BulletImpacts={b2i(s.BulletImpacts)}\r\n" +
            $"BulletTraces={b2i(s.BulletTraces)}\r\n");

        File.WriteAllText(Path.Combine(s.GameDir, "fog_editor.ini"),
            string.Format(CultureInfo.InvariantCulture,
                "[fog_editor]\r\nfog_distance={0:0.0}\r\nfog_start={1:0.0}\r\n",
                Math.Clamp(s.FogDistance, 80f, 1200f),
                Math.Clamp(s.FogStart, -50f, 400f)));

        string crashesPath = Path.Combine(s.GameDir, "crashes.cfg");
        if (File.Exists(crashesPath))
        {
            var cr = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            foreach (string line in File.ReadAllLines(crashesPath))
            {
                var p = Regex.Split(line.Trim(), @"\s+");
                if (p.Length >= 2)
                {
                    if (!cr.ContainsKey(p[0])) order.Add(p[0]);
                    cr[p[0]] = p[1];
                }
            }
            cr["shadows"] = b2i(s.WorldShadows);
            cr["clouds"] = b2i(s.WorldClouds);
            cr["flashes"] = b2i(s.CrashesFlashes);
            cr["heathaze"] = b2i(s.CrashesHeatHaze);
            cr["vehiclelighting"] = b2i(s.CrashesVehLighting);
            cr["specularvehicle"] = b2i(s.CrashesSpecVeh);
            cr["fixblackroads"] = b2i(s.CrashesFixBlackRoads);
            cr["interiorreflections"] = b2i(s.CrashesInteriorRefl);
            cr["nopostfx"] = b2i(!s.WorldPostEffects);
            cr["fpslimit"] = b2i(!s.FrameLimiter);
            File.WriteAllLines(crashesPath, order.Select(k => $"{k} {cr[k]}"));
        }

        PatchIniKeys(Path.Combine(s.GameDir, "GTASA.WidescreenFix.ini"), new()
        {
            ["HudWidthScale"] = inv(Math.Clamp(s.WsHudScale, 0.5f, 1.25f)),
            ["HudHeightScale"] = inv(Math.Clamp(s.WsHudScale, 0.5f, 1.25f)),
            ["SMAA"] = b2i(s.WsSmaa),
            ["DisableWhiteCrosshairDot"] = b2i(s.WsDisableWhiteDot),
            ["AllowAltTabbingWithoutPausing"] = b2i(s.WsAltTab)
        });

        PatchIniKeys(Path.Combine(s.GameDir, "cleo", "samp++.ini"), new()
        {
            ["consttime"] = b2i(s.ConstTime),
            ["gametime"] = Math.Clamp(s.GameTime, 0, 23).ToString(CultureInfo.InvariantCulture),
            ["constweather"] = b2i(s.ConstWeather),
            ["gameweather"] = Math.Clamp(s.GameWeather, 0, 22).ToString(CultureInfo.InvariantCulture),
            ["160hpbar"] = b2i(s.SampPlus160Hp),
            ["hitsound"] = b2i(s.SampPlusHitSound),
            ["nogameradio"] = b2i(s.SampPlusNoRadio)
        });

        PatchIniKeys(Path.Combine(s.GameDir, "cleo", "fixtimecyc.ini"), new()
        {
            ["allambient"] = inv(Math.Clamp(s.AllAmbient, 0.3f, 1.5f)),
            ["objambient"] = inv(Math.Clamp(s.ObjAmbient, 0.3f, 1.5f))
        });
    }

    public (bool ok, string message) LaunchGame(GameSettingsState s, string host, int port, bool prioritizeHigh)
    {
        SaveSettings(s);
        string nick = string.IsNullOrWhiteSpace(s.Nickname) ? "Player" : s.Nickname.Trim();
        var (ok, _, msg) = SampDirectLauncher.Launch(s.GameDir, nick, host, port, prioritizeHigh);
        return (ok, msg);
    }
}
