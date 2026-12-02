using System.Drawing;
using ClassroomControl.UiKit;

namespace ClassroomControl.Server;

// Koyu tema renkleri — design/Main.dc.html ve design/Ayarlar.dc.html ile aynı.
internal static class Theme
{
    public static readonly Color Bg = Ui.Hex("#0F141A");
    public static readonly Color Panel = Ui.Hex("#161D25");
    public static readonly Color Border = Ui.Hex("#222B36");
    public static readonly Color BorderStrong = Ui.Hex("#2F3A47"); // düğme/giriş kenarlığı
    public static readonly Color Menu = Ui.Hex("#1B232D");
    public static readonly Color Text = Ui.Hex("#E6EDF3");
    public static readonly Color TextSoft = Ui.Hex("#C9D1D9");
    public static readonly Color Muted = Ui.Hex("#9AA4AF");
    public static readonly Color Link = Ui.Hex("#93C5FD");

    public static readonly Color Blue = Ui.Hex("#2563EB");
    public static readonly Color BlueSoftBg = Ui.Hex("#172554");
    public static readonly Color BlueSoftText = Ui.Hex("#BFDBFE");
    public static readonly Color Green = Ui.Hex("#22C55E");
    public static readonly Color GreenButton = Ui.Hex("#16A34A");
    public static readonly Color Yellow = Ui.Hex("#F5B301");
    public static readonly Color Red = Ui.Hex("#DC2626");

    // Uyarı şeridi / sarı kart vurgusu
    public static readonly Color WarnBg = Ui.Hex("#3A2F0B");
    public static readonly Color WarnText = Ui.Hex("#FCD34D");

    // Tehlikeli işlem (kaldır) kartı
    public static readonly Color DangerBorder = Ui.Hex("#5B2626");
    public static readonly Color DangerBg = Ui.Hex("#1F1414");
    public static readonly Color DangerText = Ui.Hex("#FCA5A5");

    // Izgara kutusu durum renkleri: (etiket arka planı, etiket metni, kenarlık, küçük resim zemini)
    public static readonly (Color chipBg, Color chipFg, Color border, Color thumb) Online =
        (Ui.Hex("#12331F"), Ui.Hex("#4ADE80"), Ui.Hex("#222B36"), Ui.Hex("#232B35"));
    public static readonly (Color chipBg, Color chipFg, Color border, Color thumb) Locked =
        (Ui.Hex("#1E2A44"), Ui.Hex("#93C5FD"), Ui.Hex("#222B36"), Ui.Hex("#1A2338"));
    public static readonly (Color chipBg, Color chipFg, Color border, Color thumb) YellowCard =
        (Ui.Hex("#3A2F0B"), Ui.Hex("#FCD34D"), Ui.Hex("#F5B301"), Ui.Hex("#2E2709"));
    public static readonly (Color chipBg, Color chipFg, Color border, Color thumb) Waiting =
        (Ui.Hex("#2A2140"), Ui.Hex("#C4B5FD"), Ui.Hex("#222B36"), Ui.Hex("#1F1A2E"));
    public static readonly (Color chipBg, Color chipFg, Color border, Color thumb) Offline =
        (Ui.Hex("#262B31"), Ui.Hex("#9AA4AF"), Ui.Hex("#222B36"), Ui.Hex("#14181D"));

    public static MenuRenderer MenuRenderer() => new(new MenuColors(Menu, BorderStrong, Border));
}
