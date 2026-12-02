using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ClassroomControl.Server;

// Öğretmen konsolu: koyu temalı pencere. Sunucu (keşif + bağlantı) bu pencerede
// çalışır. Ajanlar bağlanır, ızgarada görünür; kilit/mesaj/sarı kart buradan verilir.

// Tek kopya: konsol açılışta zaten başladıysa ve öğretmen kısayola da tıklarsa ikinci kopya
// aynı portu (TCP 47001) dinleyemez. Bu durumda açık olan pencereyi öne getirip çıkarız.
using var single = new Mutex(initiallyOwned: true, @"Local\KursuOgretmenMain", out var first);
if (!first)
{
    BringExistingToFront();
    return;
}

ApplicationConfiguration.Initialize();
Application.Run(new MainForm());

static void BringExistingToFront()
{
    var me = Process.GetCurrentProcess();
    foreach (var p in Process.GetProcessesByName(me.ProcessName))
    {
        if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
        // Yalnız simge durumundaysa geri yükle; tam ekransa boyutunu bozma.
        if (Native.IsIconic(p.MainWindowHandle)) Native.ShowWindow(p.MainWindowHandle, 9 /* SW_RESTORE */);
        Native.SetForegroundWindow(p.MainWindowHandle);
        break;
    }
}

static partial class Native
{
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
}
