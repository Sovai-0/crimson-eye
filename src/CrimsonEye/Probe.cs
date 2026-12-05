using System.Diagnostics;
using System.Drawing.Imaging;

namespace CrimsonEye;

internal static class Probe
{
    public static int Run(bool wallpaper, string report)
    {
        using var window = new Form { Text = "Crimson Eye — проверка", ClientSize = new Size(1000, 650),
            BackColor = Color.Black, StartPosition = FormStartPosition.CenterScreen, TopMost = true };
        using var surface = wallpaper ? new DesktopSurface(Screen.PrimaryScreen!.Bounds) : null;
        if (!wallpaper)
            window.Show();

        using var renderer = new Renderer(surface?.Handle ?? window.Handle);
        var watch = Stopwatch.StartNew();
        var frames = 0;
        while (watch.Elapsed.TotalSeconds < 2)
        {
            Application.DoEvents();
            if (wallpaper)
                renderer.Draw(Screen.PrimaryScreen!.Bounds.Size, Frame.Initial((float)watch.Elapsed.TotalSeconds));
            else
                renderer.Draw(window.ClientSize, Frame.Initial((float)watch.Elapsed.TotalSeconds));
            frames++;
            Thread.Sleep(16);
        }

        renderer.Draw(wallpaper ? Screen.PrimaryScreen!.Bounds.Size : window.ClientSize,
            Frame.Initial(0), Path.ChangeExtension(report, ".png"));
        if (!wallpaper)
        {
            var side = Frame.Initial(0);
            side.Eye.X = 0.26f;
            side.Eye.Y = 0.11f;
            renderer.Draw(window.ClientSize, side, Path.ChangeExtension(report, ".gaze.png"));
            side.Eye.Z = 0;
            renderer.Draw(window.ClientSize, side, Path.ChangeExtension(report, ".closed.png"));
        }
        if (!wallpaper)
        {
            foreach (var style in VisualStyle.Presets)
            {
                var styled = Frame.Initial(0.25f);
                style.Apply(ref styled, false, 0.65f);
                if (style.Palette is Palette.Crimson or Palette.Blood)
                    styled.Drops[0] = new System.Numerics.Vector4(0.68f, 0.17f, 0.98f, 1);
                renderer.Draw(window.ClientSize, styled, Path.ChangeExtension(report, $".{style.Name}.png"));
            }
        }
        bool attached = surface?.IsBelowIcons ?? true;
        File.WriteAllText(report, $"Mode: {(wallpaper ? "wallpaper" : "window")}\nGPU: {renderer.AdapterName}\nFrames presented: {frames}\nBelow Explorer icons: {(wallpaper ? attached.ToString() : "n/a")}\n{surface?.Placement}\n");
        return attached && frames > 5 ? 0 : 1;
    }
}
