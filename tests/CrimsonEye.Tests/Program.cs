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

var tracking = new EyeOptions(Pupil: 0.56f, AutoBlink: false, MicroMovements: false);
var moved = new Point(-400, 300);
var trackingScene = new EyeScene();
var crimson = VisualStyle.Presets[0];
var neutral = trackingScene.Update(0, center, area, tracking, crimson);
var flick = trackingScene.Update(1 / 30.0, moved, area, tracking, crimson);
var narrowed = trackingScene.Update(0.13, moved, area, tracking, crimson);
Frame recovered = default;
for (var tick = 5; tick <= 45; tick++)
    recovered = trackingScene.Update(tick / 30.0, moved, area, tracking, crimson);
Check(flick.Eye.X > 0 && flick.Pupil.X > 0, "pupil leads the iris on a mouse flick");
Check(narrowed.Eye.W < neutral.Eye.W - 0.22f, "fast mouse movement visibly constricts the pupil");
Check(recovered.Eye.W > neutral.Eye.W - 0.04f, "pupil returns to normal after the flick");
Check(flick.Fx.Z == 0 && narrowed.Fx.Z == 0, "mouse flick does not trigger a glitch");

var micro = new EyeMotion(new Random(4));
Frame stillA = micro.Update(0, center, area, tracking with { MicroMovements = true });
Frame stillB = micro.Update(0.14, center, area, tracking with { MicroMovements = true });
Check(stillA.Pupil == Vector4.Zero && stillB.Pupil == Vector4.Zero, "stationary pupil does not jitter");
var withoutTremor = new EyeMotion(new Random(4));
withoutTremor.Update(0.14, center, area, tracking);
micro.Update(0.17, moved, area, tracking with { MicroMovements = true });
withoutTremor.Update(0.17, moved, area, tracking);
var trembling = micro.Update(0.24, moved, area, tracking with { MicroMovements = true });
var smooth = withoutTremor.Update(0.24, moved, area, tracking);
float tremorOffset = Vector4.Distance(trembling.Pupil, smooth.Pupil);
Check(tremorOffset is > 0 and < 0.008f, "subtle pupil jitter only during the flick response");
trembling = micro.Update(1.17, moved, area, tracking with { MicroMovements = true });
smooth = withoutTremor.Update(1.17, moved, area, tracking);
Check(trembling.Pupil != smooth.Pupil, "pupil jitter is still present one second after the flick");
trembling = micro.Update(1.27, moved, area, tracking with { MicroMovements = true });
smooth = withoutTremor.Update(1.27, moved, area, tracking);
Check(trembling.Pupil == smooth.Pupil, "pupil jitter fades after the flick");

foreach (int fps in new[] { 30, 60 })
{
    var ordinary = new EyeMotion(new Random(4));
    ordinary.Update(0, center, area, tracking);
    var normal = ordinary.Update(1.0 / fps, center + new Size(1800 / fps, 0), area, tracking);
    Check(normal.Eye.X > 0 && ordinary.State == LidState.Open &&
        MathF.Abs(normal.Eye.W - tracking.Pupil) < 0.008f, $"ordinary cursor movement still tracks at {fps} FPS");
}

var sustained = new EyeMotion(new Random(4));
sustained.Update(0, center, area, tracking);
Frame travel = default;
for (int tick = 1; tick <= 40; tick++)
    travel = sustained.Update(tick / 30.0, center + new Size(tick * 95, 0), area, tracking);
Check(sustained.State == LidState.Open && travel.Eye.W > tracking.Pupil - 0.04f, "one reaction per sustained swipe");

var resumed = new EyeMotion(new Random(4));
resumed.Update(0, center, area, tracking);
var resumedFrame = resumed.Update(3, moved, area, tracking);
Check(resumed.State == LidState.Open && MathF.Abs(resumedFrame.Eye.W - tracking.Pupil) < 0.008f,
    "cursor movement while rendering is paused does not count as a flick");

var reduced = new EyeMotion(new Random(4));
reduced.Update(0, center, area, tracking with { ReducedMotion = true, MicroMovements = true });
var relaxed = reduced.Update(1 / 30.0, moved, area, tracking with { ReducedMotion = true, MicroMovements = true });
Check(relaxed.Pupil == Vector4.Zero && MathF.Abs(relaxed.Eye.W - tracking.Pupil) < 0.001f,
    "reduced motion suppresses pupil jitter and contraction");

