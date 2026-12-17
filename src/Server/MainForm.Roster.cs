using System.Globalization;
using System.Text.RegularExpressions;
using ClassroomControl.Shared;

namespace ClassroomControl.Server;

// Sınıf / öğrenci listesi (1.4.7+). Öğrenci giriş ekranında sınıfını ve adını listeden seçer;
// listede yoksa yazar ve öğretmen onaylayınca listeye eklenir. Öğretmen "Sınıf listesi"
// ekranından düzeltir / siler. Liste her değişince bağlı öğrencilerin giriş ekranına gönderilir.
public sealed partial class MainForm
{
    private readonly object _rosterLock = new();
    private readonly Dictionary<string, string> _pendingClass = new(); // agentId → istekteki sınıf

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // "9-A" < "10-A" < "Hazırlık-B": önce baştaki sayı, sonra metin.
    internal static int CompareClass(string a, string b)
    {
        static (int, string) key(string s)
        {
            var m = Regex.Match(s, @"^\d+");
            return (m.Success && int.TryParse(m.Value, out var n) ? n : int.MaxValue, s);
        }
        var (na, sa) = key(a); var (nb, sb) = key(b);
        return na != nb ? na.CompareTo(nb) : string.Compare(sa, sb, Tr, CompareOptions.IgnoreCase);
    }

    private Roster BuildRoster()
    {
        lock (_rosterLock)
            return new Roster(_settings.Roster
                .OrderBy(kv => kv.Key, Comparer<string>.Create(CompareClass))
                .Select(kv => new RosterClass(kv.Key, kv.Value.OrderBy(n => n, StringComparer.Create(Tr, true)).ToList()))
                .ToList());
    }

    // Onaylanan öğrenciyi listeye ekle (zaten varsa dokunma). Eklendiyse true.
    private bool AddToRoster(string cls, string name)
    {
        cls = RosterText.Class(cls);
        name = RosterText.Student(name);
        if (cls.Length == 0 || name.Length == 0) return false;
        lock (_rosterLock)
        {
            var key = _settings.Roster.Keys.FirstOrDefault(k => RosterText.Same(k, cls));
            if (key is null) _settings.Roster[key = cls] = new List<string>();
            var list = _settings.Roster[key];
            if (list.Any(n => RosterText.Same(n, name))) return false;
            list.Add(name);
        }
        return true;
    }

    // Kaydet ve bağlı öğrencilerin giriş ekranlarını güncelle.
    private void RosterChanged()
    {
        _settings.Save();
        var roster = BuildRoster();
        _ = _server.BroadcastRosterAsync(roster, _cts.Token);
    }

    private void OpenRosterEditor(IWin32Window? owner = null)
    {
        Dictionary<string, List<string>> copy;
        lock (_rosterLock) copy = _settings.Roster.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
        using var dlg = new RosterForm(copy);
        dlg.ShowDialog(owner ?? this);
        if (!dlg.Changed) return;
        lock (_rosterLock) _settings.Roster = dlg.Result;
        RosterChanged();
        Log("Sınıf listesi güncellendi");
    }

    // ---- Etkinlik kaydı (kayıt öğrencinin bilgisayarında; burada yalnız görüntülenir) ----

    private readonly Dictionary<string, ActivityForm> _activityForms = new();
    private readonly FileAssembler _activityIncoming = new();
    private static string ActivityTemp => Path.Combine(Path.GetTempPath(), "Kursu-etkinlik");

    private void OpenActivity(string agentId)
    {
        if (_activityForms.TryGetValue(agentId, out var open) && !open.IsDisposed) { open.Activate(); return; }
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        if (a is null) return;
        var title = string.IsNullOrWhiteSpace(a.StudentName) ? a.PcName : $"{a.PcName} · {a.StudentName}";
        var f = new ActivityForm(agentId, title, day =>
        {
            var online = _registry.All.FirstOrDefault(x => x.AgentId == agentId)?.Online == true;
            if (online) Send(agentId, new Command(CmdAction.GetActivity, Text: day.ToString("yyyy-MM-dd")));
            return online;
        });
        f.FormClosed += (_, _) => _activityForms.Remove(agentId);
        _activityForms[agentId] = f;
        f.Show(this);
    }

    // Ağ iş parçacığında çağrılır.
    private void OnActivityChunk(string agentId, FileChunk chunk)
    {
        string? done;
        try { done = _activityIncoming.Add(chunk, Path.Combine(ActivityTemp, FileTransfer.SafeName(agentId)), overwrite: true); }
        catch { return; }
        if (done is null) return;
        BeginInvoke(() =>
        {
            if (_activityForms.TryGetValue(agentId, out var f) && !f.IsDisposed) f.Received(done);
        });
    }

    private void ApplyTeacherName()
    {
        _announcer.Name = _settings.AnnouncedName;
    }
}
