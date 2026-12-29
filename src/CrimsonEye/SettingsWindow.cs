namespace CrimsonEye;

internal sealed partial class SettingsWindow : Form
{
    private readonly Action<AppSettings> apply;
    private readonly List<Action> refresh = [];
    private readonly Font uiFont = new("Segoe UI", 10);
    private AppSettings settings;
    private bool syncing;

    public SettingsWindow(AppSettings settings, Action<AppSettings> apply)
    {
        this.apply = apply;
        this.settings = settings;
        Text = "Настройки Crimson Eye";
        WindowTheme.Apply(this);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(880, 704);
        MinimumSize = new Size(660, 470);
        ShowInTaskbar = false;
        Font = uiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        InitializeLayout();
        AddAppearance();
        AddClock();
        AddEye();
        AddEffects();
        AddTears();
        AddWindow();
        AddWallpaper();
        RefreshSettings(settings);
        Load += (_, _) => ShowPage(0, animate: false);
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
        if (settings.Eye.ReducedMotion)
            FinishTransition();
        apply(settings);
    }

    private void AddAppearance()
    {
        var page = Page("Внешний вид", '\uE790');
        var form = Card(page, "Пресеты");
        var selector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 275,
            AccessibleName = "Пресет" };
        Row(form, "Пресет", selector);
        selector.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || selector.SelectedItem is not VisualStyle chosen)
                return;
            Change(settings with { Style = chosen });
            RefreshSettings(settings);
        };
        selector.DisplayMember = nameof(VisualStyle.Name);
        refresh.Add(() =>
        {
            var choices = VisualStyle.Presets.Concat(settings.SavedPresets).ToArray();
            selector.Items.Clear();
            selector.Items.AddRange(choices);
            selector.SelectedIndex = Array.FindIndex(choices, preset =>
                preset.Name.Equals(settings.Style.Name, StringComparison.OrdinalIgnoreCase));
        });

        var actions = ActionRow(form);
        actions.Controls.Add(ActionButton("Сохранить вид…", SaveAppearance));
        actions.Controls.Add(ActionButton("Вернуть Crimson", () =>
        {
            Change(settings with { Style = VisualStyle.Presets[0] });
            RefreshSettings(settings);
        }));
        form = Card(page, "Глаз и фон");
        var background = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Фон" };
        background.Items.AddRange(["Классический", "Чёрный", "Звёздная пыль", "Цифровая сетка"]);
        Row(form, "Фон", background);
        refresh.Add(() => background.SelectedIndex = (int)settings.Style.Background);
        background.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && background.SelectedIndex >= 0)
                Style(style => style with { Background = (BackgroundStyle)background.SelectedIndex });
        };
        AddColor(form, "Цвет глаза", style => style.EyeRgb, (style, rgb) => style with { EyeRgb = rgb });
        AddColor(form, "Цвет фона", style => style.BackgroundRgb, (style, rgb) => style with { BackgroundRgb = rgb });
        var shape = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Форма глаза" };
        shape.Items.AddRange(["Классический", "Круглый", "Узкий", "Кошачий", "Кошачий зрачок"]);
        Row(form, "Форма глаза", shape);
        refresh.Add(() => shape.SelectedIndex = (int)settings.Style.Shape);
        shape.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && shape.SelectedIndex >= 0)
                Style(style => style with { Shape = (EyeShape)shape.SelectedIndex });
        };
        form = Card(page, "Отрисовка");
        Checkbox(form, "Рисовать символами", () => settings.Style.Ascii, value => Style(style => style with { Ascii = value }));
        Percent(form, "Плотность символов", () => settings.Style.Density, value => Style(style => style with { Density = value }));
        Percent(form, "Яркость", () => settings.Style.Brightness, value => Style(style => style with { Brightness = value }));
        Percent(form, "Контраст", () => settings.Style.Contrast, value => Style(style => style with { Contrast = value }));
        Percent(form, "Насыщенность", () => settings.Style.Saturation, value => Style(style => style with { Saturation = value }));
    }

    private void AddColor(TableLayoutPanel form, string label, Func<VisualStyle, int?> get,
        Func<VisualStyle, int?, VisualStyle> set)
    {
        var picker = new ColorButton { AccessibleName = label };
        Row(form, label, picker);

        refresh.Add(() =>
        {
            var color = PresetColor(get(settings.Style));
            picker.SetSwatch(color);
            picker.Text = get(settings.Style) is int rgb ? $"#{rgb:X6}" : "По пресету";
        });
        picker.Click += (_, _) =>
        {
            int? current = get(settings.Style);
            using var dialog = new TintDialog(label, PresetColor(current), current.HasValue);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                Style(style => set(style, dialog.Rgb));
                RefreshSettings(settings);
            }
        };
    }

    private Color PresetColor(int? custom)
    {
        int rgb = custom ?? (settings.Style.Palette switch
        {
            Palette.Matrix => 0x29FF33,
            Palette.Monochrome => 0xF0F2F7,
            Palette.Blood => 0xBA182F,
            Palette.Cyber => 0x30A8FF,
            _ => 0xD02931
        });
        return Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
    }

    private void SaveAppearance()
    {
        using var dialog = new Form
        {
            Text = "Сохранить вид", Font = Font, AutoScaleMode = AutoScaleMode.Dpi,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(380, 134), ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false,
            BackColor = Surface, ForeColor = TextColor
        };
        var fields = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Padding = new Padding(16) };
        WindowTheme.Apply(dialog);
        var nameField = new TextBox { Dock = DockStyle.Top, AccessibleName = "Имя вида", MaxLength = VisualStyle.MaxPresetNameLength,
            BackColor = Field, ForeColor = TextColor };
        if (settings.SavedPresets.Any(preset => preset.Name == settings.Style.Name))
            nameField.Text = settings.Style.Name;
        var save = FlatButton("Сохранить", field: true);
        save.DialogResult = DialogResult.OK;
        var cancel = FlatButton("Отмена");
        cancel.DialogResult = DialogResult.Cancel;
        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Top };
        actions.Controls.AddRange([cancel, save]);
        fields.Controls.Add(new Label { Text = "Имя вида", AutoSize = true });
        fields.Controls.Add(nameField);
        fields.Controls.Add(actions);
        dialog.Controls.Add(fields);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        dialog.ActiveControl = nameField;
        nameField.SelectAll();
        save.Enabled = !string.IsNullOrWhiteSpace(nameField.Text);
        nameField.TextChanged += (_, _) => save.Enabled = !string.IsNullOrWhiteSpace(nameField.Text);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string name = nameField.Text.Trim();
        if (VisualStyle.Presets.Any(preset => preset.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Выбери имя, которое отличается от названия встроенного пресета.",
                "Имя уже занято", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var saved = settings.SavedPresets.ToList();
        int index = saved.FindIndex(preset => preset.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var current = settings.Style with { Name = name };
        if (index < 0)
            saved.Add(current);
        else
        {
            if (MessageBox.Show(this, $"Заменить сохранённый вид «{saved[index].Name}»?",
                    "Сохранить вид", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            saved[index] = current;
        }
        Change(settings with { Style = current, SavedPresets = saved.ToArray() });
        RefreshSettings(settings);
    }

    private void AddEye()
    {
        var page = Page("Глаз", '\uE7B3');
        var form = Card(page, "Движение");
        Percent(form, "Размер зрачка", () => settings.Eye.Pupil, value => Eye(eye => eye with { Pupil = value }));
        Percent(form, "Скорость взгляда", () => settings.Eye.GazeSpeed, value => Eye(eye => eye with { GazeSpeed = value }));
        Checkbox(form, "Автоматическое моргание", () => settings.Eye.AutoBlink, value => Eye(eye => eye with { AutoBlink = value }));
        Checkbox(form, "Микродвижения", () => settings.Eye.MicroMovements, value => Eye(eye => eye with { MicroMovements = value }));
        form = Card(page, "Прямой взгляд");
        Checkbox(form, "После долгого движения мыши", () => settings.Eye.DirectStare,
            value => Eye(eye => eye with { DirectStare = value }));
        Number(form, "Сила дрожи при прямом взгляде, %", 0, EyeOptions.MaxStareTremorStrength,
            () => settings.Eye.StareTremorStrength, value => Eye(eye => eye with { StareTremorStrength = value }));
        Number(form, "Частота дрожи, смен/с", 1, EyeOptions.MaxStareTremorFrequency,
            () => settings.Eye.StareTremorFrequency, value => Eye(eye => eye with { StareTremorFrequency = value }));
        form = Card(page, "Комфорт");
        Checkbox(form, "Меньше движения и мерцания", () => settings.Eye.ReducedMotion, value => Eye(eye => eye with { ReducedMotion = value }));
        Number(form, "Закрывать при простое, с (0 — выкл.)", 0, 3600, () => settings.Eye.IdleSeconds,
            value => Eye(eye => eye with { IdleSeconds = value }));
    }

    private void AddEffects()
    {
        var page = Page("Эффекты", '\uE945');
        var form = Card(page, "Экран");
        Percent(form, "CRT", () => CurrentEffects.Crt, value => Effect(fx => fx with { Crt = value }));
        Percent(form, "Свечение", () => CurrentEffects.Bloom, value => Effect(fx => fx with { Bloom = value }));
        Percent(form, "Глитч", () => CurrentEffects.Glitch, value => Effect(fx => fx with { Glitch = value }));
        Percent(form, "Расслоение цветов", () => CurrentEffects.Aberration, value => Effect(fx => fx with { Aberration = value }));
        form = Card(page, "Текстура и свет");
        Percent(form, "Цифровой шум", () => CurrentEffects.Noise, value => Effect(fx => fx with { Noise = value }));
        Percent(form, "Виньетка", () => CurrentEffects.Vignette, value => Effect(fx => fx with { Vignette = value }));
        Percent(form, "Мерцание", () => CurrentEffects.Flicker, value => Effect(fx => fx with { Flicker = value }));
        Percent(form, "Искривление", () => CurrentEffects.Curvature, value => Effect(fx => fx with { Curvature = value }));
    }

    private void AddTears()
    {
        var page = Page("Слёзы", '\uE8A7');
        var form = Card(page, "Поведение");
        Checkbox(form, "Автоматические слёзы", () => CurrentTears.Enabled, value => Tear(tears => tears with { Enabled = value }));
        Checkbox(form, "Красные слёзы", () => CurrentTears.Red, value => Tear(tears => tears with { Red = value }));
        form = Card(page, "Движение слёз");
        Percent(form, "Интенсивность", () => CurrentTears.Intensity, value => Tear(tears => tears with { Intensity = value }));
        Number(form, "Средний интервал, с", 5, 600, () => CurrentTears.Interval, value => Tear(tears => tears with { Interval = value }));
        Percent(form, "Скорость", () => CurrentTears.Speed, value => Tear(tears => tears with { Speed = value }));
        Percent(form, "Длительность", () => CurrentTears.Duration, value => Tear(tears => tears with { Duration = value }));
    }

    private void AddWindow()
    {
        var page = Page("Окно", '\uE737');
        var form = Card(page, "Предпросмотр");
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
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

    private void Checkbox(TableLayoutPanel form, string text, Func<bool> get, Action<bool> set)
    {
        var field = new Toggle { Text = text, Dock = DockStyle.Top, Margin = new Padding(0, 2, 0, 2), Height = 31 };
        Wide(form, field);
        refresh.Add(() => field.Checked = get());
        field.CheckedChanged += (_, _) => { if (!syncing) set(field.Checked); };
    }

    private NumericUpDown Number(TableLayoutPanel form, string text, int min, int max, Func<int> get, Action<int> set)
    {
        var field = new NumericUpDown { Minimum = min, Maximum = max, Width = 80, AccessibleName = text,
            BackColor = Field, ForeColor = TextColor };
        Row(form, text, field);
        refresh.Add(() => field.Value = Math.Clamp(get(), min, max));
        field.ValueChanged += (_, _) => { if (!syncing) set((int)field.Value); };
        return field;
    }

    private void Percent(TableLayoutPanel form, string text, Func<float> get, Action<float> set)
    {
        var slider = new PercentSlider { AccessibleName = text, Dock = DockStyle.Fill, Margin = Padding.Empty };
        var value = new Label
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleRight, ForeColor = TextColor
        };
        var input = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 24, ColumnCount = 2, RowCount = 1, TabStop = false };
        input.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        input.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 47));
        input.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        input.Controls.Add(slider, 0, 0);
        input.Controls.Add(value, 1, 0);
        Row(form, text, input);
        slider.ValueChanged += (_, _) =>
        {
            value.Text = $"{slider.Value}%";
            if (!syncing)
                set(slider.Value / 100f);
        };
        refresh.Add(() =>
        {
            slider.Value = (int)MathF.Round(get() * 100);
            value.Text = $"{slider.Value}%";
        });
    }

    private Effects CurrentEffects => settings.Style.Effects ?? new Effects();
    private TearOptions CurrentTears => settings.Style.Tears ?? new TearOptions();
    private void Style(Func<VisualStyle, VisualStyle> edit) => Change(settings with { Style = edit(settings.Style) });
    private void Effect(Func<Effects, Effects> edit) => Style(style => style with { Effects = edit(CurrentEffects) });
    private void Tear(Func<TearOptions, TearOptions> edit) => Style(style => style with { Tears = edit(CurrentTears) });
    private void Eye(Func<EyeOptions, EyeOptions> edit) => Change(settings with { Eye = edit(settings.Eye) });
    private void Window(Func<WindowOptions, WindowOptions> edit) => Change(settings with { Window = edit(settings.Window) });
}
