using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Koyu temalı küçük pencereler: metin isteme ve onay (design/Ayarlar.dc.html'deki
// "Emin misiniz?" penceresinin görünümü). Standart MessageBox açık renkli kalıyordu.
internal static class DarkDialog
{
    // Metin iste (mesaj, site adresi…). Vazgeçilirse null.
    public static string? Prompt(IWin32Window? owner, string title, string label, string okText = "Gönder", string placeholder = "", string initial = "", int maxLength = 0)
    {
        using var f = NewForm(title, 460);
        var y = Ui.Px(24);
        var lbl = new Label { Text = label, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(f.ClientSize.Width - Ui.Px(48), Ui.Px(22)), ForeColor = Theme.TextSoft, Font = Ui.F(14), BackColor = Theme.Panel };
        y += Ui.Px(30);
        var tb = new RoundTextBox(Theme.Bg, Theme.BorderStrong, Theme.Text) { Location = new Point(Ui.Px(24), y), Width = f.ClientSize.Width - Ui.Px(48), Text = initial };
        tb.Box.PlaceholderText = placeholder;
        if (maxLength > 0) tb.Box.MaxLength = maxLength;
        y += tb.Height + Ui.Px(20);

        var (ok, cancel) = AddButtons(f, y, okText, Theme.Blue);
        f.Controls.AddRange(new Control[] { lbl, tb });
        f.ClientSize = new Size(f.ClientSize.Width, ok.Bottom + Ui.Px(24));
        f.Shown += (_, _) => tb.Box.Focus();
        return f.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(tb.Text) ? tb.Text.Trim() : null;
    }

    // Onay iste. danger = kırmızı onay düğmesi.
    public static bool Confirm(IWin32Window? owner, string title, string message, string okText, bool danger = false)
    {
        using var f = NewForm(title, 460);
        var y = Ui.Px(24);
        var head = new Label { Text = title, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(f.ClientSize.Width - Ui.Px(48), Ui.Px(28)), ForeColor = Theme.Text, Font = Ui.F(18, FontStyle.Bold), BackColor = Theme.Panel };
        y += Ui.Px(38);
        var msgSize = TextRenderer.MeasureText(message, Ui.F(14), new Size(f.ClientSize.Width - Ui.Px(48), 0), TextFormatFlags.WordBreak);
        var msg = new Label { Text = message, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(f.ClientSize.Width - Ui.Px(48), msgSize.Height + Ui.Px(4)), ForeColor = Theme.TextSoft, Font = Ui.F(14), BackColor = Theme.Panel };
        y += msg.Height + Ui.Px(20);

        var (ok, _) = AddButtons(f, y, okText, danger ? Theme.Red : Theme.Blue);
        f.Controls.AddRange(new Control[] { head, msg });
        f.ClientSize = new Size(f.ClientSize.Width, ok.Bottom + Ui.Px(24));
        return f.ShowDialog(owner) == DialogResult.OK;
    }

    // Bilgisayara / öğrenciye takma ad. studentTyped null ise öğrenci alanı gösterilmez.
    // Vazgeçilirse null. Boş bırakılan alan: asıl ad geri gelir.
    public static (string pc, string? student)? Rename(IWin32Window? owner, string realPc, string currentPc, string? studentTyped, string? currentStudent)
    {
        using var f = NewForm("Adını değiştir", 460);
        var w = f.ClientSize.Width - Ui.Px(48);
        var y = Ui.Px(24);
        var head = new Label { Text = "Adını değiştir", AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(w, Ui.Px(28)), ForeColor = Theme.Text, Font = Ui.F(18, FontStyle.Bold), BackColor = Theme.Panel };
        y += Ui.Px(34);
        const string note = "Yeni ad yalnız bu bilgisayarda (öğretmen konsolunda) görünür; öğrenci bilgisayarında bir şey değişmez. Boş bırakırsanız asıl ad görünür.";
        var noteH = TextRenderer.MeasureText(note, Ui.F(12), new Size(w, 0), TextFormatFlags.WordBreak).Height;
        var noteLbl = new Label { Text = note, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(w, noteH + Ui.Px(4)), ForeColor = Theme.TextSoft, Font = Ui.F(12), BackColor = Theme.Panel };
        y += noteLbl.Height + Ui.Px(14);
        f.Controls.AddRange(new Control[] { head, noteLbl });

        RoundTextBox Field(string label, string hint, string value)
        {
            f.Controls.Add(new Label { Text = label, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(w, Ui.Px(22)), ForeColor = Theme.Text, Font = Ui.FSemi(13), BackColor = Theme.Panel });
            y += Ui.Px(24);
            var tb = new RoundTextBox(Theme.Bg, Theme.BorderStrong, Theme.Text) { Location = new Point(Ui.Px(24), y), Width = w, Text = value };
            tb.Box.MaxLength = 40;
            tb.Box.PlaceholderText = hint;
            f.Controls.Add(tb);
            y += tb.Height + Ui.Px(4);
            f.Controls.Add(new Label { Text = "Asıl ad: " + hint, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(w, Ui.Px(18)), ForeColor = Theme.TextSoft, Font = Ui.F(11), BackColor = Theme.Panel });
            y += Ui.Px(26);
            return tb;
        }

        var pc = Field("Bilgisayar adı", realPc, currentPc == realPc ? "" : currentPc);
        RoundTextBox? st = studentTyped is null ? null
            : Field("Öğrenci adı", studentTyped, currentStudent == studentTyped ? "" : currentStudent ?? "");
        y += Ui.Px(6);

        var (ok, _) = AddButtons(f, y, "Kaydet", Theme.Blue);
        f.ClientSize = new Size(f.ClientSize.Width, ok.Bottom + Ui.Px(24));
        f.Shown += (_, _) => pc.Box.Focus();
        if (f.ShowDialog(owner) != DialogResult.OK) return null;
        return (pc.Text.Trim(), st?.Text.Trim());
    }

    // Onay + bir seçenek kutusu. Seçenek işaretlenince onay düğmesi kırmızı olur ve metni değişir.
    // Vazgeçilirse (false, _).
    public static (bool ok, bool option) ConfirmWithOption(IWin32Window? owner, string title, string message,
        string okText, string optionText, string optionHint, string okTextWithOption)
    {
        using var f = NewForm(title, 480);
        var w = f.ClientSize.Width - Ui.Px(48);
        var y = Ui.Px(24);
        var head = new Label { Text = title, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(w, Ui.Px(28)), ForeColor = Theme.Text, Font = Ui.F(18, FontStyle.Bold), BackColor = Theme.Panel };
        y += Ui.Px(38);
        var msgSize = TextRenderer.MeasureText(message, Ui.F(14), new Size(w, 0), TextFormatFlags.WordBreak);
        var msg = new Label { Text = message, AutoSize = false, Location = new Point(Ui.Px(24), y), Size = new Size(w, msgSize.Height + Ui.Px(4)), ForeColor = Theme.TextSoft, Font = Ui.F(14), BackColor = Theme.Panel };
        y += msg.Height + Ui.Px(14);
        var box = new CheckBox { Text = optionText, AutoSize = true, Location = new Point(Ui.Px(24), y), ForeColor = Theme.Text, Font = Ui.F(14), BackColor = Theme.Panel };
        y += Ui.Px(28);
        var hintSize = TextRenderer.MeasureText(optionHint, Ui.F(12), new Size(w - Ui.Px(20), 0), TextFormatFlags.WordBreak);
        var hint = new Label { Text = optionHint, AutoSize = false, Location = new Point(Ui.Px(44), y), Size = new Size(w - Ui.Px(20), hintSize.Height + Ui.Px(4)), ForeColor = Theme.TextSoft, Font = Ui.F(12), BackColor = Theme.Panel };
        y += hint.Height + Ui.Px(20);

        var (ok, cancel) = AddButtons(f, y, okText, Theme.Blue);
        var right = ok.Right;
        box.CheckedChanged += (_, _) =>
        {
            ok.Text = box.Checked ? okTextWithOption : okText;
            ok.Fill = box.Checked ? Theme.Red : Theme.Blue;
            ok.FitWidth();
            ok.Left = right - ok.Width;
            cancel.Left = ok.Left - Ui.Px(10) - cancel.Width;
            ok.Invalidate();
        };
        f.Controls.AddRange(new Control[] { head, msg, box, hint });
        f.ClientSize = new Size(f.ClientSize.Width, ok.Bottom + Ui.Px(24));
        var result = f.ShowDialog(owner) == DialogResult.OK;
        return (result, result && box.Checked);
    }

    private static Form NewForm(string title, int widthCss)
    {
        var f = new Form
        {
            Text = title,
            BackColor = Theme.Panel,
            ForeColor = Theme.Text,
            Font = Ui.F(14),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            ClientSize = new Size(Ui.Px(widthCss), Ui.Px(200))
        };
        Ui.UseDarkTitleBar(f);
        return f;
    }

    private static (RoundButton ok, RoundButton cancel) AddButtons(Form f, int y, string okText, Color okColor)
    {
        var ok = new RoundButton { Text = okText, Fill = okColor, TextColor = Color.White, DialogResult = DialogResult.OK }.FitWidth();
        var cancel = new RoundButton { Text = "Vazgeç", Fill = Color.Transparent, Border = Theme.BorderStrong, TextColor = Theme.Text, DialogResult = DialogResult.Cancel }.FitWidth();
        ok.Location = new Point(f.ClientSize.Width - Ui.Px(24) - ok.Width, y);
        cancel.Location = new Point(ok.Left - Ui.Px(10) - cancel.Width, y);
        f.Controls.AddRange(new Control[] { cancel, ok });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        return (ok, cancel);
    }
}
