namespace CrimsonEye;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try
        {
            if (args is ["--wallpaper-worker", var prefix, var owner, var path] && int.TryParse(owner, out int process))
                return WallpaperWorker.Run(prefix, process, path);

#pragma warning disable WFO5001 // WinForms dark theming on supported Windows versions.
            if (!SystemInformation.HighContrast)
                Application.SetColorMode(SystemColorMode.Dark);
#pragma warning restore WFO5001
            if (args.Length == 2 && (args[0] == "--probe-wallpaper" || args[0] == "--probe-window"))
                return Probe.Run(args[0] == "--probe-wallpaper", args[1]);

            if (args.Length == 2 && args[0] == "--probe-settings")
                return Probe.RunSettings(args[1]);

            if (args.Length == 3 && args[0] is "--bench-window" or "--bench-wallpaper" or "--bench-resize"
                && int.TryParse(args[1], out int duration))
                return Benchmark.Run(args[0] == "--bench-wallpaper", Math.Clamp(duration, 3, 3600),
                    args[0] == "--bench-resize", args[2]);

            if (args is ["--probe-wallpaper-switch", var report])
                return Probe.RunWallpaperSwitch(report);

            using var instance = new Mutex(initiallyOwned: true, "Local\\CrimsonEye.Controller", out bool onlyInstance);
            if (!onlyInstance)
                return 0;
            var store = new SettingsStore();
            bool startup = args is ["--startup-wallpaper"];
            if (startup && !store.Load().Wallpaper.AutoStart)
                return 0;
            using var window = new EyeWindow(store);
            if (startup)
                window.Shown += (_, _) => window.StartWallpaper();
            Application.Run(window);
            return 0;
        }
        catch (Exception error)
        {
            if (args.Length == 2 && args[0].StartsWith("--probe-", StringComparison.Ordinal))
                File.WriteAllText(args[1], error.ToString());
            else if (args.Length == 3 && args[0].StartsWith("--bench-", StringComparison.Ordinal))
                File.WriteAllText(args[2], error.ToString());
            else if (args is not ["--wallpaper-worker", ..])
                MessageBox.Show(error.Message, "Crimson Eye", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
