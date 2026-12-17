using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClassroomControl.Agent;

// Sanal masaüstü (Win+Ctrl+D) ile kaçmayı önler.
//
// Giriş / kilit / sarı kart / yansıtma ekranları yalnız açıldıkları sanal masaüstünde "en üstte"
// durur. Öğrenci yeni bir masaüstüne geçince ekran eskisinde kalıyordu. İki önlem:
//  1) KeepOnCurrentDesktop: ekran öğrencinin o an baktığı masaüstünde değilse oraya taşınır
//     (Windows'un belgelenmiş IVirtualDesktopManager arayüzü).
//  2) KeyBlocker: ekran açıkken Windows tuşu (Win+Ctrl+D, Win+Tab, Win+D…), Alt+Tab, Alt+Esc,
//     Ctrl+Esc ve Ctrl+Shift+Esc (Görev Yöneticisi) engellenir. Yönetici yetkisi gerekmez.
//     Ctrl+Alt+Del Windows'un güvenlik ekranıdır, engellenemez.
public static class DesktopGuard
{
    // ---- IVirtualDesktopManager (shobjidl_core.h, belgelenmiş) ----
    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out int onCurrentDesktop);
        [PreserveSig] int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);
        [PreserveSig] int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }

    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
    private class VirtualDesktopManagerClass { }

    private static IVirtualDesktopManager? _vdm;
    private static bool _vdmFailed;

    private static IVirtualDesktopManager? Vdm
    {
        get
        {
            if (_vdm is null && !_vdmFailed)
            {
                try { _vdm = (IVirtualDesktopManager)new VirtualDesktopManagerClass(); }
                catch { _vdmFailed = true; } // eski Windows: sanal masaüstü yok
            }
            return _vdm;
        }
    }

    // Pencere öğrencinin baktığı masaüstünde değilse oraya taşı. Taşındıysa true.
    public static bool KeepOnCurrentDesktop(Form form, bool activate = true)
    {
        var vdm = Vdm;
        if (vdm is null || !form.Visible || !form.IsHandleCreated) return false;
        try
        {
            if (vdm.IsWindowOnCurrentVirtualDesktop(form.Handle, out var on) != 0 || on != 0) return false;
            var current = CurrentDesktopId(vdm);
            if (current == Guid.Empty) return false;
            if (vdm.MoveWindowToDesktop(form.Handle, ref current) != 0) return false;
            form.TopMost = true;
            if (activate) form.Activate();
            return true;
        }
        catch { return false; }
    }

    // Şu an görünen masaüstünün kimliği: yeni gösterilen bir pencere her zaman o anki masaüstüne
    // yerleşir. Görünmez, ekran dışı küçük bir pencere açıp kimliğini okuruz.
    private static Guid CurrentDesktopId(IVirtualDesktopManager vdm)
    {
        using var probe = new Form
        {
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Location = new System.Drawing.Point(-32000, -32000), Size = new System.Drawing.Size(1, 1),
            Opacity = 0, ShowInTaskbar = true, // görev çubuğu penceresi olmalı; araç pencereleri masaüstüne bağlanmaz
        };
        probe.Show();
        try { return vdm.GetWindowDesktopId(probe.Handle, out var id) == 0 ? id : Guid.Empty; }
        finally { probe.Close(); }
    }

    // ---- Windows'un "pencereleri tuttur" (yarım ekran) özelliği ----
    // Kilit / sarı kart / giriş / yansıtma açıkken Windows'un tutturma özelliği tamamen kapatılır:
    // Görev Görünümü'ndeki "Sola/Sağa tuttur", pencereyi kenara sürükleme ve tutturma düzenleri çalışmaz.
    // Ekran kapanınca eski haline döner. Ayar KALICI yazılmaz (SPIF_UPDATEINIFILE yok): program çökse bile
    // oturum kapatılınca/yeniden başlatılınca kendiliğinden geri gelir; ayrıca açılışta işaret dosyasına
    // bakılıp hemen geri açılır.
    public static class SnapBlocker
    {
        private const uint SPI_GETWINARRANGING = 0x0082, SPI_SETWINARRANGING = 0x0083, SPIF_SENDCHANGE = 0x02;
        private static bool _disabledByUs;

        private static string FlagFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kursu", "tutturma-kapali.flag");

        public static bool IsWindowsSnapOn()
        {
            int on = 1;
            return !SystemParametersInfo(SPI_GETWINARRANGING, 0, ref on, 0) || on != 0;
        }

        public static void Enable()
        {
            if (_disabledByUs) return;
            try
            {
                if (!IsWindowsSnapOn()) return; // zaten kapalı (öğretmen/öğrenci kapatmış): dokunma
                if (!SystemParametersInfoSet(SPI_SETWINARRANGING, 0, IntPtr.Zero, SPIF_SENDCHANGE)) return; // uiParam = FALSE (kapat)
                _disabledByUs = true;
                try { Directory.CreateDirectory(Path.GetDirectoryName(FlagFile)!); File.WriteAllText(FlagFile, DateTime.Now.ToString("O")); } catch { }
            }
            catch { }
        }

        public static void Disable()
        {
            if (!_disabledByUs) return;
            Restore();
        }

        // Açılışta: önceki çalışma tutturmayı kapatıp geri açamadan bittiyse geri aç.
        public static void RestoreAfterCrash()
        {
            if (File.Exists(FlagFile)) Restore();
        }

        private static void Restore()
        {
            try
            {
                SystemParametersInfoSet(SPI_SETWINARRANGING, 1, IntPtr.Zero, SPIF_SENDCHANGE); // uiParam = TRUE (aç); denendi: değer uiParam ile verilir
            }
            catch { }
            _disabledByUs = false;
            try { File.Delete(FlagFile); } catch { }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint action, uint uiParam, ref int pvParam, uint winIni);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool SystemParametersInfoSet(uint action, uint uiParam, IntPtr pvParam, uint winIni);
    }

    // ---- Tam ekran sabitleme ----
    // Görev Görünümü'nden (dokunmatik yüzeyde üç parmakla yukarı kaydırma ya da görev çubuğu düğmesi)
    // pencere "Sola tuttur / Sağa tuttur" ile yarım ekrana küçültülüp yanında başka program
    // kullanılabiliyordu. Bu sınıf pencerenin her konum/boyut değişikliğini birincil ekranın tamamına
    // (görev çubuğu dahil) zorlar; küçültme, taşıma, yeniden boyutlandırma ve geri alma komutlarını yutar.
    public sealed class FullScreenPin : NativeWindow
    {
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_SIZE = 0xF000, SC_MOVE = 0xF010, SC_MINIMIZE = 0xF020, SC_RESTORE = 0xF120;
        private const int SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002;

        private readonly Func<bool> _enabled;

        // enabled: false dönerse pencere serbest bırakılır (ör. yansıtmanın pencere modu).
        public FullScreenPin(Form form, Func<bool>? enabled = null)
        {
            _enabled = enabled ?? (() => true);
            form.HandleCreated += (_, _) => AssignHandle(form.Handle);
            form.HandleDestroyed += (_, _) => ReleaseHandle();
            if (form.IsHandleCreated) AssignHandle(form.Handle);
        }

        public static System.Drawing.Rectangle Target => Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1024, 768);

        // Pencereyi tam ekrana yerleştirir (görev çubuğunu da kaplar).
        public static void Apply(Form form)
        {
            if (form.WindowState != FormWindowState.Normal) form.WindowState = FormWindowState.Normal;
            if (form.Bounds != Target) form.Bounds = Target;
        }

        protected override void WndProc(ref Message m)
        {
            if (_enabled())
            {
                if (m.Msg == WM_SYSCOMMAND)
                {
                    var cmd = (int)((long)m.WParam & 0xFFF0);
                    if (cmd is SC_SIZE or SC_MOVE or SC_MINIMIZE or SC_RESTORE) return; // yut
                }
                else if (m.Msg == WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero)
                {
                    var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
                    var t = Target;
                    wp.x = t.X; wp.y = t.Y; wp.cx = t.Width; wp.cy = t.Height;
                    wp.flags &= ~(SWP_NOSIZE | SWP_NOMOVE);
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
            }
            base.WndProc(ref m);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy, flags; }
    }

    // ---- Klavye engeli (WH_KEYBOARD_LL) ----
    public static class KeyBlocker
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int LLKHF_ALTDOWN = 0x20;
        private static IntPtr _hook = IntPtr.Zero;
        private static readonly HookProc Proc = Callback; // GC toplamasın

        public static bool Enabled => _hook != IntPtr.Zero;

        public static void Enable()
        {
            if (_hook != IntPtr.Zero) return;
            using var mod = Process.GetCurrentProcess().MainModule;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, Proc, GetModuleHandle(mod?.ModuleName), 0);
        }

        public static void Disable()
        {
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        private static IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                var key = (Keys)k.vkCode;
                var alt = (k.flags & LLKHF_ALTDOWN) != 0;
                var ctrl = (GetAsyncKeyState((int)Keys.ControlKey) & 0x8000) != 0;
                var shift = (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
                var block =
                    key is Keys.LWin or Keys.RWin or Keys.Apps ||   // tüm Win kısayolları (masaüstü, Win+D, Win+Tab…)
                    (alt && key is Keys.Tab or Keys.Escape) ||      // Alt+Tab, Alt+Esc
                    (ctrl && key == Keys.Escape);                   // Ctrl+Esc (Başlat), Ctrl+Shift+Esc (Görev Yöneticisi)
                _ = shift;
                if (block) return (IntPtr)1;
            }
            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    }
}
