using System.Runtime.InteropServices;
using System.Text;

namespace CrimsonEye;

internal sealed class SessionEvents : NativeWindow, IDisposable
{
    private readonly Action changed;
    private bool locked;
    private bool suspended;
    public bool IsPaused => locked || suspended;

    public SessionEvents(Action changed)
    {
        this.changed = changed;
        CreateHandle(new CreateParams { Caption = "Crimson Eye session events" });
        WTSRegisterSessionNotification(Handle, 0);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x02B1 && message.WParam is 7 or 8)
        {
            locked = message.WParam == 7;
            changed();
        }
        if (message.Msg == 0x0218 && message.WParam is 4 or 7 or 18)
        {
            suspended = message.WParam == 4;
            changed();
        }
        base.WndProc(ref message);
    }

    public static bool ForegroundCovers(Rectangle monitor)
    {
        nint foreground = GetForegroundWindow();
        if (foreground == 0 || foreground == GetShellWindow() || IsIconic(foreground))
            return false;
        var name = new StringBuilder(70);
        GetClassName(foreground, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            return false;
        if (GetCloaked(foreground, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;
        if (GetFrameBounds(foreground, 9, out var window, Marshal.SizeOf<NativeRect>()) < 0)
            return false;
        const int tolerance = 2;
        return window.Left <= monitor.Left + tolerance && window.Top <= monitor.Top + tolerance &&
            window.Right >= monitor.Right - tolerance && window.Bottom >= monitor.Bottom - tolerance;
    }

    public void Dispose()
    {
        if (Handle == 0)
            return;
        WTSUnRegisterSessionNotification(Handle);
        DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("wtsapi32.dll")] private static extern bool WTSRegisterSessionNotification(nint window, uint flags);
    [DllImport("wtsapi32.dll")] private static extern bool WTSUnRegisterSessionNotification(nint window);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int GetFrameBounds(nint window, uint attribute, out NativeRect value, int bytes);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int GetCloaked(nint window, uint attribute, out int value, int bytes);
}
