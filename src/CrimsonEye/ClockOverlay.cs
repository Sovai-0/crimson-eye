using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Numerics;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CrimsonEye;

internal enum ClockFace { Minimal, Tiles, Dial }
internal enum ClockFont { Light, Bold, Mono, Serif }
internal enum ClockAnimation { None, Fade, Slide }

internal sealed record ClockOptions(bool Enabled = false, ClockFace Face = ClockFace.Minimal,
    ClockFont Font = ClockFont.Light, ClockAnimation Animation = ClockAnimation.Slide,
    bool Seconds = true, bool Weekday = true, bool Date = true, int X = 50, int Y = 6, int Scale = 100)
{
    public ClockOptions Validated() => this with
    {
        X = Math.Clamp(X, 0, 100), Y = Math.Clamp(Y, 0, 100), Scale = Math.Clamp(Scale, 50, 200),
        Face = Enum.IsDefined(Face) ? Face : ClockFace.Minimal,
        Font = Enum.IsDefined(Font) ? Font : ClockFont.Light,
        Animation = Enum.IsDefined(Animation) ? Animation : ClockAnimation.None
    };

    public Rectangle Bounds(Size area)
    {
        float scale = Math.Min(area.Width / 1920f, area.Height / 1080f) * Scale / 100f;
        int width = Math.Clamp((int)Math.Round((Face == ClockFace.Dial ? 516 : 396) * scale), 1, area.Width);
        int height = Math.Clamp((int)Math.Round(128 * scale), 1, area.Height);
        return new Rectangle((int)Math.Round((area.Width - width) * X / 100d),
            (int)Math.Round((area.Height - height) * Y / 100d), width, height);
    }

    public string Calendar(DateTime time)
    {
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        string day = Weekday ? time.ToString("dddd", culture) : "";
        string date = Date ? time.ToString("d MMMM yyyy", culture) : "";
        return (Weekday && Date ? day + "  ·  " + date : day + date).ToUpper(culture);
    }
}

internal sealed class ClockOverlay(ID3D11Device device) : IDisposable
{
    private ClockOptions? last;
    private Size size;
    private DateTime stamp;
    private int changeStart;
    public ID3D11ShaderResourceView Current { get; private set; } = null!;
    public ID3D11ShaderResourceView? Previous { get; private set; }

