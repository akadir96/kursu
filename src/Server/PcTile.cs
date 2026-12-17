using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

public enum PcStatus { Online, Locked, YellowCard, Waiting, Offline, Help }

// Izgaradaki tek bilgisayar kutusu (design/Main.dc.html): üstte küçük ekran görüntüsü,
// altta PC adı + öğrenci/uygulama, sağda durum etiketi. Kendi çizer; her yenilemede
// yeniden kurulmaz, yalnızca verisi güncellenir (titreme olmaz).
public sealed class PcTile : Control
{
    private Image? _image;
    private DateTime _shotUtc;
    private bool _hover;

    public string AgentId { get; }
    public string PcName { get; private set; } = "";
    public string SubLine { get; private set; } = "";
    public string App { get; private set; } = "";
    public PcStatus Status { get; private set; }
    public string StatusText { get; private set; } = "";

    public PcTile(string agentId)
    {
        AgentId = agentId;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(Ui.Px(180), Ui.Px(164));
        Margin = new Padding(0, 0, Ui.Px(12), Ui.Px(12));
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    public void Update(AgentInfo a, PcStatus status, string statusText)
    {
        var changed = PcName != a.PcName || Status != status || StatusText != statusText;
        PcName = a.PcName;
        App = string.IsNullOrWhiteSpace(a.ForegroundApp) ? "—" : a.ForegroundApp;
        var sub = string.IsNullOrWhiteSpace(a.StudentName) ? App
            : string.IsNullOrEmpty(a.ClassName) ? a.StudentName : $"{a.StudentName} · {a.ClassName}";
        changed |= SubLine != sub;
        SubLine = sub;
        Status = status;
        StatusText = statusText;
        AccessibleName = $"{PcName}, {StatusText}, {SubLine}";

        if (a.LastJpeg is not null && a.LastShotUtc != _shotUtc)
        {
            try
            {
                using var ms = new MemoryStream(a.LastJpeg);
                var img = Image.FromStream(ms);
                _image?.Dispose();
                _image = img;
                _shotUtc = a.LastShotUtc;
                changed = true;
            }
            catch { }
        }
        if (changed) Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty);
        if (e.KeyCode == Keys.Apps || (e.KeyCode == Keys.F10 && e.Shift))
            ContextMenuStrip?.Show(this, new Point(Ui.Px(24), Ui.Px(48)));
        base.OnKeyDown(e);
    }

    private (Color chipBg, Color chipFg, Color border, Color thumb) Palette => Status switch
    {
        PcStatus.Locked => Theme.Locked,
        PcStatus.YellowCard => Theme.YellowCard,
        PcStatus.Waiting => Theme.Waiting,
        PcStatus.Offline => Theme.Offline,
        PcStatus.Help => Theme.YellowCard, // el kaldırdı: dikkat çeken sarı kenarlık
        _ => Theme.Online
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.BackdropOf(Parent));
        Ui.Smooth(g);
        var pal = Palette;

        // Kart
        var border = pal.border;
        if (Status != PcStatus.YellowCard && (_hover || Focused)) border = Theme.BorderStrong;
        Ui.DrawCard(g, ClientRectangle, Ui.Px(12), Theme.Panel, border, Math.Max(1, Ui.Scale));
        if (Focused && ShowFocusCues)
        {
            using var fp = new Pen(Color.FromArgb(160, Theme.Link), Math.Max(2, Ui.Scale * 2));
            using var path = Ui.RoundRect(new RectangleF(1.5f, 1.5f, Width - 4, Height - 4), Ui.Px(12));
            g.DrawPath(fp, path);
        }

