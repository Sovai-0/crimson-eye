using System.Runtime.InteropServices;

namespace CrimsonEye;

internal static partial class WindowTheme
{
    public static void Apply(Form window) => window.HandleCreated += (_, _) =>
    {
        if (!SystemInformation.HighContrast)
        {
            int enabled = 1;
            DwmSetWindowAttribute(window.Handle, 20, in enabled, sizeof(int));
        }
    };

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
