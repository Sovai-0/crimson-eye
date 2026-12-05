using System.Diagnostics;
using System.Drawing.Imaging;

namespace CrimsonEye;

internal static class Probe
{
    public static int RunSettings(string report)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report))!, "probe-settings");
        var store = new SettingsStore(folder);
        store.Save(new AppSettings());
        using var window = new EyeWindow(store);
        window.Show();
        Application.DoEvents();
        window.Size = new Size(820, 520);
        window.MainMenuStrip!.Items[1].PerformClick();
        var controls = Application.OpenForms.OfType<SettingsWindow>().Single();
        var tabs = controls.Controls.OfType<TabControl>().Single();
        var layout = tabs.TabPages[0].Controls.OfType<TableLayoutPanel>().Single();
        layout.Controls.OfType<ComboBox>().Single().SelectedIndex = 4;
        layout.Controls.OfType<Button>().Single(button => button.Text == "Сохранить свой пресет").PerformClick();
        var sizes = new Stopwatch();
        sizes.Start();
        while (sizes.Elapsed.TotalMilliseconds < 450)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        var windowMenu = (ToolStripMenuItem)window.MainMenuStrip.Items[2];
        windowMenu.DropDownItems[2].PerformClick();
        bool fullscreen = window.FormBorderStyle == FormBorderStyle.None &&
            window.Bounds == Screen.FromControl(window).Bounds;
        windowMenu.DropDownItems[0].PerformClick();
        controls.Close();
        window.Close();
        var settings = store.Load();
        bool passed = fullscreen && settings.Window.Placement?.Width == 820 &&
            settings.CustomPreset?.Palette == Palette.Blood && settings.Window.Mode == WindowMode.Windowed;
        File.WriteAllText(report, $"Settings restored: {passed}\nFullscreen: {fullscreen}\nWidth: {settings.Window.Placement?.Width}\nPreset: {settings.CustomPreset?.Palette}\n");
        return passed ? 0 : 1;
    }

    public static int RunWallpaperSwitch(string report)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report))!, "probe-wallpaper");
        var store = new SettingsStore(folder);
        store.Save(new AppSettings());
        using var window = new EyeWindow(store);
        window.Show();
        window.StartWallpaper();
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 12 && !window.WallpaperActive)
        {
            Application.DoEvents();
            Thread.Sleep(8);
        }
        bool first = window.WallpaperActive && !window.Visible;
        window.ShowPreview();
        bool restored = !window.WallpaperActive && window.Visible;
        window.Close();
        File.WriteAllText(report, $"Wallpaper worker presented under Explorer: {first}\nWindow restored and worker stopped: {restored}\n");
        return first && restored ? 0 : 1;
    }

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
