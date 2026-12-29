namespace CrimsonEye;

internal sealed partial class SettingsWindow
{
    private void AddClock()
    {
        var page = Page("Часы", '\uE823');
        var look = Card(page, "Циферблат");
        var position = new ClockPosition { Dock = DockStyle.Top, Height = 117, AccessibleName = "Положение часов" };
        void Edit(ClockOptions options)
        {
            Change(settings with { Clock = options });
            position.Invalidate();
        }
        Checkbox(look, "Показывать часы", () => settings.Clock.Enabled, value => Edit(settings.Clock with { Enabled = value }));
        void Choice(string name, string[] names, Func<int> get, Action<int> set)
        {
            var field = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210 };
            field.Items.AddRange(names);
            Row(look, name, field);
            refresh.Add(() => field.SelectedIndex = get());
            field.SelectedIndexChanged += (_, _) =>
            {
                if (!syncing && field.SelectedIndex >= 0)
                    set(field.SelectedIndex);
            };
        }
        Choice("Стиль", ["Минимализм", "Табло", "Стрелки и цифры"],
            () => (int)settings.Clock.Face, index => Edit(settings.Clock with { Face = (ClockFace)index }));
        Choice("Шрифт", ["Segoe UI Light", "Segoe UI Bold", "Consolas", "Georgia"],
            () => (int)settings.Clock.Font, index => Edit(settings.Clock with { Font = (ClockFont)index }));
        Choice("Смена цифр", ["Без анимации", "Растворение", "Сдвиг вверх"],
            () => (int)settings.Clock.Animation, index => Edit(settings.Clock with { Animation = (ClockAnimation)index }));

        var details = Card(page, "Время и календарь");
        Checkbox(details, "Секунды", () => settings.Clock.Seconds, value => Edit(settings.Clock with { Seconds = value }));
        Checkbox(details, "День недели", () => settings.Clock.Weekday, value => Edit(settings.Clock with { Weekday = value }));
        Checkbox(details, "Дата", () => settings.Clock.Date, value => Edit(settings.Clock with { Date = value }));

        var placement = Card(page, "Положение и размер");
        placement.ColumnStyles[0].Width = 45;
        placement.ColumnStyles[1].Width = 55;
        position.Dock = DockStyle.Fill;
        position.MinimumSize = new Size(0, 117);
        placement.Controls.Add(position, 0, placement.RowCount++);
        var fields = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        placement.Controls.Add(fields, 1, 1);
        var horizontal = Number(fields, "Слева, %", 0, 100, () => settings.Clock.X, value => Edit(settings.Clock with { X = value }));
        var vertical = Number(fields, "Сверху, %", 0, 100, () => settings.Clock.Y, value => Edit(settings.Clock with { Y = value }));
        Number(fields, "Размер, %", 50, 200, () => settings.Clock.Scale, value => Edit(settings.Clock with { Scale = value }));
        refresh.Add(position.Invalidate);
        position.Paint += (_, e) =>
        {
            var screen = Preview();
            var marker = settings.Clock.Bounds(screen.Size);
            marker.Offset(screen.Location);
            RoundFill(e.Graphics, screen, 5, Canvas, Canvas, Border);
            if (screen.Width > 145)
                TextRenderer.DrawText(e.Graphics, "Перетащи часы", Font, screen, Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            RoundFill(e.Graphics, marker, 3, Selected, Selected, Highlight);
        };

        Rectangle Preview()
        {
            var monitor = WallpaperWorker.TargetScreen(settings.Wallpaper.Monitor, Screen.AllScreens);
            var area = monitor.WorkingArea;
            float scale = Math.Min((position.Height - 8f) / area.Height, (position.Width - 8f) / area.Width);
            int width = Math.Max(1, (int)(area.Width * scale));
            int height = Math.Max(1, (int)(area.Height * scale));
            return new Rectangle((position.Width - width) / 2, (position.Height - height) / 2, width, height);
        }

        Point grab = default;
        position.MouseDown += (_, e) =>
        {
            var screen = Preview();
            if (e.Button != MouseButtons.Left || !screen.Contains(e.Location))
            {
                position.Capture = false;
                return;
            }
            var marker = settings.Clock.Bounds(screen.Size);
            marker.Offset(screen.Location);
            grab = marker.Contains(e.Location) ? new Point(e.X - marker.X, e.Y - marker.Y)
                : new Point(marker.Width / 2, marker.Height / 2);
            position.Capture = true;
            MoveClock(e.Location);
        };
        position.MouseMove += (_, e) =>
        {
            if (position.Capture)
                MoveClock(e.Location);
        };
        void MoveClock(Point point)
        {
            var screen = Preview();
            var marker = settings.Clock.Bounds(screen.Size);
            int x = (int)Math.Round((point.X - screen.Left - grab.X) * 100d / Math.Max(1, screen.Width - marker.Width));
            int y = (int)Math.Round((point.Y - screen.Top - grab.Y) * 100d / Math.Max(1, screen.Height - marker.Height));
            var next = settings.Clock with { X = Math.Clamp(x, 0, 100), Y = Math.Clamp(y, 0, 100) };
            if (settings.Clock == next)
                return;
            Edit(next);
            syncing = true;
            try
            {
                horizontal.Value = next.X;
                vertical.Value = next.Y;
            }
            finally { syncing = false; }
        }
    }

    private sealed class ClockPosition : Panel
    {
        public ClockPosition()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Hand;
        }
    }
}