var surprise = new EyeMotion(new Random(4));
var sleeping = tracking with { IdleSeconds = 5 };
for (int tick = 0; tick <= 210; tick++)
    surprise.Update(tick / 30.0, center, area, sleeping);
Check(surprise.State == LidState.Closed, "eye sleeps before the surprise wake-up");
surprise.Update(211 / 30.0, moved, area, sleeping);
var startled = surprise.Update(215 / 30.0, moved, area, sleeping);
Check(startled.Pupil.Z > 0.9f && startled.Eye.Z > 0.95f && startled.Eye.W > tracking.Pupil + 0.18f,
    "a flick after stillness wakes the eye wide open with a larger pupil");
for (int tick = 216; tick <= 240; tick++)
    startled = surprise.Update(tick / 30.0, moved, area, sleeping);
Check(startled.Pupil.Z < 0.07f, "surprise settles after half a second");

var anger = new EyeMotion(new Random(4));
anger.Update(0, center, area, tracking);
anger.Update(0.03, moved, area, tracking);
anger.Update(0.48, moved, area, tracking);
var secondFlick = anger.Update(0.51, center, area, tracking);
Check(secondFlick.Pupil.W == 0, "two flicks keep the regular reaction");
anger.Update(0.98, center, area, tracking);
anger.Update(1.01, moved, area, tracking);
var scowl = anger.Update(1.16, moved, area, tracking);
Check(scowl.Pupil.W > 0.94f && scowl.Eye.W < tracking.Pupil * 0.45f &&
    MathF.Abs(scowl.Eye.X - EyeMotion.GazeTarget(moved, area).X) < 0.02f,
    "three separate flicks trigger the scowl while tracking the cursor");
scowl = anger.Update(2.98, moved, area, tracking);
Check(scowl.Pupil.W > 0.99f, "anger holds for two seconds");
for (int tick = 91; tick <= 110; tick++)
    scowl = anger.Update(tick / 30.0, moved, area, tracking);
Check(scowl.Pupil.W < 0.02f, "anger fades after two seconds");

var slowFlicks = new EyeMotion(new Random(4));
slowFlicks.Update(0, center, area, tracking);
for (int index = 0; index < 3; index++)
{
    var from = index == 1 ? moved : center;
    var to = index == 1 ? center : moved;
    slowFlicks.Update(index * 1.1 + 0.01, from, area, tracking);
    Check(slowFlicks.Update(index * 1.1 + 0.04, to, area, tracking).Pupil.W == 0,
        "flicks spaced outside the two-second window do not trigger anger");
}

var stare = new EyeMotion(new Random(4));
var active = tracking with { AutoBlink = true, MicroMovements = true, IdleSeconds = 0 };
stare.Update(0, moved, area, active);
var waiting = stare.Update(90, moved, area, active);
Check(waiting.Eye.X > 0.10f, "a stationary mouse does not trigger a stare when the timer is ready");
var continued = moved + new Size(10, 0);
double stareStart = 90 + 1 / 30.0;
stare.Update(stareStart, continued, area, active);
for (int tick = 1; tick < 150; tick++)
{
    var glance = stare.Update(stareStart + tick / 30.0, tick < 65 ? continued : center - new Size(220, 190), area, active);
    if (tick >= 7)
        Check(MathF.Abs(glance.Eye.X) < 0.001f && MathF.Abs(glance.Eye.Y) < 0.001f &&
            glance.Eye.Z > 0.99f && glance.Eye.W < tracking.Pupil * 0.25f && glance.Pupil == Vector4.Zero,
            "direct stare holds with a small centered pupil while the mouse moves");
}
var following = stare.Update(stareStart + 5, center - new Size(220, 190), area, active);
Check(following.Eye.X < -0.025f, "cursor tracking resumes after five seconds");
following = stare.Update(stareStart + 5.03, center - new Size(210, 190), area, active);
Check(following.Eye.X < -0.05f, "ordinary movement cannot immediately trigger another stare");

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
Console.WriteLine("Eye animation, pupil tracking, tear, preset and configuration checks passed.");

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
