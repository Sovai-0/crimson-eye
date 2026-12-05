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
    private readonly EyeMotion eye = new();
    private float previousFrame;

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
            float now = (float)elapsed.Elapsed.TotalSeconds;
            float delta = now - previousFrame;
            if (delta < 1f / 60)
                return;
            previousFrame = now;
            renderer?.Draw(ClientSize, eye.Update(now, delta, EyeMotion.ReadCursor(), RectangleToScreen(ClientRectangle)));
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
