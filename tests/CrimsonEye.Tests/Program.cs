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

    var sweep = new EyeMotion(new Random(4));
    var pointer = center;
    sweep.Update(0, pointer, area, tracking);
    for (int tick = 1; tick <= 24; tick++)
    {
        int speed = Math.Min(3400, 900 + tick * 220);
        pointer.X += speed / fps;
        var gradual = sweep.Update(tick / (double)fps, pointer, area, tracking);
        Check(sweep.State == LidState.Open && gradual.Eye.W > tracking.Pupil - 0.005f,
            $"a smooth acceleration above the flick speed stays neutral at {fps} FPS");
    }

    var zigzag = new EyeMotion(new Random(4));
    pointer = center;
    zigzag.Update(0, pointer, area, tracking);
    int leg = fps / 6;
    int step = 3300 / fps;
    for (int tick = 1; tick <= leg * 3; tick++)
    {
        pointer.Offset(tick <= leg ? step : 0, tick <= leg ? 0 : tick <= 2 * leg ? step : -step);
        var turned = zigzag.Update(tick / (double)fps, pointer, area, tracking);
        Check(turned.Pupil.W == 0, $"fast turns in the middle of the monitor do not cause anger at {fps} FPS");
    }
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
var normalWake = new EyeMotion(new Random(4));
var sleeping = tracking with { IdleSeconds = 5, Pupil = 0.25f };
var reducedSleep = sleeping with { ReducedMotion = true };
for (int tick = 0; tick <= 210; tick++)
{
    surprise.Update(tick / 30.0, center, area, sleeping);
    normalWake.Update(tick / 30.0, center, area, reducedSleep);
}
Check(surprise.State == LidState.Closed, "eye sleeps before the surprise wake-up");
Frame startled = default;
for (int tick = 211; tick <= 215; tick++)
{
    startled = surprise.Update(tick / 30.0, moved, area, sleeping);
    var awake = normalWake.Update(tick / 30.0, moved, area, reducedSleep);
    Check(startled.Eye.Z == awake.Eye.Z && startled.Pupil.Z == 0 && startled.Pupil.W == 0,
        "surprise does not change the lid shape or opening");
}
Check(startled.Eye.W > 0.91f, "a flick after stillness dilates the pupil close to its maximum");
for (int tick = 216; tick <= 250; tick++)
    startled = surprise.Update(tick / 30.0, moved, area, sleeping);
Check(MathF.Abs(startled.Eye.W - sleeping.Pupil) < 0.04f, "pupil returns to normal after surprise");

var anger = new EyeMotion(new Random(4));
var viewport = new Rectangle(-1320, -110, 1040, 560);
var leftEdge = new Point(area.Left + 5, center.Y);
var topEdge = new Point(center.X, area.Top);
var rightEdge = new Point(area.Right - 1, center.Y);
var bottomEdge = new Point(center.X, area.Bottom - 1);
anger.Update(0, center, viewport, tracking, area);
anger.Update(0.15, leftEdge, viewport, tracking, area);
var twoEdges = anger.Update(0.90, topEdge, viewport, tracking, area);
Check(twoEdges.Pupil.W == 0, "two monitor sides do not cause anger");
anger.Update(2.14, rightEdge, viewport, tracking, area);
var scowl = anger.Update(2.29, rightEdge, viewport, tracking, area);
Check(scowl.Pupil.W > 0.94f && scowl.Eye.W < tracking.Pupil * 0.45f &&
    MathF.Abs(scowl.Eye.X - EyeMotion.GazeTarget(rightEdge, viewport).X) < 0.02f,
    "three monitor sides inside two seconds trigger the scowl while tracking the cursor");
scowl = anger.Update(4.12, rightEdge, viewport, tracking, area);
Check(scowl.Pupil.W > 0.99f, "anger holds for two seconds");
for (int tick = 125; tick <= 146; tick++)
    scowl = anger.Update(tick / 30.0, rightEdge, viewport, tracking, area);
Check(scowl.Pupil.W < 0.02f, "anger fades after two seconds");

var edges = new EyeMotion(new Random(4));
edges.Update(0, center, viewport, tracking, area);
edges.Update(0.15, new Point(area.Left, area.Top), viewport, tracking, area);
edges.Update(0.30, new Point(viewport.Left, center.Y), viewport, tracking, area);
edges.Update(0.45, rightEdge, viewport, tracking, area);
edges.Update(0.60, new Point(area.Right, center.Y), viewport, tracking, area);
edges.Update(0.75, rightEdge, viewport, tracking, area);
Check(edges.Update(0.90, bottomEdge, viewport, tracking, area).Pupil.W == 0,
    "corners, the window border, repeated sides and points outside the monitor do not add another side");
