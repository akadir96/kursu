using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace ClassroomControl.Agent;

// Bilgisayarın kalıcı kimliği. BİLGİSAYARA bağlıdır, Windows hesabına değil: aynı bilgisayara
// farklı bir öğrenci hesabıyla girilse de öğretmen konsolunda aynı kutu kullanılır.
//
// Kaynaklar: Windows'un MachineGuid'i + bilgisayar adı + DONANIM numarası.
// Donanım numarası şart: okul laboratuvarlarında bilgisayarlar aynı disk görüntüsünden (imaj)
// kurulur; MachineGuid ve çoğu zaman bilgisayar adı da kopyalanır. 1.3.1 öncesinde bu
// bilgisayarlar tek kimlik paylaşıyordu ve öğretmenin onayı yanlış bilgisayara gidiyordu.
//  - Önce anakartın SMBIOS sistem UUID'si (her anakartta farklı),
//  - geçersiz/varsayılan ise (bazı anakartlarda herkeste aynı) fiziksel ağ kartının MAC adresi.
public static class AgentIdentity
{
    public static string LoadOrCreate()
    {
        var machineGuid = ReadMachineGuid();
        var hw = HardwareId();
        if (string.IsNullOrEmpty(machineGuid) && string.IsNullOrEmpty(hw)) return LegacyPerUserId();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{machineGuid}|{Environment.MachineName.ToUpperInvariant()}|{hw}"));
        return "m" + Convert.ToHexString(bytes, 0, 16).ToLowerInvariant();
    }

    // Tanı için (öğretmen konsolunda değil; test ve günlük amaçlı).
    public static string HardwareId() => SmbiosUuid() ?? PrimaryMac() ?? "";

    private static string? ReadMachineGuid()
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                                       .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            return key?.GetValue("MachineGuid") as string;
        }
        catch { return null; }
    }

    // ---- SMBIOS tip 1 (Sistem Bilgisi) UUID'si: GetSystemFirmwareTable('RSMB') ----
    [DllImport("kernel32.dll")]
    private static extern uint GetSystemFirmwareTable(uint provider, uint tableId, byte[]? buffer, uint size);

    // Üreticilerin sık kullandığı "boş" UUID'ler: bunlar herkeste aynıdır, kimlik için kullanılmaz.
    private static readonly HashSet<string> BadUuids = new(StringComparer.OrdinalIgnoreCase)
    {
        "00000000000000000000000000000000", "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF",
        "03000200040005000006000700080009", // yaygın OEM varsayılanı
    };

    private static string? SmbiosUuid()
    {
        try
        {
            const uint RSMB = 0x52534D42;
            var size = GetSystemFirmwareTable(RSMB, 0, null, 0);
            if (size == 0) return null;
            var buf = new byte[size];
            if (GetSystemFirmwareTable(RSMB, 0, buf, size) == 0) return null;

            // RawSMBIOSData: 4 bayt sürüm + 4 bayt uzunluk, ardından tablolar.
            var len = BitConverter.ToInt32(buf, 4);
            var i = 8; var end = Math.Min(buf.Length, 8 + len);
            while (i + 4 <= end)
            {
                var type = buf[i]; var hlen = buf[i + 1];
                if (hlen < 4) break;
                if (type == 1 && hlen >= 0x19 && i + 0x18 < end)
                {
                    var hex = Convert.ToHexString(buf, i + 8, 16);
                    return BadUuids.Contains(hex) ? null : hex;
                }
                if (type == 127) break; // tablo sonu
                // Biçimli alanı atla, sonra çift sıfırla biten metin alanını atla.
                var j = i + hlen;
                while (j + 1 < end && !(buf[j] == 0 && buf[j + 1] == 0)) j++;
                i = j + 2;
            }
        }
        catch { }
        return null;
    }

    // Fiziksel (kablolu ya da kablosuz) ağ kartlarının en küçük MAC adresi — sanal kartlar hariç.
    private static string? PrimaryMac() => AllMacs().FirstOrDefault();

    // Tüm fiziksel ağ kartlarının MAC'leri (sıralı). Toplu açma (Wake-on-LAN) için öğretmene bildirilir.
    public static string[] AllMacs()
    {
        try
        {
            string[] virt = { "virtual", "hyper-v", "vmware", "virtualbox", "vpn", "tap", "bluetooth", "loopback", "pseudo", "wan miniport" };
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet)
                .Where(n => !virt.Any(v => n.Description.Contains(v, StringComparison.OrdinalIgnoreCase)))
                .Select(n => n.GetPhysicalAddress().ToString())
                .Where(m => m.Length == 12 && m != "000000000000")
                .Distinct()
                .OrderBy(m => m, StringComparer.Ordinal)
                .ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    private static string LegacyPerUserId()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kursu");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "agent-id.txt");
        if (File.Exists(file))
        {
            var existing = File.ReadAllText(file).Trim();
            if (!string.IsNullOrWhiteSpace(existing)) return existing;
        }
        var id = Guid.NewGuid().ToString("N");
        File.WriteAllText(file, id);
        return id;
    }
}
