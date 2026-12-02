using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ClassroomControl.Server;

// Toplu açma: kapalı bilgisayarlara "sihirli paket" (6×FF + 16×MAC) gönderir. Tek küçük UDP paketi.
// Koşul: bilgisayarın BIOS/UEFI'sinde "Wake on LAN" açık olmalı ve kablolu ağa bağlı olmalı.
public static class WakeOnLan
{
    public static int Send(IEnumerable<string> macs)
    {
        var targets = Broadcasts().ToList();
        var sent = 0;
        using var udp = new UdpClient { EnableBroadcast = true };
        foreach (var mac in macs.Distinct())
        {
            var bytes = Parse(mac);
            if (bytes is null) continue;
            var packet = new byte[6 + 16 * 6];
            for (var i = 0; i < 6; i++) packet[i] = 0xFF;
            for (var r = 0; r < 16; r++) Buffer.BlockCopy(bytes, 0, packet, 6 + r * 6, 6);
            foreach (var ip in targets)
                foreach (var port in new[] { 9, 7 })
                    try { udp.Send(packet, packet.Length, new IPEndPoint(ip, port)); } catch { }
            sent++;
        }
        return sent;
    }

    private static byte[]? Parse(string mac)
    {
        var hex = new string(mac.Where(Uri.IsHexDigit).ToArray());
        return hex.Length == 12 ? Convert.FromHexString(hex) : null;
    }

    // Genel yayın + her etkin ağ kartının alt ağ yayın adresi (bazı yönlendiriciler genel yayını iletmez).
    private static IEnumerable<IPAddress> Broadcasts()
    {
        yield return IPAddress.Broadcast;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
            foreach (var ua in ni.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask is not null))
            {
                var ip = ua.Address.GetAddressBytes(); var mask = ua.IPv4Mask.GetAddressBytes();
                if (IPAddress.IsLoopback(ua.Address)) continue;
                var b = new byte[4];
                for (var i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~mask[i]);
                yield return new IPAddress(b);
            }
    }
}
