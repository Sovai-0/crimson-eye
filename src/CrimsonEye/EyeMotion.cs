using System.Numerics;
using System.Runtime.InteropServices;

namespace CrimsonEye;

internal sealed class EyeMotion
{
    private Vector2 gaze;

    public static Vector2 GazeTarget(Point cursor, Rectangle area)
    {
        float scale = MathF.Max(1, MathF.Min(area.Width / 2.18f, area.Height / 1.33f));
        var relative = new Vector2(cursor.X - (area.Left + area.Width * 0.5f),
            area.Top + area.Height * 0.5f - cursor.Y) / scale;
        var limit = relative.Length();
        if (limit > 1)
            relative /= limit;
        return relative * new Vector2(0.285f, 0.167f);
    }

    public Frame Update(float time, float delta, Point? cursor, Rectangle area)
    {
        if (cursor is Point mouse)
        {
            var target = GazeTarget(mouse, area);
            gaze = Vector2.Lerp(gaze, target, 1 - MathF.Exp(-13 * delta));
        }
        var frame = Frame.Initial(time);
        frame.Eye.X = gaze.X;
        frame.Eye.Y = gaze.Y;
        return frame;
    }

    public static Point? ReadCursor() =>
        GetPhysicalCursorPos(out var position) ? position : null;

    [DllImport("user32.dll")]
    private static extern bool GetPhysicalCursorPos(out Point position);
}
