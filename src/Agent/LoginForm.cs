using ClassroomControl.Shared;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// Açılış giriş ekranı (design/Giris.dc.html). Sunucuya (öğretmen bilgisayarına) bağlıyken
// görünür. Öğrenci (1) öğretmen bilgisayarını, (2) sınıfını ve adını seçer ya da yazar ve
// öğretmenden izin ister. Kilit açma kodu ile de geçilebilir. Sunucu yoksa bu ekran gösterilmez.
public sealed class LoginForm : Form
{
    private const int MaxNameLength = 30;
    private const int MaxClassLength = 12;

    private readonly Label _clock = new();
    private readonly Label _date = new();
    private readonly Label _leftHint = new();

    private readonly RoundPanel _card = new();
    private readonly Label _title = new();
    private readonly Label _hint = new();
    // 1. Öğretmen bilgisayarı
    private readonly Label _teacherLabel = new();
    private readonly FlowLayoutPanel _teachers = new();
    private List<ServerAnnouncement> _servers = new();
    private ServerAnnouncement? _current, _connecting;
    // 2. Sınıf ve ad
    private readonly Label _classLabel = new();
    private readonly RoundTextBox _class = new(Day.Card, Day.InputBorder, Day.Text);
    private readonly FlowLayoutPanel _classChips = new();
    private readonly RoundPanel _listWrap = new();
    private readonly ListBox _list = new();
    private Roster? _roster;
    private readonly Label _nameLabel = new();
    private readonly Label _countLabel = new();
    private readonly RoundTextBox _name = new(Day.Card, Day.InputBorder, Day.Text);
    private readonly RoundButton _request = new();
    private readonly RoundPanel _sent = new();
    private readonly Label _status = new();
    private readonly Panel _divider = new();
    private readonly LinkLabel _codeToggle = new();
    private readonly RoundTextBox _code = new(Day.Card, Day.InputBorder, Day.Text);
    private readonly RoundButton _codeBtn = new();

    private readonly RoundButton _infoBtn = new();
    private readonly RoundPanel _info = new();
    private readonly System.Windows.Forms.Timer _tick = new();

    private bool _requested, _showCode;

    // Öğretmen konsolundan yeni kod gelince güncellenir (SetUnlockCode komutu).
    public string UnlockCode { get; set; }

    // Öğrenci izin istediğinde tetiklenir (ad, sınıf).
    public event Action<string, string?>? OnRequestAccess;
    // Öğretmen bilgisayarına bağlanılamıyor: öğrenci adını yazıp "Giriş yap" dedi (bilgisayar açılır).
    public event Action<string, string?>? OnOfflineLogin;

    // Öğretmen bilgisayarı bir süredir yok (ağ yok / öğretmen kapalı): izin istenemez, adla giriş yapılır.
    private bool _offline;
    public bool Offline
    {
        get => _offline;
        set
        {
            if (_offline == value) return;
            _offline = value;
            _request.Text = value ? "Giriş yap" : "Öğretmenden izin iste";
            _request.Fill = value ? Day.OkText : Day.Blue;
            if (value) _requested = false; // bekleyen istek kalmadı
            _status.Text = "";
            _leftHint.Text = value
                ? "Öğretmen bilgisayarı bulunamadı. Adınızı yazarak bilgisayarı açabilirsiniz; adınız kaydedilir."
                : "Ders başlamadan bilgisayarı açmak için öğretmeninizin onayı gerekir.";
            SetServers(_servers, _current);
        }
    }
    // Öğrenci başka bir öğretmen bilgisayarı seçti.
    public event Action<ServerAnnouncement>? OnChooseServer;
    // Doğru kilit açma kodu girildiğinde tetiklenir.
    public event Action? OnUnlocked;

