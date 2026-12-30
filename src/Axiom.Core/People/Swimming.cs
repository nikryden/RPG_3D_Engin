using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>Breaststroke, and treading water when hardly moving. One stroke for each stride.</summary>
public static class Swimming
{
    /// <summary>The surface of the water is this far above the feet, as in Walker.</summary>
    private const float Surface = 1.2f;

    // Hands seen from the chest while upright: stretched, apart, pulled in. Up becomes forward while lying.
    private static readonly Vector3[] Hands = [new(0.07f, 0.62f, 0.12f), new(0.42f, 0.42f, 0.16f), new(0.30f, 0.06f, 0.30f), new(0.08f, 0.10f, 0.30f), new(0.06f, 0.42f, 0.20f)];
    // Feet seen from the hips: stretched, drawn up, kicked out.
    private static readonly Vector3[] Feet = [new(0.07f, -0.84f, -0.03f), new(0.07f, -0.83f, -0.02f), new(0.13f, -0.56f, -0.24f), new(0.34f, -0.52f, -0.20f), new(0.28f, -0.76f, -0.06f)];

    public static Stance At(Skeleton s, float stride, float speed)
    {
        float phase = stride - MathF.Floor(stride), flat = Terrain.Smooth(0.15f, 0.9f, speed), turn = phase * MathF.Tau;
        var stance = Stance.Standing(s);
        float pitch = float.Lerp(0.22f, 1.32f, flat) - 0.10f * flat * MathF.Sin(turn), chest = s[Joint.Chest].Y + 0.06f;

        // The body turns around the chest, which stays just below the surface.
        stance.Hips = new(pitch, 0, 0);
        var arm = new Vector3(0, chest, s[Joint.Chest].Z) - s[Joint.Hips];
        var place = new Vector3(0, Surface - 0.10f * flat + 0.025f * MathF.Sin(turn + 0.8f), s[Joint.Hips].Z + 0.10f * flat);
        stance.Shift = place - Vector3.Transform(arm, Pose.Turn(pitch)) - s[Joint.Hips];
        stance.Chest = new(-0.12f * flat, 0, 0);
        stance.Look = new(0, 0.10f + 0.28f * flat * MathF.Max(MathF.Sin(turn - 1.6f), 0));
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            Vector3 hand = Around(Hands, phase), foot = Around(Feet, phase + 0.12f);
            // Treading water: hands draw circles at the surface, and the legs pedal.
            float circle = turn + (side > 0 ? 0 : 0.6f), pedal = turn + (side > 0 ? 0 : MathF.PI);
            hand = Vector3.Lerp(new(0.34f + 0.12f * MathF.Cos(circle), 0.02f + 0.03f * MathF.Sin(circle), 0.30f + 0.09f * MathF.Sin(circle)), hand, flat);
            foot = Vector3.Lerp(new(0.13f, -0.70f + 0.07f * MathF.Sin(pedal), 0.05f + 0.16f * MathF.Cos(pedal)), foot, flat);
            half.Hand = s[Joint.Chest] + hand with { X = hand.X * side };
            half.Foot = Vector3.Transform(foot with { X = foot.X * side }, Pose.Turn(pitch)) + s[Joint.Hips] + stance.Shift;
            half.FootPitch = pitch + float.Lerp(0.5f, 1.0f, flat);
            half.Knee = Vector3.Transform(new(0.7f * side, 0, 1), Pose.Turn(pitch));
            half.Elbow = new(1f * side, -0.2f, -0.5f);
            half.Curl = 0.10f;
        }
        return stance;
    }

    /// <summary>A smooth way through all points and back to the first.</summary>
    private static Vector3 Around(Vector3[] points, float t)
    {
        t = (t - MathF.Floor(t)) * points.Length;
        int i = (int)t, n = points.Length;
        t -= i;
        Vector3 a = points[(i + n - 1) % n], b = points[i % n], c = points[(i + 1) % n], d = points[(i + 2) % n];
        return 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    }
}
