using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>
/// How dogs and cats walk, trot and gallop. Paws follow each other as measured on real animals: in a walk left hind,
/// left front, right hind, right front, a quarter of a stride apart, with every paw on the ground for more than half of
/// it; in a trot the diagonal pairs move together; in a gallop first the hind and then the front paws.
/// </summary>
public static class BeastGait
{
    /// <summary>Speed over the root of leg length times gravity. Animals of any size change gait at the same number.</summary>
    public static float Pace(float speed, float height) => speed / MathF.Sqrt(9.81f * height);

    /// <summary>Meters covered by one whole stride. After Alexander: 2.3 leg lengths times the pace to the power 0.6.</summary>
    public static float StrideLength(float speed, float height, float prowl = 0) =>
        2.3f * height * MathF.Pow(MathF.Max(Pace(speed, height), 0.12f), 0.6f) * (1 + 0.15f * prowl);

    /// <summary>The share of a stride that a paw is on the ground.</summary>
    public static float Duty(float speed, float height, float prowl = 0)
    {
        float pace = Pace(speed, height);
        return float.Lerp(float.Lerp(0.66f, 0.42f, Smooth(0.35f, 1.0f, pace)), 0.27f, Smooth(1.6f, 2.8f, pace)) + 0.06f * prowl;
    }

    /// <summary>When each paw lands, as a share of the stride: front left, front right, hind left, hind right.</summary>
    public static (float FrontLeft, float FrontRight, float HindLeft, float HindRight) Beats(float speed, float height)
    {
        float pace = Pace(speed, height), trot = Smooth(0.45f, 0.75f, pace), gallop = Gallop(pace);
        float front = float.Lerp(0.25f, 0.5f, trot);
        return (float.Lerp(front, 0.48f, gallop), float.Lerp(front + 0.5f, 0.60f, gallop), 0, float.Lerp(0.5f, 0.12f, gallop));
    }

    public static float Gallop(float pace) => Smooth(1.55f, 1.9f, pace);

    /// <summary>Moves a standing animal into its stride. Prowl is 1 for a cat that slinks: low, slow, the shoulder blades high.</summary>
    public static void Walk(BeastStance s, BeastBody body, float stride, float speed, float prowl)
    {
        if (speed < 0.02f) return;
        float height = body.Height, pace = Pace(speed, height), trot = Smooth(0.45f, 0.75f, pace), gallop = Gallop(pace);
        float share = Smooth(0, 0.25f, pace), duty = Duty(speed, height, prowl), travel = StrideLength(speed, height, prowl) * duty;
        var beats = Beats(speed, height);
        float most = body.Hoofed ? 0.30f : 0.75f;
        ReadOnlySpan<float> starts = [beats.FrontLeft, beats.FrontRight, beats.HindLeft, beats.HindRight];
        float lift = height * float.Lerp(float.Lerp(0.13f, 0.24f, trot), 0.30f, gallop) * (1 - 0.35f * prowl);
        for (int i = 0; i < 4; i++)
        {
            float at = Fraction(stride - starts[i]);
            // On the ground it moves back exactly as fast as the body moves forward.
            float ahead, up = 0, bend;
            if (at < duty)
            {
                float t = at / duty;
                ahead = 0.5f - t;
                bend = most * Smooth(0.70f, 1, t);
            }
            else
            {
                float t = (at - duty) / (1 - duty), eased = t * t * (3 - 2 * t);
                ahead = eased * 1.06f - 0.5f - 0.06f * Smooth(0.75f, 1, t); // reaches a little too far, then pulls back
                up = lift * MathF.Sin(MathF.PI * MathF.Pow(t, 0.8f)) * share;
                bend = float.Lerp(most + 0.75f * MathF.Sin(MathF.PI * MathF.Min(t * 1.4f, 1)), -0.12f, Smooth(0.35f, 0.95f, t)) * (1 - Smooth(0.95f, 1, t));
            }
            var paw = s.Paws[i];
            // The faster, the closer all paws come to one line below the body.
            float inward = 1 - 0.45f * Smooth(0.2f, 1.2f, pace) - 0.25f * prowl;
            s.Paws[i] = new(new(paw.At.X * inward, paw.At.Y + up, paw.At.Z + ahead * travel + height * 0.03f), bend * share);
        }

        float whole = MathF.Tau * stride, swing = MathF.Sin(whole);
        // Walking, the body is lowest when a leg lands. Trotting, it falls onto each pair and flies off it again.
        s.Hips.Y += height * share * (-0.012f * MathF.Cos(2 * whole) * (1 - trot) + 0.030f * MathF.Cos(2 * (whole - MathF.PI * (duty + 0.5f) - MathF.PI / 2)) * trot * (1 - gallop) - 0.02f);
        s.Hips.X += height * 0.018f * MathF.Sin(whole) * (1 - trot) * share;
        s.Roll += 0.05f * swing * share * (1 - gallop);
        float sway = 0.055f * MathF.Cos(whole) * share * (1 - 0.6f * trot);
        s.Curl += sway;
        s.NeckTurn -= sway * 2; // the eyes stay on the way
        s.Neck += (0.05f * MathF.Cos(2 * whole + 0.6f) * (1 - trot) + 0.05f * trot) * share + 0.22f * gallop;
        s.Head += 0.03f * MathF.Cos(2 * whole + 1.2f) * share + 0.05f * gallop;
        // At a gallop the back folds while the hind legs swing forward, and stretches when they push.
        float fold = MathF.Cos(MathF.Tau * (stride - 0.86f)) * gallop;
        s.Pitch += 0.10f * fold - 0.05f * MathF.Sin(MathF.Tau * (stride - 0.30f)) * gallop;
        s.Loin += 0.22f * fold;
        s.Chest -= 0.20f * fold;
        s.Hips.Y += height * 0.05f * MathF.Sin(MathF.Tau * (stride - 0.10f)) * gallop;
        s.Heel += 0.10f * trot;
        s.TailUp += 0.06f * MathF.Cos(2 * whole) * trot;
        s.TailSwing += 0.10f * swing * share;
        // Each shoulder blade is pushed up while its paw carries weight.
        float Blade(float start) => MathF.Sin(MathF.PI * Math.Clamp(Fraction(stride - start) / duty, 0, 1));
        s.LeftBlade += height * (0.02f + 0.075f * prowl) * Blade(starts[0]) * share;
        s.RightBlade += height * (0.02f + 0.075f * prowl) * Blade(starts[1]) * share;
    }

    public static float Fraction(float v) => v - MathF.Floor(v);

    public static float Smooth(float from, float to, float v)
    {
        float t = Math.Clamp((v - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
