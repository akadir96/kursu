using System.Runtime.InteropServices;
using System.Windows.Forms;
using ClassroomControl.Shared;

namespace ClassroomControl.Agent;

// Uzaktan kontrol: öğretmenden gelen fare/klavye olaylarını bu bilgisayarda uygular (SendInput).
// Konum 0..1 oransal gelir (çözünürlükten bağımsız) ve ana ekrana eşlenir.
// Yönetici yetkisi gerekmez; yönetici izni (UAC) pencerelerine Windows gereği erişilemez.
public static class RemoteInput
{
    public static void Apply(InputEvent e)
    {
        try
        {
            switch (e.Kind)
            {
                case InputKind.Move: Mouse(e.X, e.Y, MOUSEEVENTF_MOVE, 0); break;
                case InputKind.Down: Mouse(e.X, e.Y, MOUSEEVENTF_MOVE | ButtonFlag(e.Button, down: true), 0); break;
                case InputKind.Up: Mouse(e.X, e.Y, MOUSEEVENTF_MOVE | ButtonFlag(e.Button, down: false), 0); break;
                case InputKind.Wheel: Mouse(e.X, e.Y, MOUSEEVENTF_MOVE | MOUSEEVENTF_WHEEL, e.Delta); break;
                case InputKind.KeyDown: Key((ushort)e.Key, up: false); break;
                case InputKind.KeyUp: Key((ushort)e.Key, up: true); break;
            }
        }
        catch { }
    }

    private const uint MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004,
        MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010, MOUSEEVENTF_MIDDLEDOWN = 0x0020,
        MOUSEEVENTF_MIDDLEUP = 0x0040, MOUSEEVENTF_WHEEL = 0x0800, MOUSEEVENTF_ABSOLUTE = 0x8000;

    private static uint ButtonFlag(int b, bool down) => b switch
    {
        1 => down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP,
        2 => down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP,
        _ => down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP,
    };

    private static void Mouse(double x, double y, uint flags, int wheel)
    {
        // Mutlak koordinat 0..65535 ana ekran üzerinde.
        var input = new INPUT
        {
            type = 0,
            u = new InputUnion
            {
                mi = new MOUSEINPUT
                {
                    dx = (int)(Math.Clamp(x, 0, 1) * 65535), dy = (int)(Math.Clamp(y, 0, 1) * 65535),
                    mouseData = unchecked((uint)wheel), dwFlags = flags | MOUSEEVENTF_ABSOLUTE
                }
            }
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    private static void Key(ushort vk, bool up)
    {
        // Ctrl+Alt+Del vb. güvenli tuş dizileri SendInput ile gönderilemez (Windows kuralı).
        var input = new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 0x0002u : 0u } } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
}

// "Öğretmen bilgisayarınızı kontrol ediyor" şeridi (üst ortada, odak çalmaz, tıklama geçer).
public sealed class RemoteBanner : Form
{
    public RemoteBanner()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = UiKit.Ui.Hex("#3A2F0B");
        Size = new System.Drawing.Size(UiKit.Ui.Px(420), UiKit.Ui.Px(36));
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = new System.Drawing.Point(wa.Left + (wa.Width - Width) / 2, wa.Top);
        Controls.Add(new Label
        {
            Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
            Text = "● Öğretmen bilgisayarınızı kontrol ediyor", ForeColor = UiKit.Ui.Hex("#FCD34D"),
            Font = UiKit.Ui.FSemi(13), BackColor = UiKit.Ui.Hex("#3A2F0B")
        });
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x20 | 0x80 | 0x08000000; return cp; } }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason is not (CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
