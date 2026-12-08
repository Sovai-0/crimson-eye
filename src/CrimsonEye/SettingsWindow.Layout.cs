using System.Diagnostics;

namespace CrimsonEye;

internal sealed partial class SettingsWindow
{
    private static readonly Color Canvas = Color.FromArgb(16, 17, 23);
    private static readonly Color Surface = Color.FromArgb(24, 26, 35);
    private static readonly Color Field = Color.FromArgb(34, 37, 49);
    private static readonly Color Border = Color.FromArgb(56, 60, 77);
    private static readonly Color TextColor = Color.FromArgb(237, 238, 245);
    private static readonly Color Muted = Color.FromArgb(166, 173, 194);
    private static readonly Color Selected = Color.FromArgb(75, 34, 55);
    private static readonly Color Highlight = Color.FromArgb(255, 110, 150);

    private readonly Panel pages = new() { Dock = DockStyle.Fill, BackColor = Canvas, TabIndex = 1 };
    private readonly TableLayoutPanel rail = new() { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true };
    private readonly List<(Panel Host, NavigationButton Link)> sections = [];
    private readonly System.Windows.Forms.Timer transition = new() { Interval = 15 };
    private int activePage = -1;
    private long transitionStart;

    private void InitializeLayout()
    {
        BackColor = Canvas;
        ForeColor = TextColor;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var sidebar = new Panel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Surface, Padding = new Padding(12, 23, 12, 12),
            TabIndex = 0
        };
        sidebar.Controls.Add(rail);
        pages.Margin = Padding.Empty;
        layout.Controls.Add(sidebar, 1, 0);
        layout.Controls.Add(pages, 0, 0);
        Controls.Add(layout);
        transition.Tick += (_, _) =>
        {
            float time = Math.Min(1, (float)Stopwatch.GetElapsedTime(transitionStart).TotalMilliseconds / 155);
            float progress = 1 - (1 - time) * (1 - time);
            var link = sections[activePage].Link;
            link.BackColor = Color.FromArgb(
                (int)(Surface.R + (Selected.R - Surface.R) * progress),
                (int)(Surface.G + (Selected.G - Surface.G) * progress),
                (int)(Surface.B + (Selected.B - Surface.B) * progress));
            if (time >= 1)
                transition.Stop();
        };
    }

    private TableLayoutPanel Page(string title)
    {
        var host = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(22, 18, 22, 18), Visible = false };
        var form = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Top,
            BackColor = Surface, Padding = new Padding(14, 8, 14, 12)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 59));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 41));
        var heading = new Label
        {
            Text = title, AutoSize = false, Dock = DockStyle.Top, Height = 43,
            Font = new Font(Font.FontFamily, 17, FontStyle.Bold),
            TextAlign = ContentAlignment.TopLeft
        };
        heading.Disposed += (_, _) => heading.Font.Dispose();
        host.Controls.Add(form);
        host.Controls.Add(heading);
        pages.Controls.Add(host);

        int index = sections.Count;
        var link = new NavigationButton
        {
            Text = title, Height = 38, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 4),
            ForeColor = Muted, BackColor = Surface
        };
        link.Click += (_, _) => ShowPage(index, animate: true);
        rail.Controls.Add(link);
        sections.Add((host, link));
        return form;
    }

    private void ShowPage(int index, bool animate)
    {
        if (activePage == index)
            return;
        transition.Stop();
        var section = sections[index];
        pages.SuspendLayout();
        if (activePage >= 0)
        {
            var previous = sections[activePage];
            previous.Host.Hide();
            previous.Link.SetSelected(false);
            previous.Link.ForeColor = Muted;
            previous.Link.BackColor = Surface;
        }
        activePage = index;
        section.Host.Show();
        section.Link.SetSelected(true);
        section.Link.ForeColor = TextColor;
        pages.ResumeLayout();

        bool animated = animate && !settings.Eye.ReducedMotion && SystemInformation.IsMenuAnimationEnabled;
        section.Link.BackColor = animated ? Surface : Selected;
        if (animated)
        {
            transitionStart = Stopwatch.GetTimestamp();
            transition.Start();
        }
    }

    private static void Section(TableLayoutPanel form, string title) => Wide(form, new Label
    {
        Text = title, ForeColor = Highlight, AutoSize = true, Margin = new Padding(4, 10, 4, 4)
    });

    private static void Row(TableLayoutPanel form, string label, Control control)
    {
        int row = form.RowCount++;
        var caption = new Label
        {
            Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 3, 8, 3)
        };
        // Keep longer labels readable when the settings window is narrowed.
        form.Layout += (_, _) =>
        {
            if (form.GetColumnWidths() is [var width, ..] && width > 12 && caption.MaximumSize.Width != width - 12)
                caption.MaximumSize = new Size(width - 12, 0);
        };
        form.Controls.Add(caption, 0, row);
        if (control is ComboBox)
        {
            control.BackColor = Field;
            control.ForeColor = TextColor;
            control.Dock = DockStyle.Fill;
        }
        if (control is Button)
            control.Dock = DockStyle.Fill;
        if (control.Dock == DockStyle.None)
            control.Anchor = AnchorStyles.Left;
        control.Margin = new Padding(4, 3, 4, 3);
        form.Controls.Add(control, 1, row);
    }

    private static void Wide(TableLayoutPanel form, Control control)
    {
        form.Controls.Add(control, 0, form.RowCount++);
        form.SetColumnSpan(control, 2);
    }

    private static FlowLayoutPanel ActionRow(TableLayoutPanel form)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        Wide(form, row);
        return row;
    }

    private static Button ActionButton(string text, Action onClick)
    {
        var button = FlatButton(text, field: true);
        button.Click += (_, _) => onClick();
        return button;
    }

    private static Button FlatButton(string text, bool field = false)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, MinimumSize = new Size(0, 28),
            ForeColor = field ? TextColor : Muted, UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = Border;
        PaintButton(button, field ? Field : Surface);
        return button;
    }

    private static void PaintButton(Button button, Color background)
    {
        button.BackColor = background;
        button.FlatAppearance.MouseOverBackColor = background == Surface ? Field : background;
        button.FlatAppearance.MouseDownBackColor = Selected;
    }

    private sealed class NavigationButton : Button
    {
        private bool hovered;
        private bool selected;

        public NavigationButton()
        {
            FlatStyle = FlatStyle.Flat;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void SetSelected(bool value)
        {
            selected = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(hovered && !selected ? Field : BackColor);
            int unit = LogicalToDeviceUnits(1);
            if (selected)
            {
                using var brush = new SolidBrush(Highlight);
                e.Graphics.FillRectangle(brush, 0, 0, 3 * unit, Height);
            }
            var bounds = new Rectangle(12 * unit, 0, Width - 14 * unit, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3 * unit, -3 * unit));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    }

    private sealed class ColorButton : Button
    {
        private Color swatch;

        public void SetSwatch(Color value)
        {
            swatch = value;
            Invalidate();
        }

        public ColorButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderColor = Border;
            ForeColor = TextColor;
            MinimumSize = new Size(0, 28);
            TextAlign = ContentAlignment.MiddleLeft;
            Padding = new Padding(29, 0, 0, 0);
            PaintButton(this, Field);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int size = LogicalToDeviceUnits(14);
            using var brush = new SolidBrush(swatch);
            e.Graphics.FillRectangle(brush, LogicalToDeviceUnits(9), (Height - size) / 2, size, size);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            transition.Dispose();
        base.Dispose(disposing);
    }
}
