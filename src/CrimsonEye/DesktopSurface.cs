using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal sealed class DesktopSurface : NativeWindow, IDisposable
{
    private const int Child = 0x40000000;
    private const int Layered = 0x80000;
    private const int Transparent = 0x20;
    private const int NoActivate = 0x08000000;
    private readonly nint parent;
    private readonly nint shellView;
    private readonly nint wallpaperLayer;

    public DesktopSurface(Rectangle bounds)
    {
        var programManager = FindWindow("Progman", null);
        if (programManager == 0)
            throw new InvalidOperationException("Не найден рабочий стол Explorer.");

        // Windows uses different shell hierarchies depending on the desktop compositor.
        SendMessageTimeout(programManager, 0x052C, 0xD, 1, 2, 1000, out _);
        bool layered = (GetWindowLongPtr(programManager, -20).ToInt64() & 0x00200000) != 0;
        if (layered)
        {
            shellView = FindWindowEx(programManager, 0, "SHELLDLL_DefView", null);
            wallpaperLayer = FindWindowEx(programManager, 0, "WorkerW", null);
            if (shellView == 0 || wallpaperLayer == 0)
                throw new InvalidOperationException("Explorer ещё не создал слои рабочего стола.");
            parent = programManager;
        }
        else
        {
            for (nint window = GetTopWindow(0); window != 0; window = GetWindow(window, 2))
            {
                if (FindWindowEx(window, 0, "SHELLDLL_DefView", null) == 0)
                    continue;
                parent = FindWindowEx(0, window, "WorkerW", null);
                if (parent != 0)
                    break;
            }
            if (parent == 0)
                throw new InvalidOperationException("Не найден слой обоев Explorer.");
        }

        try
        {
            nint previousDpi = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(parent));
            try
            {
                CreateHandle(new CreateParams
                {
                    Caption = "Crimson Eye Wallpaper",

                    Style = unchecked((int)0x80000000),
                    ExStyle = Transparent | NoActivate | (layered ? Layered : 0),
                    Width = 1,
                    Height = 1
                });
                if (layered && !SetLayeredWindowAttributes(Handle, 0, 255, 2))
                    throw new Win32Exception();
                if (SetWindowLongPtr(Handle, -16, Child) == 0)
                    throw new Win32Exception();
                Marshal.SetLastPInvokeError(0);
                if (SetParent(Handle, parent) == 0 && Marshal.GetLastPInvokeError() != 0)
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "Не удалось подключиться к окну Explorer.");
            }
            finally
            {
                if (previousDpi != 0)
                    SetThreadDpiAwarenessContext(previousDpi);
            }

            Place(bounds);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public nint Host => parent;
    public bool IsAttached => Handle != 0 && IsWindow(Handle) && GetParent(Handle) == parent &&
        (shellView == 0 || IsWindow(shellView) && IsWindow(wallpaperLayer));

    public string Placement
    {
        get
        {
            var stack = new List<string>();
            for (nint item = GetWindow(parent, 5); item != 0; item = GetWindow(item, 2))
            {
                var name = new System.Text.StringBuilder(128);
                GetClassName(item, name, name.Capacity);
                stack.Add($"0x{item:X} {name}");
            }
            return $"surface=0x{Handle:X}, view=0x{shellView:X}, wallpaper=0x{wallpaperLayer:X}; {string.Join(", ", stack)}";
        }
    }

    public bool IsBelowIcons
    {
        get
        {
            if (!IsAttached)
                return false;
            if (shellView == 0)
                return true;
            bool found = false;
            for (nint sibling = GetWindow(shellView, 2); sibling != 0; sibling = GetWindow(sibling, 2))
            {
                if (sibling == wallpaperLayer)
                    return found;
                found |= sibling == Handle;
            }
            return false;
        }
    }


    public Size ClientSize
    {
        get
        {
            if (!GetClientRect(Handle, out var client))
                throw new Win32Exception();
            return new Size(client.Right, client.Bottom);
        }
    }

    public void Place(Rectangle bounds)
    {
        var origin = Point.Empty;
        if (!ClientToScreen(parent, ref origin) ||
            !SetWindowPos(Handle, shellView, bounds.X - origin.X, bounds.Y - origin.Y, bounds.Width, bounds.Height, 0x10 | 0x40))
            throw new Win32Exception();
    }

    internal static nint FindOwnedSurface(int process)
    {
        nint programManager = FindWindow("Progman", null);
        nint match = FindOwnedChild(programManager, process);
        if (match != 0)
            return match;
        for (nint worker = FindWindowEx(0, 0, "WorkerW", null); worker != 0;
            worker = FindWindowEx(0, worker, "WorkerW", null))
        {
            match = FindOwnedChild(worker, process);
            if (match != 0)
                return match;
        }
        return 0;
    }

    private static nint FindOwnedChild(nint parent, int process)
    {
        if (parent == 0)
            return 0;
        for (nint child = FindWindowEx(parent, 0, null, "Crimson Eye Wallpaper"); child != 0;
            child = FindWindowEx(parent, child, null, "Crimson Eye Wallpaper"))
        {
            GetWindowThreadProcessId(child, out int pid);
            if (pid == process)
                return child;
        }
        return 0;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84)
        {
            message.Result = -1; // HTTRANSPARENT
            return;
        }
        if (message.Msg == 0x21)
        {
            message.Result = 3; // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (Handle != 0)
            DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string? className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string? className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, System.Text.StringBuilder name, int capacity);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetParent(nint window, nint parent);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetClientRect(nint window, out NativeRect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll")] private static extern nint GetWindowDpiAwarenessContext(nint window);
    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint dpi);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);
}
