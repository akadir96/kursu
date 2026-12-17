using System.Drawing;
using System.Text;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// 1.4 eklemeleri: ses kapatma, sohbet, yardım isteği, uzaktan kontrol, toplu açma. (Yoklama raporu 1.4.1'de kullanıcı isteğiyle kaldırıldı.)
// Hepsi ağı az yorar: yalnız küçük mesajlar; görüntü yalnız uzaktan kontrolde ve yalnız o bilgisayardan.
public sealed partial class MainForm
{
    private readonly Dictionary<string, DateTime> _help = new();             // el kaldıranlar
    private readonly Dictionary<string, TeacherChatForm> _chats = new();
    private readonly Dictionary<string, RemoteControlForm> _remotes = new();
    private readonly Dictionary<string, bool> _wantMuted = new();
    private bool _allMuted;
    private readonly RoundPanel _helpCard = new();
    private string _helpSig = "";
    private readonly ContextMenuStrip _soundMenu = new();

    private void InitExtras()
    {
        _server.OnChat += (id, m) => BeginInvoke(() => ReceiveChat(id, m.Text));
        _server.OnHelp += (id, cancel) =>
        {
            lock (_lock) { if (cancel) _help.Remove(id); else _help[id] = DateTime.UtcNow; }
            if (!cancel) Log($"{PcName(id)}: yardım istiyor");
        };
        _server.OnMacs += (id, name, macs) =>
        {
            lock (_lock)
            {
                _settings.KnownPcs[id] = new ServerSettings.KnownPc { Name = name, Macs = macs, LastSeenUtc = DateTime.UtcNow };
            }
            BeginInvoke(() => _settings.Save());
        };

        _soundMenu.Renderer = Theme.MenuRenderer();
        _soundMenu.BackColor = Theme.Menu; _soundMenu.Font = Ui.F(13); _soundMenu.ShowImageMargin = false;
        _soundMenu.Items.Add(MenuItem("Tüm sesleri kapat", () => SetMuteAll(true)));
        _soundMenu.Items.Add(MenuItem("Tüm sesleri aç (%50 seviyede)", () => SetMuteAll(false)));
    }

    private string PcName(string id) => _registry.All.FirstOrDefault(a => a.AgentId == id)?.PcName ?? "PC";

    private static ToolStripMenuItem MenuItem(string text, Action onClick, Color? color = null)
    {
        var it = new ToolStripMenuItem(text) { ForeColor = color ?? Theme.Text, Padding = new Padding(Ui.Px(4), Ui.Px(5), Ui.Px(4), Ui.Px(5)) };
        it.Click += (_, _) => onClick();
        return it;
    }

    // Üst çubuk: ses düğmesi
    private RoundButton BuildSoundButton()
    {
        RoundButton b = null!;
        b = ToolButton("", Glyph.Speaker, primary: false, () => _soundMenu.Show(b, new Point(0, b.Height + Ui.Px(4))));
        b.Width = Ui.Px(44);
        b.AccessibleName = "Ses";
        new ToolTip().SetToolTip(b, "Öğrenci seslerini kapat / aç");
        return b;
    }

    // Kutu menüsüne eklenenler
    private void AddExtraTileItems(ContextMenuStrip m, string agentId)
    {
        m.Items.Add(MenuItem("Sohbet", () => OpenChat(agentId)));
        m.Items.Add(MenuItem("Uzaktan kontrol", () => OpenRemote(agentId)));
        m.Items.Add(MenuItem("Sesi kapat", () => SetMute(agentId, true)));
        m.Items.Add(MenuItem("Sesi aç (%50 seviyede)", () => SetMute(agentId, false)));
    }

    // ---- Ses ----
    private void SetMuteAll(bool mute)
    {
        _allMuted = mute;
        foreach (var a in _registry.All) { lock (_lock) _wantMuted[a.AgentId] = mute; MarkStateCmd(a.AgentId); }
        Broadcast(new Command(mute ? CmdAction.MuteOn : CmdAction.MuteOff));
        Log(mute ? "Tüm öğrenci sesleri kapatıldı" : "Öğrenci sesleri açıldı (%50)");
    }

    private void SetMute(string agentId, bool mute)
    {
        lock (_lock) _wantMuted[agentId] = mute;
        MarkStateCmd(agentId);
        Send(agentId, new Command(mute ? CmdAction.MuteOn : CmdAction.MuteOff));
    }

    private bool WantMuted(string agentId) { lock (_lock) return _wantMuted.TryGetValue(agentId, out var m) ? m : _allMuted; }

    // ---- Sohbet ----
    private TeacherChatForm ChatFor(string agentId)
    {
        if (!_chats.TryGetValue(agentId, out var f) || f.IsDisposed)
        {
            f = new TeacherChatForm($"Sohbet — {PcName(agentId)}");
            f.OnSend += t => _ = _server.SendChatAsync(agentId, t, _cts.Token);
            _chats[agentId] = f;
        }
        return f;
    }

    private void OpenChat(string agentId) { var f = ChatFor(agentId); f.Show(); f.Activate(); }

