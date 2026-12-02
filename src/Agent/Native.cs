using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ClassroomControl.Agent;

// Windows API çağrıları. Öne çıkan pencereyi ve uygulamayı okumak için.
internal static class Native
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    // Öne çıkan uygulamanın adını "işlem - pencere başlığı" biçiminde verir.
    public static string ForegroundAppName()
    {
        try
        {
            var hWnd = GetForegroundWindow();
            if (hWnd == IntPtr.Zero) return "";

            var sb = new StringBuilder(256);
            GetWindowText(hWnd, sb, sb.Capacity);
            var title = sb.ToString();

            GetWindowThreadProcessId(hWnd, out var pid);
            string proc = "";
            try { proc = Process.GetProcessById((int)pid).ProcessName; } catch { }

            if (!string.IsNullOrEmpty(proc) && !string.IsNullOrEmpty(title))
                return $"{proc} - {title}";
            return !string.IsNullOrEmpty(proc) ? proc : title;
        }
        catch
        {
            return "";
        }
    }
}
