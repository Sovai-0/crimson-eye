using System.Drawing;
using System.Numerics;
using CrimsonEye;

var area = new Rectangle(-1600, -300, 1600, 900);
var center = new Point(-800, 150);
Check(EyeMotion.GazeTarget(center, area) == Vector2.Zero, "center and negative coordinates");
var far = EyeMotion.GazeTarget(new Point(50000, -30000), area);
Check(far.X > 0 && far.Y > 0 && far.X <= 0.2851f && far.Y <= 0.1671f, "global gaze limit");
var options = new EyeOptions(IdleSeconds: 1, AutoBlink: false, MicroMovements: false);
var motion = new EyeMotion(new Random(3));
var frame = motion.Update(0, center, area, options);
for (int tick = 1; tick <= 150; tick++)
    frame = motion.Update(tick / 60.0, center, area, options);
Check(motion.State == LidState.Closed && frame.Eye.Z < 0.01f, "falls asleep");
for (int tick = 151; tick <= 200; tick++)
    frame = motion.Update(tick / 60.0, new Point(-720, 170), area, options);
Check(motion.State == LidState.Open && frame.Eye.Z > 0.99f, "wakes on movement");
Check(MathF.Abs(GazeAfter(30) - GazeAfter(144)) < 0.002f, "gaze damping independent of frame rate");

motion = new EyeMotion(new Random(3));
bool blinked = false;
for (int tick = 0; tick <= 1000; tick++)
{
    frame = motion.Update(tick / 120.0, center, area, new EyeOptions());
    if (motion.State == LidState.Blinking)
        blinked = true;
    Check(frame.Eye.Z is >= 0 and <= 1 && frame.Eye.W is >= 0 and <= 1, "animation remains bounded");
}
Check(blinked, "blink scheduled");
var tears = new TearMotion(new Random(1));
var tearOptions = new TearOptions();
tears.Cue(0);
var dry = Frame.Initial(0);
tears.Update(0, tearOptions, false, ref dry);
var wet = Frame.Initial(0.7f);
tears.Update(0.7, tearOptions with { Enabled = false }, false, ref wet);
Check(wet.Drops[0].Y > 0 && wet.Drops[0].Z > 0, "active drops continue when spawning stops");
var faded = Frame.Initial(2.5f);
tears.Update(2.5, tearOptions with { Enabled = false }, false, ref faded);
Check(faded.Drops[0] == Vector4.Zero, "drops expire");
Check(VisualStyle.Presets.Length == 6 && VisualStyle.Presets.All(preset => preset.Ascii), "all presets load");
var folder = Path.Combine(Path.GetTempPath(), "CrimsonEye.Tests." + Guid.NewGuid().ToString("N"));
var store = new SettingsStore(folder);
try
{
    Check(store.Load().Eye.IdleSeconds == 120, "missing configuration falls back to defaults");
    var saved = new AppSettings { Style = VisualStyle.Presets[4], Window = new WindowOptions(Fps: 200) };
    store.Save(saved);
    var loaded = store.Load();
    Check(loaded.Style.Palette == Palette.Blood && loaded.Window.Fps == 144, "settings round trip and clamp");
    File.WriteAllText(store.FilePath, "{missing");
    Check(store.Load().Style.Palette == Palette.Crimson, "broken JSON falls back to defaults");
}
finally
{
    if (File.Exists(store.FilePath))
        File.Delete(store.FilePath);
    if (Directory.Exists(folder))
        Directory.Delete(folder);
}
Console.WriteLine("Eye animation, tear, preset and configuration checks passed.");

void Check(bool passed, string name)
{
    if (!passed)
        throw new Exception($"Check failed: {name}");
}

float GazeAfter(int fps)
{
    var eye = new EyeMotion(new Random(3));
    eye.Update(0, center, area, options with { ReducedMotion = true });
    Frame result = default;
    for (int tick = 1; tick <= fps; tick++)
        result = eye.Update(tick / (double)fps, new Point(-690, 150), area, options with { ReducedMotion = true });
    return result.Eye.X;
}
