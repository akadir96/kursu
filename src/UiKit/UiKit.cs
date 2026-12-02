using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ClassroomControl.UiKit;

// Hem öğretmen (Server) hem öğrenci (Agent) uygulamasının paylaştığı çizim parçaları.
// Tasarım (design/*.dc.html) yuvarlak köşeli kartlar, 44 px düğmeler ve ince çizgi
// ikonlar kullanıyor; standart WinForms kontrolleri bunları çizemediği için burada
// küçük, kendi çizen kontroller var. Bu dosya iki projeye bağlantı (Link) ile derlenir.

// Ölçüler tasarımdaki CSS piksel değerleriyle yazılır; Px() ekran ölçeğine çevirir.
internal static class Ui
{
    private static float? _scale;

    public static float Scale
    {
        get
        {
            if (_scale is null)
            {
                using var g = Graphics.FromHwnd(IntPtr.Zero);
                _scale = g.DpiX / 96f;
            }
            return _scale.Value;
        }
    }

    public static int Px(float cssPx) => (int)Math.Round(cssPx * Scale);

    // Yazı tipi: tasarımda Inter; Windows'ta eşdeğeri Segoe UI. Boyut CSS piksel olarak verilir.
    public static Font F(float cssPx, FontStyle style = FontStyle.Regular)
        => new("Segoe UI", cssPx * 0.75f, style, GraphicsUnit.Point);

    public static Font FSemi(float cssPx)
        => new("Segoe UI Semibold", cssPx * 0.75f, FontStyle.Regular, GraphicsUnit.Point);

    public static Color Hex(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromArgb(Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..6], 16));
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    // Bir kontrolün "arkasındaki" görünen renk (yuvarlak köşelerin dışını boyamak için).
    // Windows 10/11 başlık çubuğunu koyu yap (öğretmen konsolu koyu tema).
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void UseDarkTitleBar(Form f)
    {
        void apply()
        {
            try { var on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, sizeof(int)); } catch { }
        }
        if (f.IsHandleCreated) apply(); else f.HandleCreated += (_, _) => apply();
    }

    public static Color BackdropOf(Control? c)
    {
        while (c is not null)
        {
            if (c is RoundPanel rp && rp.FillColor.A == 255) return rp.FillColor;
            if (c.BackColor.A == 255) return c.BackColor;
            c = c.Parent;
        }
        return SystemColors.Control;
    }

    // Yuvarlak kart çizer: dolgu + kenarlık (isteğe bağlı kesik çizgi).
    public static void DrawCard(Graphics g, Rectangle bounds, float radius, Color fill, Color border, float borderWidth = 1, bool dashed = false)
    {
        var r = new RectangleF(bounds.X + borderWidth / 2f, bounds.Y + borderWidth / 2f, bounds.Width - borderWidth - 1, bounds.Height - borderWidth - 1);
        using var path = RoundRect(r, radius);
        if (fill.A > 0) { using var b = new SolidBrush(fill); g.FillPath(b, path); }
        if (borderWidth > 0 && border.A > 0)
        {
            using var pen = new Pen(border, borderWidth);
            if (dashed) pen.DashStyle = DashStyle.Dash;
            g.DrawPath(pen, path);
        }
    }

    public static void DrawText(Graphics g, string text, Font font, Color color, Rectangle r,
        TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix)
        => TextRenderer.DrawText(g, text, font, r, color, flags);
}

// Tasarımdaki çizgi ikonlar (24x24 görünüm kutusu, 2 px çizgi). Lucide/Feather tarzı.
internal enum Glyph { None, Lock, Unlock, Message, Globe, Settings, Monitor, Back, Check, Info, Close, Person, Folder, Power, Speaker }