Check(edges.Update(1.05, leftEdge, viewport, tracking, area).Pupil.W > 0,
    "a third distinct side counts after invalid and repeated contacts");

var slowEdges = new EyeMotion(new Random(4));
slowEdges.Update(0, center, area, tracking);
slowEdges.Update(0.2, leftEdge, area, tracking);
slowEdges.Update(0.95, topEdge, area, tracking);
Check(slowEdges.Update(2.21, rightEdge, area, tracking).Pupil.W == 0, "the oldest edge contact expires after two seconds");
Check(slowEdges.Update(2.26, bottomEdge, area, tracking).Pupil.W > 0, "three recent contacts still count after an old one expires");

var reducedEdges = new EyeMotion(new Random(4));
reducedEdges.Update(0, center, area, reducedSleep);
reducedEdges.Update(0.2, leftEdge, area, reducedSleep);
reducedEdges.Update(0.4, topEdge, area, reducedSleep);
Check(reducedEdges.Update(0.6, rightEdge, area, reducedSleep).Pupil.W == 0,
    "reduced motion disables the monitor-edge reaction");

foreach (int fps in new[] { 30, 60 })
{
    var stare = new EyeMotion(new Random(4));
    var disabled = new EyeMotion(new Random(4));
    var active = tracking with { AutoBlink = true, MicroMovements = true, IdleSeconds = 0 };
    var disabledOptions = active with { DirectStare = false };
    Frame frameBeforeStare = default;
    Frame firstStare = default;
    for (int tick = 0; tick <= 6 * fps; tick++)
    {
        double now = tick / (double)fps;
        var slow = Orbit(now, 9);
        Check(stare.Update(now, slow, area, active).Eye.W > 0.5f, "slow motion does not build up to a stare");
    }
    for (int tick = 0; tick <= 5 * fps; tick++)
    {
        double now = 7 + tick / (double)fps;
        var cursor = Orbit(now, 250);
        var glance = stare.Update(now, cursor, area, active);
        var off = disabled.Update(now, cursor, area, disabledOptions);
        if (tick < 5 * fps)
        {
            Check(glance.Eye.W > 0.5f, "direct gaze waits for five seconds of brisk input");
            frameBeforeStare = glance;
        }
        else
            firstStare = glance;
        Check(off.Eye.W > 0.5f, "the direct-gaze toggle disables the reaction");
    }

    const double stareStart = 12;
    float smallestPupil = 1;
    float largestPupil = 0;
    float leftmostGaze = 1;
    float rightmostGaze = -1;
    float earlyTremor = 0;
    float lateTremor = 0;
    float lastTremor = 0;
    float lastGazeFraction = 1;
    int directionChanges = 0;
    int framesInTransit = 0;
    var frozenGaze = new Vector2(firstStare.Eye.X, firstStare.Eye.Y);
    Check(Vector2.Distance(frozenGaze, new Vector2(frameBeforeStare.Eye.X, frameBeforeStare.Eye.Y)) < 0.005f,
        "the gaze freezes where it was looking");
    var otherSide = center - new Size(220, 190);
    for (int tick = 1; tick < fps * 6.6; tick++)
    {
        double age = tick / (double)fps;
        var glance = stare.Update(stareStart + age, otherSide, area, active);
        Check(glance.Eye.Z > 0.99f && stare.State != LidState.Blinking, "direct gaze does not blink");
        var gazePosition = new Vector2(glance.Eye.X, glance.Eye.Y);
        if (age < 0.5)
        {
            Check(gazePosition == frozenGaze && glance.Pupil == Vector4.Zero,
                "the gaze freezes for half a second even when the mouse moves away");
            continue;
        }
        Check(glance.Pupil.Y == 0, "the glitch-like tremor is strictly horizontal");
        float tremor = glance.Pupil.X;
        if (age < 1.6)
        {
            float fraction = Vector2.Dot(gazePosition, frozenGaze) / frozenGaze.LengthSquared();
            Check(fraction <= lastGazeFraction + 0.00001f && fraction >= 0 &&
                Vector2.Distance(gazePosition, frozenGaze * fraction) < 0.0001f,
                "the gaze travels smoothly from the frozen position toward the center");
            lastGazeFraction = fraction;
            if (fraction is > 0.15f and < 0.85f)
                framesInTransit++;
            if (age < 0.8)
                earlyTremor = MathF.Max(earlyTremor, MathF.Abs(tremor));
            if (age > 1.40)
                lateTremor = MathF.Max(lateTremor, MathF.Abs(tremor));
            if (tremor * lastTremor < 0)
                directionChanges++;
            lastTremor = tremor;
            continue;
        }

        Check(MathF.Abs(glance.Eye.X) < 0.0045f && MathF.Abs(glance.Eye.Y) < 0.0035f &&
            glance.Eye.W < tracking.Pupil * 0.26f,
            "direct gaze stays centered with a small pupil while the mouse moves");
        Check(tremor == 0, "strong tremor settles while the eye still looks forward");
        smallestPupil = MathF.Min(smallestPupil, glance.Eye.W);
        largestPupil = MathF.Max(largestPupil, glance.Eye.W);
        leftmostGaze = MathF.Min(leftmostGaze, glance.Eye.X);
        rightmostGaze = MathF.Max(rightmostGaze, glance.Eye.X);
    }
    Check(earlyTremor is > 0.025f and <= 0.034f && lateTremor < earlyTremor * 0.15f && directionChanges > 20,
        $"short, rapid left-right steps soften during the transition at {fps} FPS");
    Check(framesInTransit > fps / 2, $"the gaze takes around a second to reach the center at {fps} FPS");
    Check(largestPupil - smallestPupil > 0.015f && rightmostGaze - leftmostGaze > 0.005f,
        $"the pupil pulse and gaze drift remain animated during direct gaze at {fps} FPS");
    var following = stare.Update(stareStart + 6.6, otherSide, area, active);
    Check(following.Eye.X < -0.015f, "cursor tracking resumes after five seconds");
    following = stare.Update(stareStart + 6.66, otherSide + new Size(10, 0), area, active);
    Check(following.Eye.X < -0.05f, "ordinary movement cannot immediately trigger another stare");
}

