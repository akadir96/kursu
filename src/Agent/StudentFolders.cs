using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Öğrencinin masaüstündeki paylaşılan klasör:
//   Masaüstü\Kürsü\Öğretmenden Gelenler   <- öğretmenin gönderdiği dosyalar buraya düşer
//   Masaüstü\Kürsü\Öğretmene Gönder       <- öğrenci buraya koyar; öğretmen "Dosyaları topla" deyince gider
// Ajan her açılışta klasörleri oluşturur (silinmişse geri gelir). Her öğrenci hesabının kendi
// masaüstü olduğu için bunu kurulum değil ajan yapar.
public static class StudentFolders
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Brand.Name);
    public static string Incoming => Path.Combine(Root, "Öğretmenden Gelenler");
    public static string Outgoing => Path.Combine(Root, "Öğretmene Gönder");

    public static void Ensure()
    {
        try
        {
            Directory.CreateDirectory(Incoming);
            Directory.CreateDirectory(Outgoing);
        }
        catch { /* masaüstü yazılamıyorsa dosya paylaşımı çalışmaz ama uygulama sürer */ }
    }

    // Kürsü klasörünün İÇİNDEKİ her şeyi siler (iki alt klasör boş olarak geri oluşturulur).
    // Silinen öğe sayısını döner. Açık (kilitli) dosyalar atlanır.
    public static int Clear()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        // Masaüstü yolu bulunamazsa göreli bir yolda (çalışma klasörü) silme yapılmasın.
        if (string.IsNullOrEmpty(desktop) || !Path.IsPathRooted(desktop)) return 0;
        var root = new DirectoryInfo(Path.Combine(desktop, Brand.Name));
        if (!root.Exists || (root.Attributes & FileAttributes.ReparsePoint) != 0) { Ensure(); return 0; }

        var removed = 0;
        foreach (var e in root.EnumerateFileSystemInfos())
            removed += DeleteEntry(e);
        Ensure();
        return removed;
    }

    private static int DeleteEntry(FileSystemInfo e)
    {
        try
        {
            if (e is DirectoryInfo d && (d.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                var n = 0;
                foreach (var c in d.EnumerateFileSystemInfos()) n += DeleteEntry(c);
                // "Öğretmenden Gelenler" / "Öğretmene Gönder" klasörlerinin kendisi kalır.
                if (!string.Equals(d.FullName, Incoming, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(d.FullName, Outgoing, StringComparison.OrdinalIgnoreCase))
                {
                    d.Delete(recursive: false); n++;
                }
                return n;
            }
            // Dosya ya da bağlantı (bağlantının gösterdiği yere dokunulmaz).
            if (e is DirectoryInfo link) link.Delete();
            else { e.Attributes = FileAttributes.Normal; e.Delete(); } // salt okunur da silinsin
            return 1;
        }
        catch { return 0; } // açık dosya vb.: atla
    }

    // Öğretmene gönderilecek dosyalar: yalnız klasörün kendisindeki dosyalar; gizli/geçici olanlar hariç
    // (ör. Word'ün açıkken oluşturduğu "~$Ödev.docx" kilit dosyası).
    public static List<string> FilesToSend()
    {
        try
        {
            return new DirectoryInfo(Outgoing).GetFiles()
                .Where(f => !f.Name.StartsWith("~$") && !f.Name.StartsWith(".")
                            && (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0
                            && f.Length <= FileTransfer.MaxFileBytes)
                .Select(f => f.FullName).ToList();
        }
        catch { return new(); }
    }
}
