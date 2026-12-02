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
