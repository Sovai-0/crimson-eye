using System.Diagnostics;

namespace CrimsonEye;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        try
        {
            if (args.Length == 2 && (args[0] == "--probe-wallpaper" || args[0] == "--probe-window"))
                return Probe.Run(args[0] == "--probe-wallpaper", args[1]);

            using var window = new EyeWindow();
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

internal sealed class EyeWindow : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 8 };
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private Renderer? renderer;
    private readonly EyeScene eye = new();
    private double nextFrame;
    private static readonly EyeOptions Options = new();

    public EyeWindow()
    {
        Text = "Crimson Eye";
        BackColor = Color.Black;
        ClientSize = new Size(1000, 650);
        MinimumSize = new Size(320, 240);
        StartPosition = FormStartPosition.CenterScreen;
        ResizeRedraw = false;
        timer.Tick += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
                return;
            double now = elapsed.Elapsed.TotalSeconds;
            if (now < nextFrame)
                return;
            nextFrame = Math.Max(now, nextFrame + 1.0 / 60);
            renderer?.Draw(ClientSize, eye.Update(now, EyeMotion.ReadCursor(), RectangleToScreen(ClientRectangle), Options, VisualStyle.Presets[0]));
        };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            renderer = new Renderer(Handle);
            timer.Start();
        }
        catch
        {
            Close();
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            renderer?.Dispose();
        }
        base.Dispose(disposing);
    }
}
