using System.Numerics;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal enum LidState { Open, Blinking, Squinting, Closed }

internal sealed record EyeOptions(float Pupil = 0.4f, float GazeSpeed = 0.7f, int IdleSeconds = 120,
    bool AutoBlink = true, bool MicroMovements = true, bool ReducedMotion = false, bool DirectStare = true,
    int StareTremorStrength = 100, int StareTremorFrequency = 26)
{
    public const int MaxStareTremorStrength = 200;
    public const int MaxStareTremorFrequency = 30;
}

internal sealed class EyeMotion
{
    private enum Expression { Neutral, Surprise, Anger, Stare }

    private const double BlinkLength = 0.245;
    private const double FlickRearmDelay = 0.10;
    private const float FlickSpeed = 2800;
    private const float TurnCosine = 0.35f;
    private const double PupilTremorLength = 1.05;
    private const double StrainLength = 5;
    private const double StrainPause = 0.28;
    private const double StarePause = 0.5;
    private const double StareTravel = 1.1;
    private const double StareLength = 5;
    private const double EdgeWindow = 2;
    private const int EdgeMargin = 8;
    private readonly Random random;
    private readonly double[] edgeTouches = new double[4];
    private Vector2 gaze;
    private Vector2 pupilAim;
    private Vector2 lastVelocity;
    private Vector2 lastFlickDirection;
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
    private double fastMotionTime;
    private double lastFastMotion = double.NegativeInfinity;
    private double stareShiftAt;
    private Vector2 stareOrigin;
    private double recentFlick = double.NegativeInfinity;
    private Rectangle edgeMonitor;
    private int lastEdge = -1;
    private float angryLid;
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

    public Frame Update(double now, Point? cursor, Rectangle area, EyeOptions options, Rectangle? monitor = null)
    {
        double sampleInterval = now - (lastTime ?? now);
        float delta = (float)Math.Clamp(sampleInterval, 0, 0.15);
        if (lastTime is null)
        {
            lastMovement = now;
            nextBlink += now;
            pupil = options.Pupil;
        }
        lastTime = now;
        if (now >= expressionUntil || options.ReducedMotion || (!options.DirectStare && expression == Expression.Stare))
            expression = Expression.Neutral;
        if (options.ReducedMotion)
            recentFlick = double.NegativeInfinity;

        bool continuousSample = sampleInterval is > 0 and <= 0.12;
        TrackScreenEdges(now, cursor, monitor ?? area, options.ReducedMotion || sampleInterval <= 0);
        if (!continuousSample || !lastCursor.HasValue || !cursor.HasValue || options.ReducedMotion || !options.DirectStare ||
            now - lastFastMotion > StrainPause)
            fastMotionTime = 0;

        if (cursor is Point mouse && lastCursor is Point previous && previous != mouse)
        {
            if (!options.ReducedMotion && continuousSample)
            {
                var displacement = new Vector2(mouse.X - previous.X, mouse.Y - previous.Y);
                if (options.DirectStare && expression != Expression.Stare)
                    TrackFastMotion(now, sampleInterval, displacement, monitor ?? area);
                ReactToMovement(now, (float)sampleInterval, now - lastMovement, displacement);
            }
            else
                lastVelocity = Vector2.Zero;
            lastMovement = now;
        }
        else
            lastVelocity = Vector2.Zero;
        lastCursor = cursor;

        bool staring = expression == Expression.Stare;
        bool surprised = expression == Expression.Surprise;
        bool angry = expression == Expression.Anger;
        double shiftAge = now - stareShiftAt;
        float shiftProgress = (float)Math.Clamp(shiftAge / StareTravel, 0, 1);
        if (staring)
        {
            gaze = Vector2.Lerp(stareOrigin, Vector2.Zero, Smooth(shiftProgress));
            pupilAim = gaze;
        }
        else if (cursor is Point targetCursor)
        {
            var rate = 8 + 12 * options.GazeSpeed;
            if (!options.ReducedMotion && now < saccadeUntil)
                rate *= 2.15f;
            var target = GazeTarget(targetCursor, area);
            gaze = Vector2.Lerp(gaze, target, Damp(rate, delta));
            pupilAim = Vector2.Lerp(pupilAim, target, Damp(rate * 1.65f, delta));
        }

        bool idle = !staring && options.IdleSeconds > 0 && now - lastMovement >= options.IdleSeconds;
        bool squint = expression == Expression.Neutral && !options.ReducedMotion && !idle && now < squintUntil;
        if (!options.AutoBlink || idle || staring)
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
        angryLid = options.ReducedMotion ? 0 :
            angryLid + ((angry ? 1 : 0) - angryLid) * Damp(angry ? 20 : 7, delta);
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
            Expression.Surprise => MathF.Max(options.Pupil, 0.94f),
            Expression.Anger => options.Pupil * 0.36f,
            Expression.Stare => MathF.Max(0, options.Pupil * 0.23f + pupilPulse * 0.5f),
            _ => Math.Clamp(options.Pupil + pupilPulse - contraction, 0, 1)
        };
        pupil += (pupilTarget - pupil) * Damp(pupilTarget < pupil || surprised ? 25 : 6, delta);

