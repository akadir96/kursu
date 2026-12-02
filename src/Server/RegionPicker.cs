using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// "Ekranın bir bölümünü yansıt": ekran alıntısı aracı gibi. Ekran kararır, öğretmen fareyle bir
// dikdörtgen sürükler; seçilen alan aydınlık görünür. Esc: vazgeç.
internal sealed class RegionPicker : Form
{
    private readonly Bitmap _shot;
    private readonly Rectangle _screen;
    private Point _start;
    private Rectangle _sel;
    private bool _dragging;

    public Rectangle? Selected { get; private set; } // ekran koordinatı

    public RegionPicker()
    {
        _screen = Screen.PrimaryScreen!.Bounds;
        _shot = new Bitmap(_screen.Width, _screen.Height);
        using (var g = Graphics.FromImage(_shot)) g.CopyFromScreen(_screen.Location, Point.Empty, _screen.Size);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = _screen;
        TopMost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = true; _start = e.Location; _sel = Rectangle.Empty; Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        _sel = Rectangle.FromLTRB(Math.Min(_start.X, e.X), Math.Min(_start.Y, e.Y), Math.Max(_start.X, e.X), Math.Max(_start.Y, e.Y));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        if (_sel.Width >= Ui.Px(160) && _sel.Height >= Ui.Px(100))
        {
            Selected = new Rectangle(_screen.X + _sel.X, _screen.Y + _sel.Y, _sel.Width, _sel.Height);
            DialogResult = DialogResult.OK;
            Close();
        }
        else { _sel = Rectangle.Empty; Invalidate(); } // çok küçük: yeniden seç
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImage(_shot, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
        // Seçimin dışını karart: seçim yoksa tümü, varsa üst/alt/sol/sağ şeritler.
        using (var dim = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
        {
            var W = ClientSize.Width; var H = ClientSize.Height;
            if (_sel.IsEmpty) g.FillRectangle(dim, 0, 0, W, H);
            else
            {
                g.FillRectangle(dim, 0, 0, W, _sel.Top);                                   // üst
                g.FillRectangle(dim, 0, _sel.Bottom, W, H - _sel.Bottom);                  // alt
                g.FillRectangle(dim, 0, _sel.Top, _sel.Left, _sel.Height);                 // sol
                g.FillRectangle(dim, _sel.Right, _sel.Top, W - _sel.Right, _sel.Height);   // sağ
            }
        }
        Ui.Smooth(g);
        if (!_sel.IsEmpty)
        {
            using var pen = new Pen(Ui.Hex("#22C55E"), Math.Max(2, Ui.Px(2)));
            g.DrawRectangle(pen, _sel);
            using var f = Ui.FSemi(12);
            var label = $"{_sel.Width} × {_sel.Height}";
            var size = TextRenderer.MeasureText(label, f);
            var lr = new Rectangle(_sel.X, Math.Max(0, _sel.Y - size.Height - Ui.Px(10)), size.Width + Ui.Px(14), size.Height + Ui.Px(6));
            Ui.DrawCard(g, lr, Ui.Px(6), Ui.Hex("#0D2A1A"), Color.Transparent, 0);
            TextRenderer.DrawText(g, label, f, lr, Ui.Hex("#6EE7B7"), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        // Üstte ipucu
        using var hf = Ui.FSemi(14);
        const string hint = "Yansıtılacak bölümü fareyle sürükleyerek seçin  ·  Esc: vazgeç";
        var hs = TextRenderer.MeasureText(hint, hf);
        var hr = new Rectangle((Width - hs.Width) / 2 - Ui.Px(18), Ui.Px(24), hs.Width + Ui.Px(36), hs.Height + Ui.Px(18));
        Ui.DrawCard(g, hr, Ui.Px(10), Ui.Hex("#161D25"), Ui.Hex("#2F3A47"), 1);
        TextRenderer.DrawText(g, hint, hf, hr, Ui.Hex("#E6EDF3"), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _shot.Dispose();
        base.Dispose(disposing);
    }
}

// Yansıtılan bölümün çevresinde ince yeşil çerçeve (öğretmen ne paylaştığını görsün).
// Tıklamalar içinden geçer; yakalamadan hariç tutulur ve zaten bölümün dışında durur.
internal sealed class RegionFrame : Form
{
    private const int Thick = 3;

    public RegionFrame(Rectangle region)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        Bounds = Rectangle.Inflate(region, Thick + 1, Thick + 1);
        HandleCreated += (_, _) => { try { SetWindowDisplayAffinity(Handle, 0x11); } catch { } };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x20 /* TRANSPARENT: tıklama geçer */ | 0x80 /* TOOLWINDOW */ | 0x08000000 /* NOACTIVATE */;
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var b = new SolidBrush(Ui.Hex("#22C55E"));
        var w = Width; var h = Height;
        e.Graphics.FillRectangle(b, 0, 0, w, Thick);
        e.Graphics.FillRectangle(b, 0, h - Thick, w, Thick);
        e.Graphics.FillRectangle(b, 0, 0, Thick, h);
        e.Graphics.FillRectangle(b, w - Thick, 0, Thick, h);
    }

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
}
