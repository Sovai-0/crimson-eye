namespace CrimsonEye;

internal sealed partial class SettingsWindow : Form
{
    private readonly Action<AppSettings> apply;
    private readonly List<Action> refresh = [];
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private AppSettings settings;
    private bool syncing;

    public SettingsWindow(AppSettings settings, Action<AppSettings> apply)
    {
        this.apply = apply;
        this.settings = settings;
        Text = "Настройки Crimson Eye";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(440, 500);
        MinimumSize = new Size(370, 390);
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9);
        AutoScaleMode = AutoScaleMode.Dpi;
        Controls.Add(tabs);
        AddAppearance();
        AddEye();
        AddEffects();
        AddTears();
        AddWindow();
        AddWallpaper();
        RefreshSettings(settings);
    }

    public void RefreshSettings(AppSettings updated)
    {
        settings = updated;
        syncing = true;
        try
        {
            foreach (var update in refresh)
                update();
        }
        finally
        {
            syncing = false;
        }
    }

    private void Change(AppSettings updated)
    {
        if (syncing)
            return;
        settings = updated.Validated();
        apply(settings);
    }

    private void AddAppearance()
    {
        var form = Page("Вид");
        var selector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        selector.Items.AddRange(VisualStyle.Presets.Select(preset => (object)preset.Name).ToArray());
        selector.Items.Add("Свой пресет");
        Row(form, "Пресет", selector);
        selector.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || selector.SelectedIndex < 0)
                return;
            var chosen = selector.SelectedIndex == VisualStyle.Presets.Length
                ? settings.CustomPreset : VisualStyle.Presets[selector.SelectedIndex];
            if (chosen is not null)
                Change(settings with { Style = chosen });
            RefreshSettings(settings);
        };
        refresh.Add(() =>
        {
            int index = Array.FindIndex(VisualStyle.Presets, preset => preset.Name == settings.Style.Name);
            selector.SelectedIndex = index >= 0 ? index : settings.CustomPreset is not null ? VisualStyle.Presets.Length : -1;
        });

        Button(form, "Сохранить свой пресет", () =>
        {
            var custom = settings.Style with { Name = "Свой пресет" };
            Change(settings with { CustomPreset = custom, Style = custom });
            RefreshSettings(settings);
        });
        Button(form, "Вернуть Crimson", () =>
        {
            Change(settings with { Style = VisualStyle.Presets[0] });
            RefreshSettings(settings);
        });
        Checkbox(form, "Рисовать символами", () => settings.Style.Ascii, value => Style(style => style with { Ascii = value }));
        Percent(form, "Плотность символов", () => settings.Style.Density, value => Style(style => style with { Density = value }));
        Percent(form, "Яркость", () => settings.Style.Brightness, value => Style(style => style with { Brightness = value }));
        Percent(form, "Контраст", () => settings.Style.Contrast, value => Style(style => style with { Contrast = value }));
        Percent(form, "Насыщенность", () => settings.Style.Saturation, value => Style(style => style with { Saturation = value }));
    }

    private void AddEye()
    {
        var form = Page("Глаз");
        Percent(form, "Размер зрачка", () => settings.Eye.Pupil, value => Eye(eye => eye with { Pupil = value }));
        Percent(form, "Скорость взгляда", () => settings.Eye.GazeSpeed, value => Eye(eye => eye with { GazeSpeed = value }));
        Checkbox(form, "Автоматическое моргание", () => settings.Eye.AutoBlink, value => Eye(eye => eye with { AutoBlink = value }));
        Checkbox(form, "Микродвижения", () => settings.Eye.MicroMovements, value => Eye(eye => eye with { MicroMovements = value }));
        Checkbox(form, "Меньше движения и мерцания", () => settings.Eye.ReducedMotion, value => Eye(eye => eye with { ReducedMotion = value }));
        Number(form, "Закрывать при простое, с (0 — выкл.)", 0, 3600, () => settings.Eye.IdleSeconds,
            value => Eye(eye => eye with { IdleSeconds = value }));
    }

    private void AddEffects()
    {
        var form = Page("Эффекты");
        Percent(form, "CRT", () => CurrentEffects.Crt, value => Effect(fx => fx with { Crt = value }));
        Percent(form, "Свечение", () => CurrentEffects.Bloom, value => Effect(fx => fx with { Bloom = value }));
        Percent(form, "Глитч", () => CurrentEffects.Glitch, value => Effect(fx => fx with { Glitch = value }));
        Percent(form, "Расслоение цветов", () => CurrentEffects.Aberration, value => Effect(fx => fx with { Aberration = value }));
        Percent(form, "Цифровой шум", () => CurrentEffects.Noise, value => Effect(fx => fx with { Noise = value }));
        Percent(form, "Виньетка", () => CurrentEffects.Vignette, value => Effect(fx => fx with { Vignette = value }));
        Percent(form, "Мерцание", () => CurrentEffects.Flicker, value => Effect(fx => fx with { Flicker = value }));
        Percent(form, "Искривление", () => CurrentEffects.Curvature, value => Effect(fx => fx with { Curvature = value }));
    }

    private void AddTears()
    {
        var form = Page("Слёзы");
        Checkbox(form, "Автоматические слёзы", () => CurrentTears.Enabled, value => Tear(tears => tears with { Enabled = value }));
        Checkbox(form, "Красные слёзы", () => CurrentTears.Red, value => Tear(tears => tears with { Red = value }));
        Percent(form, "Интенсивность", () => CurrentTears.Intensity, value => Tear(tears => tears with { Intensity = value }));
        Number(form, "Средний интервал, с", 5, 600, () => CurrentTears.Interval, value => Tear(tears => tears with { Interval = value }));
        Percent(form, "Скорость", () => CurrentTears.Speed, value => Tear(tears => tears with { Speed = value }));
        Percent(form, "Длительность", () => CurrentTears.Duration, value => Tear(tears => tears with { Duration = value }));
    }

    private void AddWindow()
    {
        var form = Page("Окно");
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        mode.Items.AddRange(["Обычное окно", "Без рамок", "Во весь экран"]);
        Row(form, "Режим окна", mode);
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (mode.SelectedIndex >= 0)
                Window(window => window with { Mode = (WindowMode)mode.SelectedIndex });
        };
        refresh.Add(() => mode.SelectedIndex = (int)settings.Window.Mode);
        Checkbox(form, "Поверх остальных окон", () => settings.Window.AlwaysOnTop,
            value => Window(window => window with { AlwaysOnTop = value }));
        Checkbox(form, "Показывать FPS в заголовке", () => settings.Window.ShowFps,
            value => Window(window => window with { ShowFps = value }));
        Number(form, "Ограничение FPS", 30, 144, () => settings.Window.Fps,
            value => Window(window => window with { Fps = value }));
    }

    partial void AddWallpaper();

    private TableLayoutPanel Page(string title)
    {
        var page = new TabPage(title) { AutoScroll = true };
        var form = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Top, Padding = new Padding(10) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        page.Controls.Add(form);
        tabs.TabPages.Add(page);
        return form;
    }

    private static void Row(TableLayoutPanel form, string label, Control control)
    {
        int row = form.RowCount++;
        form.Controls.Add(new Label { AutoSize = true, Text = label, Anchor = AnchorStyles.Left }, 0, row);
        form.Controls.Add(control, 1, row);
    }

    private static void Wide(TableLayoutPanel form, Control control)
    {
        form.Controls.Add(control, 0, form.RowCount++);
        form.SetColumnSpan(control, 2);
    }

    private void Checkbox(TableLayoutPanel form, string text, Func<bool> get, Action<bool> set)
    {
        var field = new CheckBox { AutoSize = true, Text = text };
        Wide(form, field);
        refresh.Add(() => field.Checked = get());
        field.CheckedChanged += (_, _) => { if (!syncing) set(field.Checked); };
    }

    private static void Button(TableLayoutPanel form, string text, Action click)
    {
        var button = new Button { AutoSize = true, Text = text };
        Wide(form, button);
        button.Click += (_, _) => click();
    }

    private void Number(TableLayoutPanel form, string text, int min, int max, Func<int> get, Action<int> set)
    {
        var field = new NumericUpDown { Minimum = min, Maximum = max, Width = 80, AccessibleName = text };
        Row(form, text, field);
        refresh.Add(() => field.Value = Math.Clamp(get(), min, max));
        field.ValueChanged += (_, _) => { if (!syncing) set((int)field.Value); };
    }

    private void Percent(TableLayoutPanel form, string text, Func<float> get, Action<float> set) =>
        Number(form, text, 0, 100, () => (int)MathF.Round(get() * 100), value => set(value / 100f));

    private Effects CurrentEffects => settings.Style.Effects ?? new Effects();
    private TearOptions CurrentTears => settings.Style.Tears ?? new TearOptions();
    private void Style(Func<VisualStyle, VisualStyle> edit) => Change(settings with { Style = edit(settings.Style) });
    private void Effect(Func<Effects, Effects> edit) => Style(style => style with { Effects = edit(CurrentEffects) });
    private void Tear(Func<TearOptions, TearOptions> edit) => Style(style => style with { Tears = edit(CurrentTears) });
    private void Eye(Func<EyeOptions, EyeOptions> edit) => Change(settings with { Eye = edit(settings.Eye) });
    private void Window(Func<WindowOptions, WindowOptions> edit) => Change(settings with { Window = edit(settings.Window) });
}
