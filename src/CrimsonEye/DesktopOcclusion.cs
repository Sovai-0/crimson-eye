using System.Runtime.InteropServices;
using System.Text;

namespace CrimsonEye;

internal static class DesktopOcclusion
{
    public static bool IsCovered(Rectangle area, nint behind)
    {
        if (behind == 0 || area.IsEmpty)
            return false;

        nint visible = CreateRectRgn(area.Left, area.Top, area.Right, area.Bottom);
        nint cover = CreateRectRgn(0, 0, 0, 0);
        try
        {
            if (visible == 0 || cover == 0)
                return false;
            var name = new StringBuilder(50);
            int visited = 0;
            for (nint window = GetTopWindow(0); window != 0 && window != behind && visited < 1024;
                 window = GetWindow(window, 2), visited++)
            {
                if (!IsWindowVisible(window) || IsIconic(window) ||
                    (GetWindowLongPtr(window, -20).ToInt64() & (0x20 | 0x80000)) != 0)
                    continue;
                if (GetCloaked(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                    continue;
                if (GetFrameBounds(window, 9, out var rect, Marshal.SizeOf<NativeRect>()) < 0)
                    continue;
                var intersection = Rectangle.Intersect(area, Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
                if (intersection.Width <= 0 || intersection.Height <= 0)
                    continue;
                GetClassName(window, name, name.Capacity);
                if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                    continue;
                if (SetRectRgn(cover, intersection.Left, intersection.Top, intersection.Right, intersection.Bottom) &&
                    CombineRgn(visible, visible, cover, 4) == 1) // RGN_DIFF, NULLREGION
                    return true;
            }
            return false;
        }
        finally
        {
            if (cover != 0)
                DeleteObject(cover);
            if (visible != 0)
                DeleteObject(visible);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool SetRectRgn(nint region, int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(nint target, nint first, nint second, int mode);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int GetFrameBounds(nint window, uint attribute, out NativeRect value, int bytes);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int GetCloaked(nint window, uint attribute, out int value, int bytes);
}
