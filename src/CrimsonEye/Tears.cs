using System.Numerics;

namespace CrimsonEye;

internal sealed class TearMotion(Random? random = null)
{
    private readonly Random random = random ?? Random.Shared;
    private readonly Drop[] drops = new Drop[6];
    private double? nextTear;

    // Each strip stores x, distance from the lid, opacity, and lid opening at birth.
    public void Update(double now, TearOptions options, bool reducedMotion, ref Frame frame)
    {
        if ((nextTear is null || nextTear > now + options.Interval * 1.45) && options.Enabled)
            nextTear = now + NextDelay(options);
        if (!options.Enabled || reducedMotion)
            nextTear = null;
        else if (nextTear is double next && now >= next && frame.Eye.Z > 0.45f)
        {
            Add(now, frame.Eye.Z, options);
            nextTear = now + NextDelay(options);
        }
        else if (nextTear is double expired && now >= expired)
        {
            nextTear = now + 3;
        }

        for (int index = 0; index < drops.Length; index++)
        {
            ref var drop = ref drops[index];
            if (!drop.Active)
                continue;
            float age = (float)(now - drop.Born);
            float falling = MathF.Max(0, age - 0.34f);
            float distance = drop.Speed * falling * falling;
            if (age >= drop.Lifetime || distance > 1.2f)
            {
                drop = default;
                continue;
            }

            float opacity = MathF.Min(Math.Clamp(age / 0.22f, 0, 1), Math.Clamp((drop.Lifetime - age) / 0.4f, 0, 1));
            frame.Style.W = 1;
            frame.Drops[index] = new Vector4(drop.Origin + drop.Drift * falling, distance, opacity, drop.Lid);
        }
    }

    internal void Cue(double now) => nextTear = now;

    private double NextDelay(TearOptions options) => options.Interval * (0.65 + random.NextDouble() * 0.7);

    private void Add(double now, float opening, TearOptions options)
    {
        int free = Array.FindIndex(drops, drop => !drop.Active);
        if (free < 0)
            return;
        float side = random.Next(2) == 0 ? -1 : 1;
        drops[free] = new Drop(true, now, side * (0.46f + random.NextSingle() * 0.26f),
            side * (0.025f + random.NextSingle() * 0.055f), 0.22f + 0.9f * options.Speed,
            0.95f + 1.9f * options.Duration, opening);
    }

    private readonly record struct Drop(bool Active, double Born, float Origin, float Drift, float Speed,
        float Lifetime, float Lid);
}
