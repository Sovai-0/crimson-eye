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
            if (args.Length == 2 && (args[0] == "--probe-wallpaper" || args[0] == "--probe-window"))
                return Probe.Run(args[0] == "--probe-wallpaper", args[1]);

            if (args.Length == 2 && args[0] == "--probe-settings")
                return Probe.RunSettings(args[1]);

            using var window = new EyeWindow(new SettingsStore());
            Application.Run(window);
            return 0;
        }
        catch (Exception error)
        {
            if (args.Length == 2 && args[0].StartsWith("--probe-", StringComparison.Ordinal))
                File.WriteAllText(args[1], error.ToString());
            else
                MessageBox.Show(error.Message, "Crimson Eye", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
