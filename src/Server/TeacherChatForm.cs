using System.Drawing;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Öğretmenin bir öğrenciyle sohbet penceresi (koyu tema). Kapatılınca gizlenir, konuşma korunur.
internal sealed class TeacherChatForm : Form
{
    private readonly RichTextBox _log = new();
    private readonly TextBox _input = new();
    public event Action<string>? OnSend;

    public TeacherChatForm(string title)
    {
        Text = title;
        Size = new Size(Ui.Px(420), Ui.Px(480));
        MinimumSize = new Size(Ui.Px(320), Ui.Px(300));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        Ui.UseDarkTitleBar(this);

        _log.ReadOnly = true; _log.BorderStyle = BorderStyle.None; _log.BackColor = Theme.Panel; _log.ForeColor = Theme.Text;
        _log.Font = Ui.F(13); _log.Dock = DockStyle.Fill; _log.DetectUrls = false;

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = Ui.Px(52), BackColor = Theme.Bg, Padding = new Padding(Ui.Px(8)) };
        var send = new RoundButton { Text = "Gönder", Fill = Theme.Blue, TextColor = Color.White, Font = Ui.FSemi(13), Dock = DockStyle.Right, Width = Ui.Px(90), Height = Ui.Px(36) };
        _input.Font = Ui.F(13); _input.Dock = DockStyle.Fill; _input.MaxLength = 500;
        _input.BackColor = Theme.Panel; _input.ForeColor = Theme.Text; _input.BorderStyle = BorderStyle.FixedSingle;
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
        Append("Siz", t, Theme.Link);
        OnSend?.Invoke(t);
    }

    public void Append(string who, string text, Color color)
    {
        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = color;
        _log.SelectionFont = Ui.FSemi(12);
        _log.AppendText($"{who}  {DateTime.Now:HH:mm}\n");
        _log.SelectionColor = Theme.Text;
        _log.SelectionFont = Ui.F(13);
        _log.AppendText(text + "\n\n");
        _log.ScrollToCaret();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
