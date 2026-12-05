using System.Runtime.InteropServices;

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

    public void Dispose()
    {
        if (Handle == 0)
            return;
        WTSUnRegisterSessionNotification(Handle);
        DestroyHandle();
    }

    [DllImport("wtsapi32.dll")] private static extern bool WTSRegisterSessionNotification(nint window, uint flags);
    [DllImport("wtsapi32.dll")] private static extern bool WTSUnRegisterSessionNotification(nint window);
}
