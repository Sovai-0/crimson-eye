using System.Globalization;

namespace CrimsonEye;

internal sealed partial class SettingsWindow
{
    private sealed class TintDialog : Form
    {
        private readonly TextBox hex = new()
        {
            Width = 96, MaxLength = 7, AccessibleName = "HEX", BackColor = Field, ForeColor = TextColor
        };

        public int? Rgb { get; private set; }

        public TintDialog(string title, Color initial, bool custom)
        {
            Text = title;
            WindowTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = MinimizeBox = MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(400, 168);
            BackColor = Surface;
            ForeColor = TextColor;

            var content = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(13)
            };
            var swatches = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
            foreach (int rgb in new[] { 0xD02931, 0xFF764A, 0xFFD45C, 0x55D978, 0x40D8DB, 0x2895FF, 0xA347FF, 0xFF67A8, 0xF0F2F7 })
            {
                var swatch = FlatButton("", field: true);
                swatch.AutoSize = false;
                swatch.Size = new Size(31, 28);
                swatch.AccessibleName = $"#{rgb:X6}";
                swatch.Click += (_, _) => hex.Text = $"#{rgb:X6}";
                PaintButton(swatch, Color.FromArgb(unchecked((int)0xFF000000) | rgb));
                swatches.Controls.Add(swatch);
            }

            var input = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var sample = new Panel { Size = new Size(31, 26), Margin = new Padding(3, 3, 6, 3), BorderStyle = BorderStyle.FixedSingle };
            var label = new Label { Text = "HEX", AutoSize = true, Margin = new Padding(4, 7, 4, 3) };
            hex.Margin = new Padding(3, 5, 4, 3);
            var more = ActionButton("Палитра Windows…", () =>
            {
                using var dialog = new ColorDialog { Color = sample.BackColor, FullOpen = true, AnyColor = true, SolidColorOnly = true };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    hex.Text = $"#{dialog.Color.ToArgb() & 0xFFFFFF:X6}";
            });
            input.Controls.AddRange([sample, label, hex, more]);

            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 9, 0, 0) };
            var save = ActionButton("Применить", () => DialogResult = DialogResult.OK);
            var reset = ActionButton("По пресету", () => { Rgb = null; DialogResult = DialogResult.OK; });
            reset.Enabled = custom;
            var cancel = FlatButton("Отмена");
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange([save, reset, cancel]);
            content.Controls.AddRange([swatches, input, actions]);
            Controls.Add(content);
            AcceptButton = save;
            CancelButton = cancel;

            hex.TextChanged += (_, _) =>
            {
                string value = hex.Text.TrimStart('#');
                int rgb = 0;
                save.Enabled = value.Length == 6 && int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
                if (save.Enabled)
                {
                    Rgb = rgb;
                    sample.BackColor = Color.FromArgb(unchecked((int)0xFF000000) | Rgb.Value);
                }
            };
            hex.Text = $"#{initial.ToArgb() & 0xFFFFFF:X6}";
            ActiveControl = hex;
            hex.SelectAll();
        }
    }
}
