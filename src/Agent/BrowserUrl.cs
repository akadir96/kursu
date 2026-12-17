using System.Runtime.InteropServices;

namespace ClassroomControl.Agent;

// Öndeki tarayıcı penceresinin adres çubuğundaki adresi okur (Chrome, Edge, Firefox, Opera, Brave, Yandex).
// Windows'un erişilebilirlik arayüzü (UI Automation, COM) kullanılır: ekran okuyucuların da kullandığı yol.
// Paket boyutu için WPF'in UIAutomationClient kitaplığı pakete konmuyor; bu yüzden COM arayüzü burada
// elle tanımlandı (yalnız kullanılan yöntemlere kadar; vtable sırası Windows SDK UIAutomationClient.h ile aynı).
public static class BrowserUrl
{
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "firefox", "opera", "brave", "browser" /* Yandex */, "vivaldi" };

    public static bool IsBrowser(string processName) => Browsers.Contains(processName);

    private const int UIA_ControlTypePropertyId = 30003;
    private const int UIA_EditControlTypeId = 50004;
    private const int UIA_ValueValuePropertyId = 30045;
    private const int TreeScope_Descendants = 4;

    [ThreadStatic] private static IUIAutomation? _uia;

    // Adres çubuğundaki metin (bulunamazsa null). Arka plan iş parçacığında çağırın: birkaç yüz ms sürebilir.
    public static string? Read(IntPtr hwnd)
    {
        try
        {
            _uia ??= (IUIAutomation)new CUIAutomation();
            if (_uia.ElementFromHandle(hwnd, out var root) != 0 || root is null) return null;
            if (_uia.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_EditControlTypeId, out var cond) != 0) return null;
            // İlk düzenleme kutusu tarayıcıların hepsinde adres çubuğudur (sayfa içeriğinden önce gelir).
            if (root.FindFirst(TreeScope_Descendants, cond, out var edit) != 0 || edit is null) return null;
            if (edit.GetCurrentPropertyValue(UIA_ValueValuePropertyId, out var v) != 0) return null;
            var s = (v as string)?.Trim();
            return string.IsNullOrEmpty(s) ? null : Clean(s);
        }
        catch { _uia = null; return null; }
    }

    // Adres gibi görünmüyorsa (öğrenci adres çubuğuna bir şey yazıyor olabilir) null.
    private static string? Clean(string s)
    {
        if (s.Contains(' ') && !s.Contains("://")) return null;
        if (!s.Contains('.') && !s.Contains("://") && !s.StartsWith("localhost")) return null;
        return s.Length > 300 ? s[..300] + "…" : s;
    }

    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")]
    private class CUIAutomation { }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void _CompareElements();
        void _CompareRuntimeIds();
        void _GetRootElement();
        [PreserveSig] int ElementFromHandle(IntPtr hwnd, out IUIAutomationElement? element);
        void _ElementFromPoint();
        void _GetFocusedElement();
        void _GetRootElementBuildCache();
        void _ElementFromHandleBuildCache();
        void _ElementFromPointBuildCache();
        void _GetFocusedElementBuildCache();
        void _CreateTreeWalker();
        void _get_ControlViewWalker();
        void _get_ContentViewWalker();
        void _get_RawViewWalker();
        void _get_RawViewCondition();
        void _get_ControlViewCondition();
        void _get_ContentViewCondition();
        void _CreateCacheRequest();
        void _CreateTrueCondition();
        void _CreateFalseCondition();
        [PreserveSig] int CreatePropertyCondition(int propertyId, [MarshalAs(UnmanagedType.Struct)] object value,
                                                  [MarshalAs(UnmanagedType.IUnknown)] out object condition);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        void _SetFocus();
        void _GetRuntimeId();
        [PreserveSig] int FindFirst(int scope, [MarshalAs(UnmanagedType.IUnknown)] object condition, out IUIAutomationElement? found);
        void _FindAll();
        void _FindFirstBuildCache();
        void _FindAllBuildCache();
        void _BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? value);
    }
}