    public LoginForm(string unlockCode)
    {
        UnlockCode = unlockCode;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = DesktopGuard.FullScreenPin.Target; // görev çubuğu dahil tüm ekran
        _ = new DesktopGuard.FullScreenPin(this);    // yarım ekrana tutturma / küçültme yok
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Day.Bg;
        Font = Ui.F(14);
        KeyPreview = true;
        DoubleBuffered = true;

        BuildLeft();
        BuildCard();
        BuildInfo();

        Resize += (_, _) => LayoutCard();
        Shown += (_, _) => { LayoutCard(); (_class.Text.Length == 0 ? _class.Box : _name.Box).Focus(); };

        _tick.Interval = 1000;
        _tick.Tick += (_, _) => UpdateClock();
        _tick.Start();
        UpdateClock();

        // Odak kaçarsa geri al.
        Deactivate += (_, _) => { if (Visible) BeginInvoke(() => { TopMost = true; Activate(); }); };
    }

    // ---- Sol: saat / tarih ----

    private void BuildLeft()
    {
        foreach (var l in new[] { _clock, _date, _leftHint })
        {
            l.BackColor = Day.Bg;
            l.AutoSize = false;
            Controls.Add(l);
        }
        _clock.Font = Ui.F(96, FontStyle.Bold);
        _clock.ForeColor = Day.Text;
        _date.Font = Ui.F(20);
        _date.ForeColor = Day.Muted;
        _leftHint.Font = Ui.F(15);
        _leftHint.ForeColor = Day.Subtle;
        _leftHint.Text = "Ders başlamadan bilgisayarı açmak için öğretmeninizin onayı gerekir.";
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH:mm");
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        _date.Text = tr.TextInfo.ToTitleCase(now.ToString("dddd, d MMMM", tr));
    }

    // ---- Sağ: giriş kartı ----