    private void ReceiveChat(string agentId, string text)
    {
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId);
        var who = string.IsNullOrWhiteSpace(a?.StudentName) ? PcName(agentId) : $"{a!.StudentName} ({a.PcName})";
        var f = ChatFor(agentId);
        f.Append(who, text, Theme.WarnText);
        if (!f.Visible) f.Show(); // odak çalmaz (ShowWithoutActivation)
        Log($"{PcName(agentId)}: yeni mesaj");
    }

    // ---- Uzaktan kontrol ----
    private void OpenRemote(string agentId)
    {
        var a = _registry.All.FirstOrDefault(x => x.AgentId == agentId && x.Online);
        if (a is null) return;
        if (_remotes.TryGetValue(agentId, out var open) && !open.IsDisposed) { open.Activate(); return; }
        var f = new RemoteControlForm(a, e => _server.SendInputAsync(agentId, e, _cts.Token));
        f.FormClosed += (_, _) => { _remotes.Remove(agentId); Send(agentId, new Command(CmdAction.RemoteStop)); Log($"{a.PcName}: uzaktan kontrol bitti"); };
        _remotes[agentId] = f;
        Send(agentId, new Command(CmdAction.RemoteStart));
        Log($"{a.PcName}: uzaktan kontrol başladı");
        f.Show(this);
    }

    // ---- Toplu açma ----
    private void WakeAll()
    {
        List<string> macs;
        int pcs;
        lock (_lock)
        {
            var online = _registry.All.Where(a => a.Online).Select(a => a.AgentId).ToHashSet();
            var off = _settings.KnownPcs.Where(kv => !online.Contains(kv.Key)).ToList();
            pcs = off.Count;
            macs = off.SelectMany(kv => kv.Value.Macs).ToList();
        }
        if (pcs == 0)
        {
            DarkDialog.Confirm(this, "Açılacak bilgisayar yok",
                "Kapalı ve daha önce görülmüş bir bilgisayar yok. Bilgisayarlar bir kez Kürsü'ye bağlandıktan sonra buradan açılabilir.", "Tamam");
            return;
        }
        var sent = WakeOnLan.Send(macs);
        Log($"{pcs} kapalı bilgisayara açılma sinyali gönderildi");
        DarkDialog.Confirm(this, "Açılma sinyali gönderildi",
            $"{pcs} kapalı bilgisayara \"uyan\" sinyali gönderildi. Açılan bilgisayarlar 1–2 dakika içinde listede görünür.\n\n" +
            "Açılmayan olursa: o bilgisayarın BIOS/UEFI ayarında \"Wake on LAN\" açık olmalı ve kablolu ağa bağlı olmalı.", "Tamam");
        _ = sent;
    }

    // ---- Yardım istekleri kartı ----
    private void RefreshHelp()
    {
        List<KeyValuePair<string, DateTime>> list;
        lock (_lock) list = _help.OrderBy(h => h.Value).ToList();
        var sig = string.Join("|", list.Select(h => h.Key + Ago(h.Value)));
        if (sig == _helpSig && _helpCard.Controls.Count > 0) return;
        _helpSig = sig;

        var card = _helpCard;
        card.SuspendLayout();
        foreach (Control c in card.Controls.Cast<Control>().ToList()) c.Dispose();
        card.Controls.Clear();
        var pad = Ui.Px(16); var w = card.Width - pad * 2; var y = pad;
        card.Controls.Add(new Label { Text = "Yardım istekleri", Font = Ui.FSemi(16), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        y += Ui.Px(34);
        if (list.Count == 0)
        {
            card.Controls.Add(new Label { Text = "El kaldıran yok.", Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
            y += Ui.Px(24);
        }
        foreach (var (id, at) in list)
        {
            var a = _registry.All.FirstOrDefault(x => x.AgentId == id);
            var item = new RoundPanel { FillColor = Theme.Bg, Radius = 10, Location = new Point(pad, y), Size = new Size(w, Ui.Px(64)) };
            var name = string.IsNullOrWhiteSpace(a?.StudentName) ? PcName(id) : $"{a!.StudentName} · {a.PcName}";
            item.Controls.Add(new Label { Text = name, Font = Ui.FSemi(13), ForeColor = Theme.Text, BackColor = Theme.Bg, AutoSize = false, AutoEllipsis = true, Location = new Point(Ui.Px(12), Ui.Px(10)), Size = new Size(w - Ui.Px(150), Ui.Px(20)) });
            item.Controls.Add(new Label { Text = "El kaldırdı · " + Ago(at), Font = Ui.F(12), ForeColor = Theme.Muted, BackColor = Theme.Bg, AutoSize = true, Location = new Point(Ui.Px(12), Ui.Px(32)) });
            var look = new RoundButton { Text = "Ekrana bak", Fill = Theme.Blue, TextColor = Color.White, Font = Ui.FSemi(12), Radius = 8, Size = new Size(Ui.Px(90), Ui.Px(36)) };
            look.Location = new Point(w - Ui.Px(12) - look.Width - Ui.Px(40), (item.Height - look.Height) / 2);
            var done = new RoundButton { Glyph = Glyph.Check, Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, Radius = 8, Size = new Size(Ui.Px(36), Ui.Px(36)), AccessibleName = "Tamam" };
            done.Location = new Point(w - Ui.Px(12) - done.Width, look.Top);
            var aid = id;
            look.Click += (_, _) => ShowBig(aid);
            done.Click += (_, _) => { lock (_lock) _help.Remove(aid); Send(aid, new Command(CmdAction.HelpDone)); RefreshUi(); };
            item.Controls.Add(look); item.Controls.Add(done);
            card.Controls.Add(item);
            y += item.Height + Ui.Px(10);
        }
        card.Height = y + pad - Ui.Px(6);
        card.ResumeLayout();
        LayoutAside();
    }

    private bool HelpRequested(string agentId) { lock (_lock) return _help.ContainsKey(agentId); }
}
