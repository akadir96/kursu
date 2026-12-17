using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Bir öğrenci bilgisayarının etkinlik kaydı (1.4.7+). Kayıt öğrencinin bilgisayarında durur;
// bu pencere istenen günü ister (CmdAction.GetActivity), gelen dosyayı gösterir.
// Satır biçimi öğrenci tarafındaki ActivityLog ile aynı: "saat<TAB>tür<TAB>metin".
internal sealed class ActivityForm : Form
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly Func<DateTime, bool> _request; // günü iste; bilgisayar bağlı değilse false
    private DateTime _day = DateTime.Today;
    private string? _file;
    private readonly Label _dayLabel = new();
    private readonly Label _status = new();
    private readonly ListBox _list = new();
    private readonly RoundTextBox _search = new(Theme.Bg, Theme.BorderStrong, Theme.Text);
    private readonly CheckBox _sitesOnly = new();
    private List<(string time, string kind, string text)> _rows = new();
    private readonly System.Windows.Forms.Timer _timeout = new() { Interval = 12000 };

    public string AgentId { get; }

    public ActivityForm(string agentId, string title, Func<DateTime, bool> request)
    {
        AgentId = agentId;
        _request = request;
        Text = $"Etkinlik kaydı — {title}";
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = Ui.F(14);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = true;
        MinimizeBox = true;
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 728);
        ClientSize = new Size(Math.Min(Ui.Px(980), wa.Width - Ui.Px(40)), Math.Min(Ui.Px(680), wa.Height - Ui.Px(60)));
        MinimumSize = new Size(Ui.Px(640), Ui.Px(420));
        Ui.UseDarkTitleBar(this);

        var pad = Ui.Px(20);
        var top = new Panel { Dock = DockStyle.Top, Height = Ui.Px(128), BackColor = Theme.Panel };
        top.Controls.Add(new Label { Text = title, Font = Ui.F(18, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, pad) });

        var y = pad + Ui.Px(40);
        RoundButton Btn(string text, Action a, int x)
        {
            var b = new RoundButton { Text = text, Font = Ui.FSemi(13), Height = Ui.Px(38), Radius = 8, Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, Location = new Point(x, y) }.FitWidth(12);
            b.Click += (_, _) => a();
            top.Controls.Add(b);
            return b;
        }
        var prev = Btn("◀", () => LoadDay(_day.AddDays(-1)), pad);
        _dayLabel.Font = Ui.FSemi(14); _dayLabel.ForeColor = Theme.Text; _dayLabel.BackColor = Theme.Panel;
        _dayLabel.AutoSize = false; _dayLabel.TextAlign = ContentAlignment.MiddleCenter;
        _dayLabel.Bounds = new Rectangle(prev.Right + Ui.Px(6), y, Ui.Px(200), Ui.Px(38));
        top.Controls.Add(_dayLabel);
        var next = Btn("▶", () => { if (_day < DateTime.Today) LoadDay(_day.AddDays(1)); }, _dayLabel.Right + Ui.Px(6));
        var today = Btn("Bugün", () => LoadDay(DateTime.Today), next.Right + Ui.Px(8));
        var refresh = Btn("Yenile", () => LoadDay(_day), today.Right + Ui.Px(8));

        _search.Location = new Point(refresh.Right + Ui.Px(20), y);
        _search.Size = new Size(Ui.Px(220), Ui.Px(38));
        _search.Box.PlaceholderText = "Ara (site, program…)";
        _search.Box.AccessibleName = "Kayıtta ara";
        _search.Box.TextChanged += (_, _) => Fill();
        top.Controls.Add(_search);
        _sitesOnly.Text = "Yalnız siteler";
        _sitesOnly.ForeColor = Theme.Text; _sitesOnly.BackColor = Theme.Panel; _sitesOnly.Font = Ui.F(13); _sitesOnly.AutoSize = true;
        _sitesOnly.Location = new Point(_search.Right + Ui.Px(14), y + Ui.Px(8));
        _sitesOnly.CheckedChanged += (_, _) => Fill();
        top.Controls.Add(_sitesOnly);

        _status.Font = Ui.F(13); _status.ForeColor = Theme.Muted; _status.BackColor = Theme.Panel;
        _status.AutoSize = false; _status.Bounds = new Rectangle(pad, y + Ui.Px(46), Ui.Px(700), Ui.Px(22));
        top.Controls.Add(_status);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = Ui.Px(64), BackColor = Theme.Panel };
        var save = new RoundButton { Text = "Dosyaya kaydet…", Font = Ui.FSemi(13), Height = Ui.Px(40), Radius = 8, Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text }.FitWidth(14);
        save.Click += (_, _) => SaveAs();
        bottom.Controls.Add(save);
        bottom.Resize += (_, _) => save.Location = new Point(bottom.Width - pad - save.Width, Ui.Px(12));

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(pad, 0, pad, 0) };
        _list.Dock = DockStyle.Fill;
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = Theme.Bg;
        _list.ForeColor = Theme.Text;
        _list.Font = Ui.F(13);
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = Ui.Px(28);
        _list.IntegralHeight = false;
        _list.HorizontalScrollbar = false;
        _list.AccessibleName = "Etkinlik kaydı";
        _list.DrawItem += DrawRow;
        _list.Resize += (_, _) => _list.Invalidate();
        body.Controls.Add(_list);

        Controls.Add(body);
        Controls.Add(bottom);
        Controls.Add(top);

        _timeout.Tick += (_, _) =>
        {
            _timeout.Stop();
            _status.Text = "Yanıt gelmedi. Bilgisayar kapalı olabilir ya da öğrenci programı eski (1.4.7'den önce) olabilir.";
        };
        Shown += (_, _) => LoadDay(DateTime.Today);
    }

    private void LoadDay(DateTime day)
    {
        _day = day.Date;
        _dayLabel.Text = _day == DateTime.Today ? $"Bugün, {_day.ToString("d MMMM", Tr)}" : _day.ToString("d MMMM yyyy, ddd", Tr);
        _rows = new();
        _file = null;
        Fill();
        if (_request(_day)) { _status.Text = "Kayıt isteniyor…"; _timeout.Stop(); _timeout.Start(); }
        else _status.Text = "Bilgisayar şu an bağlı değil. Açıldığında yeniden deneyin.";
    }

    // Öğrenciden dosya geldi (UI iş parçacığında çağrılır). Dosya adı "yyyy-MM-dd.log" ya da geçici ad.
    public void Received(string path)
    {
        _timeout.Stop();
        try
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            _file = path;
            _rows = lines.Select(l => l.Split('\t', 3)).Where(p => p.Length == 3).Select(p => (p[0], p[1], p[2])).ToList();
            var sites = _rows.Count(r => r.kind == "site");
            _status.Text = _rows.Count == 0 ? "Bu gün için kayıt yok." : $"{_rows.Count} kayıt, {sites} site / sayfa. En yenisi en üstte.";
        }
        catch (Exception ex) { _status.Text = "Kayıt okunamadı: " + ex.Message; }
        Fill();
    }

    private void Fill()
    {
        var q = _search.Text.Trim();
        var rows = _rows.AsEnumerable().Reverse()
            .Where(r => !_sitesOnly.Checked || r.kind == "site")
            .Where(r => q.Length == 0 || Tr.CompareInfo.IndexOf(r.text, q, CompareOptions.IgnoreCase) >= 0)
            .ToArray();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var r in rows) _list.Items.Add(r);
        _list.EndUpdate();
    }

    private static (string label, Color color) Kind(string kind) => kind switch
    {
        "site" => ("Site", Ui.Hex("#60A5FA")),
        "acik" => ("Program", Theme.TextSoft),
        "ogretmen" => ("Öğretmen", Theme.WarnText),
        "giris" => ("Giriş", Ui.Hex("#4ADE80")),
        "sistem" => ("Sistem", Theme.Muted),
        _ => (kind, Theme.Muted),
    };

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var (time, kind, text) = ((string, string, string))_list.Items[e.Index];
        var sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Theme.BorderStrong : (e.Index % 2 == 0 ? Theme.Bg : Ui.Hex("#121820"))))
            e.Graphics.FillRectangle(bg, e.Bounds);
        var b = e.Bounds;
        const TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var x = b.X + Ui.Px(10);
        TextRenderer.DrawText(e.Graphics, time, _list.Font, new Rectangle(x, b.Y, Ui.Px(70), b.Height), Theme.Muted, f);
        x += Ui.Px(76);
        var (label, color) = Kind(kind);
        using (var kf = Ui.FSemi(12)) TextRenderer.DrawText(e.Graphics, label, kf, new Rectangle(x, b.Y, Ui.Px(80), b.Height), color, f);
        x += Ui.Px(86);
        TextRenderer.DrawText(e.Graphics, text, _list.Font, new Rectangle(x, b.Y, b.Right - x - Ui.Px(8), b.Height), Theme.Text, f);
    }

    private void SaveAs()
    {
        if (_rows.Count == 0) { _status.Text = "Kaydedilecek kayıt yok."; return; }
        using var dlg = new SaveFileDialog
        {
            Filter = "Metin dosyası (*.txt)|*.txt",
            FileName = FileTransfer.SafeName($"{Text.Replace("Etkinlik kaydı — ", "")} {_day:yyyy-MM-dd}.txt"),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var sb = new StringBuilder();
        sb.AppendLine(Text).AppendLine(_day.ToString("d MMMM yyyy dddd", Tr)).AppendLine();
        foreach (var (time, kind, text) in _rows) sb.AppendLine($"{time}  {Kind(kind).label,-9} {text}");
        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
        _status.Text = "Kaydedildi: " + dlg.FileName;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timeout.Dispose();
        base.Dispose(disposing);
    }
}