internal static class Icons
{
    public static void Draw(Graphics g, Glyph icon, RectangleF box, Color color, float stroke = 2f)
    {
        if (icon == Glyph.None) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X, box.Y);
        var s = Math.Min(box.Width, box.Height) / 24f;
        g.ScaleTransform(s, s);
        using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        switch (icon)
        {
            case Glyph.Lock:
                using (var p = Ui.RoundRect(new RectangleF(4, 11, 16, 10), 2)) g.DrawPath(pen, p);
                g.DrawArc(pen, 8, 3, 8, 8, 180, 180);
                g.DrawLine(pen, 8, 7, 8, 11);
                g.DrawLine(pen, 16, 7, 16, 11);
                break;
            case Glyph.Unlock:
                using (var p = Ui.RoundRect(new RectangleF(4, 11, 16, 10), 2)) g.DrawPath(pen, p);
                g.DrawArc(pen, 8, 3, 8, 8, 180, 140);
                g.DrawLine(pen, 8, 7, 8, 11);
                break;
            case Glyph.Message:
                // Konuşma balonu: yuvarlak kutu + sol altta kuyruk.
                using (var p = Ui.RoundRect(new RectangleF(3, 4, 18, 13), 3)) g.DrawPath(pen, p);
                g.DrawLines(pen, new[] { new PointF(8, 17), new PointF(6, 21), new PointF(12, 17) });
                break;
            case Glyph.Globe:
                g.DrawEllipse(pen, 3, 3, 18, 18);
                g.DrawLine(pen, 3, 12, 21, 12);
                g.DrawEllipse(pen, 7.5f, 3, 9, 18);
                break;
            case Glyph.Settings:
                g.DrawEllipse(pen, 9, 9, 6, 6);
                for (var i = 0; i < 8; i++)
                {
                    var a = i * Math.PI / 4;
                    float x1 = 12 + (float)Math.Cos(a) * 6.5f, y1 = 12 + (float)Math.Sin(a) * 6.5f;
                    float x2 = 12 + (float)Math.Cos(a) * 9.5f, y2 = 12 + (float)Math.Sin(a) * 9.5f;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                g.DrawEllipse(pen, 5.5f, 5.5f, 13, 13);
                break;
            case Glyph.Monitor:
                using (var p = Ui.RoundRect(new RectangleF(3, 4, 18, 12), 2)) g.DrawPath(pen, p);
                g.DrawLine(pen, 8, 20, 16, 20);
                g.DrawLine(pen, 12, 16, 12, 20);
                break;
            case Glyph.Back:
                g.DrawLines(pen, new[] { new PointF(15, 18), new PointF(9, 12), new PointF(15, 6) });
                break;
            case Glyph.Check:
                g.DrawLines(pen, new[] { new PointF(5, 12.5f), new PointF(10, 17.5f), new PointF(19, 7) });
                break;
            case Glyph.Info:
                g.DrawLine(pen, 12, 6, 12, 14);
                g.DrawLine(pen, 12, 18, 12, 18.2f);
                break;
            case Glyph.Speaker:
                using (var p = new GraphicsPath())
                {
                    p.AddLines(new[] { new PointF(4, 9), new PointF(8, 9), new PointF(13, 5), new PointF(13, 19), new PointF(8, 15), new PointF(4, 15) });
                    p.CloseFigure();
                    g.DrawPath(pen, p);
                }
                g.DrawArc(pen, 13, 8, 6, 8, -60, 120);
                break;
            case Glyph.Power:
                g.DrawArc(pen, 4.5f, 5.5f, 15, 15, -50, 280);
                g.DrawLine(pen, 12, 3, 12, 12);
                break;
            case Glyph.Folder:
                using (var p = new GraphicsPath())
                {
                    p.AddLine(3, 7, 3, 19); p.AddLine(3, 19, 21, 19); p.AddLine(21, 19, 21, 9);
                    p.AddLine(21, 9, 12, 9); p.AddLine(12, 9, 10, 6); p.AddLine(10, 6, 4, 6);
                    p.CloseFigure();
                    g.DrawPath(pen, p);
                }
                break;
            case Glyph.Person:
                g.DrawEllipse(pen, 8, 3, 8, 8);
                g.DrawArc(pen, 4, 14, 16, 14, 180, 180);
                break;
            case Glyph.Close:
                g.DrawLine(pen, 6, 6, 18, 18);
                g.DrawLine(pen, 18, 6, 6, 18);
                break;
        }
        g.Restore(state);
    }
}

// Yuvarlak köşeli kart/panel. Çocuk kontrollerin BackColor'u FillColor olmalı.
internal class RoundPanel : Panel
{
    private Color _fill = Color.White, _border = Color.Transparent;
    private int _radius = 12;
    private float _borderWidth = 1;
    private bool _dashed;

