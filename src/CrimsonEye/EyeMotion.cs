using System.Numerics;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal enum LidState { Open, Blinking, Squinting, Closed }

internal sealed record EyeOptions(float Pupil = 0.4f, float GazeSpeed = 0.7f, int IdleSeconds = 120,
    bool AutoBlink = true, bool MicroMovements = true, bool ReducedMotion = false);

internal sealed class EyeMotion
{
    private enum Expression { Neutral, Surprise, Anger, Stare }

    private const double BlinkLength = 0.245;
    private const double FlickRearmDelay = 0.10;
    private const double PupilTremorLength = 1.05;
    private const double StareLength = 5;
    private readonly Random random;
    private Vector2 gaze;
    private Vector2 pupilAim;
    private Point? lastCursor;
    private double? lastTime;
    private double lastMovement;
    private double nextBlink;
    private double previousBlink = double.NegativeInfinity;
    private double blinkStart = double.NegativeInfinity;
    private double saccadeUntil;
    private double flickRearmAt;
    private double constrictionAt = double.NegativeInfinity;
    private float constrictionStrength;
    private double squintUntil;
    private Expression expression;
    private double expressionUntil;
    private double nextStare;
    private double recentFlick = double.NegativeInfinity;
    private double olderFlick = double.NegativeInfinity;
    private Vector2 lidShape;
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
        double sampleInterval = now - (lastTime ?? now);
        float delta = (float)Math.Clamp(sampleInterval, 0, 0.15);
        if (lastTime is null)
        {
            lastMovement = now;
            nextBlink += now;
            nextStare = now + StareDelay();
            pupil = options.Pupil;
        }
        lastTime = now;
        if (now >= expressionUntil || options.ReducedMotion)
            expression = Expression.Neutral;
        if (options.ReducedMotion)
            olderFlick = recentFlick = double.NegativeInfinity;

        if (cursor is Point mouse)
        {
            if (lastCursor is Point previous && previous != mouse)
            {
                if (!options.ReducedMotion && sampleInterval is > 0 and <= 0.12)
                    ReactToMovement(now, sampleInterval, now - lastMovement, previous, mouse, options.IdleSeconds);
                lastMovement = now;
            }
            lastCursor = mouse;
        }

        bool staring = expression == Expression.Stare;
        bool surprised = expression == Expression.Surprise;
        bool angry = expression == Expression.Anger;
        if (staring || cursor.HasValue)
        {
            var rate = 8 + 12 * options.GazeSpeed;
            if (!options.ReducedMotion && now < saccadeUntil)
                rate *= 2.15f;
            var target = Vector2.Zero;
            if (staring)
                rate = 40;
            else
                target = GazeTarget(cursor.GetValueOrDefault(), area);
            gaze = Vector2.Lerp(gaze, target, Damp(rate, delta));
            pupilAim = Vector2.Lerp(pupilAim, target, Damp(rate * 1.65f, delta));
        }

        bool idle = !staring && options.IdleSeconds > 0 && now - lastMovement >= options.IdleSeconds;
        bool squint = expression == Expression.Neutral && !options.ReducedMotion && !idle && now < squintUntil;
        if (!options.AutoBlink || idle || staring || surprised)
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
        openness += ((idle ? 0 : squintAmount) - openness) * Damp(idle ? 3.8f : surprised ? 24 : 9, delta);
        var lidTarget = new Vector2(surprised ? 1 : 0, angry ? 1 : 0);
        lidShape = options.ReducedMotion ? Vector2.Zero :
            Vector2.Lerp(lidShape, lidTarget, Damp(expression == Expression.Neutral ? 7 : 20, delta));
        double blinkAge = now - blinkStart;
        bool blinking = blinkAge >= 0 && blinkAge < BlinkLength;
        float blink = blinking ? BlinkOpen((float)blinkAge) : 1;
        State = idle ? LidState.Closed : blinking ? LidState.Blinking : squint ? LidState.Squinting : LidState.Open;
        float pupilPulse = options.ReducedMotion ? 0 : 0.025f * MathF.Sin((float)(now * 2.15));
        double flickAge = now - constrictionAt;
        float contraction = options.ReducedMotion ? 0 : constrictionStrength *
            (float)Math.Clamp(1 - (flickAge - 0.13) / 0.52, 0, 1);
        float pupilTarget = expression switch
        {
            Expression.Surprise => MathF.Min(1, options.Pupil + 0.22f),
            Expression.Anger => options.Pupil * 0.36f,
            Expression.Stare => options.Pupil * 0.23f,
            _ => Math.Clamp(options.Pupil + pupilPulse - contraction, 0, 1)
        };
        pupil += (pupilTarget - pupil) * Damp(pupilTarget < pupil || surprised ? 25 : 6, delta);

