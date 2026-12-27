using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SampLauncher.Services;

public enum FistShapeMode
{
    Original = 0,
    RoundedSquare = 1,
    Circle = 2
}

public sealed class HudConfigState
{
    public string HealthHex { get; set; } = "#BD1F1F";
    public string ArmourHex { get; set; } = "#DCDCDC";
    public string BreathHex { get; set; } = "#4FB0FF";
    public string MoneyHex { get; set; } = "#56693C";
    public string WantedHex { get; set; } = "#FFFF00";
    public string ClockHex { get; set; } = "#F1CBAC";
    public string AmmoHex { get; set; } = "#F1CBAC";
    public string FontSaHex { get; set; } = "#ACCBF1";
    public string FontGta3Hex { get; set; } = "#E1E1E1";
    public string OutlineHex { get; set; } = "#000000";
    public string RadarRingHex { get; set; } = "#FFFFFF";
    public byte RadarRingAlpha { get; set; } = 255;
    public string RadarZBarHex { get; set; } = "#C8C8C8";
    public byte RadarZBarAlpha { get; set; } = 200;

    public int RadarScaleX { get; set; } = 94;
    public int RadarScaleY { get; set; } = 76;
    public int WantedStarSpacing { get; set; } = 18;
    public string MoneyFormatPositive { get; set; } = "$%08d";
    public string ClockFormat { get; set; } = "*";
    public bool InterfaceEditorAsiPresent { get; set; }
    public bool HudTxdPresent { get; set; }
    public bool HasOriginalFistBackup { get; set; }
}

public static class HudEditorService
{
    public static HudConfigState Load(string gameDir)
    {
        var st = new HudConfigState();
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
            return st;

        st.InterfaceEditorAsiPresent = File.Exists(Path.Combine(gameDir, "InterfaceEditor.asi"));
        string txdPath = Path.Combine(gameDir, "models", "hud.txd");
        st.HudTxdPresent = File.Exists(txdPath);
        st.HasOriginalFistBackup = File.Exists(txdPath + ".orig.bak");

        string iniPath = Path.Combine(gameDir, "InterfaceEditor.ini");
        if (!File.Exists(iniPath)) return st;

        var kv = ReadIniMain(iniPath);
        if (kv.TryGetValue("HealthBar.Color", out var hp)) st.HealthHex = FromIeAbgr(hp, st.HealthHex);
        if (kv.TryGetValue("ArmourBar.Color", out var arm)) st.ArmourHex = FromIeAbgr(arm, st.ArmourHex);
        if (kv.TryGetValue("BreathBar.Color", out var br)) st.BreathHex = FromIeAbgr(br, st.BreathHex);
        if (kv.TryGetValue("Money.Color", out var mon)) st.MoneyHex = FromIeAbgr(mon, st.MoneyHex);
        if (kv.TryGetValue("WantedStars.Color", out var ws)) st.WantedHex = FromIeAbgr(ws, st.WantedHex);
        if (kv.TryGetValue("Fonts.SA.Color", out var fsa)) st.FontSaHex = FromIeAbgr(fsa, st.FontSaHex);
        if (kv.TryGetValue("Fonts.GTA3.Color", out var fg3)) st.FontGta3Hex = FromIeAbgr(fg3, st.FontGta3Hex);
        if (kv.TryGetValue("Fonts.MenuBackGround.Color", out var outl)) st.OutlineHex = FromIeAbgr(outl, st.OutlineHex);

        st.ClockHex = kv.TryGetValue("Clock.Color", out var clk) ? FromIeAbgr(clk, st.FontSaHex) : st.FontSaHex;
        st.AmmoHex = kv.TryGetValue("Weapon.Ammo.Text.Color", out var amm) ? FromIeAbgr(amm, st.FontSaHex) : st.FontSaHex;

        byte rr = ParseByte(kv, "Radar.RingPlane.Color.Red", 255);
        byte rg = ParseByte(kv, "Radar.RingPlane.Color.Green", 255);
        byte rb = ParseByte(kv, "Radar.RingPlane.Color.Blue", 255);
        st.RadarRingHex = $"#{rr:X2}{rg:X2}{rb:X2}";
        st.RadarRingAlpha = ParseByte(kv, "Radar.RingPlane.Color.Alpha", 255);

        byte zr = ParseByte(kv, "Radar.ZPosBar.Bar.Color.Red", 200);
        byte zg = ParseByte(kv, "Radar.ZPosBar.Bar.Color.Green", 200);
        byte zb = ParseByte(kv, "Radar.ZPosBar.Bar.Color.Blue", 200);
        st.RadarZBarHex = $"#{zr:X2}{zg:X2}{zb:X2}";
        st.RadarZBarAlpha = ParseByte(kv, "Radar.ZPosBar.Bar.Color.Alpha", 200);

        st.RadarScaleX = ParseInt(kv, "Radar.Main.X-Scale", 94);
        st.RadarScaleY = ParseInt(kv, "Radar.Main.Y-Scale", 76);
        st.WantedStarSpacing = ParseInt(kv, "WantedStars.DistanceBetweenStars", 18);
        if (kv.TryGetValue("Money.Format.Positive", out var mf) && !string.IsNullOrWhiteSpace(mf))
            st.MoneyFormatPositive = mf;
        if (kv.TryGetValue("Clock.Format", out var cf) && !string.IsNullOrWhiteSpace(cf))
            st.ClockFormat = cf;

        return st;
    }

