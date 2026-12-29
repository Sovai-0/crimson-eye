using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrimsonEye;

internal enum WindowMode { Windowed, Borderless, Fullscreen }

internal sealed record Placement(int X, int Y, int Width, int Height)
{
    public Rectangle ToRectangle() => new(X, Y, Width, Height);
    public static Placement FromRectangle(Rectangle bounds) => new(bounds.X, bounds.Y, bounds.Width, bounds.Height);

    public Placement Validated() => new(Math.Clamp(X, -65536, 65536), Math.Clamp(Y, -65536, 65536),
        Math.Clamp(Width, 320, 8192), Math.Clamp(Height, 240, 8192));
}

internal sealed record WindowOptions(WindowMode Mode = WindowMode.Windowed, bool AlwaysOnTop = false,
    int Fps = 60, bool ShowFps = false, Placement? Placement = null);

internal sealed record WallpaperOptions(string? Monitor = null, int Fps = 30, bool AutoStart = false);

internal sealed record AppSettings
{
    public EyeOptions Eye { get; init; } = new();
    public VisualStyle Style { get; init; } = VisualStyle.Presets[0];
    public VisualStyle[] SavedPresets { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VisualStyle? CustomPreset { get; init; }
    public WindowOptions Window { get; init; } = new();
    public WallpaperOptions Wallpaper { get; init; } = new();
    public ClockOptions Clock { get; init; } = new();

    public AppSettings Validated()
    {
        var eye = Eye ?? new EyeOptions();
        var window = Window ?? new WindowOptions();
        var wallpaper = Wallpaper ?? new WallpaperOptions();
        IEnumerable<VisualStyle> saved = (SavedPresets ?? []).OfType<VisualStyle>();
        if (CustomPreset is not null)
            saved = saved.Append(CustomPreset with { Name = "Свой пресет" });
        return this with
        {
            Eye = eye with { Pupil = Unit(eye.Pupil, 0.4f), GazeSpeed = Unit(eye.GazeSpeed, 0.7f),
                IdleSeconds = eye.IdleSeconds <= 0 ? 0 : Math.Clamp(eye.IdleSeconds, 1, 3600),
                StareTremorStrength = Math.Clamp(eye.StareTremorStrength, 0, EyeOptions.MaxStareTremorStrength),
                StareTremorFrequency = Math.Clamp(eye.StareTremorFrequency, 1, EyeOptions.MaxStareTremorFrequency) },
            Style = NormalizeStyle(Style ?? VisualStyle.Presets[0]),
            Clock = (Clock ?? new ClockOptions()).Validated(),
            SavedPresets = saved.Select(NormalizeStyle)
                .Where(style => !VisualStyle.Presets.Any(builtIn => builtIn.Name.Equals(style.Name, StringComparison.OrdinalIgnoreCase)))
                .DistinctBy(style => style.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            CustomPreset = null,
            Window = window with { Fps = Math.Clamp(window.Fps, 30, 144),
                Mode = Enum.IsDefined(window.Mode) ? window.Mode : WindowMode.Windowed,
                Placement = window.Placement?.Validated() },
            Wallpaper = wallpaper with { Fps = Math.Clamp(wallpaper.Fps, 30, 60) }
        };
    }

    private static VisualStyle NormalizeStyle(VisualStyle style)
    {
        var effects = style.Effects ?? new Effects();
        var tears = style.Tears ?? new TearOptions();
        string name = string.IsNullOrWhiteSpace(style.Name) ? "Crimson" : style.Name.Trim();
        return style with
        {
            Name = name[..Math.Min(name.Length, VisualStyle.MaxPresetNameLength)],
            Palette = Enum.IsDefined(style.Palette) ? style.Palette : Palette.Crimson,
            Shape = Enum.IsDefined(style.Shape) ? style.Shape : EyeShape.Classic,
            Background = Enum.IsDefined(style.Background) ? style.Background : BackgroundStyle.Classic,
            EyeRgb = ValidRgb(style.EyeRgb ?? style.AccentRgb),
            BackgroundRgb = ValidRgb(style.BackgroundRgb ?? style.AccentRgb),
            AccentRgb = null,
            Density = Unit(style.Density, 0.76f), Brightness = Unit(style.Brightness, 0.55f),
            Contrast = Unit(style.Contrast, 0.49f), Saturation = Unit(style.Saturation, 0.55f),
            Effects = new Effects(Unit(effects.Crt), Unit(effects.Bloom), Unit(effects.Glitch),
                Unit(effects.Aberration), Unit(effects.Noise), Unit(effects.Vignette), Unit(effects.Flicker), Unit(effects.Curvature)),
            Tears = tears with { Intensity = Unit(tears.Intensity, 0.38f), Interval = Math.Clamp(tears.Interval, 5, 600),
                Speed = Unit(tears.Speed, 0.45f), Duration = Unit(tears.Duration, 0.45f) }
        };
    }

    private static int? ValidRgb(int? rgb) => rgb is >= 0 and <= 0xFFFFFF ? rgb : null;
    private static float Unit(float value, float fallback = 0) => float.IsFinite(value) ? Math.Clamp(value, 0, 1) : fallback;
}

internal sealed class SettingsStore(string? directory = null)
{
    private static readonly JsonSerializerOptions Json = VisualStyle.Json;

    private string DirectoryPath { get; } = directory ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrimsonEye");
    public string FilePath => Path.Combine(DirectoryPath, "settings.json");

    public AppSettings Load()
    {
        try
        {
            using var file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<AppSettings>(file, Json)?.Validated() ?? new AppSettings().Validated();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings().Validated();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        string temp = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, settings, Json);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
