using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrimsonEye;

internal enum Palette { Crimson, Glitch, Matrix, Monochrome, Blood, Cyber }
internal enum EyeShape { Classic, Round, Narrow, Cat, ClassicCatPupil }
internal enum BackgroundStyle { Classic, Black, Stars, Grid }

internal sealed record Effects(float Crt = 0.18f, float Bloom = 0.22f, float Glitch = 0.16f,
    float Aberration = 0.10f, float Noise = 0.26f, float Vignette = 0.23f, float Flicker = 0.05f,
    float Curvature = 0);

internal sealed record TearOptions(bool Enabled = true, bool Red = false, float Intensity = 0.38f,
    int Interval = 60, float Speed = 0.45f, float Duration = 0.45f);

internal sealed record VisualStyle(string Name = "Crimson", Palette Palette = Palette.Crimson,
    float Density = 0.76f, float Brightness = 0.55f, float Contrast = 0.49f, float Saturation = 0.55f,
    bool Ascii = true, Effects? Effects = null, TearOptions? Tears = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AccentRgb = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] EyeShape Shape = EyeShape.Classic,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] BackgroundStyle Background = BackgroundStyle.Classic,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EyeRgb = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? BackgroundRgb = null)
{
    public const int MaxPresetNameLength = 48;

    public static readonly VisualStyle[] Presets = Enum.GetNames<Palette>().Select(name =>
    {
        using var file = Renderer.Asset($"Presets.{name}.json");
        return JsonSerializer.Deserialize<VisualStyle>(file, Json) ??
            throw new InvalidOperationException($"Не удалось прочитать пресет {name}.");
    }).ToArray();

    public static JsonSerializerOptions Json => new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public void Apply(ref Frame frame, bool reducedMotion, float glitch)
    {
        var effects = Effects ?? new Effects();
        var tears = Tears ?? new TearOptions();
        frame.View.W = Density;
        frame.Ascii = new Vector4(Ascii ? 1 : 0, Brightness, Contrast, Saturation);
        frame.Fx = new Vector4(effects.Crt, effects.Bloom, reducedMotion ? 0 : glitch * effects.Glitch, effects.Aberration);
        frame.FxMore = new Vector4(effects.Noise, effects.Vignette, reducedMotion ? 0 : effects.Flicker, effects.Curvature);
        frame.Style = new Vector4((int)Palette, tears.Intensity, tears.Red ? 1 : 0, 0);
        frame.Pupil.Z = (int)Shape;
        frame.EyeTint = Tint(EyeRgb);
        frame.BackgroundTint = Tint(BackgroundRgb);
        frame.BackgroundTint.W += 2 * (int)Background;
    }

    private static Vector4 Tint(int? color) => color is int rgb
        ? new Vector4((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1)
        : Vector4.Zero;
}