        // Küçük ekran görüntüsü
        var pad = Ui.Px(8);
        var thumb = new Rectangle(pad, pad, Width - pad * 2, Ui.Px(100));
        using (var clip = Ui.RoundRect(thumb, Ui.Px(8)))
        {
            using (var b = new SolidBrush(pal.thumb)) g.FillPath(b, clip);
            var st = g.Save();
            g.SetClip(clip);
            if (_image is not null)
            {
                DrawCover(g, _image, thumb);
                if (Status == PcStatus.Offline)
                    using (var dim = new SolidBrush(Color.FromArgb(170, pal.thumb))) g.FillRectangle(dim, thumb);
            }
            else
            {
                DrawPlaceholder(g, thumb, pal);
            }
            g.Restore(st);
        }

        // Alt satırlar: PC adı / öğrenci ya da uygulama, sağda durum etiketi.
        using var chipFont = Ui.FSemi(11);
        var chipW = TextRenderer.MeasureText(StatusText, chipFont, Size.Empty, TextFormatFlags.NoPadding).Width + Ui.Px(16);
        var chipH = Ui.Px(20);
        var textTop = thumb.Bottom + Ui.Px(8);
        var textW = Width - pad * 2 - chipW - Ui.Px(6);

        using var nameFont = Ui.FSemi(13);
        using var subFont = Ui.F(12);
        Ui.DrawText(g, PcName, nameFont, Theme.Text, new Rectangle(pad, textTop, textW, Ui.Px(20)));
        Ui.DrawText(g, SubLine, subFont, Theme.Muted, new Rectangle(pad, textTop + Ui.Px(20), textW, Ui.Px(18)));

        var chip = new Rectangle(Width - pad - chipW, textTop + Ui.Px(9), chipW, chipH);
        Ui.DrawCard(g, chip, chipH / 2f, pal.chipBg, Color.Transparent, 0);
        TextRenderer.DrawText(g, StatusText, chipFont, chip, pal.chipFg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    // Görüntüyü kutuyu dolduracak şekilde ortadan kırparak çiz (CSS object-fit: cover).
    private static void DrawCover(Graphics g, Image img, Rectangle box)
    {
        var scale = Math.Max((float)box.Width / img.Width, (float)box.Height / img.Height);
        var w = img.Width * scale; var h = img.Height * scale;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(img, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }

    // Görüntü henüz gelmediyse tasarımdaki gibi: nokta + uygulama adı + çizgiler.
    private void DrawPlaceholder(Graphics g, Rectangle box, (Color chipBg, Color chipFg, Color border, Color thumb) pal)
    {
        var p = Ui.Px(8);
        var dot = Ui.Px(6);
        using (var b = new SolidBrush(Status == PcStatus.Online ? Theme.Link : pal.chipFg))
            g.FillEllipse(b, box.X + p, box.Y + p + Ui.Px(5), dot, dot);
        using var f = Ui.F(11);
        var label = Status == PcStatus.Offline ? "Bağlantı yok" : App;
        Ui.DrawText(g, label, f, Theme.TextSoft, new Rectangle(box.X + p + dot + Ui.Px(4), box.Y + p, box.Width - p * 2 - dot, Ui.Px(16)));

        var inner = new Rectangle(box.X + p, box.Y + p + Ui.Px(22), box.Width - p * 2, box.Height - p * 2 - Ui.Px(22));
        using (var ip = Ui.RoundRect(inner, Ui.Px(5)))
        using (var ib = new SolidBrush(Color.FromArgb(15, 255, 255, 255)))
            g.FillPath(ib, ip);
        float[] widths = { 0.7f, 0.9f, 0.55f };
        for (var i = 0; i < widths.Length; i++)
        {
            var bar = new RectangleF(inner.X + Ui.Px(6), inner.Y + Ui.Px(6) + i * Ui.Px(8), (inner.Width - Ui.Px(12)) * widths[i], Ui.Px(4));
            using var bp = Ui.RoundRect(bar, Ui.Px(2));
            using var bb = new SolidBrush(Color.FromArgb(i == 0 ? 46 : 26, 255, 255, 255));
            g.FillPath(bb, bp);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _image?.Dispose(); _image = null; }
        base.Dispose(disposing);
    }
}