    public void Prepare(ref Frame frame, Rectangle area, ClockOptions options, bool reduced, DateTime now)
    {
        var bounds = options.Bounds(area.Size);
        bounds.Offset(area.Location);
        long unit = options.Seconds ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute;
        var tick = new DateTime(now.Ticks / unit * unit);
        bool rebuild = last is null || size != bounds.Size || last.Face != options.Face ||
            last.Font != options.Font || last.Date != options.Date || last.Weekday != options.Weekday ||
            last.Seconds != options.Seconds || last.Animation != options.Animation;
        if (rebuild || tick != stamp)
        {
            var next = CreateView(bounds.Size, options, tick);
            Previous?.Dispose();
            Previous = null;
            if (!rebuild && tick.Ticks - stamp.Ticks == unit && !reduced && options.Animation != ClockAnimation.None)
                Previous = Current;
            else
                Current?.Dispose();
            Current = next;
            // Keep unchanged groups stationary during the rollover.
            int start = options.Face == ClockFace.Dial ? 120 : 0;
            int group = stamp.Hour != tick.Hour ? 0 : stamp.Minute != tick.Minute ? 1 : 2;
            changeStart = (int)((start + 198 - (options.Seconds ? 180 : 120) + group * 120) * bounds.Height / 128f);
            size = bounds.Size;
            last = options;
            stamp = tick;
        }
        float progress = Math.Clamp((float)(now - tick).TotalMilliseconds / 285, 0, 1);
        if (Previous != null && (progress >= 1 || reduced))
        {
            Previous.Dispose();
            Previous = null;
        }
        frame.ClockBounds = new Vector4(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        frame.ClockMotion = new Vector4(Previous == null ? 0 : (int)options.Animation,
            1 - MathF.Pow(1 - progress, 3), changeStart, options.Date || options.Weekday ? 0.72f : 1);
    }

    private ID3D11ShaderResourceView CreateView(Size pixels, ClockOptions options, DateTime time)
    {
        using var image = new Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(image))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.ScaleTransform(pixels.Width / (options.Face == ClockFace.Dial ? 516f : 396f), pixels.Height / 128f);
            Paint(graphics, options, time);
        }
        var data = image.LockBits(new Rectangle(Point.Empty, pixels), ImageLockMode.ReadOnly, image.PixelFormat);
        try
        {
            using var texture = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,
                (uint)pixels.Width, (uint)pixels.Height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable),
                new SubresourceData(data.Scan0, (uint)data.Stride, (uint)(data.Stride * pixels.Height)));
            return device.CreateShaderResourceView(texture);
        }
        finally { image.UnlockBits(data); }
    }

    private static void Paint(Graphics g, ClockOptions options, DateTime time)
    {
        using var accent = new SolidBrush(Color.FromArgb(255, 105, 133));
        using var panel = new SolidBrush(Color.FromArgb(208, 17, 17, 24));
        using var edge = new Pen(Color.FromArgb(88, 232, 228, 245), 1.3f);
        if (options.Face == ClockFace.Dial)
        {
            DrawDial(g, time, options.Seconds, panel, edge, accent);
            g.TranslateTransform(120, 0);
        }

        var family = options.Font switch
        {
            ClockFont.Bold => "Segoe UI", ClockFont.Mono => "Consolas",
            ClockFont.Serif => "Georgia", _ => "Segoe UI Light"
        };
        using var digits = new Font(family, 76, options.Font == ClockFont.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var caption = new Font("Segoe UI Semibold", 17, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var shadow = new SolidBrush(Color.FromArgb(210, 0, 0, 0));
        string calendar = options.Calendar(time);
        int y = calendar.Length > 0 ? 48 : 64;
        int count = options.Seconds ? 3 : 2;
        for (int i = 0; i < count; i++)
        {
            int x = 198 + 120 * i - (count - 1) * 60;
            if (options.Face == ClockFace.Tiles)
            {
                using var tile = new GraphicsPath();
                tile.AddRoundedRectangle(new Rectangle(x - 55, y - 42, 110, 84), new Size(14, 14));
                g.FillPath(panel, tile);
                g.DrawPath(edge, tile);
            }
            else if (i > 0)
            {
                g.FillEllipse(accent, x - 64, y - 13, 8, 8);
                g.FillEllipse(accent, x - 64, y + 9, 8, 8);
            }
            int pair = i == 0 ? time.Hour : i == 1 ? time.Minute : time.Second;
            string label = pair.ToString("D2", CultureInfo.InvariantCulture);
            g.DrawString(label, digits, shadow, x + 1, y + 2, center);
            g.DrawString(label, digits, i == 2 ? accent : Brushes.White, x, y, center);
        }
        if (calendar.Length > 0)
        {
            g.DrawString(calendar, caption, shadow, 199, 111, center);
            g.DrawString(calendar, caption, Brushes.WhiteSmoke, 198, 109, center);
        }
    }

    private static void DrawDial(Graphics g, DateTime time, bool seconds, Brush panel, Pen edge, Brush accent)
    {
        var state = g.Save();
        g.TranslateTransform(62, 64);
        g.FillEllipse(panel, -57, -57, 114, 114);
        g.DrawEllipse(edge, -57, -57, 114, 114);
        for (int i = 0; i < 60; i++)
        {
            g.FillRectangle(i % 5 == 0 ? Brushes.White : Brushes.Gray, -1, -50, 2, i % 5 == 0 ? 7 : 2);
            g.RotateTransform(6);
        }
        void Hand(double degrees, int length, int width, Brush brush)
        {
            var origin = g.Save();
            g.RotateTransform((float)degrees);
            g.FillRectangle(brush, -width / 2f, -length, width, length + 5);
            g.Restore(origin);
        }
        Hand(time.TimeOfDay.TotalHours * 30, 25, 5, Brushes.White);
        Hand(time.TimeOfDay.TotalMinutes * 6, 38, 3, Brushes.White);
        if (seconds)
            Hand(time.Second * 6, 44, 2, accent);
        g.FillEllipse(accent, -4, -4, 8, 8);
        g.Restore(state);
    }

    public void Dispose()
    {
        Current?.Dispose();
        Previous?.Dispose();
    }
}
