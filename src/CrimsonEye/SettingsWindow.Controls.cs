using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal sealed partial class SettingsWindow
{
    private const TextFormatFlags PaintText = TextFormatFlags.PreserveGraphicsClipping |
        TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.NoPadding;
    private const ControlStyles PaintControl = ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
        ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque;

    private static void RoundFill(Graphics graphics, Rectangle bounds, int radius, Color top, Color bottom, Color outline = default)
    {
        if (bounds.Width < 2 || bounds.Height < 2)
            return;
        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        using var shape = new GraphicsPath();
        shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();

        var smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using Brush brush = top == bottom ? new SolidBrush(top) : new LinearGradientBrush(bounds, top, bottom, 90);
        graphics.FillPath(brush, shape);
        if (!outline.IsEmpty)
        {
            using var pen = new Pen(outline);
            graphics.DrawPath(pen, shape);
        }
        graphics.SmoothingMode = smoothing;
    }

    private static Color Blend(Color from, Color to, float progress) => Color.FromArgb(
        (int)(from.R + (to.R - from.R) * progress),
        (int)(from.G + (to.G - from.G) * progress),
        (int)(from.B + (to.B - from.B) * progress));

    private static void PaintControlBackground(Control control, Graphics graphics)
    {
        int y = control.Top;
        for (Control? parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is SurfaceTable surface)
            {
                surface.PaintChildBackground(graphics, control.ClientRectangle, y);
                return;
            }
            if (parent.BackColor.A > 0)
            {
                graphics.Clear(parent.BackColor);
                return;
            }
            y += parent.Top;
        }
        graphics.Clear(Surface);
    }

    private sealed class SurfaceTable : TableLayoutPanel
    {
        private readonly Color sheen;
        private readonly Color rim;
        private readonly bool glass;

        public SurfaceTable(bool glass)
        {
            this.glass = glass;
            sheen = glass ? Color.FromArgb(49, 46, 64) : Color.FromArgb(32, 32, 41);
            rim = glass ? Color.FromArgb(94, 82, 105) : Color.FromArgb(56, 55, 69);
            BackColor = Color.Transparent;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void PaintChildBackground(Graphics graphics, Rectangle bounds, int y)
        {
            if (bounds.Width < 1 || bounds.Height < 1)
                return;
            int span = Math.Max(1, Height - BottomInset);
            using var brush = new LinearGradientBrush(bounds, Blend(sheen, Surface, Math.Clamp((float)y / span, 0, 1)),
                Blend(sheen, Surface, Math.Clamp((float)(y + bounds.Height) / span, 0, 1)), 90);
            graphics.FillRectangle(brush, bounds);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            var bounds = new Rectangle(1, 1, Width - 3, Height - BottomInset);
            int radius = LogicalToDeviceUnits(16);
            RoundFill(e.Graphics, new Rectangle(bounds.X, bounds.Y + 2, bounds.Width, bounds.Height), radius, Color.FromArgb(9, 9, 13),
                Color.FromArgb(9, 9, 13));
            RoundFill(e.Graphics, bounds, radius, sheen, Surface, rim);
        }

        private int BottomInset => LogicalToDeviceUnits(glass ? 4 : 14);
    }

    private sealed class PageTitle : Label
    {
        private readonly Font titleFont = new("Segoe UI Semibold", 24);
        private float progress = 1;

        public PageTitle(string title)
        {
            Text = title;
            Font = titleFont;
            Dock = DockStyle.Top;
            Height = 58;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void Reveal(float value)
        {
            progress = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var bounds = ClientRectangle;
            bounds.Offset(LogicalToDeviceUnits(1) + (int)(LogicalToDeviceUnits(8) * (1 - progress)), 0);
            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, Blend(Muted, TextColor, progress),
                PaintText | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                titleFont.Dispose();
            base.Dispose(disposing);
        }
    }

    private class RoundedButton : Button
    {
        protected bool Hovered { get; private set; }

        public RoundedButton()
        {
            FlatStyle = FlatStyle.Flat;
            BackColor = Color.Transparent;
            SetStyle(PaintControl, true);
        }

        protected Rectangle ButtonBounds => new(1, 1, Width - 3, Height - 3);
        protected Color FrameColor => Focused && ShowFocusCues ? Highlight : Border;

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintControlBackground(this, e.Graphics);
            var face = BackColor.A == 0 ? Field : BackColor;
            if (Hovered && Enabled)
                face = Blend(face, TextColor, Capture ? 0.15f : 0.08f);
            RoundFill(e.Graphics, ButtonBounds, LogicalToDeviceUnits(8), face, Blend(face, Canvas, 0.15f), FrameColor);
            var text = Rectangle.FromLTRB(Padding.Left, 0, Width - Padding.Right, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, text, Enabled ? ForeColor : Muted,
                PaintText | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hovered = false; Invalidate(); }
    }

    private sealed class NavigationButton(char glyph) : RoundedButton
    {
        private readonly Font glyphFont = new("Segoe MDL2 Assets", 11);
        private float selection;

        public void Select(float value)
        {
            selection = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintControlBackground(this, e.Graphics);
            var bounds = ButtonBounds;
            int radius = LogicalToDeviceUnits(11);
            if (selection > 0 || Hovered)
            {
                Color surface = Blend(Field, Selected, selection);
                Color rim = Blend(Border, Color.FromArgb(138, 76, 104), selection);
                RoundFill(e.Graphics, bounds, radius, Blend(surface, TextColor, 0.08f), surface, rim);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3), TextColor, Surface);

            int iconSize = LogicalToDeviceUnits(25);
            var icon = new Rectangle(LogicalToDeviceUnits(8), (Height - iconSize) / 2, iconSize, iconSize);
            var iconPlate = Blend(Field, Color.FromArgb(106, 58, 80), selection);
            RoundFill(e.Graphics, icon, LogicalToDeviceUnits(7), Blend(iconPlate, TextColor, 0.06f), iconPlate);
            TextRenderer.DrawText(e.Graphics, glyph.ToString(), glyphFont, icon, Blend(Muted, Highlight, selection),
                PaintText | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var textBounds = Rectangle.FromLTRB(LogicalToDeviceUnits(41), 0, Width - LogicalToDeviceUnits(7), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Blend(Muted, TextColor, selection),
                PaintText | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                glyphFont.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class ColorButton : RoundedButton
    {
        private Color swatch;

        public void SetSwatch(Color value)
        {
            swatch = value;
            Invalidate();
        }

        public ColorButton()
        {
            ForeColor = TextColor;
            MinimumSize = new Size(0, 28);
            TextAlign = ContentAlignment.MiddleLeft;
            Padding = new Padding(34, 0, 3, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int size = LogicalToDeviceUnits(14);
            var chip = new Rectangle(LogicalToDeviceUnits(10), (Height - size) / 2, size, size);
            RoundFill(e.Graphics, chip, LogicalToDeviceUnits(4), swatch, swatch, Blend(swatch, TextColor, 0.35f));
        }
    }

    private sealed class Toggle : CheckBox
    {
        public Toggle()
        {
            FlatStyle = FlatStyle.Flat;
            BackColor = Color.Transparent;
            SetStyle(PaintControl, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintControlBackground(this, e.Graphics);
            int pad = LogicalToDeviceUnits(4);
            int width = LogicalToDeviceUnits(36);
            int height = LogicalToDeviceUnits(19);
            var track = new Rectangle(Width - width - pad, (Height - height) / 2, width, height);
            var color = Checked ? Selected : Field;
            RoundFill(e.Graphics, track, height / 2, color, color, Checked ? Highlight : Border);
            int size = height - 2 * pad;
            var thumb = new Rectangle(Checked ? track.Right - size - pad : track.Left + pad, track.Top + pad, size, size);
            RoundFill(e.Graphics, thumb, size / 2, Checked ? Highlight : Muted, Checked ? Highlight : Muted);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(pad, 0, track.Left - 2 * pad, Height), Muted,
                PaintText | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), TextColor, Surface);
        }
    }

    private sealed partial class PercentSlider : TrackBar
    {
        public PercentSlider()
        {
            AutoSize = false;
            Minimum = 0;
            Maximum = 100;
            TickStyle = TickStyle.None;
            SetStyle(PaintControl, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintControlBackground(this, e.Graphics);
            const int getThumb = 0x0419; // TBM_GETTHUMBRECT uses the same position as native mouse hit-testing.
            SendMessage(Handle, getThumb, 0, out var thumb);
            int x = (thumb.Left + thumb.Right) / 2;
            int y = (thumb.Top + thumb.Bottom) / 2;
            int radius = LogicalToDeviceUnits(5);
            int barHeight = LogicalToDeviceUnits(4);
            var bar = new Rectangle(radius, y - barHeight / 2, Width - 2 * radius, barHeight);
            RoundFill(e.Graphics, bar, barHeight / 2, Border, Border);
            RoundFill(e.Graphics, bar with { Width = Math.Max(0, x - radius) }, barHeight / 2, Highlight, Highlight);
            RoundFill(e.Graphics, new Rectangle(x - radius, y - radius, 2 * radius, 2 * radius), radius, Highlight, Highlight);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), TextColor, Surface);
        }

        protected override void OnValueChanged(EventArgs e)
        {
            base.OnValueChanged(e);
            Invalidate();
        }

        public override Size GetPreferredSize(Size proposedSize) => LogicalToDeviceUnits(new Size(48, 24));

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
        private static partial nint SendMessage(nint handle, int message, nint wParam, out NativeRect bounds);
    }
}
