using ClassroomControl.Shared;
using System.Drawing;
using ClassroomControl.UiKit;

namespace ClassroomControl.Agent;

// Öğrenci ekranlarının gündüz teması — design/Giris.dc.html ve design/SariKart.dc.html ile aynı.
internal static class Day
{
    public static readonly Color Bg = Ui.Hex("#F4F6F9");
    public static readonly Color Card = Color.White;
    public static readonly Color Text = Ui.Hex("#111827");
    public static readonly Color TextBody = Ui.Hex("#374151");
    public static readonly Color Muted = Ui.Hex("#4B5563");
    public static readonly Color Subtle = Ui.Hex("#6B7280");
    public static readonly Color Line = Ui.Hex("#E5E7EB");
    public static readonly Color InputBorder = Ui.Hex("#D1D5DB");
    public static readonly Color Blue = Ui.Hex("#2563EB");
    public static readonly Color BlueHover = Ui.Hex("#1D4ED8");
    public static readonly Color Dark = Ui.Hex("#111827");
    public static readonly Color Error = Ui.Hex("#B91C1C");

    // "Öğretmen bilgisayarına bağlı" hapı
    public static readonly Color OkBg = Ui.Hex("#ECFDF3");
    public static readonly Color OkText = Ui.Hex("#15803D");
    public static readonly Color OkDot = Ui.Hex("#16A34A");

    // "İstek gönderildi" kutusu
    public static readonly Color InfoBg = Ui.Hex("#EFF6FF");
    public static readonly Color InfoTitle = Ui.Hex("#1E40AF");
    public static readonly Color InfoText = Ui.Hex("#1E3A8A");

    // "!" bilgilendirme düğmesi
    public static readonly Color WarnBorder = Ui.Hex("#F59E0B");
    public static readonly Color WarnBg = Ui.Hex("#FFF7E6");
    public static readonly Color WarnText = Ui.Hex("#B45309");

    // Sarı kart ekranı
    public static readonly Color YellowBg = Ui.Hex("#FFFBEB");
    public static readonly Color YellowCard = Ui.Hex("#F5B301");
    public static readonly Color YellowBorder = Ui.Hex("#FDE68A");
    public static readonly Color YellowTrack = Ui.Hex("#FEF3C7");
    public static readonly Color YellowAccent = Ui.Hex("#92400E");
    public static readonly Color Stone = Ui.Hex("#57534E");
    public static readonly Color StoneMuted = Ui.Hex("#78716C");

    // Logo + "Kürsü / Sınıf Yönetim Sistemi" (sol üst). Giriş ve kilit ekranları ortak kullanır.
    public static void DrawBrand(Graphics g, Point at, Color textColor)
    {
        Ui.Smooth(g);
        var s = Ui.Px(44);
        Ui.DrawCard(g, new Rectangle(at.X, at.Y, s, s), Ui.Px(12), Blue, Color.Transparent, 0);
        Icons.Draw(g, Glyph.Monitor, new RectangleF(at.X + Ui.Px(11), at.Y + Ui.Px(11), Ui.Px(22), Ui.Px(22)), Color.White);
        // Üstte kalın "Kürsü", altında küçük "Sınıf Yönetim Sistemi".
        using var f = Ui.F(18, FontStyle.Bold);
        using var t = Ui.F(12);
        var x = at.X + s + Ui.Px(12);
        Ui.DrawText(g, Brand.Name, f, textColor, new Rectangle(x, at.Y, Ui.Px(300), Ui.Px(26)));
        Ui.DrawText(g, Brand.Tagline, t, Subtle, new Rectangle(x, at.Y + Ui.Px(24), Ui.Px(300), Ui.Px(20)));
    }
}
