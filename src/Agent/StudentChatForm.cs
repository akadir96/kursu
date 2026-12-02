using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// Öğrencinin öğretmenle sohbet penceresi (gündüz tema). Tepsi menüsünden açılır; öğretmenden mesaj
// gelince kendiliğinden açılır (odağı çalmadan). Kapatılınca gizlenir, konuşma korunur.
public sealed class StudentChatForm : Form
{
    private readonly RichTextBox _log = new();
    private readonly TextBox _input = new();
    public event Action<string>? OnSend;

    public StudentChatForm()
    {
        Text = "Öğretmenle sohbet";
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        Size = new Size(Ui.Px(380), Ui.Px(460));
        MinimumSize = new Size(Ui.Px(300), Ui.Px(300));
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(wa.Right - Width - Ui.Px(16), wa.Bottom - Height - Ui.Px(16)); // sağ alt
        BackColor = Day.Bg;
        TopMost = true;

        _log.ReadOnly = true; _log.BorderStyle = BorderStyle.None; _log.BackColor = Color.White;
        _log.Font = Ui.F(13); _log.Dock = DockStyle.Fill; _log.DetectUrls = false;

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = Ui.Px(52), BackColor = Day.Bg, Padding = new Padding(Ui.Px(8)) };
        var send = new RoundButton { Text = "Gönder", Fill = Day.Blue, TextColor = Color.White, Font = Ui.FSemi(13), Dock = DockStyle.Right, Width = Ui.Px(90), Height = Ui.Px(36) };
        _input.Font = Ui.F(13); _input.Dock = DockStyle.Fill; _input.MaxLength = 500;
        _input.PlaceholderText = "Mesajınızı yazın…";
        _input.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendNow(); } };
        send.Click += (_, _) => SendNow();
        bottom.Controls.Add(_input);
        bottom.Controls.Add(send);
        Controls.Add(_log);
        Controls.Add(bottom);
    }

    protected override bool ShowWithoutActivation => true;

    private void SendNow()
    {
        var t = _input.Text.Trim();
        if (t.Length == 0) return;
        _input.Clear();
        Append("Ben", t, Day.Blue);
        OnSend?.Invoke(t);
    }

    public void Append(string who, string text, Color color)
    {
        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = color;
        _log.SelectionFont = Ui.FSemi(12);
        _log.AppendText($"{who}  {DateTime.Now:HH:mm}\n");
        _log.SelectionColor = Day.Text;
        _log.SelectionFont = Ui.F(13);
        _log.AppendText(text + "\n\n");
        _log.ScrollToCaret();
    }

    public void ShowQuietly()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (!Visible) Show();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