        var currentGaze = gaze;
        var pupilOffset = options.ReducedMotion || staring ? Vector2.Zero : Vector2.Clamp(
            (pupilAim - gaze) * 0.7f, new Vector2(-0.023f), new Vector2(0.023f));
        if (options.MicroMovements && !options.ReducedMotion)
        {
            float drift = staring ? (float)Math.Clamp((shiftAge - StareTravel) * 8, 0, 1) : 1;
            currentGaze += drift * new Vector2(MathF.Sin((float)(now * 3.63)) * 0.0033f,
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
        if (staring && shiftAge >= 0 && shiftProgress < 1)
        {
            int step = (int)(shiftAge * options.StareTremorFrequency);
            float offset = 0.026f + 0.008f * ((step * 7) % 11) / 10;
            float direction = step % 2 == 0 ? 1 : -1;
            pupilOffset.X = direction * offset * (1 - Smooth(shiftProgress)) * (options.StareTremorStrength / 100f);
        }
        var frame = Frame.Initial((float)now);
        frame.Eye = new Vector4(currentGaze, openness * blink, pupil);
        frame.Pupil = new Vector4(pupilOffset, 0, angryLid);
        return frame;
    }

    private void TrackFastMotion(double now, double sampleInterval, Vector2 displacement, Rectangle monitor)
    {
        float speed = Math.Clamp(Math.Min(monitor.Width, monitor.Height) * 0.9f, 650, 1600);
        float distance = speed * (float)sampleInterval;
        if (displacement.LengthSquared() < distance * distance)
            return;

        lastFastMotion = now;
        fastMotionTime += sampleInterval;
        if (fastMotionTime < StrainLength - 0.000001)
            return;

        expression = Expression.Stare;
        stareOrigin = gaze;
        stareShiftAt = now + StarePause;
        expressionUntil = stareShiftAt + StareTravel + StareLength;
        fastMotionTime = 0;
        Array.Fill(edgeTouches, double.NegativeInfinity);
    }

    private void ReactToMovement(double now, float sampleInterval, double stillTime, Vector2 displacement)
    {
        float distance = displacement.Length();
        float threshold = MathF.Max(34, FlickSpeed * sampleInterval);
        bool fast = distance >= threshold;
        var direction = fast ? displacement / distance : Vector2.Zero;
        bool newDirection = fast && Vector2.Dot(direction, lastFlickDirection) <= TurnCosine;
        float speed = distance / sampleInterval;
        float previousSpeed = lastVelocity.Length();
        bool abrupt = speed >= previousSpeed * 1.55f ||
            Vector2.Dot(direction, lastVelocity) <= TurnCosine * previousSpeed;
        lastVelocity = displacement / sampleInterval;

        bool stillSwiping = now < flickRearmAt;
        bool canFlick = !stillSwiping || (newDirection && now - recentFlick >= 0.08);
        if (!(fast && abrupt && canFlick))
        {
            if (stillSwiping && distance > MathF.Max(10, 1300 * sampleInterval))
                flickRearmAt = now + FlickRearmDelay;
            return;
        }

        flickRearmAt = now + FlickRearmDelay;
        if (expression is Expression.Anger or Expression.Stare)
            return;
        lastFlickDirection = direction;
        recentFlick = now;

        if (stillTime >= 5)
        {
            expression = Expression.Surprise;
            expressionUntil = now + 0.55;
            return;
        }
        if (expression == Expression.Surprise)
            return;
        saccadeUntil = now + 0.135;
        squintUntil = now + 0.40;
        constrictionAt = now;
        constrictionStrength = Math.Clamp(0.22f + 0.18f * (distance / threshold - 1), 0, 0.40f);
    }

    private void TrackScreenEdges(double now, Point? cursor, Rectangle monitor, bool reset)
    {
        int edge = cursor is Point position && monitor.Contains(position) ? ScreenEdge(position, monitor) : -1;
        if (reset || monitor != edgeMonitor || !cursor.HasValue)
        {
            Array.Fill(edgeTouches, double.NegativeInfinity);
            edgeMonitor = monitor;
        }
        else if (edge >= 0 && edge != lastEdge && expression is not (Expression.Anger or Expression.Stare))
        {
            edgeTouches[edge] = now;
            int touched = 0;
            foreach (double time in edgeTouches)
                if (now - time <= EdgeWindow)
                    touched++;

            if (touched >= 3)
            {
                expression = Expression.Anger;
                expressionUntil = now + 2;
                Array.Fill(edgeTouches, double.NegativeInfinity);
            }
        }
        lastEdge = edge;
    }

    private static int ScreenEdge(Point cursor, Rectangle monitor)
    {
        bool left = cursor.X - monitor.Left < EdgeMargin;
        bool right = monitor.Right - 1 - cursor.X < EdgeMargin;
        bool top = cursor.Y - monitor.Top < EdgeMargin;
        bool bottom = monitor.Bottom - 1 - cursor.Y < EdgeMargin;
        // Require a single side so diagonal corner touches cannot count twice.
        if ((left || right) && (top || bottom))
            return -1;
        if (left)
            return 0;
        if (right)
            return 1;
        if (top)
            return 2;
        return bottom ? 3 : -1;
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
