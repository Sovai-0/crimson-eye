using System.Diagnostics;

namespace CrimsonEye;

internal sealed partial class SettingsWindow
{
    private static readonly Color Canvas = Color.FromArgb(15, 15, 20);
    private static readonly Color Surface = Color.FromArgb(24, 24, 31);
    private static readonly Color Field = Color.FromArgb(36, 36, 46);
    private static readonly Color Border = Color.FromArgb(64, 64, 77);
    private static readonly Color TextColor = Color.FromArgb(241, 239, 246);
    private static readonly Color Muted = Color.FromArgb(172, 171, 190);
    private static readonly Color Selected = Color.FromArgb(77, 42, 60);
    private static readonly Color Highlight = Color.FromArgb(250, 143, 174);

    private readonly PagesPanel pages = new() { Dock = DockStyle.Fill, BackColor = Canvas, TabIndex = 1, Margin = Padding.Empty };
    private readonly SurfaceTable rail = new(glass: true) { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
    private readonly List<(Panel Host, PageTitle Heading, NavigationButton Link)> sections = [];
    private readonly System.Windows.Forms.Timer transition = new() { Interval = 15 };
    private int activePage = -1;
    private long transitionStart;

    private void InitializeLayout()
    {
        BackColor = Canvas;
        ForeColor = TextColor;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = new Padding(8, 0, 18, 0)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 202));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var sidebar = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, Padding = new Padding(0, 18, 0, 8), TabIndex = 0 };
        rail.Padding = new Padding(10, 11, 10, 10);
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var brand = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent, WrapContents = false,
            Margin = new Padding(8, 8, 0, 13), TabStop = false
        };
        var icon = new PictureBox { Width = 24, Height = 24, SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 7, 0) };
        Load += (_, _) => icon.Image = Icon?.ToBitmap();
        icon.Disposed += (_, _) => icon.Image?.Dispose();
        var name = new Label { Text = "Crimson Eye", AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
        brand.Controls.AddRange([icon, name]);
        rail.Controls.Add(brand, 0, rail.RowCount++);
        sidebar.Controls.Add(rail);
        layout.Controls.Add(sidebar, 1, 0);
        layout.Controls.Add(pages, 0, 0);
        Controls.Add(layout);
        transition.Tick += (_, _) =>
        {
            float time = Math.Min(1, (float)Stopwatch.GetElapsedTime(transitionStart).TotalMilliseconds / 175);
            float progress = 1 - (1 - time) * (1 - time);
            var page = sections[activePage];
            page.Heading.Reveal(progress);
            page.Link.Select(progress);
            if (time >= 1)
                transition.Stop();
        };
        VisibleChanged += (_, _) => { if (!Visible) FinishTransition(); };
    }

    private Panel Page(string title, char glyph)
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 18, 18, 10),
            Visible = false, AccessibleName = title
        };
        var heading = new PageTitle(title);
        host.Controls.Add(heading);
        pages.Controls.Add(host);

        int index = sections.Count;
        var link = new NavigationButton(glyph)
        {
            Text = title, Height = 41, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 4)
        };
        link.Click += (_, _) => ShowPage(index, animate: true);
        rail.Controls.Add(link, 0, rail.RowCount++);
        sections.Add((host, heading, link));
        return host;
    }

    private void ShowPage(int index, bool animate)
    {
        if (activePage == index)
            return;
        FinishTransition();
        var section = sections[index];
        pages.SuspendLayout();
        if (activePage >= 0)
        {
            sections[activePage].Host.Hide();
            sections[activePage].Link.Select(0);
        }
        activePage = index;
        section.Host.Show();
        pages.ResumeLayout(performLayout: true);
        section.Host.PerformLayout();

        bool animated = animate && !settings.Eye.ReducedMotion && SystemInformation.IsMenuAnimationEnabled;
        section.Heading.Reveal(animated ? 0 : 1);
        section.Link.Select(animated ? 0 : 1);
        if (animated)
        {
            transitionStart = Stopwatch.GetTimestamp();
            transition.Start();
        }
    }

    private void FinishTransition()
    {
        if (!transition.Enabled)
            return;
        transition.Stop();
        sections[activePage].Heading.Reveal(1);
        sections[activePage].Link.Select(1);
    }

    private static TableLayoutPanel Card(Panel page, string title)
    {
        var card = new SurfaceTable(glass: false)
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Top,
            Padding = new Padding(15, 10, 15, 20),
            AccessibleName = title, AccessibleRole = AccessibleRole.Grouping
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        var label = new Label
        {
            Text = title, ForeColor = TextColor, AutoSize = true, Margin = new Padding(4, 1, 4, 7),
            Font = new Font("Segoe UI Semibold", 11)
        };
        label.Disposed += (_, _) => label.Font.Dispose();
        Wide(card, label);
        page.Controls.Add(card);
        card.BringToFront();
        return card;
    }

    private static void Row(TableLayoutPanel form, string label, Control control)
    {
        int row = form.RowCount++;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var caption = new Label
        {
            Text = label, ForeColor = Muted, AutoSize = true, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4, 3, 8, 3)
        };
        form.Controls.Add(caption, 0, row);
        if (control is ComboBox combo)
        {
            combo.AccessibleName ??= label;
            combo.BackColor = Field;
            combo.ForeColor = TextColor;
            combo.FlatStyle = FlatStyle.Flat;
            combo.Dock = DockStyle.Fill;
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
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(control, 0, form.RowCount++);
        form.SetColumnSpan(control, 2);
    }

    private static FlowLayoutPanel ActionRow(TableLayoutPanel form)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, BackColor = Color.Transparent,
            WrapContents = false
        };
        Wide(form, row);
        return row;
    }

    private static Button ActionButton(string text, Action onClick)
    {
        var button = FlatButton(text, field: true);
        button.Click += (_, _) => onClick();
        return button;
    }

    private static Button FlatButton(string text, bool field = false) => new RoundedButton
    {
        Text = text, AutoSize = true, MinimumSize = new Size(0, 29), Padding = new Padding(7, 0, 7, 0),
        ForeColor = field ? TextColor : Muted
    };

    private sealed class PagesPanel : Panel
    {
        protected override CreateParams CreateParams
        {
            get
            {
                const int composited = 0x02000000; // Present the cards and their native controls together.
                var parameters = base.CreateParams;
                parameters.ExStyle |= composited;
                return parameters;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            transition.Stop();
            base.Dispose(true);
            transition.Dispose();
            uiFont.Dispose();
            return;
        }
        base.Dispose(false);
    }
}
