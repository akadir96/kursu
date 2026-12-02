using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClassroomControl.UiKit;

// Ana ekranın görüntüsünü alıp JPEG'e çevirir. Öğrenci (küçük resim, canlı izleme) ve
// öğretmen (ekranımı yansıt) aynı kodu kullanır; dosya iki projeye Link ile eklenir.
internal static class ScreenCapture
{
    private static readonly ImageCodecInfo Jpeg =
        ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    public static Rectangle PrimaryBounds => Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1280, 720);

    // maxWidth: görüntü en fazla bu genişliğe küçültülür (oran korunur).
    // drawCursor: fare imlecini de çiz (yansıtmada öğrenciler öğretmenin faresini görsün).
    public static (byte[] jpeg, int w, int h) CaptureJpeg(int maxWidth = 1024, long quality = 50, bool drawCursor = false)
        => CaptureJpeg(null, maxWidth, quality, drawCursor);

    // region: ekranın yalnız bir bölümü (ekran koordinatı); null = tüm ana ekran.
    public static (byte[] jpeg, int w, int h) CaptureJpeg(Rectangle? region, int maxWidth, long quality, bool drawCursor)
    {
        var bounds = region ?? PrimaryBounds;
        using var full = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(full))
        {
            g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);
            if (drawCursor) DrawCursor(g, bounds);
        }

        var scale = Math.Min(1.0, (double)maxWidth / bounds.Width);
        var w = Math.Max(1, (int)(bounds.Width * scale));
        var h = Math.Max(1, (int)(bounds.Height * scale));

        using var small = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(small))
        {
            // Küçültme gerekiyorsa yazılar okunur kalsın diye yüksek kaliteli; gerekmiyorsa birebir kopya.
            g.InterpolationMode = scale < 1.0 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(full, 0, 0, w, h);
        }

        using var ms = new MemoryStream();
        using var pars = new EncoderParameters(1);
        pars.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        small.Save(ms, Jpeg, pars);
        return (ms.ToArray(), w, h);
    }

    // ---- İmleç ----

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CURSORINFO pci);
    [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO info);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, int step, IntPtr brush, int flags);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);

    private static void DrawCursor(Graphics g, Rectangle bounds)
    {
        try
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            if (!GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return;
            int hx = 0, hy = 0;
            if (GetIconInfo(ci.hCursor, out var ii))
            {
                hx = ii.xHotspot; hy = ii.yHotspot;
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
            var hdc = g.GetHdc();
            try { DrawIconEx(hdc, ci.pt.X - bounds.X - hx, ci.pt.Y - bounds.Y - hy, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3 /* DI_NORMAL */); }
            finally { g.ReleaseHdc(hdc); }
        }
        catch { }
    }
}
