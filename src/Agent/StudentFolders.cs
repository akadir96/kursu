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
