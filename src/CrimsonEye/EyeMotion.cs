using System.Numerics;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal enum LidState { Open, Blinking, Squinting, Closed }

internal sealed record EyeOptions(float Pupil = 0.4f, float GazeSpeed = 0.7f, int IdleSeconds = 120,
    bool AutoBlink = true, bool MicroMovements = true, bool ReducedMotion = false);

internal sealed class EyeMotion
{
    private const double BlinkLength = 0.245;
    private readonly Random random;
    private Vector2 gaze;
    private Point? lastCursor;
    private double? lastTime;
    private double lastMovement;
    private double nextBlink;
    private double previousBlink = double.NegativeInfinity;
    private double blinkStart = double.NegativeInfinity;
    private double saccadeUntil;
    private double squintUntil;
    private double dilateUntil;
    private float openness = 1;
    private float pupil = 0.4f;
    public LidState State { get; private set; }

    public EyeMotion(Random? random = null)
    {
        this.random = random ?? Random.Shared;
        nextBlink = BlinkInterval();
    }

    public static Vector2 GazeTarget(Point cursor, Rectangle area)
    {
        float scale = MathF.Max(1, MathF.Min(area.Width / 2.18f, area.Height / 1.33f));
        var relative = new Vector2(cursor.X - (area.Left + area.Width * 0.5f),
            area.Top + area.Height * 0.5f - cursor.Y) / scale;
        var length = relative.Length();
        if (length > 1)
            relative /= length;
        return relative * new Vector2(0.285f, 0.167f);
    }

    public Frame Update(double now, Point? cursor, Rectangle area, EyeOptions options)
    {
        float delta = (float)Math.Clamp(now - (lastTime ?? now), 0, 0.15);
        if (lastTime is null)
        {
            lastMovement = now;
            nextBlink += now;
            pupil = options.Pupil;
        }
        lastTime = now;
        if (cursor is Point mouse)
        {
            if (lastCursor is Point previous && previous != mouse)
            {
                lastMovement = now;
                var distance = Vector2.Distance(new Vector2(previous.X, previous.Y), new Vector2(mouse.X, mouse.Y));
                if (distance > MathF.Max(22, 1550 * delta) && now > saccadeUntil)
                {
                    saccadeUntil = now + 0.135;
                    squintUntil = now + 0.40;
                    dilateUntil = now + 0.9;
                }
            }
            lastCursor = mouse;
            var rate = 6 + 10 * options.GazeSpeed;
            if (!options.ReducedMotion && now < saccadeUntil)
                rate *= 2.15f;
            gaze = Vector2.Lerp(gaze, GazeTarget(mouse, area), Damp(rate, delta));
        }

        bool idle = options.IdleSeconds > 0 && now - lastMovement >= options.IdleSeconds;
        bool squint = !options.ReducedMotion && !idle && now < squintUntil;
        if (!options.AutoBlink || idle)
        {
            blinkStart = double.NegativeInfinity;
            nextBlink = now + 3;
        }
        else if (now >= nextBlink)
        {
            double scheduled = nextBlink;
            blinkStart = now - scheduled < BlinkLength ? scheduled : now;
            bool isSecondBlink = scheduled - previousBlink < 0.5;
            previousBlink = blinkStart;
            nextBlink = blinkStart + (!isSecondBlink && !options.ReducedMotion && random.NextDouble() < 0.11
                ? BlinkLength + 0.10 : BlinkInterval());
        }

        float squintAmount = squint ? 0.76f : 1;
        openness += ((idle ? 0 : squintAmount) - openness) * Damp(idle ? 3.8f : 9, delta);
        double blinkAge = now - blinkStart;
        bool blinking = blinkAge >= 0 && blinkAge < BlinkLength;
        float blink = blinking ? BlinkOpen((float)blinkAge) : 1;
        State = idle ? LidState.Closed : blinking ? LidState.Blinking : squint ? LidState.Squinting : LidState.Open;
        float pupilPulse = options.ReducedMotion ? 0 : 0.025f * MathF.Sin((float)(now * 2.15));
        var pupilTarget = options.Pupil + pupilPulse + (!options.ReducedMotion && now < dilateUntil ? 0.12f : 0);
        pupil += (Math.Clamp(pupilTarget, 0, 1) - pupil) * Damp(4.4f, delta);

        var currentGaze = gaze;
        if (options.MicroMovements && !options.ReducedMotion)
            currentGaze += new Vector2(MathF.Sin((float)(now * 3.63)) * 0.0033f,
                MathF.Sin((float)(now * 2.81)) * 0.0025f);
        var frame = Frame.Initial((float)now);
        frame.Eye = new Vector4(currentGaze, openness * blink, pupil);
        return frame;
    }

    private double BlinkInterval() => 3 + random.NextDouble() * 5;
    private static float Damp(float rate, float delta) => 1 - MathF.Exp(-rate * delta);

    private static float BlinkOpen(float age)
    {
        if (age < 0.085f)
            return 1 - Smooth(age / 0.085f);
        if (age < 0.105f)
            return 0;
        return Smooth((age - 0.105f) / 0.14f);
    }

    private static float Smooth(float amount) => amount * amount * (3 - 2 * amount);

    public static Point? ReadCursor() =>
        GetPhysicalCursorPos(out var position) ? position : null;

    [DllImport("user32.dll")]
    private static extern bool GetPhysicalCursorPos(out Point position);
}