    public RoundPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get => _fill; set { _fill = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get => _border; set { _border = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get => _radius; set { _radius = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float BorderWidth { get => _borderWidth; set { _borderWidth = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Dashed { get => _dashed; set { _dashed = value; Invalidate(); } }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.BackdropOf(Parent));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.Smooth(e.Graphics);
        Ui.DrawCard(e.Graphics, ClientRectangle, Ui.Px(_radius), _fill, _border, _border.A > 0 ? Math.Max(1, _borderWidth * Ui.Scale) : 0, _dashed);
        base.OnPaint(e);
    }
}

// Yuvarlak, isteğe bağlı ikonlu düğme. Button'dan türer: klavye (Enter/Boşluk),
// AcceptButton ve erişilebilirlik çalışmaya devam eder.
internal class RoundButton : Button
{
    private bool _hover, _down;

    public RoundButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Height = Ui.Px(44);
        Font = Ui.FSemi(14);
        Fill = Ui.Hex("#2563EB");
        TextColor = Color.White;
        Margin = new Padding(Ui.Px(4), 0, Ui.Px(4), 0);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Fill { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Border { get; set; } = Color.Transparent;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color TextColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Glyph Glyph { get; set; } = Glyph.None;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public int Radius { get; set; } = 10;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Dashed { get; set; }
    // Metin sola mı (menü/bağlantı tarzı) yoksa ortaya mı yaslı.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool AlignLeft { get; set; }

    // Metin + ikon + iç boşluğa göre genişliği ayarla (tasarımdaki padding: 0 18px).
    public RoundButton FitWidth(float paddingCss = 18)
    {
        var tw = TextRenderer.MeasureText(Text, Font).Width;
        var iconW = Glyph != Glyph.None ? Ui.Px(18) + (string.IsNullOrEmpty(Text) ? 0 : Ui.Px(8)) : 0;
        Width = tw + iconW + Ui.Px(paddingCss) * 2;
        return this;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.BackdropOf(Parent));
        Ui.Smooth(g);

        var fill = Fill;
        var text = TextColor;
        if (!Enabled) { fill = Blend(fill, Ui.BackdropOf(Parent), 0.5f); text = Blend(text, Ui.BackdropOf(Parent), 0.5f); }
        else if (_down) fill = Shade(fill, 0.12f);
        else if (_hover) fill = Shade(fill, 0.06f);

        // Saydam dolgulu (yalnız kenarlıklı) düğmede üzerine gelince hafif vurgu.
        if (Fill.A == 0 && Enabled && (_hover || _down))
            fill = Color.FromArgb(_down ? 40 : 24, text);

        Ui.DrawCard(g, ClientRectangle, Ui.Px(Radius), fill, Border, Border.A > 0 ? Math.Max(1, Ui.Scale) : 0, Dashed);

        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Color.FromArgb(160, Ui.Hex("#93C5FD")), Math.Max(2, Ui.Scale * 2));
            using var p = Ui.RoundRect(new RectangleF(1.5f, 1.5f, Width - 4, Height - 4), Ui.Px(Radius));
            g.DrawPath(pen, p);
        }

        var iconSize = Ui.Px(18);
        var gap = Glyph != Glyph.None && !string.IsNullOrEmpty(Text) ? Ui.Px(8) : 0;
        var textSize = string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var contentW = (Glyph != Glyph.None ? iconSize : 0) + gap + textSize.Width;
        var x = AlignLeft ? Ui.Px(10) : (Width - contentW) / 2;

        if (Glyph != Glyph.None)
        {
            Icons.Draw(g, Glyph,new RectangleF(x, (Height - iconSize) / 2f, iconSize, iconSize), text);
            x += iconSize + gap;
        }
        if (!string.IsNullOrEmpty(Text))
        {
            var r = new Rectangle(x, 0, Math.Max(0, Width - x - (AlignLeft ? Ui.Px(10) : 0)), Height);
            TextRenderer.DrawText(g, Text, Font, r, text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    private static Color Shade(Color c, float amount)
    {
        // Koyu renkleri açarak, açık renkleri koyulaştırarak vurgula.
        var lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
        return lum < 0.35 ? Blend(c, Color.White, amount) : Blend(c, Color.Black, amount);
    }

    public static Color Blend(Color a, Color b, float t)
        => Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}

// Hap şeklinde durum etiketi ("Bağlı", "Kilitli", sayaç rozeti…).
internal class Chip : Control
{
    public Chip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Font = Ui.FSemi(11);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Fill { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color TextColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color? Dot { get; set; }

    public void Set(string text, Color fill, Color fg, Color? dot = null)
    {
        Text = text; Fill = fill; TextColor = fg; Dot = dot;
        var tw = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        Size = new Size(tw + Ui.Px(16) + (dot is null ? 0 : Ui.Px(16)), Math.Max(Ui.Px(22), Font.Height + Ui.Px(6)));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.BackdropOf(Parent));
        Ui.Smooth(g);
        Ui.DrawCard(g, ClientRectangle, Height / 2f, Fill, Color.Transparent, 0);
        var x = Ui.Px(8);
        if (Dot is { } d)
        {
            var ds = Ui.Px(8);
            using var b = new SolidBrush(d);
            g.FillEllipse(b, x, (Height - ds) / 2f, ds, ds);
            x += ds + Ui.Px(8);
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), TextColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}

// Yuvarlak kenarlıklı metin kutusu (tasarımdaki 44–48 px girişler).
internal class RoundTextBox : RoundPanel
{
    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };
    private Color _normalBorder, _focusBorder = Ui.Hex("#2563EB");

    public RoundTextBox(Color fill, Color border, Color text, float fontCss = 16)
    {
        FillColor = fill; BorderColor = _normalBorder = border; Radius = 10;
        Box.BackColor = fill; Box.ForeColor = text; Box.Font = Ui.F(fontCss);
        Padding = new Padding(Ui.Px(14), 0, Ui.Px(14), 0); // Height'tan ÖNCE: yerleşim iç boşluğu bilsin
        Height = Ui.Px(44);
        Controls.Add(Box);
        PlaceBox(); // genişlik hiç değişmezse (ör. tam 200 px) Resize gelmez; yine de yerleştir
        Box.GotFocus += (_, _) => BorderColor = _focusBorder;
        Box.LostFocus += (_, _) => BorderColor = _normalBorder;
        Click += (_, _) => Box.Focus();
        Resize += (_, _) => PlaceBox();
    }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => Box.Text; set => Box.Text = value ?? ""; }

    private void PlaceBox()
    {
        Box.Width = Width - Padding.Horizontal;
        Box.Location = new Point(Padding.Left, (Height - Box.Height) / 2);
    }
}

// Koyu/açık temalı sağ tık menüsü için renk tablosu.
internal sealed class MenuColors : ProfessionalColorTable
{
    private readonly Color _bg, _border, _hover;
    public MenuColors(Color bg, Color border, Color hover) { _bg = bg; _border = border; _hover = hover; UseSystemColors = false; }
    public override Color ToolStripDropDownBackground => _bg;
    public override Color ImageMarginGradientBegin => _bg;
    public override Color ImageMarginGradientMiddle => _bg;
    public override Color ImageMarginGradientEnd => _bg;
    public override Color MenuBorder => _border;
    public override Color MenuItemBorder => _hover;
    public override Color MenuItemSelected => _hover;
    public override Color MenuItemSelectedGradientBegin => _hover;
    public override Color MenuItemSelectedGradientEnd => _hover;
    public override Color MenuItemPressedGradientBegin => _hover;
    public override Color MenuItemPressedGradientEnd => _hover;
    public override Color SeparatorDark => _border;
    public override Color SeparatorLight => _bg;
}

internal sealed class MenuRenderer : ToolStripProfessionalRenderer
{
    public MenuRenderer(MenuColors colors) : base(colors) { RoundedEdges = false; }

    // Öğenin kendi ForeColor'unu kullan (ör. "Kapat" kırmızı); seçiliyken de değiştirme.
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? e.Item.ForeColor : Color.Gray;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.ForeColor ?? e.ArrowColor;
        base.OnRenderArrow(e);
    }
}
