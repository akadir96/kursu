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
        ClientSize = new Size(Math.Min(Ui.Px(780), wa.Width - Ui.Px(40)), Math.Min(Ui.Px(600), wa.Height - Ui.Px(60)));
        Ui.UseDarkTitleBar(this);

        var pad = Ui.Px(24);
        var w = ClientSize.Width - pad * 2;
        var y = pad;
        Controls.Add(new Label { Text = "Sınıf listesi", Font = Ui.F(18, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = true, Location = new Point(pad, y) });
        y += Ui.Px(36);
        const string note = "Öğrenciler giriş ekranında sınıflarını ve adlarını bu listeden seçer. Listede olmayan öğrenci adını yazar; " +
                            "girişini onaylayınca listeye eklenir. Yanlış yazılanları buradan düzeltebilir ya da silebilirsiniz.";
        var noteH = TextRenderer.MeasureText(note, Ui.F(13), new Size(w, 0), TextFormatFlags.WordBreak).Height;
        Controls.Add(new Label { Text = note, Font = Ui.F(13), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false, Size = new Size(w, noteH + 2), Location = new Point(pad, y) });
        y += noteH + Ui.Px(16);

        var leftW = Ui.Px(220);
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
        Btn("Sil", DeleteClass, danger: true);
        bx = rightX;
        Btn("+ Öğrenci", AddStudent);
        Btn("Düzelt", RenameStudent);
        Btn("Başka sınıfa taşı", MoveStudents);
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
            var text = l.Items[e.Index]!.ToString()!;
            if (l == _classes && _data.TryGetValue(text, out var st)) text += $"   ({st.Count})";
            TextRenderer.DrawText(e.Graphics, text, l.Font, Rectangle.Inflate(e.Bounds, -Ui.Px(10), 0), sel ? Color.White : Theme.Text,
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

    private static void Merge(List<string> into, IEnumerable<string> names)
    {
        foreach (var n in names)
            if (n.Length > 0 && !into.Any(x => RosterText.Same(x, n))) into.Add(n);
    }
}
