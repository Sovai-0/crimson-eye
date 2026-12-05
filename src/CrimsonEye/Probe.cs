using System.Diagnostics;
using System.Runtime.InteropServices;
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
        bool occlusion = CheckOcclusion(window);
        bool fullscreen = window.FormBorderStyle == FormBorderStyle.None &&
            window.Bounds == Screen.FromControl(window).Bounds;
        windowMenu.DropDownItems[0].PerformClick();
        controls.Close();
        window.Close();
        var settings = store.Load();
        bool passed = fullscreen && occlusion && settings.Window.Placement?.Width == 820 &&
            settings.CustomPreset?.Palette == Palette.Blood && settings.Window.Mode == WindowMode.Windowed;
        File.WriteAllText(report, $"Settings restored: {passed}\nFullscreen: {fullscreen}\nFull and partial occlusion distinguished: {occlusion}\nWidth: {settings.Window.Placement?.Width}\nPreset: {settings.CustomPreset?.Palette}\n");
        return passed ? 0 : 1;
    }

    private static bool CheckOcclusion(Form behind)
    {
        var area = new Rectangle(behind.Left + 30, behind.Top + 40, 180, 120);
        using var cover = new Form
        {
            Bounds = new Rectangle(area.X - 2, area.Y - 2, area.Width + 4, area.Height + 4),
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            TopMost = true,
            ShowInTaskbar = false
        };
        cover.Show();
        Application.DoEvents();
        bool full = DesktopOcclusion.IsCovered(area, behind.Handle);
        cover.Width = area.Width / 2;
        Application.DoEvents();
        bool exposed = !DesktopOcclusion.IsCovered(area, behind.Handle);
        return full && exposed;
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
        int worker = window.WallpaperProcessId ?? -1;
        nint initial = DesktopSurface.FindOwnedSurface(worker);
        bool recovery = false;
        if (initial != 0 && PostMessage(initial, 0x0010, 0, 0)) // Close only the wallpaper window created by this probe.
        {
            watch.Restart();
            while (watch.Elapsed.TotalSeconds < 5)
            {
                Application.DoEvents();
                nint current = DesktopSurface.FindOwnedSurface(worker);
                if (current != 0 && current != initial)
                {
                    recovery = true;
                    break;
                }
                Thread.Sleep(8);
            }
        }

        window.ShowPreview();
        bool restored = !window.WallpaperActive && window.Visible;
        window.Close();
        bool stopped = DesktopSurface.FindOwnedSurface(worker) == 0;
        File.WriteAllText(report, $"Wallpaper worker presented under Explorer: {first}\nWallpaper recreated after its HWND was destroyed: {recovery}\nWindow restored and worker stopped: {restored && stopped}\n");
        return first && recovery && restored && stopped ? 0 : 1;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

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
            CapturePupilMotion(renderer, window.ClientSize, report);
            CaptureExpressions(renderer, window.ClientSize, report);
            foreach (var style in VisualStyle.Presets)
            {
                var styled = Frame.Initial(0.25f);
                style.Apply(ref styled, false, 0.65f);
                if (style.Palette is Palette.Crimson or Palette.Blood)
                {
                    styled.Style.W = 1;
                    styled.Drops[0] = new System.Numerics.Vector4(0.68f, 0.17f, 0.98f, 1);
                }
                renderer.Draw(window.ClientSize, styled, Path.ChangeExtension(report, $".{style.Name}.png"));
            }
        }
        bool attached = surface?.IsBelowIcons ?? true;
        File.WriteAllText(report, $"Mode: {(wallpaper ? "wallpaper" : "window")}\nGPU: {renderer.AdapterName}\nFrames presented: {frames}\nBelow Explorer icons: {(wallpaper ? attached.ToString() : "n/a")}\n{surface?.Placement}\n");
        return attached && frames > 5 ? 0 : 1;
    }

    private static void CapturePupilMotion(Renderer renderer, Size size, string report)
    {
        var scene = new EyeScene();
        var area = new Rectangle(Point.Empty, size);
        var center = new Point(size.Width / 2, size.Height / 2);
        var side = center + new Size(size.Width / 5, size.Height / 5);
        var options = new EyeOptions(Pupil: 0.56f, AutoBlink: false);
        var crimson = VisualStyle.Presets[0];
        var calm = scene.Update(0, center, area, options, crimson);
        renderer.Draw(size, calm, Path.ChangeExtension(report, ".calm.png"));
        calm.View.W = 0.30f;
        renderer.Draw(size, calm, Path.ChangeExtension(report, ".density30.png"));
        calm.View.W = 1;
        renderer.Draw(size, calm, Path.ChangeExtension(report, ".density100.png"));
        calm.Ascii.X = 0;
        renderer.Draw(size, calm, Path.ChangeExtension(report, ".iris-raw.png"));
        scene.Update(1 / 30.0, side, area, options, crimson);
        renderer.Draw(size, scene.Update(0.12, side, area, options, crimson), Path.ChangeExtension(report, ".flick.png"));
        for (var tick = 4; tick < 40; tick++)
            scene.Update(tick / 30.0, side, area, options, crimson);
        renderer.Draw(size, scene.Update(1.4, side, area, options, crimson), Path.ChangeExtension(report, ".settled.png"));
    }

    private static void CaptureExpressions(Renderer renderer, Size size, string report)
    {
        var area = new Rectangle(Point.Empty, size);
        var center = new Point(size.Width / 2, size.Height / 2);
        var side = center + new Size(size.Width / 5, size.Height / 5);
        var options = new EyeOptions(Pupil: 0.25f, AutoBlink: false);
        var crimson = VisualStyle.Presets[0];
        var motion = new EyeMotion();

        motion.Update(0, side, area, options);
        motion.Update(5, side, area, options);
        motion.Update(5.03, center, area, options);
        Capture(5.19, center, "surprise");

        motion.Update(5.51, new Point(area.Left, center.Y), area, options);
        motion.Update(5.76, new Point(center.X, area.Top), area, options);
        motion.Update(6.01, new Point(area.Right - 1, center.Y), area, options);
        Capture(6.17, center, "anger");

        motion.Update(90, center, area, options);
        motion.Update(90.03, side, area, options);
        motion.Update(91, side, area, options);
        motion.Update(91.03, side + new Size(10, 0), area, options);
        Capture(91.4, side, "stare");

        void Capture(double now, Point cursor, string name)
        {
            var frame = motion.Update(now, cursor, area, options);
            crimson.Apply(ref frame, false, 0);
            renderer.Draw(size, frame, Path.ChangeExtension(report, $".{name}.png"));
        }
    }
}
