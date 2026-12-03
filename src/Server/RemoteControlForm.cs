using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ClassroomControl.Shared;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Uzaktan kontrol penceresi: öğrencinin ekranını (yalnız değişen kareler, ~4/sn) gösterir;
// pencere içindeki fare ve klavye olaylarını öğrenciye iletir. Kapatınca kontrol biter.
internal sealed class RemoteControlForm : Form
{
    private readonly AgentInfo _agent;
    private readonly Func<InputEvent, Task> _send;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 80 };
    private Image? _image;
    private DateTime _shown;
    private DateTime _lastMove;

    public RemoteControlForm(AgentInfo agent, Func<InputEvent, Task> send)
    {
        _agent = agent; _send = send;
        Text = $"{agent.PcName} — uzaktan kontrol (kapatınca biter)";
        BackColor = Color.Black;
        Size = new Size(Ui.Px(1100), Ui.Px(700));
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized; // öğrenci ekranı olabildiğince büyük ve net görünsün
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Ui.UseDarkTitleBar(this);
        _timer.Tick += (_, _) => LoadFrame();
        _timer.Start();
    }

    private void LoadFrame()
    {
        if (_agent.LastJpeg is null || _agent.LastShotUtc == _shown) return;
        try
        {
            using var ms = new MemoryStream(_agent.LastJpeg);
            var img = Image.FromStream(ms);
            // Eski sürüm öğrenciler uzaktan kontrol sırasında da küçük (480 px) ızgara görüntüsü
            // gönderir; net görüntünün yerine bulanık kare koymayalım.
            if (_image is not null && img.Width <= 480 && _image.Width > img.Width)
            {
                img.Dispose();
                _shown = _agent.LastShotUtc;
                return;
            }
            _image?.Dispose();
            _image = new Bitmap(img); img.Dispose();
            _shown = _agent.LastShotUtc;
            Invalidate();
        }
        catch { }
    }

    // Görüntünün pencerede kapladığı alan (oranı korunur).
    private RectangleF ImageRect()
    {
        if (_image is null) return RectangleF.Empty;
        var s = Math.Min((float)ClientSize.Width / _image.Width, (float)ClientSize.Height / _image.Height);
        var w = _image.Width * s; var h = _image.Height * s;
        return new RectangleF((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
    }

    private bool Map(Point p, out double x, out double y)
    {
        var r = ImageRect();
        x = y = 0;
        if (r.Width <= 0 || !r.Contains(p)) return false;
        x = (p.X - r.X) / r.Width; y = (p.Y - r.Y) / r.Height;
        return true;
    }

    private static int Btn(MouseButtons b) => b == MouseButtons.Right ? 1 : b == MouseButtons.Middle ? 2 : 0;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        // Ağı yormasın: en çok ~30 hareket/sn
        if ((DateTime.UtcNow - _lastMove).TotalMilliseconds < 33) return;
        _lastMove = DateTime.UtcNow;
        if (Map(e.Location, out var x, out var y)) _ = _send(new InputEvent(InputKind.Move, x, y));
    }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (Map(e.Location, out var x, out var y)) _ = _send(new InputEvent(InputKind.Down, x, y, Btn(e.Button))); }
    protected override void OnMouseUp(MouseEventArgs e) { if (Map(e.Location, out var x, out var y)) _ = _send(new InputEvent(InputKind.Up, x, y, Btn(e.Button))); }
    protected override void OnMouseWheel(MouseEventArgs e) { if (Map(e.Location, out var x, out var y)) _ = _send(new InputEvent(InputKind.Wheel, x, y, Delta: e.Delta)); }

    // Tüm tuşlar (oklar, Tab, Enter dahil) öğrenciye gitsin.
    protected override bool IsInputKey(Keys keyData) => true;
    protected override bool ProcessDialogKey(Keys keyData) => false;
    protected override void OnKeyDown(KeyEventArgs e) { _ = _send(new InputEvent(InputKind.KeyDown, Key: (int)e.KeyCode)); e.Handled = true; e.SuppressKeyPress = true; }
    protected override void OnKeyUp(KeyEventArgs e) { _ = _send(new InputEvent(InputKind.KeyUp, Key: (int)e.KeyCode)); e.Handled = true; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.Black);
        if (_image is null)
        {
            using var f = Ui.F(15);
            TextRenderer.DrawText(g, "Öğrenci ekranı bekleniyor…", f, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(_image, ImageRect());
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Dispose();
        _image?.Dispose();
        base.OnFormClosed(e);
    }
}