    private void BuildCard()
    {
        _card.FillColor = Day.Card;
        _card.Radius = 18;
        _card.Width = Ui.Px(460);
        Controls.Add(_card);

        _title.Text = "Hoş geldiniz";
        _title.Font = Ui.F(24, FontStyle.Bold);
        _title.ForeColor = Day.Text;

        _hint.Text = "Öğretmen bilgisayarını ve sınıfınızı seçin, adınızı listeden bulun ya da yazın.";
        _hint.Font = Ui.F(14);
        _hint.ForeColor = Day.Muted;

        // 1. Öğretmen bilgisayarı
        _teacherLabel.Text = "1. Öğretmen bilgisayarı";
        _teachers.BackColor = Day.Card;
        _teachers.WrapContents = true;
        _teachers.Margin = Padding.Empty;

        // 2. Sınıf
        _classLabel.Text = "2. Sınıfınız";
        _class.Height = Ui.Px(44);
        _class.Box.MaxLength = MaxClassLength;
        _class.Box.PlaceholderText = "ör. 9-A";
        _class.Box.AccessibleName = "Sınıfınız";
        _class.Box.TextChanged += (_, _) => { PaintClassChips(); FillList(); LayoutCard(); };
        _class.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _name.Box.Focus(); } };
        _classChips.BackColor = Day.Card;
        _classChips.WrapContents = true;
        _classChips.Margin = Padding.Empty;

        // 3. Ad: yazdıkça sınıfın listesi süzülür; listeden seçmek de olur.
        _nameLabel.Text = "3. Adınız ve soyadınız";
        foreach (var l in new[] { _teacherLabel, _classLabel, _nameLabel })
        {
            l.Font = Ui.FSemi(14);
            l.ForeColor = Day.Text;
        }
        _countLabel.Font = Ui.F(12);
        _countLabel.ForeColor = Day.Subtle;
        _countLabel.TextAlign = ContentAlignment.MiddleRight;
        _countLabel.Text = $"0/{MaxNameLength}";

        _name.Height = Ui.Px(44);
        _name.Box.MaxLength = MaxNameLength;
        _name.Box.PlaceholderText = "Adınızı yazın ya da listeden seçin";
        _name.Box.AccessibleName = "Adınız ve soyadınız";
        _name.Box.TextChanged += (_, _) => { _countLabel.Text = $"{_name.Text.Length}/{MaxNameLength}"; if (!_picking) FillList(); };
        _name.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; RequestAccess(); }
            else if (e.KeyCode == Keys.Down && _listWrap.Visible && _list.Items.Count > 0) { e.SuppressKeyPress = true; _list.Focus(); _list.SelectedIndex = 0; }
        };

        _listWrap.FillColor = Day.Card;
        _listWrap.BorderColor = Day.InputBorder;
        _listWrap.Radius = 10;
        _listWrap.Padding = new Padding(Ui.Px(4));
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = Day.Card;
        _list.ForeColor = Day.Text;
        _list.Font = Ui.F(14);
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = Ui.Px(32);
        _list.IntegralHeight = false;
        _list.Dock = DockStyle.Fill;
        _list.AccessibleName = "Sınıf listesi";
        _list.DrawItem += DrawListItem;
        _list.Click += (_, _) => PickFromList();
        _list.DoubleClick += (_, _) => { PickFromList(); RequestAccess(); };
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; PickFromList(); RequestAccess(); } };
        _listWrap.Controls.Add(_list);

        _request.Text = "Öğretmenden izin iste";
        _request.Font = Ui.FSemi(16);
        _request.Fill = Day.Blue;
        _request.TextColor = Color.White;
        _request.Height = Ui.Px(50);
        _request.Margin = Padding.Empty;
        _request.Click += (_, _) => RequestAccess();

        _sent.FillColor = Day.InfoBg;
        _sent.Radius = 12;
        _sent.Controls.Add(new Label { Text = "İstek gönderildi", Font = Ui.F(15, FontStyle.Bold), ForeColor = Day.InfoTitle, BackColor = Day.InfoBg, AutoSize = true, Location = new Point(Ui.Px(18), Ui.Px(18)) });
        _sent.Controls.Add(new Label { Text = "Öğretmeninizin onayı bekleniyor…", Font = Ui.F(14), ForeColor = Day.InfoText, BackColor = Day.InfoBg, AutoSize = true, Location = new Point(Ui.Px(18), Ui.Px(46)) });
        _sent.Height = Ui.Px(84);

        _status.Font = Ui.F(13);
        _status.ForeColor = Day.Error;

        _divider.BackColor = Day.Line;
        _divider.Height = 1;

        _codeToggle.Text = "Kilit açma kodu ile giriş";
        _codeToggle.Font = Ui.FSemi(14);
        _codeToggle.LinkColor = Day.Blue;
        _codeToggle.ActiveLinkColor = Day.BlueHover;
        _codeToggle.LinkBehavior = LinkBehavior.HoverUnderline;
        _codeToggle.AutoSize = true;
        _codeToggle.LinkClicked += (_, _) => { _showCode = !_showCode; LayoutCard(); if (_showCode) _code.Box.Focus(); };

        _code.Height = Ui.Px(48);
        _code.Box.UseSystemPasswordChar = true;
        _code.Box.PlaceholderText = "Kilit açma kodu";
        _code.Box.AccessibleName = "Kilit açma kodu";
        _code.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryCode(); } };

        _codeBtn.Text = "Aç";
        _codeBtn.Fill = Day.Dark;
        _codeBtn.TextColor = Color.White;
        _codeBtn.Height = Ui.Px(48);
        _codeBtn.Width = Ui.Px(72);
        _codeBtn.Margin = Padding.Empty;
        _codeBtn.Click += (_, _) => TryCode();

        foreach (Control c in new Control[] { _title, _hint, _teacherLabel, _classLabel, _nameLabel, _countLabel, _status })
        {
            c.BackColor = Day.Card;
            if (c is Label l) l.AutoSize = false;
        }
        _codeToggle.BackColor = Day.Card;
        _card.Controls.AddRange(new Control[] { _title, _hint, _teacherLabel, _teachers, _classLabel, _class, _classChips,
            _nameLabel, _countLabel, _name, _listWrap, _request, _sent, _status, _divider, _codeToggle, _code, _codeBtn });
        SetServers(new(), null);
        SetRoster(null);
    }

    // ---- 1. Öğretmen bilgisayarları ----

    private static string TeacherText(ServerAnnouncement s) => string.IsNullOrWhiteSpace(s.Name) ? $"Öğretmen ({s.Ip})" : s.Name!;

    // Ağdaki öğretmen bilgisayarları; bağlı olan mavi. connectingTo: öğrencinin az önce seçtiği.
    public void SetServers(List<ServerAnnouncement> servers, ServerAnnouncement? current, ServerAnnouncement? connectingTo = null)
    {
        _servers = servers;
        _current = current;
        if (connectingTo is not null) _connecting = connectingTo;
        if (current is not null && _connecting?.ServerId == current.ServerId) _connecting = null;
        // Bağlı olunan öğretmen listede yoksa (duyurusu gecikti) yine de göster.
        if (current is not null && !servers.Any(s => s.ServerId == current.ServerId)) _servers = servers.Append(current).ToList();

        _teachers.SuspendLayout();
        foreach (Control c in _teachers.Controls.Cast<Control>().ToList()) c.Dispose();
        _teachers.Controls.Clear();
        if (_servers.Count == 0)
            _teachers.Controls.Add(new Label
            {
                Text = _offline ? "Öğretmen bilgisayarı bulunamadı. Adınızı yazıp \"Giriş yap\"a basın." : "Öğretmen bilgisayarı aranıyor…",
                Font = Ui.F(14), ForeColor = Day.Muted, BackColor = Day.Card, AutoSize = true, Margin = new Padding(0, Ui.Px(8), 0, Ui.Px(8)),
                MaximumSize = new Size(Math.Max(Ui.Px(200), _teachers.Width), 0),
            });
        foreach (var s in _servers)
        {
            var isCurrent = _connecting is null ? s.ServerId == _current?.ServerId : s.ServerId == _connecting.ServerId;
            var b = new RoundButton
            {
                Text = (isCurrent ? "✓ " : "") + TeacherText(s) + (isCurrent && _connecting is not null ? " (bağlanıyor…)" : ""),
                Font = Ui.FSemi(13), Height = Ui.Px(38), Radius = 19,
                Fill = isCurrent ? Day.Blue : Day.Card, Border = isCurrent ? Color.Transparent : Day.InputBorder,
                TextColor = isCurrent ? Color.White : Day.Text,
                Margin = new Padding(0, 0, Ui.Px(8), Ui.Px(8)), AccessibleName = "Öğretmen: " + TeacherText(s),
            }.FitWidth(14);
            var target = s;
            b.Click += (_, _) => OnChooseServer?.Invoke(target);
            _teachers.Controls.Add(b);
        }
        _teachers.ResumeLayout();
        LayoutCard();
    }

    // ---- 2. Sınıf ve öğrenci listesi ----

    // Öğretmenden gelen liste (null: henüz gelmedi ya da eski konsol; öğrenci elle yazar).
    public void SetRoster(Roster? roster)
    {
        _roster = roster;
        _classChips.SuspendLayout();
        foreach (Control c in _classChips.Controls.Cast<Control>().ToList()) c.Dispose();
        _classChips.Controls.Clear();
        foreach (var cls in roster?.Classes ?? new())
        {
            var b = new RoundButton
            {
                Text = cls.Name, Font = Ui.FSemi(13), Height = Ui.Px(34), Radius = 8,
                Margin = new Padding(0, 0, Ui.Px(6), Ui.Px(6)), AccessibleName = "Sınıf " + cls.Name, Tag = cls.Name,
            }.FitWidth(12);
            b.Click += (_, _) => { _class.Text = (string)b.Tag!; _name.Box.Focus(); };
            _classChips.Controls.Add(b);
        }
        _classChips.ResumeLayout();
        PaintClassChips();
        FillList();
        LayoutCard();
    }

    private void PaintClassChips()
    {
        var cls = RosterText.Class(_class.Text);
        foreach (RoundButton b in _classChips.Controls.OfType<RoundButton>())
        {
            var on = RosterText.Same((string)b.Tag!, cls);
            b.Fill = on ? Day.Blue : Day.Card;
            b.Border = on ? Color.Transparent : Day.InputBorder;
            b.TextColor = on ? Color.White : Day.Text;
            b.Invalidate();
        }
    }

    private RosterClass? SelectedClass()
    {
        var cls = RosterText.Class(_class.Text);
        return _roster?.Classes.FirstOrDefault(c => RosterText.Same(c.Name, cls));
    }

    private bool _picking;

    // Seçili sınıfın öğrencileri, yazılan ada göre süzülmüş.
    private void FillList()
    {
        var typed = _name.Text.Trim();
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var items = (SelectedClass()?.Students ?? new())
            .Where(n => typed.Length == 0 || tr.CompareInfo.IndexOf(n, typed, CompareOptions.IgnoreCase) >= 0)
            .ToArray();
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange(items);
        _list.EndUpdate();
        if (Visible) LayoutCard();
    }

    private void PickFromList()
    {
        if (_list.SelectedItem is not string n) return;
        _picking = true;
        _name.Text = n;
        _name.Box.SelectionStart = n.Length;
        _picking = false;
    }

    private void DrawListItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Day.Blue : Day.Card)) e.Graphics.FillRectangle(bg, e.Bounds);
        var r = Rectangle.Inflate(e.Bounds, -Ui.Px(10), 0);
        TextRenderer.DrawText(e.Graphics, _list.Items[e.Index].ToString(), _list.Font, r, sel ? Color.White : Day.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // Kart içi yerleşim. Ekran yeterince yüksekse tek sütun (solda saat, sağda kart); değilse
    // (ör. 1366x768, %125 ölçek) saat gizlenir ve kart iki sütunlu olur: solda öğretmen ve sınıf,
    // sağda ad listesi. Ad listesi kalan yere göre 3-7 satır gösterir.
    private bool _inLayout, _twoCol;

    private int AvailHeight => ClientSize.Height > 0 ? ClientSize.Height - Ui.Px(24 + 44 + 24) - Ui.Px(48) : Ui.Px(700);

    private void LayoutCard()
    {
        if (_inLayout) return;
        _inLayout = true;
        try
        {
            var rowH = _list.ItemHeight;
            var listRows = _list.Items.Count;
            var showList = !_requested && listRows > 0;
            var avail = AvailHeight;

            // Önce tek sütunu en az 3 satırlık listeyle dene; sığmazsa iki sütun.
            _twoCol = false;
            _card.Width = Ui.Px(460);
            var listMin = showList ? Math.Min(listRows, 3) * rowH + Ui.Px(8) : 0;
            if (LayoutCardOnce(listMin, showList) > avail && ClientSize.Width > 0)
            {
                _twoCol = true;
                _card.Width = Math.Min(Ui.Px(880), ClientSize.Width - Ui.Px(48) * 2);
            }
            // Listeyi sığdığı kadar uzat (en çok 7, en az 3 satır).
            var rows = showList ? Math.Min(listRows, 7) : 0;
            while (rows > 3 && LayoutCardOnce(rows * rowH + Ui.Px(8), showList) > avail) rows--;
            LayoutCardOnce(showList ? rows * rowH + Ui.Px(8) : 0, showList);
        }
        finally { _inLayout = false; }
        LayoutAll();
    }

    private int LayoutCardOnce(int listH, bool showList)
    {
        var pad = Ui.Px(32);
        var colGap = Ui.Px(40);
        var full = _card.Width - pad * 2;
        var w = _twoCol ? (full - colGap) / 2 : full;
        var gap = Ui.Px(16);
        var x0 = pad;
        var y = pad;

        int place(Control c, int height, int x = -1, int width = -1)
        {
            c.Location = new Point(x < 0 ? x0 : x, y);
            c.Size = new Size(width < 0 ? w : width, height);
            return c.Bottom;
        }
        int textHeight(Label l, int width) => TextRenderer.MeasureText(l.Text, l.Font, new Size(width, 0), TextFormatFlags.WordBreak).Height;

        y = place(_title, Ui.Px(34)) + Ui.Px(4);
        y = place(_hint, textHeight(_hint, w)) + gap;

        // 1. Öğretmen (istek gönderildikten sonra da görünür: öğrenci yanlış öğretmeni seçtiyse değiştirebilsin)
        y = place(_teacherLabel, Ui.Px(22)) + Ui.Px(6);
        _teachers.MaximumSize = new Size(w, 0);
        var th = _teachers.GetPreferredSize(new Size(w, 0)).Height;
        y = place(_teachers, Math.Min(th, Ui.Px(46) * 2)) + Ui.Px(6);

        var form = !_requested;
        _classLabel.Visible = _class.Visible = _nameLabel.Visible = _countLabel.Visible = _name.Visible = _request.Visible = form;
        _classChips.Visible = form && _classChips.Controls.Count > 0;
        _listWrap.Visible = form && showList;
        _sent.Visible = _requested;
        if (form)
        {
            // 2. Sınıf: kısa kutu + altında listedeki sınıflar
            y = place(_classLabel, Ui.Px(22)) + Ui.Px(6);
            y = place(_class, Ui.Px(44), x0, Ui.Px(120)) + Ui.Px(8);
            if (_classChips.Visible)
            {
                var ch = _classChips.GetPreferredSize(new Size(w, 0)).Height;
                y = place(_classChips, Math.Min(ch, Ui.Px(40) * 3)) + Ui.Px(2);
            }
            y += Ui.Px(6);
        }

        // İki sütunda ad bölümü sağ sütunun tepesinden başlar.
        var leftBottom = y;
        if (_twoCol) { x0 = pad + w + colGap; y = pad; }

        if (form)
        {
            // 3. Ad + süzülen liste
            place(_nameLabel, Ui.Px(22), x0, w - Ui.Px(64));
            place(_countLabel, Ui.Px(22), x0 + w - Ui.Px(60), Ui.Px(60));
            y += Ui.Px(28);
            y = place(_name, Ui.Px(44)) + Ui.Px(8);
            if (showList) y = place(_listWrap, listH) + Ui.Px(10);
            y += Ui.Px(4);
            y = place(_request, Ui.Px(50)) + gap;
        }
        else
        {
            y = place(_sent, Ui.Px(84)) + gap;
        }

        _status.Visible = !string.IsNullOrEmpty(_status.Text);
        if (_status.Visible) y = place(_status, textHeight(_status, w)) + Ui.Px(12);

        // Alt kısım (kod ile giriş) tüm genişlikte.
        if (_twoCol) { y = Math.Max(y, leftBottom); x0 = pad; w = full; }
        y = place(_divider, 1) + Ui.Px(8);
        _codeToggle.Location = new Point(pad, y + Ui.Px(10));
        y += Ui.Px(44);

        _code.Visible = _codeBtn.Visible = _showCode;
        if (_showCode)
        {
            y += Ui.Px(4);
            var cw = Math.Min(w, Ui.Px(396));
            place(_codeBtn, Ui.Px(48), pad + cw - _codeBtn.Width, _codeBtn.Width);
            y = place(_code, Ui.Px(48), pad, cw - _codeBtn.Width - Ui.Px(10));
        }
        _card.Height = y + pad - Ui.Px(8);
        return _card.Height;
    }

    // Ekran yerleşimi: solda saat, sağda kart, ikisi birlikte ortalanır. İki sütunda kart ortada, saat yok.
    private void LayoutAll()
    {
        if (ClientSize.Width == 0) return;
        var top = Ui.Px(24 + 44 + 24);
        var bottom = ClientSize.Height - Ui.Px(48);
        var side = Math.Max(Ui.Px(48), (ClientSize.Width - Ui.Px(1040)) / 2);

        _card.Left = _twoCol ? (ClientSize.Width - _card.Width) / 2 : ClientSize.Width - side - _card.Width;
        _card.Top = top + Math.Max(0, (bottom - top - _card.Height) / 2);
        _clock.Visible = _date.Visible = _leftHint.Visible = !_twoCol;

        var leftW = Math.Max(Ui.Px(200), _card.Left - side - Ui.Px(48));
        var clockH = Ui.Px(116);
        var dateH = Ui.Px(30);
        var hintH = TextRenderer.MeasureText(_leftHint.Text, _leftHint.Font, new Size(Math.Min(leftW, Ui.Px(360)), 0), TextFormatFlags.WordBreak).Height;
        var blockH = clockH + dateH + Ui.Px(24) + hintH;
        var ly = top + Math.Max(0, (bottom - top - blockH) / 2);
        _clock.SetBounds(side - Ui.Px(6), ly, leftW, clockH);
        _date.SetBounds(side, ly + clockH, leftW, dateH);
        _leftHint.SetBounds(side, ly + clockH + dateH + Ui.Px(24), Math.Min(leftW, Ui.Px(360)), hintH);

        _infoBtn.Location = new Point(ClientSize.Width - Ui.Px(32) - _infoBtn.Width, Ui.Px(24));
        _info.Location = new Point(ClientSize.Width - Ui.Px(32) - _info.Width, Ui.Px(80));
        Invalidate();
    }

    // ---- "!" bilgilendirme (KVKK aydınlatma metni) ----

    private void BuildInfo()
    {
        _infoBtn.Text = "!";
        _infoBtn.Font = Ui.F(20, FontStyle.Bold);
        _infoBtn.Fill = Day.WarnBg;
        _infoBtn.Border = Day.WarnBorder;
        _infoBtn.TextColor = Day.WarnText;
        _infoBtn.Size = new Size(Ui.Px(44), Ui.Px(44));
        _infoBtn.Radius = 22;
        _infoBtn.AccessibleName = "Bilgilendirme";
        _infoBtn.Click += (_, _) => ToggleInfo();
        Controls.Add(_infoBtn);

        _info.FillColor = Day.Card;
        _info.BorderColor = Day.Line;
        _info.Radius = 14;
        _info.Width = Ui.Px(400);
        _info.Visible = false;

        var pad = Ui.Px(20);
        var w = _info.Width - pad * 2;
        var y = pad;
        var head = new Label { Text = "Bilgilendirme", Font = Ui.F(15, FontStyle.Bold), ForeColor = Day.Text, BackColor = Day.Card, AutoSize = true, Location = new Point(pad, y + Ui.Px(4)) };
        var close = new RoundButton { Text = "×", Font = Ui.F(18), Fill = Color.Transparent, TextColor = Day.Subtle, Size = new Size(Ui.Px(32), Ui.Px(32)), Location = new Point(_info.Width - pad - Ui.Px(28), y), AccessibleName = "Kapat", Radius = 8 };
        close.Click += (_, _) => ToggleInfo();
        _info.Controls.Add(head);
        _info.Controls.Add(close);
        y += Ui.Px(40);

        string[] paragraphs =
        {
            "Bu bilgisayar, okulun sınıf yönetim sistemi (" + Brand.Name + ") ile yönetilmektedir.",
            "Ders sırasında sınıf öğretmeni ekranınızı ve öndeki uygulamanın adını görebilir; bilgisayarı kilitleyebilir, sesini kapatabilir, kendi ekranını yansıtabilir, sizinle mesajlaşabilir ve gerektiğinde uzaktan kontrol edebilir. Uzaktan kontrol sırasında ekranınızda bunu belirten bir uyarı görünür.",
            "Öğretmen, masaüstünüzdeki paylaşılan klasöre dosya gönderebilir ve oradaki dosyaları toplayabilir. Giriş ekranında seçtiğiniz ya da yazdığınız sınıf ve ad, öğretmenin listesinde görünür ve sonraki derslerde seçebilmeniz için öğretmen bilgisayarındaki sınıf listesinde saklanır; öğretmen bu listeyi düzeltebilir ya da silebilir.",
            "Bu bilgisayarda yapılanlar (giriş ve çıkış, açılan programlar ve web siteleri, öğretmenin işlemleri) " +
            $"{ActivityLog.KeepDays} gün süreyle bu bilgisayarda kaydedilir ve öğretmen tarafından görüntülenebilir. Ekran görüntüsü ve klavyede yazılanlar kaydedilmez.",
            "Bu bilgiler yalnızca okulun yerel ağında, ders düzenini sağlamak için kullanılır; internete ya da başka bir sunucuya gönderilmez. Kişisel verileriniz 6698 sayılı Kişisel Verilerin Korunması Kanunu kapsamında işlenir.",
            "Ayrıntılı bilgi ve haklarınız için sınıf öğretmeninize veya okul yönetimine başvurabilirsiniz."
        };
        using var f = Ui.F(13);
        foreach (var p in paragraphs)
        {
            var h = TextRenderer.MeasureText(p, f, new Size(w, 0), TextFormatFlags.WordBreak).Height;
            _info.Controls.Add(new Label { Text = p, Font = Ui.F(13), ForeColor = Day.TextBody, BackColor = Day.Card, AutoSize = false, Size = new Size(w, h + 2), Location = new Point(pad, y) });
            y += h + Ui.Px(8);
        }
        _info.Height = y + pad - Ui.Px(8);
        Controls.Add(_info);
    }

    private void ToggleInfo()
    {
        _info.Visible = !_info.Visible;
        if (_info.Visible) _info.BringToFront();
    }

    // ---- Davranış ----

    // Yeni bağlantıda çağrılır (TrayApp). Yansıtma/kilit sonrası yeniden göründüğünde ÇAĞRILMAZ:
    // öğrencinin "İstek gönderildi" durumu korunur.
    public void ResetForNewSession()
    {
        _requested = false;
        _status.Text = "";
        _code.Text = "";
        LayoutCard();
    }

    private void RequestAccess()
    {
        if (_current is null && !_offline) { SetStatus("Öğretmen bilgisayarına bağlanılıyor, birkaç saniye bekleyin."); return; }
        var cls = RosterText.Class(_class.Text);
        // Eski konsol liste göndermez; orada sınıf zorunlu değil.
        if (_roster is not null && cls.Length == 0) { SetStatus("Önce sınıfınızı yazın ya da seçin."); _class.Box.Focus(); return; }
        var name = RosterText.Student(_name.Text);
        if (string.IsNullOrEmpty(name)) { SetStatus("Önce adınızı yazın ya da listeden seçin."); _name.Box.Focus(); return; }
        if (!name.Contains(' ') && _roster is not null && SelectedClass()?.Students.Any(s => RosterText.Same(s, name)) != true)
        { SetStatus("Adınızı ve soyadınızı birlikte yazın."); _name.Box.Focus(); return; }
        _status.Text = "";
        if (_current is null)
        {
            // Öğretmen yok: ad kaydedilir, bilgisayar açılır (öğretmene bağlanınca adı bildirilir).
            OnOfflineLogin?.Invoke(name, cls.Length == 0 ? null : cls);
            return;
        }
        _requested = true;
        LayoutCard();
        OnRequestAccess?.Invoke(name, cls.Length == 0 ? null : cls);
    }

    private void TryCode()
    {
        if (_code.Text == UnlockCode)
        {
            _code.Text = "";
            OnUnlocked?.Invoke();
        }
        else
        {
            SetStatus("Kod hatalı.");
            _code.Text = "";
            _code.Box.Focus();
        }
    }

    private void SetStatus(string text)
    {
        _status.Text = text;
        LayoutCard();
    }

    // Öğretmen reddederse çağrılır.
    public void ShowDenied(string? reason)
    {
        _requested = false;
        SetStatus(string.IsNullOrWhiteSpace(reason) ? "İsteğiniz reddedildi. Öğretmeninize danışın." : $"Reddedildi: {reason}");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Day.DrawBrand(g, new Point(Ui.Px(32), Ui.Px(24)), Day.Text);
        using var f = Ui.F(13);
        var fy = ClientSize.Height - Ui.Px(40);
        Ui.DrawText(g, Environment.MachineName, f, Day.Subtle, new Rectangle(Ui.Px(32), fy, Ui.Px(400), Ui.Px(24)));
        Ui.DrawText(g, Brand.FullName, f, Day.Subtle, new Rectangle(ClientSize.Width - Ui.Px(432), fy, Ui.Px(400), Ui.Px(24)),
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 / kapat: hiçbir şey yapma. (Önceden ekran gizleniyordu ve öğrenci izinsiz geçiyordu.)
        // Ekranı yalnızca uygulama kapatır: izin, doğru kod ya da öğretmen onayı ile.
        // Yalnız uygulamanın kendisi (Application.Exit) ve Windows kapanırken izin ver. Alt+F4
        // "UserClosing", dışarıdan gönderilen kapat mesajı (ör. taskkill) "None", Görev Yöneticisi
        // "TaskManagerClosing" gelir; hepsi engellenir.
        if (e.CloseReason is not (CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)) e.Cancel = true;
        base.OnFormClosing(e);
    }

    // Koruma: izin yokken ekran herhangi bir yolla gizlendiyse ya da küçültüldüyse geri getir.
    public void EnsureShown()
    {
        DesktopGuard.FullScreenPin.Apply(this);
        if (!Visible) Show();
        TopMost = true;
        if (Form.ActiveForm != this) Activate();
    }
}
