using System.Runtime.InteropServices;

namespace ClassroomControl.Agent;

// Öğrenci bilgisayarının hoparlörünü kapatır / açar (Windows Core Audio; yönetici yetkisi gerekmez).
// Öğretmen "sesi kapat" dediğinde TrayApp bunu düzenli çağırır; öğrenci açsa da yeniden kapanır.
public static class AudioMute
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int NotImpl1();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr p); int UnregisterControlChangeNotify(IntPtr p);
        int GetChannelCount(out uint c);
        int SetMasterVolumeLevel(float l, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float l, ref Guid ctx);
        int GetMasterVolumeLevel(out float l);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float l);
        int SetChannelVolumeLevel(uint ch, float l, ref Guid ctx); int SetChannelVolumeLevelScalar(uint ch, float l, ref Guid ctx);
        int GetChannelVolumeLevel(uint ch, out float l); int GetChannelVolumeLevelScalar(uint ch, out float l);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    private static IAudioEndpointVolume? Endpoint()
    {
        try
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            if (en.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var dev) != 0 || dev is null) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var o) == 0 ? (IAudioEndpointVolume)o : null;
        }
        catch { return null; } // ses kartı yok vb.
    }

    // Öğretmen "sesi aç" dedi: sessizi kaldır ve sesi orta seviyeye getir (öğrenci sesi sıfıra çekmiş ya da
    // sonuna kadar açmış olabilir; sınıfta herkes aynı, duyulur ama rahatsız etmeyen seviyede başlasın).
    public const float OpenLevel = 0.5f;

    public static void Open()
    {
        var ep = Endpoint();
        if (ep is null) return;
        try
        {
            var ctx = Guid.Empty;
            ep.SetMute(false, ref ctx);
            ep.SetMasterVolumeLevelScalar(OpenLevel, ref ctx);
        }
        catch { }
    }

    // Şu anki ses seviyesi (0-1) ve sessiz mi; okunamazsa null (test / tanılama için).
    public static (float level, bool muted)? Read()
    {
        var ep = Endpoint();
        if (ep is null) return null;
        try { return ep.GetMasterVolumeLevelScalar(out var l) == 0 && ep.GetMute(out var m) == 0 ? (l, m) : null; }
        catch { return null; }
    }

    // Gerekirse uygula; zaten istenen durumdaysa dokunma.
    public static void Enforce(bool mute)
    {
        var ep = Endpoint();
        if (ep is null) return;
        try
        {
            if (ep.GetMute(out var now) == 0 && now == mute) return;
            var ctx = Guid.Empty;
            ep.SetMute(mute, ref ctx);
        }
        catch { }
    }
}
