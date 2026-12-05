namespace CrimsonEye;

internal sealed class EyeScene
{
    private readonly EyeMotion eye = new();
    private readonly TearMotion tears = new();
    private readonly Random random = new();
    private double? nextGlitch;
    private double lastGlitch = -10;

    public Frame Update(double now, Point? cursor, Rectangle area, EyeOptions options, VisualStyle style,
        Rectangle? monitor = null)
    {
        var frame = eye.Update(now, cursor, area, options, monitor);
        if (nextGlitch is null)
            nextGlitch = now + GlitchDelay();
        if (now >= nextGlitch)
        {
            lastGlitch = now;
            nextGlitch = now + GlitchDelay();
        }
        float burst = (float)Math.Clamp(1 - (now - lastGlitch) / 0.36, 0, 1);
        style.Apply(ref frame, options.ReducedMotion, burst);
        tears.Update(now, style.Tears ?? new TearOptions(), options.ReducedMotion, ref frame);
        return frame;
    }

    private double GlitchDelay() => 14 + random.NextDouble() * 26;
}
