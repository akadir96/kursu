using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Sınıf listesi düzenleme (1.4.7+). Öğrenciler kendilerini giriş ekranında ekler (öğretmen
// onaylayınca listeye girer); öğretmen burada sınıf / öğrenci ekler, adını düzeltir ya da siler.
// Değişiklikler "Kaydet" ile uygulanır ve bağlı öğrencilerin giriş ekranına gönderilir.
internal sealed class RosterForm : Form
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly Dictionary<string, List<string>> _data;
    private readonly ListBox _classes = new();
    private readonly ListBox _students = new();
    private readonly Label _studentsTitle = new();

    public bool Changed { get; private set; }
    public Dictionary<string, List<string>> Result => _data;

    public RosterForm(Dictionary<string, List<string>> data)
    {
        _data = data;
        Text = "Sınıf listesi";
        BackColor = Theme.Panel;
        ForeColor = Theme.Text;
        Font = Ui.F(14);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 728);
        ClientSize = new Size(Math.Min(Ui.Px(900), wa.Width - Ui.Px(40)), Math.Min(Ui.Px(600), wa.Height - Ui.Px(60)));
        Ui.UseDarkTitleBar(this);

        var pad = Ui.Px(24);
        var w = ClientSize.Width - pad * 2;
        var y = pad;
        Controls.Add(new Label { Text = "Sınıf listesi", Font = Ui.F(18, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        y += Ui.Px(36);
        const string note = "Öğrenciler giriş ekranında sınıflarını ve adlarını bu listeden seçer. Listede olmayan öğrenci adını yazar; " +
                            "girişini onaylayınca listeye eklenir. Yanlış yazılanları düzeltin, silin; iki kez yazılmış olanları " +
                            "seçip (Ctrl ile) \"Birleştir\"e basın. Birbirine benzeyen adlar turuncu işaretlenir.";
        var noteH = TextRenderer.MeasureText(note, Ui.F(13), new Size(w, 0), TextFormatFlags.WordBreak).Height;
        Controls.Add(new Label { Text = note, Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false, Size = new Size(w, noteH + 2), Location = new Point(pad, y) });
        y += noteH + Ui.Px(16);

        var leftW = Ui.Px(286); // altındaki dört düğme (+ Sınıf, Düzelt, Birleştir, Sil) sığsın
        var gap = Ui.Px(20);
        var rightX = pad + leftW + gap;
        var rightW = w - leftW - gap;
        var btnH = Ui.Px(38);
        var bottomH = Ui.Px(44) + pad;            // Kaydet / Vazgeç
        var listTop = y + Ui.Px(28);
        var listH = ClientSize.Height - bottomH - Ui.Px(16) - btnH - Ui.Px(10) - listTop;

        Controls.Add(new Label { Text = "Sınıflar", Font = Ui.FSemi(14), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        _studentsTitle.Font = Ui.FSemi(14); _studentsTitle.ForeColor = Theme.Text; _studentsTitle.BackColor = Theme.Panel;
        _studentsTitle.AutoSize = false; _studentsTitle.Size = new Size(rightW, Ui.Px(24)); _studentsTitle.Location = new Point(rightX, y);
        Controls.Add(_studentsTitle);

        SetupList(_classes, new Rectangle(pad, listTop, leftW, listH), "Sınıflar");
        SetupList(_students, new Rectangle(rightX, listTop, rightW, listH), "Öğrenciler");
        _classes.SelectedIndexChanged += (_, _) => FillStudents();
        _classes.DoubleClick += (_, _) => RenameClass();
        _students.DoubleClick += (_, _) => RenameStudent();
        _classes.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) DeleteClass(); else if (e.KeyCode == Keys.F2) RenameClass(); };
        _students.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) DeleteStudents(); else if (e.KeyCode == Keys.F2) RenameStudent(); };
        _students.SelectionMode = SelectionMode.MultiExtended;
        _classes.SelectionMode = SelectionMode.MultiExtended; // birden çok sınıf seçip birleştirmek için

        var by = listTop + listH + Ui.Px(10);
        int bx = pad;
        void Btn(string text, Action a, bool danger = false, int? x = null)
        {
            var b = new RoundButton
            {
                Text = text, Font = Ui.FSemi(13), Height = btnH, Radius = 8,
                Fill = Color.Transparent, Border = danger ? Theme.DangerBorder : Theme.BorderStrong,
                TextColor = danger ? Theme.DangerText : Theme.Text, Location = new Point(x ?? bx, by),
            }.FitWidth(12);
            b.Click += (_, _) => a();
            Controls.Add(b);
            bx = b.Right + Ui.Px(8);
        }
        Btn("+ Sınıf", AddClass);
        Btn("Düzelt", RenameClass);
        Btn("Birleştir", MergeClasses);
        Btn("Sil", DeleteClass, danger: true);
        var classBtnsRight = bx;
        bx = Math.Max(rightX, classBtnsRight + Ui.Px(12));
        Btn("+ Öğrenci", AddStudent);
        Btn("Liste yapıştır", PasteList);
        Btn("Düzelt", RenameStudent);
        Btn("Birleştir", MergeStudents);
        Btn("Taşı", MoveStudents);
        Btn("Sil", DeleteStudents, danger: true);

        var ok = new RoundButton { Text = "Kaydet", Fill = Theme.Blue, TextColor = Color.White, DialogResult = DialogResult.OK }.FitWidth();
        var cancel = new RoundButton { Text = "Vazgeç", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, DialogResult = DialogResult.Cancel }.FitWidth();
        ok.Location = new Point(ClientSize.Width - pad - ok.Width, ClientSize.Height - pad - ok.Height);
        cancel.Location = new Point(ok.Left - Ui.Px(10) - cancel.Width, ok.Top);
        ok.Click += (_, _) => Changed = _dirty;
        Controls.AddRange(new Control[] { cancel, ok });
        CancelButton = cancel;

        FillClasses(null);
    }

    private bool _dirty;

    private void SetupList(ListBox l, Rectangle r, string name)
    {
        l.Bounds = r;
        l.BorderStyle = BorderStyle.FixedSingle;
        l.BackColor = Theme.Bg;
        l.ForeColor = Theme.Text;
        l.Font = Ui.F(14);
        l.DrawMode = DrawMode.OwnerDrawFixed;
        l.ItemHeight = Ui.Px(30);
        l.IntegralHeight = false;
        l.AccessibleName = name;
        l.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var sel = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(sel ? Theme.Blue : Theme.Bg)) e.Graphics.FillRectangle(bg, e.Bounds);
            var item = l.Items[e.Index]!.ToString()!;
            var text = item;
            if (l == _classes && _data.TryGetValue(text, out var st)) text += $"   ({st.Count})";
            // Aynı listede benzeri var mı (ör. "Ali Yilmaz" / "Ali Yılmaz", "9-A" / "9A Şubesi" değil, "9-A" / "9 - A")?
            var key = Key(item);
            var dup = l.Items.Cast<object>().Count(x => Key(x.ToString()!) == key) > 1;
            var r = Rectangle.Inflate(e.Bounds, -Ui.Px(10), 0);
            if (dup)
            {
                const string tag = "benzer";
                var tw = TextRenderer.MeasureText(tag, Ui.F(11)).Width;
                TextRenderer.DrawText(e.Graphics, tag, Ui.F(11), new Rectangle(r.Right - tw, r.Top, tw, r.Height), sel ? Color.White : Ui.Hex("#F59E0B"),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                r.Width -= tw + Ui.Px(6);
            }
            TextRenderer.DrawText(e.Graphics, text, l.Font, r, sel ? Color.White : dup ? Ui.Hex("#FBBF24") : Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        Controls.Add(l);
    }

    private string? CurrentClass => _classes.SelectedItem as string;

    private void FillClasses(string? select)
    {
        _classes.BeginUpdate();
        _classes.Items.Clear();
        foreach (var c in _data.Keys.OrderBy(k => k, Comparer<string>.Create(MainForm.CompareClass))) _classes.Items.Add(c);
        _classes.EndUpdate();
        if (select is not null) _classes.SelectedItem = select;
        else if (_classes.Items.Count > 0) _classes.SelectedIndex = 0;
        FillStudents();
    }

    private void FillStudents(IEnumerable<string>? select = null)
    {
        _students.BeginUpdate();
        _students.Items.Clear();
        var cls = CurrentClass;
        if (cls is not null && _data.TryGetValue(cls, out var list))
            foreach (var s in list.OrderBy(n => n, StringComparer.Create(Tr, true))) _students.Items.Add(s);
        _students.EndUpdate();
        if (select is not null) foreach (var s in select) { var i = _students.Items.IndexOf(s); if (i >= 0) _students.SetSelected(i, true); }
        _studentsTitle.Text = cls is null ? "Öğrenciler" : $"{cls} öğrencileri ({_students.Items.Count})";
        _classes.Invalidate();
    }

    private string? FindClass(string name) => _data.Keys.FirstOrDefault(k => RosterText.Same(k, name));

    private void AddClass()
    {
        var t = DarkDialog.Prompt(this, "Sınıf ekle", "Sınıf adı", "Ekle", "ör. 9-A", maxLength: 12);
        if (t is null) return;
        var cls = RosterText.Class(t);
        if (FindClass(cls) is { } existing) { FillClasses(existing); return; }
        _data[cls] = new List<string>();
        _dirty = true;
        FillClasses(cls);
    }

    private void RenameClass()
    {
        if (CurrentClass is not { } cls) return;
        var t = DarkDialog.Prompt(this, "Sınıfın adını düzelt", "Sınıf adı", "Kaydet", initial: cls, maxLength: 12);
        if (t is null) return;
        var to = RosterText.Class(t);
        if (to == cls) return;
        var students = _data[cls];
        _data.Remove(cls);
        // Aynı adda sınıf varsa birleştir.
        if (FindClass(to) is { } existing) { to = existing; Merge(_data[existing], students); }
        else _data[to] = students;
        _dirty = true;
        FillClasses(to);
    }

    private void DeleteClass()
    {
        if (CurrentClass is not { } cls) return;
        var n = _data[cls].Count;
        if (!DarkDialog.Confirm(this, "Sınıf silinsin mi?", $"{cls} sınıfı{(n > 0 ? $" ve listesindeki {n} öğrenci" : "")} listeden silinecek.", "Sil", danger: true)) return;
        _data.Remove(cls);
        _dirty = true;
        FillClasses(null);
    }

    private void AddStudent()
    {
        if (CurrentClass is not { } cls) { AddClass(); if (CurrentClass is null) return; cls = CurrentClass!; }
        var t = DarkDialog.Prompt(this, "Öğrenci ekle", $"{cls} sınıfına eklenecek öğrencinin adı ve soyadı", "Ekle", maxLength: 30);
        if (t is null) return;
        var name = RosterText.Student(t);
        Merge(_data[cls], new[] { name });
        _dirty = true;
        FillStudents(new[] { _data[cls].First(s => RosterText.Same(s, name)) });
    }

    private void RenameStudent()
    {
        if (CurrentClass is not { } cls || _students.SelectedItem is not string old) return;
        var t = DarkDialog.Prompt(this, "Öğrencinin adını düzelt", "Adı ve soyadı", "Kaydet", initial: old, maxLength: 30);
        if (t is null) return;
        var name = RosterText.Student(t);
        var list = _data[cls];
        list.Remove(old);
        Merge(list, new[] { name });
        _dirty = true;
        FillStudents(new[] { list.First(s => RosterText.Same(s, name)) });
    }

    private void DeleteStudents()
    {
        if (CurrentClass is not { } cls || _students.SelectedItems.Count == 0) return;
        var sel = _students.SelectedItems.Cast<string>().ToList();
        var what = sel.Count == 1 ? sel[0] : $"{sel.Count} öğrenci";
        if (!DarkDialog.Confirm(this, "Silinsin mi?", $"{what} {cls} listesinden silinecek.", "Sil", danger: true)) return;
        _data[cls].RemoveAll(s => sel.Contains(s));
        _dirty = true;
        FillStudents();
    }

    private void MoveStudents()
    {
        if (CurrentClass is not { } cls || _students.SelectedItems.Count == 0) return;
        var sel = _students.SelectedItems.Cast<string>().ToList();
        var t = DarkDialog.Prompt(this, "Başka sınıfa taşı", $"{(sel.Count == 1 ? sel[0] : $"{sel.Count} öğrenci")} hangi sınıfa taşınsın?", "Taşı", "ör. 10-A", maxLength: 12);
        if (t is null) return;
        var to = RosterText.Class(t);
        if (RosterText.Same(to, cls)) return;
        var target = FindClass(to) ?? to;
        if (!_data.ContainsKey(target)) _data[target] = new List<string>();
        _data[cls].RemoveAll(s => sel.Contains(s));
        Merge(_data[target], sel);
        _dirty = true;
        FillClasses(cls);
    }

    // e-Okul / Excel / Word'den kopyalanmış listeyi ayrıştırır. Her satır bir öğrenci. Sütunlar sekmeyle
    // (Excel), ";" ya da "|" ile ayrılabilir. Sıra no / okul no gibi sayılar, cinsiyet, sınıf adı ve başlık
    // satırı atlanır; "Adı" ve "Soyadı" ayrı sütundaysa birleşir. "ALİ YILMAZ" -> "Ali Yılmaz".
    internal static List<string> ParsePasted(string text)
    {
        var result = new List<string>();
        var headerWords = new[] { "adı", "adi", "soyadı", "soyadi", "ad soyad", "adı soyadı", "sıra", "s.no", "no", "numara", "okul no", "cinsiyet", "cinsiyeti", "öğrenci", "sınıf", "şube" };
        var skipCells = new[] { "erkek", "kız", "kiz", "kadın", "e", "k" };
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var cells = raw.Split(new[] { '\t', ';', '|' }).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
            if (cells.Count == 0) continue;
            // Başlık satırı: hücrelerin hepsi bilinen başlık sözcükleri (ya da çoğu).
            if (cells.Count(c => headerWords.Contains(c.ToLower(Tr).TrimEnd('.', ':'))) * 2 >= cells.Count) continue;
            var parts = new List<string>();
            foreach (var c in cells)
            {
                if (!c.Any(char.IsLetter)) continue;                                  // sıra no, okul no, tarih
                if (skipCells.Contains(c.ToLower(Tr))) continue;                      // cinsiyet
                if (System.Text.RegularExpressions.Regex.IsMatch(c, @"^\d{1,2}\s*[-./]?\s*\p{L}$")) continue; // 9-A, 10/B
                if (System.Text.RegularExpressions.Regex.IsMatch(c, @"^\d{1,2}\.\s*Sınıf", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                parts.Add(c);
            }
            if (parts.Count == 0) continue;
            // Tek sütunda "12. Ali Yılmaz", "12 - Ali Yılmaz", "1) Ali Yılmaz", "1234 Ali Yılmaz" -> baştaki sayı atılır.
            var name = System.Text.RegularExpressions.Regex.Replace(string.Join(' ', parts), @"^\s*\d+\s*[\.\-\)\:]?\s*", "");
            name = RosterText.Student(name);
            if (name.Length > 30) name = name[..30].TrimEnd();
            if (name.Count(char.IsLetter) < 2) continue;
            if (!result.Any(x => Key(x) == Key(name))) result.Add(name);
        }
        return result;
    }

    // Toplu ekleme penceresi: sınıf adı + yapıştırılan liste; kaç öğrenci bulunduğu yazarken görünür.
    private void PasteList()
    {
        using var f = new Form
        {
            Text = "Listeyi yapıştır", BackColor = Theme.Panel, ForeColor = Theme.Text, Font = Ui.F(14),
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            ClientSize = new Size(Math.Min(Ui.Px(620), ClientSize.Width), Math.Min(Ui.Px(560), ClientSize.Height)),
        };
        Ui.UseDarkTitleBar(f);
        var pad = Ui.Px(24);
        var w = f.ClientSize.Width - pad * 2;
        var y = pad;
        const string note = "e-Okul, Excel ya da Word'deki sınıf listesini seçip kopyalayın (Ctrl+C), aşağıya yapıştırın (Ctrl+V). " +
                            "Her satır bir öğrenci. Sıra no, okul no ve cinsiyet sütunları kendiliğinden atlanır.";
        var noteH = TextRenderer.MeasureText(note, Ui.F(13), new Size(w, 0), TextFormatFlags.WordBreak).Height;
        f.Controls.Add(new Label { Text = note, Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false, Size = new Size(w, noteH + 2), Location = new Point(pad, y) });
        y += noteH + Ui.Px(14);

        f.Controls.Add(new Label { Text = "Sınıf", Font = Ui.FSemi(13), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y + Ui.Px(8)) });
        var cls = new RoundTextBox(Theme.Bg, Theme.BorderStrong, Theme.Text) { Location = new Point(pad + Ui.Px(70), y), Width = Ui.Px(140), Text = CurrentClass ?? "" };
        cls.Box.MaxLength = 12;
        cls.Box.PlaceholderText = "ör. 9-A";
        f.Controls.Add(cls);
        y += cls.Height + Ui.Px(12);

        var btnH = Ui.Px(44);
        var bottom = f.ClientSize.Height - pad - btnH;
        var box = new TextBox
        {
            Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, AcceptsTab = true, WordWrap = false,
            BackColor = Theme.Bg, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.F(13),
            Location = new Point(pad, y), Size = new Size(w, bottom - Ui.Px(40) - y),
            PlaceholderText = "1\t1234\tALİ\tYILMAZ\r\n2\t1235\tAYŞE\tDEMİR\r\n…",
        };
        f.Controls.Add(box);
        var count = new Label { Text = "", Font = Ui.FSemi(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false, Size = new Size(w, Ui.Px(24)), Location = new Point(pad, box.Bottom + Ui.Px(8)) };
        f.Controls.Add(count);

        var ok = new RoundButton { Text = "Listeye ekle", Fill = Theme.Blue, TextColor = Color.White }.FitWidth();
        var cancel = new RoundButton { Text = "Vazgeç", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, DialogResult = DialogResult.Cancel }.FitWidth();
        ok.Location = new Point(f.ClientSize.Width - pad - ok.Width, bottom);
        cancel.Location = new Point(ok.Left - Ui.Px(10) - cancel.Width, bottom);
        f.Controls.AddRange(new Control[] { cancel, ok });
        f.CancelButton = cancel;

        List<string> names = new();
        void Update()
        {
            names = ParsePasted(box.Text);
            var c = RosterText.Class(cls.Text);
            var existing = (c.Length > 0 && FindClass(c) is { } ex) ? _data[ex] : null;
            var fresh = existing is null ? names.Count : names.Count(n => !existing.Any(x => Key(x) == Key(n)));
            count.Text = names.Count == 0 ? "" :
                $"{names.Count} öğrenci bulundu" + (existing is not null && fresh < names.Count ? $" ({names.Count - fresh} tanesi listede zaten var)" : "") +
                $": {string.Join(", ", names.Take(3))}{(names.Count > 3 ? "…" : "")}";
            count.ForeColor = names.Count == 0 ? Theme.Muted : Theme.Text;
        }
        box.TextChanged += (_, _) => Update();
        cls.Box.TextChanged += (_, _) => Update();
        ok.Click += (_, _) =>
        {
            var c = RosterText.Class(cls.Text);
            if (c.Length == 0) { count.Text = "Sınıf adını yazın (ör. 9-A)."; count.ForeColor = Theme.DangerText; cls.Box.Focus(); return; }
            if (names.Count == 0) { count.Text = "Listede öğrenci adı bulunamadı."; count.ForeColor = Theme.DangerText; box.Focus(); return; }
            f.DialogResult = DialogResult.OK;
        };
        f.Shown += (_, _) => { if (cls.Text.Length == 0) cls.Box.Focus(); else box.Focus(); };
        if (f.ShowDialog(this) != DialogResult.OK) return;

        var to = RosterText.Class(cls.Text);
        var target = FindClass(to) ?? to;
        if (!_data.ContainsKey(target)) _data[target] = new List<string>();
        // Benzer (ı/i, büyük/küçük farkı) ad zaten varsa ikinci kez eklenmez.
        foreach (var n in names)
            if (!_data[target].Any(x => Key(x) == Key(n))) _data[target].Add(n);
        _dirty = true;
        FillClasses(target);
    }

    // Benzerlik anahtarı: Türkçe harfler sadeleşir (ı→i, ş→s…), boşluk / tire / nokta yok sayılır.
    // "Ali Yılmaz" = "ali yilmaz" = "Ali  YILMAZ"; "9-A" = "9 A" = "9/a".
    internal static string Key(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var ch in s.ToLower(Tr))
        {
            var c = ch switch { 'ı' => 'i', 'İ' => 'i', 'ş' => 's', 'ğ' => 'g', 'ü' => 'u', 'ö' => 'o', 'ç' => 'c', 'â' => 'a', 'î' => 'i', 'û' => 'u', _ => ch };
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    // Seçili sınıfları tek sınıfta topla (öğrenciler birleşir, aynı öğrenci bir kez kalır).
    private void MergeClasses()
    {
        var sel = _classes.SelectedItems.Cast<string>().ToList();
        if (sel.Count < 2)
        {
            DarkDialog.Confirm(this, "Birleştir", "Birleştirmek istediğiniz sınıfları Ctrl tuşuna basılı tutarak seçin (en az iki), sonra \"Birleştir\"e basın.", "Tamam");
            return;
        }
        var initial = sel.OrderByDescending(c => _data[c].Count).First();
        var t = DarkDialog.Prompt(this, "Sınıfları birleştir", $"{string.Join(", ", sel)} tek sınıf olacak. Sınıfın adı:", "Birleştir", initial: initial, maxLength: 12);
        if (t is null) return;
        var to = RosterText.Class(t);
        var all = new List<string>();
        foreach (var c in sel) { Merge(all, _data[c]); _data.Remove(c); }
        var target = FindClass(to) ?? to;
        if (!_data.ContainsKey(target)) _data[target] = new List<string>();
        Merge(_data[target], all);
        _dirty = true;
        FillClasses(target);
    }

    // Seçili öğrencileri tek ada indir (aynı kişi iki farklı yazımla eklenmişse).
    private void MergeStudents()
    {
        if (CurrentClass is not { } cls) return;
        var sel = _students.SelectedItems.Cast<string>().ToList();
        if (sel.Count < 2)
        {
            DarkDialog.Confirm(this, "Birleştir", "Aynı öğrencinin iki (ya da daha çok) yazımını Ctrl tuşuna basılı tutarak seçin, sonra \"Birleştir\"e basın.", "Tamam");
            return;
        }
        // Önerilen ad: Türkçe harf içeren (doğru yazılmış olması daha olası), sonra en uzun.
        var initial = sel.OrderByDescending(s => s.Count(ch => "çğıöşüÇĞİÖŞÜ".Contains(ch))).ThenByDescending(s => s.Length).First();
        var t = DarkDialog.Prompt(this, "Öğrencileri birleştir", $"{string.Join(", ", sel)} tek öğrenci olacak. Doğru adı ve soyadı:", "Birleştir", initial: initial, maxLength: 30);
        if (t is null) return;
        var name = RosterText.Student(t);
        if (name.Length == 0) return;
        var list = _data[cls];
        list.RemoveAll(s => sel.Contains(s));
        Merge(list, new[] { name });
        _dirty = true;
        FillStudents(new[] { list.First(s => RosterText.Same(s, name)) });
    }

    private static void Merge(List<string> into, IEnumerable<string> names)
    {
        foreach (var n in names)
            if (n.Length > 0 && !into.Any(x => RosterText.Same(x, n))) into.Add(n);
    }
}
