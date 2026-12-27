using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SampLauncher.Models;

namespace SampLauncher.Services;

public static class SampQueryService
{
    private static readonly Encoding Win1251;

    static SampQueryService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Win1251 = Encoding.GetEncoding(1251);
    }

    public static async Task<ServerEntry> QueryServerAsync(ServerEntry server, int timeoutMs = 1500)
    {
        var result = new ServerEntry
        {
            Name = server.Name,
            Description = server.Description,
            Host = server.Host,
            Port = server.Port,
            Hostname = server.Hostname,
            GameMode = server.GameMode,
            Language = server.Language,
            IsPinned = server.IsPinned,
            PinOrder = server.PinOrder,
            LastPlayedTicks = server.LastPlayedTicks
        };

        try
        {
            var addrs = await Dns.GetHostAddressesAsync(server.Host);
            var ip = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ip == null) return result;

            byte[] ipBytes = ip.GetAddressBytes();
            byte[] packet =
            [
                (byte)'S', (byte)'A', (byte)'M', (byte)'P',
                ipBytes[0], ipBytes[1], ipBytes[2], ipBytes[3],
                (byte)(server.Port & 0xFF),
                (byte)((server.Port >> 8) & 0xFF),
                (byte)'i'
            ];

            using var udp = new UdpClient();
            udp.Client.SendTimeout = timeoutMs;
            udp.Client.ReceiveTimeout = timeoutMs;
            var ep = new IPEndPoint(ip, server.Port);

            var sw = Stopwatch.StartNew();
            await udp.SendAsync(packet, packet.Length, ep);

            using var cts = new CancellationTokenSource(timeoutMs);
            var resp = await udp.ReceiveAsync(cts.Token);
            sw.Stop();

            byte[] d = resp.Buffer;
            if (d.Length < 16 || d[0] != 'S' || d[1] != 'A' || d[2] != 'M' || d[3] != 'P')
                return result;

            result.IsOnline = true;
            result.PingMs = Math.Max(1, (int)sw.ElapsedMilliseconds);

            int pos = 11;
            if (pos + 5 > d.Length) return result;
            pos += 1; // passworded byte
            result.Players = BitConverter.ToUInt16(d, pos); pos += 2;
            result.MaxPlayers = BitConverter.ToUInt16(d, pos); pos += 2;

            result.Hostname = ReadLenStr(d, ref pos);
            result.GameMode = ReadLenStr(d, ref pos);
            result.Language = ReadLenStr(d, ref pos);
        }
        catch
        {
            result.IsOnline = false;
            result.PingMs = -1;
        }

        return result;
    }

    private static string ReadLenStr(byte[] d, ref int pos)
    {
        if (pos + 4 > d.Length) return "";
        int len = BitConverter.ToInt32(d, pos);
        pos += 4;
        if (len <= 0 || pos + len > d.Length) return "";
        string s = Win1251.GetString(d, pos, len);
        pos += len;
        return s.Trim('\0', ' ');
    }
}