        var currentGaze = gaze;
        var pupilOffset = options.ReducedMotion || staring ? Vector2.Zero : Vector2.Clamp(
            (pupilAim - gaze) * 0.7f, new Vector2(-0.023f), new Vector2(0.023f));
        if (options.MicroMovements && !options.ReducedMotion && !staring)
        {
            currentGaze += new Vector2(MathF.Sin((float)(now * 3.63)) * 0.0033f,
                MathF.Sin((float)(now * 2.81)) * 0.0025f);
            if (expression == Expression.Neutral && flickAge < PupilTremorLength)
            {
                float t = (float)flickAge;
                float fade = MathF.Sqrt(1 - t / (float)PupilTremorLength);
                float envelope = Math.Clamp(t / 0.045f, 0, 1) * fade;
                pupilOffset += envelope * new Vector2(
                    0.0037f * MathF.Sin(t * 33.6f) + 0.0015f * MathF.Sin(t * 49.4f + 1),
                    0.0028f * MathF.Sin(t * 29.9f + 2) + 0.0012f * MathF.Sin(t * 45.2f));
            }
        }
        var frame = Frame.Initial((float)now);
        frame.Eye = new Vector4(currentGaze, openness * blink, pupil);
        frame.Pupil = new Vector4(pupilOffset, lidShape.X, lidShape.Y);
        return frame;
    }

    private void ReactToMovement(double now, double sampleInterval, double stillTime, Point previous, Point cursor,
        int idleSeconds)
    {
        var distance = Vector2.Distance(new Vector2(previous.X, previous.Y), new Vector2(cursor.X, cursor.Y));
        if (now < flickRearmAt)
        {
            if (distance > Math.Max(10, 1100 * sampleInterval))
                flickRearmAt = now + FlickRearmDelay;
            return;
        }

        float threshold = MathF.Max(28, (float)(2150 * sampleInterval));
        if (distance <= threshold)
        {
            if (expression == Expression.Neutral && now >= nextStare && now >= squintUntil &&
                (idleSeconds == 0 || stillTime < idleSeconds) && gaze.LengthSquared() >= 0.0081f &&
                distance >= Math.Max(3, 180 * sampleInterval))
            {
                expression = Expression.Stare;
                expressionUntil = now + StareLength;
                nextStare = expressionUntil + StareDelay();
                olderFlick = recentFlick = double.NegativeInfinity;
            }
            return;
        }

        flickRearmAt = now + FlickRearmDelay;
        if (expression is Expression.Anger or Expression.Stare)
            return;
        if (now - olderFlick <= 2)
        {
            expression = Expression.Anger;
            expressionUntil = now + 2;
            olderFlick = recentFlick = double.NegativeInfinity;
            return;
        }
        olderFlick = recentFlick;
        recentFlick = now;

        saccadeUntil = now + 0.135;
        if (stillTime >= 5)
        {
            expression = Expression.Surprise;
            expressionUntil = now + 0.55;
            return;
        }
        if (expression == Expression.Surprise)
            return;
        squintUntil = now + 0.40;
        constrictionAt = now;
        constrictionStrength = Math.Clamp(0.22f + 0.18f * (distance / threshold - 1), 0, 0.40f);
    }

    private double BlinkInterval() => 3 + random.NextDouble() * 5;
    private double StareDelay() => 45 + random.NextDouble() * 45;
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