var regularShake = StareFrame(tracking);
var halfShake = StareFrame(tracking with { StareTremorStrength = 50 });
var silentShake = StareFrame(tracking with { StareTremorStrength = 0 });
var slowShake = StareFrame(tracking with { StareTremorFrequency = 5 });
Check(regularShake.Pupil.X < 0 && halfShake.Pupil.X == regularShake.Pupil.X * 0.5f &&
    slowShake.Pupil.X > 0 && silentShake.Pupil.X == 0 && silentShake.Eye == regularShake.Eye,
    "strength scales the offset, frequency changes its timing and zero leaves the gaze motion intact");

var interrupted = new EyeMotion(new Random(4));
for (int tick = 0; tick <= 240; tick++)
{
    double now = tick / 60.0;
    interrupted.Update(now, Orbit(now, 250), area, tracking);
}
for (int tick = 241; tick <= 270; tick++)
    interrupted.Update(tick / 60.0, Orbit(4, 250), area, tracking);
for (int tick = 271; tick <= 510; tick++)
{
    double now = tick / 60.0;
    var glance = interrupted.Update(now, Orbit(now - 0.5, 250), area, tracking);
    Check(glance.Eye.W > 0.5f, "separate bursts of motion do not combine across a pause");
}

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
    Check(store.Load().Eye is { IdleSeconds: 120, StareTremorStrength: 100, StareTremorFrequency: 26 },
        "missing configuration falls back to defaults");
    var saved = new AppSettings { Style = VisualStyle.Presets[4], Window = new WindowOptions(Fps: 200) };
    store.Save(saved);
    var loaded = store.Load();
    Check(loaded.Style.Palette == Palette.Blood && loaded.Window.Fps == 144, "settings round trip and clamp");
    store.Save(saved with { Eye = new EyeOptions(StareTremorStrength: 290, StareTremorFrequency: -1) });
    Check(store.Load().Eye is { StareTremorStrength: 200, StareTremorFrequency: 1 }, "tremor settings are clamped");
    File.WriteAllText(store.FilePath, """{"eye":{"directStare":false,"pupil":0.35}}""");
    Check(store.Load().Eye is { DirectStare: false, Pupil: 0.35f, StareTremorStrength: 100, StareTremorFrequency: 26 },
        "older settings keep the established tremor defaults");
    var blue = crimson with { Name = "Север", EyeRgb = 0x2895FF, BackgroundRgb = 0xFF9900,
        Background = BackgroundStyle.Stars, Density = 0.45f, Shape = EyeShape.Cat };
    var green = crimson with { Name = "Лес", EyeRgb = 0x32F58B, Background = BackgroundStyle.Grid,
        Effects = new Effects(Glitch: 0.35f), Shape = EyeShape.Round };
    store.Save(saved with { Style = blue, SavedPresets = [blue, green], Eye = new EyeOptions(DirectStare: false) });
    loaded = store.Load();
    Check(loaded.Style == loaded.SavedPresets[0] && loaded.Style.EyeRgb == blue.EyeRgb &&
        loaded.Style.BackgroundRgb == blue.BackgroundRgb && loaded.Style.Background == BackgroundStyle.Stars &&
        loaded.SavedPresets.Length == 2 && loaded.SavedPresets[1].Background == BackgroundStyle.Grid &&
        loaded.SavedPresets[1].BackgroundRgb is null &&
        loaded.Style.Shape == EyeShape.Cat && loaded.SavedPresets[1].Shape == EyeShape.Round && !loaded.Eye.DirectStare &&
        loaded.SavedPresets[0].Density == blue.Density && loaded.SavedPresets[1].EyeRgb == green.EyeRgb &&
        loaded.SavedPresets[1].Effects?.Glitch == 0.35f, "selected color and named looks round-trip separately");
    Frame colorFrame = Frame.Initial(0);
    blue.Apply(ref colorFrame, false, 0);
    Check(colorFrame.Pupil.Z == (int)EyeShape.Cat, "the chosen eye shape reaches the renderer");
    Check(colorFrame.EyeTint == new Vector4(40 / 255f, 149 / 255f, 1, 1) &&
        colorFrame.BackgroundTint == new Vector4(1, 0.60f, 0, 5), "layer colors and background reach the renderer");
    (crimson with { EyeRgb = 0 }).Apply(ref colorFrame, false, 0);
    Check(colorFrame.EyeTint == new Vector4(0, 0, 0, 1) && colorFrame.BackgroundTint == Vector4.Zero,
        "black is an explicit custom color and background is independent");
    crimson.Apply(ref colorFrame, false, 0);
    Check(colorFrame.EyeTint == Vector4.Zero && colorFrame.BackgroundTint == Vector4.Zero,
        "the original palette clears the color overrides");

    File.WriteAllText(store.FilePath,
        """{"style":{"accentRgb":2659839},"savedPresets":[{"name":"Старый","accentRgb":0}]}""");
    var migratedColors = store.Load();
    Check(migratedColors.Style is { EyeRgb: 0x2895FF, BackgroundRgb: 0x2895FF, AccentRgb: null } &&
        migratedColors.SavedPresets is [{ EyeRgb: 0, BackgroundRgb: 0, AccentRgb: null }], "legacy color migrates to both layers");
    store.Save(migratedColors with { Style = migratedColors.Style with { BackgroundRgb = null } });
    Check(store.Load().Style is { EyeRgb: 0x2895FF, BackgroundRgb: null }, "resetting one migrated color persists");

    store.Save(saved with { Style = blue with { EyeRgb = 0x1000000, Background = (BackgroundStyle)42 }, CustomPreset = VisualStyle.Presets[4] });
    var legacy = store.Load();
    Check(legacy.Style is { EyeRgb: null, Background: BackgroundStyle.Classic } && legacy.CustomPreset is null && legacy.SavedPresets is
        [{ Name: "Свой пресет", Palette: Palette.Blood, Shape: EyeShape.Classic }], "legacy presets retain the classic eye");
    store.Save(legacy);
    Check(store.Load().SavedPresets.Length == 1, "migration is idempotent across restarts");
    File.WriteAllText(store.FilePath, "{missing");
    Check(store.Load().Style.Palette == Palette.Crimson, "broken JSON falls back to defaults");
    var clock = new ClockOptions(true, ClockFace.Dial, ClockFont.Serif, X: 100, Y: 100, Scale: 200);
    store.Save(saved with { Clock = clock });
    Check(store.Load().Clock == clock, "clock configuration round trips");
    foreach (var display in new[] { new Size(1920, 1080), new Size(900, 1600), new Size(320, 240) })
    {
        var bounds = clock.Bounds(display);
        Check(bounds.Right == display.Width && bounds.Bottom == display.Height && bounds.Left >= 0 && bounds.Top >= 0,
            "clock stays on screen at the bottom right");
    }
    Check(clock.Calendar(new DateTime(2026, 1, 1)) == "ЧЕТВЕРГ  ·  1 ЯНВАРЯ 2026", "Russian clock date");
    Check((clock with { Date = false, Weekday = false }).Calendar(DateTime.Now) == "", "calendar can be hidden");
}
finally
{
    if (File.Exists(store.FilePath))
        File.Delete(store.FilePath);
    if (Directory.Exists(folder))
        Directory.Delete(folder);
}
Console.WriteLine("Eye animation, pupil tracking, tear, preset and configuration checks passed.");

Point Orbit(double time, int radius) => center + new Size(
    (int)Math.Round(radius * Math.Cos(time * Math.Tau)), (int)Math.Round(radius * Math.Sin(time * Math.Tau)));

Frame StareFrame(EyeOptions eyeOptions)
{
    var eye = new EyeMotion(new Random(4));
    for (int tick = 0; tick <= 336; tick++)
    {
        double now = tick / 60.0;
        eye.Update(now, Orbit(now, 250), area, eyeOptions);
    }
    return eye.Update(5.62, Orbit(5.62, 250), area, eyeOptions);
}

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
