using System.Diagnostics;
using System.Globalization;

namespace CrimsonEye;

internal static class Benchmark
{
    public static int Run(bool wallpaper, int seconds, bool resize, string report)
    {
        using var window = new Form { Text = "Crimson Eye — измерение", ClientSize = new Size(1000, 650),
            BackColor = Color.Black, StartPosition = FormStartPosition.CenterScreen, TopMost = true };
        var desktop = Screen.PrimaryScreen!.Bounds;
        using var surface = wallpaper ? new DesktopSurface(desktop) : null;
        if (!wallpaper)
            window.Show();
        using var renderer = new Renderer(surface?.Handle ?? window.Handle);
        using var ticker = new FrameTicker { Limit = wallpaper ? 30 : 60 };
        using var loop = new ApplicationContext();
        using var process = Process.GetCurrentProcess();
        var eye = new EyeScene();
        var settings = new AppSettings().Validated();
        var intervals = new List<double>();
        var processorStart = process.TotalProcessorTime;
        double start = 0, previous = 0, nextResize = 3;
        long firstMemory = 0, peakMemory = 0;
        int resizeCount = 0, frames = 0, composed = 0;
        double maxMeasured = 0;

        ticker.Frame += now =>
        {
            if (now >= seconds + 2)
            {
                ticker.Stop();
                loop.ExitThread();
                return;
            }

            if (resize && !wallpaper && now >= nextResize)
            {
                window.ClientSize = (++resizeCount % 2 == 0) ? new Size(1000, 650) : new Size(830, 530);
                nextResize += 1.4;
            }

            Rectangle area = wallpaper ? desktop : window.RectangleToScreen(window.ClientRectangle);
            var frame = eye.Update(now, EyeMotion.ReadCursor(), area, settings.Eye, settings.Style);
            bool visible = renderer.Draw(area.Size, frame);
            if (now < 2)
                return;
            if (start == 0)
            {
                start = now;
                process.Refresh();
                processorStart = process.TotalProcessorTime;
                firstMemory = process.WorkingSet64;
                peakMemory = firstMemory;
            }
            else
            {
                intervals.Add((now - previous) * 1000);
            }
            previous = now;
            frames++;
            composed += visible ? 1 : 0;
            if (now > maxMeasured)
            {
                process.Refresh();
                peakMemory = Math.Max(peakMemory, process.WorkingSet64);
                maxMeasured = now + 1;
            }
        };

        ticker.Start();
        Application.Run(loop);
        ticker.Stop();
        process.Refresh();
        peakMemory = Math.Max(peakMemory, process.WorkingSet64);
        double duration = Math.Max(previous - start, 0.001);
        double cpu = (process.TotalProcessorTime - processorStart).TotalSeconds / duration / Environment.ProcessorCount * 100;
        intervals.Sort();
        double p95 = intervals.Count == 0 ? 0 : intervals[(int)Math.Round((intervals.Count - 1) * 0.95)];
        var lines = new[]
        {
            $"Mode: {(wallpaper ? "wallpaper" : "window")}",
            $"Adapter: {renderer.AdapterName}",
            $"Display: {desktop.Width} x {desktop.Height}",
            $"Samples: {frames}; non-occluded presents: {composed}; resized: {resizeCount}",
            $"Duration: {Number(duration)} s",
            $"Frame rate: {Number(intervals.Count / duration)} FPS; P95 interval: {Number(p95)} ms",
            $"Process CPU (all logical CPUs): {Number(cpu)}%",
            $"Working set: start {Number(firstMemory / 1048576.0)} MiB; peak {Number(peakMemory / 1048576.0)} MiB; end {Number(process.WorkingSet64 / 1048576.0)} MiB",
            $"Private memory at end: {Number(process.PrivateMemorySize64 / 1048576.0)} MiB"
        };
        File.WriteAllLines(report, lines);
        return frames >= seconds * 10 && composed > 0 ? 0 : 1;
    }

    private static string Number(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
