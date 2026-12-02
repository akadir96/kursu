using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// "Ekranımı yansıt" sırasında öğretmen ekranının üst ortasında duran küçük çubuk:
// "● Ekranınız yansıtılıyor · N bilgisayar   [Durdur]". Öğrencilere giden görüntüde GÖRÜNMEZ
// (Windows 10 2004+ ekran yakalamadan hariç tutma).
internal sealed class ProjectionBar : Form
{
    private readonly Label _text = new();
    public event Action? OnStop;

    public ProjectionBar()
    {
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Ui.Hex("#0D2A1A");
        Size = new Size(Ui.Px(440), Ui.Px(52));
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Top + Ui.Px(8));

        var panel = new RoundPanel { Dock = DockStyle.Fill, FillColor = Ui.Hex("#0D2A1A"), BorderColor = Ui.Hex("#16603A"), Radius = 12, Padding = new Padding(Ui.Px(14), 0, Ui.Px(8), 0) };
        var dot = new Panel { Size = new Size(Ui.Px(10), Ui.Px(10)), Location = new Point(Ui.Px(16), (Height - Ui.Px(10)) / 2), BackColor = Ui.Hex("#0D2A1A") };
        dot.Paint += (_, e) => { Ui.Smooth(e.Graphics); using var b = new SolidBrush(Ui.Hex("#22C55E")); e.Graphics.FillEllipse(b, 0, 0, dot.Width - 1, dot.Height - 1); };
        _text.AutoSize = false;
        _text.Location = new Point(Ui.Px(34), 0);
        _text.Size = new Size(Width - Ui.Px(34) - Ui.Px(110), Height);
        _text.TextAlign = ContentAlignment.MiddleLeft;
        _text.Font = Ui.FSemi(13);
        _text.ForeColor = Ui.Hex("#6EE7B7");
        _text.BackColor = Ui.Hex("#0D2A1A");
        var stop = new RoundButton { Text = "Durdur", Fill = Ui.Hex("#1F1414"), Border = Ui.Hex("#5B2626"), TextColor = Ui.Hex("#FCA5A5"), Font = Ui.FSemi(13), Height = Ui.Px(36), Radius = 8 }.FitWidth(14);
        stop.Location = new Point(Width - Ui.Px(10) - stop.Width, (Height - stop.Height) / 2);
        stop.Click += (_, _) => OnStop?.Invoke();
        panel.Controls.AddRange(new Control[] { dot, _text, stop });
        Controls.Add(panel);
        SetCount(0);

        HandleCreated += (_, _) =>
        {
            try { SetWindowDisplayAffinity(Handle, 0x11 /* WDA_EXCLUDEFROMCAPTURE */); } catch { }
        };
    }

    private string _what = "Ekranınız";
    public void SetRegionMode(bool region) => _what = region ? "Seçili bölüm" : "Ekranınız";
    public void SetCount(int n) => _text.Text = $"{_what} yansıtılıyor · {n} bilgisayar";

    // Etkinleşince öğretmenin çalıştığı pencereden odağı çalmasın.
    protected override bool ShowWithoutActivation => true;

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
}
