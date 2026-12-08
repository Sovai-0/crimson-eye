namespace CrimsonEye;

internal sealed partial class SettingsWindow
{
    partial void AddWallpaper()
    {
        var page = Page("Обои", '\uEB9F');
        var form = Card(page, "Рабочий стол");
        var monitor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 126 };
        Row(form, "Монитор", monitor);
        monitor.DropDown += (_, _) => RefreshSettings(settings);
        monitor.SelectedIndexChanged += (_, _) =>
        {
            if (monitor.SelectedItem is ScreenChoice choice)
                Change(settings with { Wallpaper = settings.Wallpaper with { Monitor = choice.Device } });
        };
        refresh.Add(() =>
        {
            monitor.Items.Clear();
            monitor.Items.Add(new ScreenChoice("Основной", null));
            int index = 0;
            foreach (var screen in Screen.AllScreens)
            {
                var label = $"{screen.Bounds.Width} × {screen.Bounds.Height} ({screen.Bounds.X}, {screen.Bounds.Y})";
                int option = monitor.Items.Add(new ScreenChoice(label, screen.DeviceName));
                if (screen.DeviceName == settings.Wallpaper.Monitor)
                    index = option;
            }
            monitor.SelectedIndex = index;
        });
        Number(form, "Ограничение FPS", 30, 60, () => settings.Wallpaper.Fps,
            fps => Change(settings with { Wallpaper = settings.Wallpaper with { Fps = fps } }));
        Checkbox(form, "Включать обои при входе в Windows", () => settings.Wallpaper.AutoStart,
            enabled => Change(settings with { Wallpaper = settings.Wallpaper with { AutoStart = enabled } }));
    }

    private sealed record ScreenChoice(string Label, string? Device)
    {
        public override string ToString() => Label;
    }
}