    public static void SaveIni(string gameDir, HudConfigState st)
    {
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir)) return;
        string iniPath = Path.Combine(gameDir, "InterfaceEditor.ini");

        Color rr = ParseRgb(st.RadarRingHex, Colors.White);
        Color zr = ParseRgb(st.RadarZBarHex, Color.FromRgb(200, 200, 200));

        var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HealthBar.Color"] = ToIeAbgr(st.HealthHex),
            ["ArmourBar.Color"] = ToIeAbgr(st.ArmourHex),
            ["BreathBar.Color"] = ToIeAbgr(st.BreathHex),
            ["Money.Color"] = ToIeAbgr(st.MoneyHex),
            ["WantedStars.Color"] = ToIeAbgr(st.WantedHex),
            ["Clock.Color"] = ToIeAbgr(st.ClockHex),
            ["Weapon.Ammo.Text.Color"] = ToIeAbgr(st.AmmoHex),
            ["Fonts.SA.Color"] = ToIeAbgr(st.FontSaHex),
            ["Fonts.GTA3.Color"] = ToIeAbgr(st.FontGta3Hex),
            ["Fonts.MenuBackGround.Color"] = ToIeAbgr(st.OutlineHex),

            ["Radar.RingPlane.Color.Red"] = rr.R.ToString(CultureInfo.InvariantCulture),
            ["Radar.RingPlane.Color.Green"] = rr.G.ToString(CultureInfo.InvariantCulture),
            ["Radar.RingPlane.Color.Blue"] = rr.B.ToString(CultureInfo.InvariantCulture),
            ["Radar.RingPlane.Color.Alpha"] = st.RadarRingAlpha.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part1.Color.Alpha"] = st.RadarRingAlpha.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part2.Color.Alpha"] = st.RadarRingAlpha.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part3.Color.Alpha"] = st.RadarRingAlpha.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part4.Color.Alpha"] = st.RadarRingAlpha.ToString(CultureInfo.InvariantCulture),

            ["Radar.ZPosBar.Bar.Color.Red"] = zr.R.ToString(CultureInfo.InvariantCulture),
            ["Radar.ZPosBar.Bar.Color.Green"] = zr.G.ToString(CultureInfo.InvariantCulture),
            ["Radar.ZPosBar.Bar.Color.Blue"] = zr.B.ToString(CultureInfo.InvariantCulture),
            ["Radar.ZPosBar.Bar.Color.Alpha"] = st.RadarZBarAlpha.ToString(CultureInfo.InvariantCulture),

            ["WantedStars.DistanceBetweenStars"] = Math.Clamp(st.WantedStarSpacing, 8, 40).ToString(CultureInfo.InvariantCulture),
            ["Money.Format.Positive"] = string.IsNullOrWhiteSpace(st.MoneyFormatPositive) ? "$%08d" : st.MoneyFormatPositive.Trim(),
            ["Clock.Format"] = string.IsNullOrWhiteSpace(st.ClockFormat) ? "*" : st.ClockFormat.Trim(),

            ["Radar.Main.X-Scale"] = st.RadarScaleX.ToString(CultureInfo.InvariantCulture),
            ["Radar.RingPlane.X-Scale"] = st.RadarScaleX.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part1.X-Scale"] = st.RadarScaleX.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part2.X-Scale"] = st.RadarScaleX.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part3.Y-Scale"] = st.RadarScaleX.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part4.X-Scale"] = st.RadarScaleX.ToString(CultureInfo.InvariantCulture),

            ["Radar.Main.Y-Scale"] = st.RadarScaleY.ToString(CultureInfo.InvariantCulture),
            ["Radar.RingPlane.Y-Scale"] = st.RadarScaleY.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part1.Y-Scale"] = st.RadarScaleY.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part2.Y-Scale"] = st.RadarScaleY.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part3.X-Scale"] = st.RadarScaleY.ToString(CultureInfo.InvariantCulture),
            ["Radar.Ring.Part4.Y-Scale"] = st.RadarScaleY.ToString(CultureInfo.InvariantCulture)
        };

        List<string> lines = File.Exists(iniPath)
            ? [.. File.ReadAllLines(iniPath)]
            : ["[Main]", "[Other]", "CheckExeVersion=1"];

        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool inMain = false;
        int mainInsertIdx = lines.Count;

        for (int i = 0; i < lines.Count; i++)
        {
            string tr = lines[i].Trim();
            if (tr.StartsWith('[') && tr.EndsWith(']'))
            {
                if (inMain) mainInsertIdx = i;
                inMain = tr.Equals("[Main]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inMain) continue;
            int eq = lines[i].IndexOf('=');
            if (eq <= 0) continue;
            string k = lines[i][..eq].Trim();
            if (updates.TryGetValue(k, out var newVal))
            {
                lines[i] = $"{k}={newVal}";
                written.Add(k);
            }
            mainInsertIdx = i + 1;
        }

        var missing = updates.Where(kv => !written.Contains(kv.Key)).Select(kv => $"{kv.Key}={kv.Value}").ToList();
        if (missing.Count > 0)
        {
            if (!lines.Any(l => l.Trim().Equals("[Main]", StringComparison.OrdinalIgnoreCase)))
            {
                lines.Insert(0, "[Main]");
                mainInsertIdx = 1;
            }
            lines.InsertRange(mainInsertIdx, missing);
        }

        File.WriteAllLines(iniPath, lines, Encoding.ASCII);
    }

    public static Color ParseRgb(string hex, Color fallback)
    {
        try
        {
            string clean = (hex ?? "").Trim();
            if (!clean.StartsWith('#')) clean = "#" + clean;
            if (clean.Length == 7 && ColorConverter.ConvertFromString(clean) is Color c)
                return c;
        }
        catch { }
        return fallback;
    }

    private static string FromIeAbgr(string val, string fallbackHex)
    {
        string clean = val.Trim().TrimStart('$', '#');
        if (clean.Length == 8 &&
            byte.TryParse(clean.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b) &&
            byte.TryParse(clean.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(clean.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r))
        {
            return $"#{r:X2}{g:X2}{b:X2}";
        }
        return fallbackHex;
    }

    private static string ToIeAbgr(string hex, byte alpha = 255)
    {
        var c = ParseRgb(hex, Colors.White);
        return $"${alpha:X2}{c.B:X2}{c.G:X2}{c.R:X2}";
    }

    private static Dictionary<string, string> ReadIniMain(string path)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool inMain = false;
        foreach (string line in File.ReadAllLines(path))
        {
            string tr = line.Trim();
            if (tr.StartsWith('[') && tr.EndsWith(']'))
            {
                inMain = tr.Equals("[Main]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inMain || tr.StartsWith(';') || tr.StartsWith('#')) continue;
            int eq = tr.IndexOf('=');
            if (eq > 0) d[tr[..eq].Trim()] = tr[(eq + 1)..].Trim();
        }
        return d;
    }

    private static byte ParseByte(Dictionary<string, string> d, string key, byte fb)
        => d.TryGetValue(key, out var s) && int.TryParse(s, out int v) ? (byte)Math.Clamp(v, 0, 255) : fb;

    private static int ParseInt(Dictionary<string, string> d, string key, int fb)
        => d.TryGetValue(key, out var s) && int.TryParse(s, out int v) ? v : fb;
}

/// <summary>
/// Pure C# RenderWare 3.6 TXD (0x1803FFFF) reader and lossless 32-bit BGRA8888 fist texture replacer for GTA San Andreas models\hud.txd.
/// </summary>
public static class TxdFistManager
{
    public static BitmapSource? ReadFistFromGameDir(string gameDir)
    {
        string txd = Path.Combine(gameDir, "models", "hud.txd");
        return File.Exists(txd) ? ReadTextureFromTxd(txd, "fist") : null;
    }

    public static BitmapSource? ReadTextureFromTxd(string txdPath, string targetName)
    {
        try
        {
            byte[] data = File.ReadAllBytes(txdPath);
            if (!TryLocateTextureChunk(data, targetName, out int texOff, out int texSz, out int structOff, out int structSz))
                return null;

            int stData = structOff + 12;
            uint rfmt = BitConverter.ToUInt32(data, stData + 72);
            uint d3d = BitConverter.ToUInt32(data, stData + 76);
            int w = BitConverter.ToUInt16(data, stData + 80);
            int h = BitConverter.ToUInt16(data, stData + 82);
            byte bpp = data[stData + 84];
            if (w <= 0 || h <= 0 || w > 2048 || h > 2048) return null;

            int mip0SizeOff = stData + 88;
            int mip0Bytes = BitConverter.ToInt32(data, mip0SizeOff);
            int pixOff = mip0SizeOff + 4;
            if (pixOff + mip0Bytes > structOff + 12 + structSz) return null;

            byte[] bgra = new byte[w * h * 4];
            if (d3d == 21 || d3d == 22 || (bpp == 32 && d3d < 0x1000))
            {
                Buffer.BlockCopy(data, pixOff, bgra, 0, Math.Min(bgra.Length, mip0Bytes));
                if (d3d == 22)
                {
                    for (int i = 3; i < bgra.Length; i += 4) bgra[i] = 255;
                }
            }
            else if (d3d == 0x31545844) // DXT1
            {
                DecodeDxt1(data, pixOff, w, h, bgra);
            }
            else if (d3d == 0x33545844) // DXT3
            {
                DecodeDxt3(data, pixOff, w, h, bgra);
            }
            else if (d3d == 0x34545844 || d3d == 0x35545844) // DXT4 / DXT5
            {
                DecodeDxt5(data, pixOff, w, h, bgra, premult: d3d == 0x34545844);
            }
            else
            {
                return null;
            }

            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public static BitmapSource BuildProcessedFistPreview(string imagePath, FistShapeMode shape, bool addBorder, Color borderColor, int targetSize = 256)
    {
        byte[] rawBytes = File.ReadAllBytes(imagePath);
        using var ms = new MemoryStream(rawBytes);
        var frame = BitmapFrame.Create(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);

        // Render centered uniform inside targetSize x targetSize with optional shape mask & border!
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            double sw = frame.PixelWidth;
            double sh = frame.PixelHeight;
            double scale = Math.Min(targetSize / sw, targetSize / sh);
            double dw = sw * scale;
            double dh = sh * scale;
            double ox = (targetSize - dw) * 0.5;
            double oy = (targetSize - dh) * 0.5;

            Geometry? clip = shape switch
            {
                FistShapeMode.Circle => new EllipseGeometry(new Rect(2, 2, targetSize - 4, targetSize - 4)),
                FistShapeMode.RoundedSquare => new RectangleGeometry(new Rect(2, 2, targetSize - 4, targetSize - 4), targetSize * 0.16, targetSize * 0.16),
                _ => null
            };
            if (clip != null) dc.PushClip(clip);
            dc.DrawImage(frame, new Rect(ox, oy, dw, dh));
            if (clip != null) dc.Pop();

            if (addBorder && shape != FistShapeMode.Original)
            {
                var pen = new Pen(new SolidColorBrush(borderColor), Math.Max(6, targetSize * 0.045));
                if (shape == FistShapeMode.Circle)
                    dc.DrawEllipse(null, pen, new Point(targetSize * 0.5, targetSize * 0.5), targetSize * 0.5 - 6, targetSize * 0.5 - 6);
                else
                    dc.DrawRoundedRectangle(null, pen, new Rect(6, 6, targetSize - 12, targetSize - 12), targetSize * 0.15, targetSize * 0.15);
            }
        }

        var rtb = new RenderTargetBitmap(targetSize, targetSize, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        // Convert Pbgra32 -> unpremultiplied Bgra32 for crisp GTA D3DFMT_A8R8G8B8 storage
        var bgra = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
        bgra.Freeze();
        return bgra;
    }

    public static (bool ok, string msg) PatchFistInGameDir(string gameDir, BitmapSource bgra256)
    {
        string txdPath = Path.Combine(gameDir, "models", "hud.txd");
        if (!File.Exists(txdPath))
            return (false, "Файл models\\hud.txd не найден в выбранной папке игры.");

        try
        {
            string bakPath = txdPath + ".orig.bak";
            if (!File.Exists(bakPath))
                File.Copy(txdPath, bakPath, overwrite: false);

            byte[] data = File.ReadAllBytes(txdPath);
            if (!TryLocateTextureChunk(data, "fist", out int texOff, out int texSz, out int structOff, out int structSz))
                return (false, "Текстура 'fist' не найдена внутри models\\hud.txd.");

            int w = bgra256.PixelWidth;
            int h = bgra256.PixelHeight;
            byte[] pixels = new byte[w * h * 4];
            BitmapSource src = bgra256.Format == PixelFormats.Bgra32
                ? bgra256
                : new FormatConvertedBitmap(bgra256, PixelFormats.Bgra32, null, 0);
            src.CopyPixels(pixels, w * 4, 0);

            // Build fresh 0x01 Struct payload: 88 byte RenderWare PC D3D9 header + uint32 mip0Size + BGRA8888 pixels
            byte[] newStructPayload = new byte[88 + 4 + pixels.Length];
            int oldStData = structOff + 12;
            uint rwVer = BitConverter.ToUInt32(data, structOff + 8);
            // Copy original 88-byte header template, preserving name & addressing
            Buffer.BlockCopy(data, oldStData, newStructPayload, 0, 88);
            // Platform 9 (GTA SA PC), filter 0x1102 (linear), RASTER_8888 (0x0500), D3DFMT_A8R8G8B8 (21)
            BitConverter.GetBytes((uint)9).CopyTo(newStructPayload, 0);
            BitConverter.GetBytes((uint)0x1102).CopyTo(newStructPayload, 4);
            BitConverter.GetBytes((uint)0x0500).CopyTo(newStructPayload, 72);
            BitConverter.GetBytes((uint)21).CopyTo(newStructPayload, 76);
            BitConverter.GetBytes((ushort)w).CopyTo(newStructPayload, 80);
            BitConverter.GetBytes((ushort)h).CopyTo(newStructPayload, 82);
            newStructPayload[84] = 32; // bpp = 32
            newStructPayload[85] = 1;  // mipmapCount = 1
            newStructPayload[86] = 4;  // rasterType = texture
            newStructPayload[87] = 0x01; // hasAlpha
            BitConverter.GetBytes(pixels.Length).CopyTo(newStructPayload, 88);
            Buffer.BlockCopy(pixels, 0, newStructPayload, 92, pixels.Length);

            // Wrap Struct + trailing Extension(0) inside new TextureNative chunk (0x15)
            int structChunkTotal = 12 + newStructPayload.Length;
            int extChunkTotal = 12; // 0x03 size=0
            int newTexPayloadSize = structChunkTotal + extChunkTotal;
            byte[] newTexChunk = new byte[12 + newTexPayloadSize];
            BitConverter.GetBytes((uint)0x15).CopyTo(newTexChunk, 0);
            BitConverter.GetBytes((uint)newTexPayloadSize).CopyTo(newTexChunk, 4);
            BitConverter.GetBytes(rwVer).CopyTo(newTexChunk, 8);

            // Child Struct header
            BitConverter.GetBytes((uint)0x01).CopyTo(newTexChunk, 12);
            BitConverter.GetBytes((uint)newStructPayload.Length).CopyTo(newTexChunk, 16);
            BitConverter.GetBytes(rwVer).CopyTo(newTexChunk, 20);
            Buffer.BlockCopy(newStructPayload, 0, newTexChunk, 24, newStructPayload.Length);

            // Child Extension header (0 bytes)
            int extOff = 12 + structChunkTotal;
            BitConverter.GetBytes((uint)0x03).CopyTo(newTexChunk, extOff);
            BitConverter.GetBytes((uint)0).CopyTo(newTexChunk, extOff + 4);
            BitConverter.GetBytes(rwVer).CopyTo(newTexChunk, extOff + 8);

            // Splice into root TexDictionary
            int oldTexTotal = 12 + texSz;
            int delta = newTexChunk.Length - oldTexTotal;
            byte[] output = new byte[data.Length + delta];
            Buffer.BlockCopy(data, 0, output, 0, texOff);
            Buffer.BlockCopy(newTexChunk, 0, output, texOff, newTexChunk.Length);
            int afterOld = texOff + oldTexTotal;
            Buffer.BlockCopy(data, afterOld, output, texOff + newTexChunk.Length, data.Length - afterOld);

            // Update root TexDictionary size at offset 4!
            uint oldRootSize = BitConverter.ToUInt32(data, 4);
            BitConverter.GetBytes((uint)(oldRootSize + delta)).CopyTo(output, 4);

            File.WriteAllBytes(txdPath, output);
            return (true, $"Иконка кулака вшена в models\\hud.txd ({w}×{h} 32-bit RGBA).");
        }
        catch (Exception ex)
        {
            return (false, $"Ошибка обновления hud.txd: {ex.Message}");
        }
    }

    public static (bool ok, string msg) RestoreOriginalHudTxd(string gameDir)
    {
        string txdPath = Path.Combine(gameDir, "models", "hud.txd");
        string bakPath = txdPath + ".orig.bak";
        if (!File.Exists(bakPath))
            return (false, "Резервная копия models\\hud.txd.orig.bak ещё не создана.");
        File.Copy(bakPath, txdPath, overwrite: true);
        return (true, "Восстановлен исходный models\\hud.txd со стандартной иконкой кулака.");
    }

    private static bool TryLocateTextureChunk(byte[] data, string targetName, out int texOff, out int texSz, out int structOff, out int structSz)
    {
        texOff = texSz = structOff = structSz = 0;
        if (data.Length < 12 || BitConverter.ToUInt32(data, 0) != 0x16) return false;
        int rootEnd = Math.Min(data.Length, 12 + BitConverter.ToInt32(data, 4));
        int pos = 12;
        while (pos + 12 <= rootEnd)
        {
            uint t = BitConverter.ToUInt32(data, pos);
            int sz = BitConverter.ToInt32(data, pos + 4);
            if (pos + 12 + sz > rootEnd) break;
            if (t == 0x15)
            {
                int sub = pos + 12;
                int subEnd = sub + sz;
                while (sub + 12 <= subEnd)
                {
                    uint ct = BitConverter.ToUInt32(data, sub);
                    int csz = BitConverter.ToInt32(data, sub + 4);
                    if (ct == 0x01 && csz >= 88)
                    {
                        string name = ReadFixedAscii(data, sub + 12 + 8, 32);
                        if (string.Equals(name, targetName, StringComparison.OrdinalIgnoreCase))
                        {
                            texOff = pos; texSz = sz; structOff = sub; structSz = csz;
                            return true;
                        }
                    }
                    sub += 12 + csz;
                }
            }
            pos += 12 + sz;
        }
        return false;
    }

    private static string ReadFixedAscii(byte[] data, int off, int maxLen)
    {
        int len = 0;
        while (len < maxLen && off + len < data.Length && data[off + len] != 0) len++;
        return Encoding.ASCII.GetString(data, off, len);
    }

    private static void DecodeRgb565(ushort c, out byte r, out byte g, out byte b)
    {
        r = (byte)(((c >> 11) & 31) * 255 / 31);
        g = (byte)(((c >> 5) & 63) * 255 / 63);
        b = (byte)((c & 31) * 255 / 31);
    }

    private static void DecodeDxt1(byte[] src, int off, int w, int h, byte[] bgra)
    {
        Span<byte> cr = stackalloc byte[4]; Span<byte> cg = stackalloc byte[4]; Span<byte> cb = stackalloc byte[4]; Span<byte> ca = stackalloc byte[4];
        int pos = off;
        for (int by = 0; by < h / 4; by++)
        for (int bx = 0; bx < w / 4; bx++)
        {
            ushort c0 = BitConverter.ToUInt16(src, pos);
            ushort c1 = BitConverter.ToUInt16(src, pos + 2);
            uint bits = BitConverter.ToUInt32(src, pos + 4);
            pos += 8;
            DecodeRgb565(c0, out byte r0, out byte g0, out byte b0);
            DecodeRgb565(c1, out byte r1, out byte g1, out byte b1);
            cr[0] = r0; cg[0] = g0; cb[0] = b0; ca[0] = 255;
            cr[1] = r1; cg[1] = g1; cb[1] = b1; ca[1] = 255;
            if (c0 > c1)
            {
                cr[2] = (byte)((2 * r0 + r1) / 3); cg[2] = (byte)((2 * g0 + g1) / 3); cb[2] = (byte)((2 * b0 + b1) / 3); ca[2] = 255;
                cr[3] = (byte)((r0 + 2 * r1) / 3); cg[3] = (byte)((g0 + 2 * g1) / 3); cb[3] = (byte)((b0 + 2 * b1) / 3); ca[3] = 255;
            }
            else
            {
                cr[2] = (byte)((r0 + r1) / 2); cg[2] = (byte)((g0 + g1) / 2); cb[2] = (byte)((b0 + b1) / 2); ca[2] = 255;
                cr[3] = 0; cg[3] = 0; cb[3] = 0; ca[3] = 0;
            }
            for (int py = 0; py < 4; py++)
            for (int px = 0; px < 4; px++)
            {
                int idx = (int)((bits >> ((py * 4 + px) * 2)) & 3);
                int di = ((by * 4 + py) * w + (bx * 4 + px)) * 4;
                bgra[di] = cb[idx]; bgra[di + 1] = cg[idx]; bgra[di + 2] = cr[idx]; bgra[di + 3] = ca[idx];
            }
        }
    }

    private static void DecodeDxt3(byte[] src, int off, int w, int h, byte[] bgra)
    {
        Span<byte> cr = stackalloc byte[4]; Span<byte> cg = stackalloc byte[4]; Span<byte> cb = stackalloc byte[4];
        int pos = off;
        for (int by = 0; by < h / 4; by++)
        for (int bx = 0; bx < w / 4; bx++)
        {
            ulong abits = BitConverter.ToUInt64(src, pos);
            ushort c0 = BitConverter.ToUInt16(src, pos + 8);
            ushort c1 = BitConverter.ToUInt16(src, pos + 10);
            uint cbits = BitConverter.ToUInt32(src, pos + 12);
            pos += 16;
            DecodeRgb565(c0, out byte r0, out byte g0, out byte b0);
            DecodeRgb565(c1, out byte r1, out byte g1, out byte b1);
            cr[0] = r0; cg[0] = g0; cb[0] = b0; cr[1] = r1; cg[1] = g1; cb[1] = b1;
            cr[2] = (byte)((2 * r0 + r1) / 3); cg[2] = (byte)((2 * g0 + g1) / 3); cb[2] = (byte)((2 * b0 + b1) / 3);
            cr[3] = (byte)((r0 + 2 * r1) / 3); cg[3] = (byte)((g0 + 2 * g1) / 3); cb[3] = (byte)((b0 + 2 * b1) / 3);
            for (int py = 0; py < 4; py++)
            for (int px = 0; px < 4; px++)
            {
                int i = py * 4 + px;
                int ci = (int)((cbits >> (i * 2)) & 3);
                byte a = (byte)(((abits >> (i * 4)) & 0xF) * 17);
                int di = ((by * 4 + py) * w + (bx * 4 + px)) * 4;
                bgra[di] = cb[ci]; bgra[di + 1] = cg[ci]; bgra[di + 2] = cr[ci]; bgra[di + 3] = a;
            }
        }
    }

    private static void DecodeDxt5(byte[] src, int off, int w, int h, byte[] bgra, bool premult)
    {
        int pos = off;
        Span<byte> alphas = stackalloc byte[8];
        Span<byte> cr = stackalloc byte[4]; Span<byte> cg = stackalloc byte[4]; Span<byte> cb = stackalloc byte[4];
        for (int by = 0; by < h / 4; by++)
        for (int bx = 0; bx < w / 4; bx++)
        {
            byte a0 = src[pos], a1 = src[pos + 1];
            ulong abits = 0;
            for (int k = 0; k < 6; k++) abits |= (ulong)src[pos + 2 + k] << (k * 8);
            ushort c0 = BitConverter.ToUInt16(src, pos + 8);
            ushort c1 = BitConverter.ToUInt16(src, pos + 10);
            uint cbits = BitConverter.ToUInt32(src, pos + 12);
            pos += 16;

            alphas[0] = a0; alphas[1] = a1;
            if (a0 > a1)
            {
                for (int k = 1; k <= 6; k++) alphas[1 + k] = (byte)(((7 - k) * a0 + k * a1) / 7);
            }
            else
            {
                for (int k = 1; k <= 4; k++) alphas[1 + k] = (byte)(((5 - k) * a0 + k * a1) / 5);
                alphas[6] = 0; alphas[7] = 255;
            }

            DecodeRgb565(c0, out byte r0, out byte g0, out byte b0);
            DecodeRgb565(c1, out byte r1, out byte g1, out byte b1);
            cr[0] = r0; cg[0] = g0; cb[0] = b0; cr[1] = r1; cg[1] = g1; cb[1] = b1;
            cr[2] = (byte)((2 * r0 + r1) / 3); cg[2] = (byte)((2 * g0 + g1) / 3); cb[2] = (byte)((2 * b0 + b1) / 3);
            cr[3] = (byte)((r0 + 2 * r1) / 3); cg[3] = (byte)((g0 + 2 * g1) / 3); cb[3] = (byte)((b0 + 2 * b1) / 3);

            for (int py = 0; py < 4; py++)
            for (int px = 0; px < 4; px++)
            {
                int i = py * 4 + px;
                byte a = alphas[(int)((abits >> (i * 3)) & 7)];
                int ci = (int)((cbits >> (i * 2)) & 3);
                byte r = cr[ci], g = cg[ci], b = cb[ci];
                if (premult && a > 0 && a < 255)
                {
                    r = (byte)Math.Min(255, r * 255 / a);
                    g = (byte)Math.Min(255, g * 255 / a);
                    b = (byte)Math.Min(255, b * 255 / a);
                }
                int di = ((by * 4 + py) * w + (bx * 4 + px)) * 4;
                bgra[di] = b; bgra[di + 1] = g; bgra[di + 2] = r; bgra[di + 3] = a;
            }
        }
    }
}
