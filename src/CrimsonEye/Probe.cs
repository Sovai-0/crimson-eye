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
        var blue = VisualStyle.Presets[0] with { Name = "Морской", EyeRgb = 0x2895FF, Shape = EyeShape.Round };
        var violet = VisualStyle.Presets[4] with { Name = "Сумерки", EyeRgb = 0xA347FF, BackgroundRgb = 0xFFA950 };
        store.Save(new AppSettings { SavedPresets = [blue, violet] });
        using var window = new EyeWindow(store);
        window.Show();
        Application.DoEvents();
        window.Size = new Size(820, 520);
        window.MainMenuStrip!.Items[1].PerformClick();
        var controls = Application.OpenForms.OfType<SettingsWindow>().Single();
        bool firstVisitLayout = CheckSettingsLayout(controls, "Внешний вид");
        CaptureSettings(controls, Path.ChangeExtension(report, ".first.png"));
        foreach (string title in new[] { "Часы", "Глаз", "Эффекты", "Слёзы", "Окно", "Обои" })
        {
            FindControls<Button>(controls).Single(button => button.Text == title).PerformClick();
            firstVisitLayout &= CheckSettingsLayout(controls, title);
            if (title == "Часы")
            {
                FindControls<CheckBox>(controls).Single(field => field.Text == "Показывать часы").Checked = true;
                var marker = FindControls<Panel>(controls).Single(panel => panel.AccessibleName == "Положение часов");
                var x = FindControls<NumericUpDown>(controls).Single(field => field.AccessibleName == "Слева, %");
                var y = FindControls<NumericUpDown>(controls).Single(field => field.AccessibleName == "Сверху, %");
                int center = (marker.Height / 2 << 16) | marker.Width / 2;
                int corner = (marker.Height << 16) | marker.Width;
                SendMessage(marker.Handle, 0x201, 1, center); // left button down
                SendMessage(marker.Handle, 0x200, 1, corner); // drag to bottom right
                SendMessage(marker.Handle, 0x202, 0, corner);
                if (x.Value != 100 || y.Value != 100)
                    throw new InvalidOperationException($"Clock drag ended at {x.Value}, {y.Value} instead of 100, 100.");
                x.Value = 83;
                y.Value = 6;
                CaptureSettings(controls, Path.ChangeExtension(report, ".clock.png"));
            }
            if (title == "Эффекты")
                CaptureSettings(controls, Path.ChangeExtension(report, ".first-effects.png"));
        }
        FindControls<Button>(controls).Single(button => button.Text == "Глаз").PerformClick();
        var eyeControls = FindControls<NumericUpDown>(controls).ToArray();
        var pupil = FindControls<TrackBar>(controls).Single(slider => slider.AccessibleName == "Размер зрачка");
        pupil.Value = 63;
        var blink = FindControls<CheckBox>(controls).Single(toggle => toggle.Text == "Автоматическое моргание");
        blink.Checked = false;
        var strength = eyeControls.Single(field => field.AccessibleName == "Сила дрожи при прямом взгляде, %");
        var frequency = eyeControls.Single(field => field.AccessibleName == "Частота дрожи, смен/с");
        bool tremorDefaults = strength.Value == 100 && frequency.Value == 26;
        strength.Value = 65;
        frequency.Value = 18;
        FindControls<Button>(controls).Single(button => button.Text == "Внешний вид").PerformClick();
        var selector = FindControls<ComboBox>(controls).Single(combo => combo.AccessibleName == "Пресет");
        var shape = FindControls<ComboBox>(controls).Single(combo => combo.AccessibleName == "Форма глаза");
        var picker = FindControls<Button>(controls).Single(button => button.AccessibleName == "Цвет глаза");
        var backgroundPicker = FindControls<Button>(controls).Single(button => button.AccessibleName == "Цвет фона");
        var background = FindControls<ComboBox>(controls).Single(combo => combo.AccessibleName == "Фон");
        selector.SelectedIndex = VisualStyle.Presets.Length + 1;
        bool violetSelected = picker.Text == "#A347FF" && backgroundPicker.Text == "#FFA950";
        shape.SelectedIndex = (int)EyeShape.ClassicCatPupil;
        background.SelectedIndex = (int)BackgroundStyle.Grid;
        using (var enterColor = new System.Windows.Forms.Timer { Interval = 30 })
        {
            enterColor.Tick += (_, _) =>
            {
                var prompt = Application.OpenForms.Cast<Form>().SingleOrDefault(form => form.Text == "Цвет фона");
                if (prompt is null)
                    return;
                enterColor.Stop();
                FindControls<TextBox>(prompt).Single(field => field.AccessibleName == "HEX").Text = "#40D8DB";
                ((Button)prompt.AcceptButton!).PerformClick();
            };
            enterColor.Start();
            backgroundPicker.PerformClick();
        }
        bool separateColors = backgroundPicker.Text == "#40D8DB" && picker.Text == "#A347FF";
        using (var enterName = new System.Windows.Forms.Timer { Interval = 30 })
        {
            enterName.Tick += (_, _) =>
            {
                var prompt = Application.OpenForms.Cast<Form>().SingleOrDefault(form => form.Text == "Сохранить вид");
                if (prompt is null)
                    return;
                enterName.Stop();
                prompt.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<TextBox>().Single().Text = "Ночной";
                ((Button)prompt.AcceptButton!).PerformClick();
            };
            enterName.Start();
            FindControls<Button>(controls).Single(button => button.Text == "Сохранить вид…").PerformClick();
        }
        bool savedInList = ((VisualStyle?)selector.SelectedItem)?.Name == "Ночной" && picker.Text == "#A347FF";
        var sizes = new Stopwatch();
        sizes.Start();
        while (sizes.Elapsed.TotalMilliseconds < 450)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        CaptureSettings(controls, Path.ChangeExtension(report, ".png"));
        selector.SelectedIndex = VisualStyle.Presets.Length;
        bool blueSelected = picker.Text == "#2895FF" && shape.SelectedIndex == (int)EyeShape.Round &&
            backgroundPicker.Text == "По пресету" && background.SelectedIndex == (int)BackgroundStyle.Classic;
        controls.Size = controls.MinimumSize;
        FindControls<Button>(controls).Single(button => button.Text == "Глаз").PerformClick();
        Application.DoEvents();
        var scroll = FindControls<Panel>(controls).Single(panel => panel.AccessibleName == "Глаз" && panel.Visible);
        bool fitsNarrow = CheckSettingsLayout(controls, "Глаз") && scroll.VerticalScroll.Visible;
        CaptureSettings(controls, Path.ChangeExtension(report, ".compact.png"));
        var windowMenu = (ToolStripMenuItem)window.MainMenuStrip.Items[2];
        windowMenu.DropDownItems[2].PerformClick();
        bool occlusion = CheckOcclusion(window);
        bool fullscreen = window.FormBorderStyle == FormBorderStyle.None &&
            window.Bounds == Screen.FromControl(window).Bounds;
        windowMenu.DropDownItems[0].PerformClick();
        controls.Close();
        window.Close();
        var settings = store.Load();
        bool controlsSaved = settings.Eye.Pupil == 0.63f && !settings.Eye.AutoBlink && settings.Clock is { Enabled: true, X: 83 };
        bool tremorSaved = tremorDefaults && settings.Eye.StareTremorStrength == 65 && settings.Eye.StareTremorFrequency == 18;
        bool savedLooks = violetSelected && separateColors && savedInList && blueSelected && settings.Style.EyeRgb == blue.EyeRgb &&
            settings.SavedPresets.Length == 3 && settings.SavedPresets.Any(preset =>
                preset.Name == "Ночной" && preset.EyeRgb == violet.EyeRgb && preset.BackgroundRgb == 0x40D8DB &&
                preset.Background == BackgroundStyle.Grid && preset.Shape == EyeShape.ClassicCatPupil);
        bool passed = fullscreen && occlusion && settings.Window.Placement?.Width == 820 &&
            savedLooks && tremorSaved && controlsSaved && firstVisitLayout && fitsNarrow && settings.Window.Mode == WindowMode.Windowed;
        File.WriteAllText(report, $"Settings restored: {passed}\nFullscreen: {fullscreen}\nFull and partial occlusion distinguished: {occlusion}\nWidth: {settings.Window.Placement?.Width}\nNamed looks and colors: {savedLooks}\nTremor settings: {tremorSaved}\nSliders and switches saved: {controlsSaved}\nCards fit on first visit: {firstVisitLayout}\nCards fit narrow window: {fitsNarrow}\n");
        return passed ? 0 : 1;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    private static bool CheckSettingsLayout(SettingsWindow window, string title)
    {
        var page = FindControls<Panel>(window).Single(panel => panel.AutoScroll && panel.Visible && panel.AccessibleName == title);
        return page.AccessibleName == title && !page.HorizontalScroll.Visible &&
            page.Controls.OfType<TableLayoutPanel>().All(card =>
            {
                int column = card.GetColumnWidths()[0];
                return card.Width == page.ClientSize.Width - page.Padding.Horizontal &&
                    card.Controls.OfType<Label>()
                        .Where(label => card.GetColumnSpan(label) == 1)
                        .All(label => label.Width >= Math.Min(TextRenderer.MeasureText(label.Text, label.Font).Width,
                            column - label.Margin.Horizontal) - 2);
            });
    }

    private static void CaptureSettings(Form controls, string path)
    {
        using var image = new Bitmap(controls.Width, controls.Height);
        controls.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
        image.Save(path);
    }

    private static IEnumerable<T> FindControls<T>(Control root) where T : Control =>
        root.Controls.OfType<T>().Concat(root.Controls.Cast<Control>().SelectMany(FindControls<T>));

    private static bool CheckOcclusion(Form behind)
    {
        var area = new Rectangle(behind.Left + 30, behind.Top + 40, 180, 120);
        bool wasTopmost = behind.TopMost;
        behind.TopMost = true;
        using var cover = new Form
        {
            Bounds = new Rectangle(area.X - 2, area.Y - 2, area.Width + 4, area.Height + 4),
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            TopMost = true,
            ShowInTaskbar = false
        };
        try
        {
            cover.Show(behind);
            Application.DoEvents();
            bool full = DesktopOcclusion.IsCovered(area, behind.Handle);
            cover.Width = area.Width / 2;
            Application.DoEvents();
            bool exposed = !DesktopOcclusion.IsCovered(area, behind.Handle);
            return full && exposed;
        }
        finally
        {
            cover.Close();
            behind.TopMost = wasTopmost;
        }
    }

    public static int RunWallpaperSwitch(string report)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report))!, "probe-wallpaper");
        var store = new SettingsStore(folder);
        store.Save(new AppSettings { Clock = new ClockOptions(Enabled: true), Style = VisualStyle.Presets[0] with
            { EyeRgb = 0x2895FF, BackgroundRgb = 0xE2772B, Background = BackgroundStyle.Stars } });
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
        foreach (var face in Enum.GetValues<ClockFace>())
            renderer.Draw(size, calm, Path.ChangeExtension(report, $".clock-{face}.png"),
                new ClockOptions(Enabled: true, Face: face, Font: (ClockFont)face, Scale: 125));
        foreach (var shape in Enum.GetValues<EyeShape>())
        {
            if (shape == EyeShape.Classic)
                continue;
            var shaped = calm;
            (crimson with { Shape = shape }).Apply(ref shaped, false, 0);
            renderer.Draw(size, shaped, Path.ChangeExtension(report, $".shape-{shape}.png"));
        }
        foreach (var (name, rgb) in new[] { ("blue", 0x2895FF), ("green", 0x32F58B), ("violet", 0xA347FF) })
        {
            var colored = calm;
            (crimson with { EyeRgb = rgb, BackgroundRgb = rgb }).Apply(ref colored, false, 0);
            renderer.Draw(size, colored, Path.ChangeExtension(report, $".accent-{name}.png"));
        }
        foreach (var background in Enum.GetValues<BackgroundStyle>())
        {
            var themed = calm;
            var look = crimson with { Background = background, EyeRgb = 0xFF5977, BackgroundRgb = 0x34CFFF };
            look.Apply(ref themed, false, 0);
            renderer.Draw(size, themed, Path.ChangeExtension(report, $".background-{background}.png"));
            themed.Ascii.X = 0;
            renderer.Draw(size, themed, Path.ChangeExtension(report, $".background-{background}-smooth.png"));
        }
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

        for (int tick = 0; tick <= 300; tick++)
        {
            double now = tick / 60.0;
            var cursor = center + new Size((int)(200 * Math.Cos(now * Math.Tau)), (int)(200 * Math.Sin(now * Math.Tau)));
            motion.Update(10 + now, cursor, area, options);
        }
        Capture(15.45, center, "stare-pause");
        Capture(15.72, center, "stare-tremor");
        Capture(15.75, center, "stare-tremor-next");
        Capture(17.78, side, "stare");

        void Capture(double now, Point cursor, string name)
        {
            var frame = motion.Update(now, cursor, area, options);
            crimson.Apply(ref frame, false, 0);
            renderer.Draw(size, frame, Path.ChangeExtension(report, $".{name}.png"));
        }
    }
}
