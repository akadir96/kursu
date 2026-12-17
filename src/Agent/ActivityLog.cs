using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Öğrenci etkinlik kaydı (1.4.7+). Öğrencinin kendi bilgisayarında, günde bir dosya:
// C:\ProgramData\Kursu\etkinlik\2026-12-17.log. 30 günden eskiler silinir. Öğretmen konsoldan
// "Etkinlik kaydı" ile ister; dosya öğretmene gönderilir. Ekran görüntüsü ve klavye kaydı YOK.
// Satır biçimi: "09:03:12<TAB>tür<TAB>metin" (tür: giris, acik, site, ogretmen, sistem).
public static class ActivityLog
{
    public const int KeepDays = 30;
    private static readonly object Lock = new();

    public static string Dir => Path.Combine(MachinePaths.DataDir, "etkinlik");
    public static string FileFor(DateTime day) => Path.Combine(Dir, day.ToString("yyyy-MM-dd") + ".log");

    public static void Write(string kind, string text, DateTime? at = null)
    {
        var t = at ?? DateTime.Now;
        text = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(FileFor(t), $"{t:HH:mm:ss}\t{kind}\t{text}\r\n", Encoding.UTF8);
            }
        }
        catch { /* disk dolu / izin yok: kayıt atlanır, uygulama çalışmaya devam eder */ }
    }

    public static void Cleanup()
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var f in Directory.GetFiles(Dir, "*.log"))
                if (DateTime.TryParse(Path.GetFileNameWithoutExtension(f), out var d) && d < DateTime.Today.AddDays(-KeepDays))
                    File.Delete(f);
        }
        catch { }
    }

    // Öğretmene gönderilecek dosya. O gün kayıt yoksa açıklama içeren geçici dosya.
    public static string FileToSend(DateTime day)
    {
        var f = FileFor(day);
        lock (Lock)
        {
            if (File.Exists(f))
            {
                // Açık dosyanın kopyası (gönderirken yazılmaya devam edebilir).
                var copy = Path.Combine(Path.GetTempPath(), $"kursu-etkinlik-{day:yyyy-MM-dd}.log");
                File.Copy(f, copy, overwrite: true);
                return copy;
            }
        }
        var empty = Path.Combine(Path.GetTempPath(), $"kursu-etkinlik-{day:yyyy-MM-dd}.log");
        File.WriteAllText(empty, "", Encoding.UTF8);
        return empty;
    }
}

// Öndeki pencereyi izler: program, pencere başlığı ve tarayıcıysa site adresi. En az 5 sn öne kalan
// pencereler kaydedilir (alt+tab ile hızlı geçişler kaydı doldurmasın). Kürsü'nün kendi ekranları atlanır.
public sealed class ActivityTracker
{
    private static readonly TimeSpan Stable = TimeSpan.FromSeconds(5);
    private string _lastWritten = "";
    private (string key, string kind, string text, DateTime since)? _candidate;
    private IntPtr _urlHwnd; private string _urlTitle = ""; private string? _url;

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { Tick(); } catch { }
            try { await Task.Delay(2000, ct); } catch { break; }
        }
    }

    private void Tick()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == Environment.ProcessId) return; // giriş / kilit / yansıtma ekranı
        string proc;
        try { proc = Process.GetProcessById((int)pid).ProcessName; } catch { return; }
        var sb = new StringBuilder(512);
        GetWindowText(hwnd, sb, sb.Capacity);
        var title = sb.ToString().Trim();
        if (title.Length == 0 || proc.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase)
            || proc.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) || proc.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
            return;

        string kind, text, key;
        if (BrowserUrl.IsBrowser(proc))
        {
            // Adres yalnız sekme / sayfa değişince (başlık değişince) yeniden okunur.
            if (hwnd != _urlHwnd || title != _urlTitle) { _url = BrowserUrl.Read(hwnd); _urlHwnd = hwnd; _urlTitle = title; }
            kind = "site";
            text = $"{Friendly(proc)} — {title}" + (_url is null ? "" : $" — {_url}");
            key = $"{proc}|{title}|{_url}";
        }
        else
        {
            kind = "acik";
            text = $"{Friendly(proc)} — {title}";
            key = $"{proc}|{title}";
        }

        var now = DateTime.Now;
        if (_candidate is null || _candidate.Value.key != key) { _candidate = (key, kind, text, now); return; }
        if (key != _lastWritten && now - _candidate.Value.since >= Stable)
        {
            ActivityLog.Write(_candidate.Value.kind, _candidate.Value.text, _candidate.Value.since);
            _lastWritten = key;
        }
    }

    private static string Friendly(string proc) => proc.ToLowerInvariant() switch
    {
        "chrome" => "Chrome", "msedge" => "Edge", "firefox" => "Firefox", "opera" => "Opera", "brave" => "Brave",
        "browser" => "Yandex", "vivaldi" => "Vivaldi", "explorer" => "Dosya Gezgini", "winword" => "Word",
        "excel" => "Excel", "powerpnt" => "PowerPoint", "notepad" => "Not Defteri", "mspaint" => "Paint",
        _ => proc,
    };

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder s, int max);
}
