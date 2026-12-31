using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>
/// Stairs as somebody on them sees them. Along is how far the body is from their lower end, over the ground, and Base how
/// high that end is above the feet (below 0 on the way up). Toward is 1 for whoever faces up and -1 for down.
/// </summary>
public readonly record struct Flight(float Along, float Toward, float Run, float Rise, int Count, float Base)
{
    /// <summary>How high the step at a distance from the lower end is.</summary>
    public float Height(float along) => Base + Rise * Math.Clamp(MathF.Floor(along / Run) + 1, 0, Count);
    /// <summary>The same without edges: halfway between one step and the next.</summary>
    public float Middle(float along) => Base + Rise * Math.Clamp(along / Run + 0.5f, 0, Count);
}

/// <summary>
/// Walking up and down stairs. Each foot is put on the middle of a step and stays there until the body has passed. Going
/// up, a foot is lifted first and then moved forward; going down it is moved first, and lands on its toes.
/// </summary>
public static class Stepping
{
    private const float Standing = 0.62f;

    /// <summary>In a hurry people take two steps at a time.</summary>
    public static int Treads(float speed) => speed > 1.0f ? 2 : 1;
    /// <summary>Meters over the ground for one step with each foot.</summary>
    public static float StrideLength(float run, float speed) => 2 * Treads(speed) * run;
    /// <summary>How fast somebody goes on stairs who wants to go so fast on flat ground.</summary>
    public static float Speed(float wanted) => MathF.Min(wanted * 0.38f, 1.35f);

    /// <summary>
    /// How far a stride is off, so that feet would not land in the middle of steps but across an edge. Whoever comes to
    /// stairs takes one longer or shorter step.
    /// </summary>
    public static float Off(float stride, in Flight flight, float speed)
    {
        float length = StrideLength(flight.Run, speed), front = Front(length, flight.Toward > 0), along = flight.Toward > 0 ? flight.Along : -flight.Along;
        return MathF.IEEERemainder((along + front - 0.5f * flight.Run) / length - stride, flight.Run / length);
    }

    /// <summary>How far ahead of the body a foot lands.</summary>
    private static float Front(float length, bool up) => length * Standing * (up ? 0.64f : 0.52f);

    public static Stance At(Skeleton s, float stride, float speed, in Flight flight, Manner? how = null)
    {
        how ??= Manner.Calm;
        bool up = flight.Toward > 0;
        float length = StrideLength(flight.Run, speed), front = Front(length, up), phase = stride - MathF.Floor(stride), turn = phase * MathF.Tau;
        float big = Treads(speed) - 1;
        var stance = Stance.Standing(s);
        Leg(ref stance.Left, 1, phase, flight, out float leftSlack);
        Leg(ref stance.Right, -1, (phase + 0.5f) % 1, flight, out float rightSlack);

        // Ahead is 1 when the left foot has just landed, and over is 1 when the left leg carries.
        float ahead = MathF.Cos(turn - 0.10f), over = MathF.Sin(turn + 0.30f), bob = -MathF.Cos(2 * turn - 0.9f);
        // The back stays upright: only a little forward on the way up, and not at all on the way down.
        stance.Hips = new(up ? 0.06f + 0.05f * big : 0.01f, -0.07f * how.Twist * ahead, 0.045f * how.Sway * over);
        stance.Spine = new(up ? 0.05f + 0.05f * big : 0.01f, 0.08f * how.Twist * ahead, -0.030f * how.Sway * over);
        stance.Chest = new(up ? 0.02f : 0, 0.07f * how.Twist * ahead, -0.020f * how.Sway * over);
        stance.Shift = new(0.030f * how.Sway * over, 0, up ? 0.035f : -0.015f);
        stance.Look = new(0, up ? 0.02f : 0.26f);
        float high = flight.Middle(flight.Along) + (up ? -0.015f : -0.045f) + (0.012f + 0.010f * big) * bob;
        high = MathF.Min(high, Gait.Highest(s, 1, stance.Left.Foot, stance.Shift.X, stance.Shift.Z) + leftSlack);
        stance.Shift.Y = MathF.Min(high, Gait.Highest(s, -1, stance.Right.Foot, stance.Shift.X, stance.Shift.Z) + rightSlack);

        Arm(ref stance.Left, 1, -ahead);
        Arm(ref stance.Right, -1, ahead);
        return stance;

        void Arm(ref SideStance half, int side, float swing)
        {
            float arms = how.Arms * (0.75f + 0.35f * big);
            half.Hand = Stance.Arm(s, side, 0.05f + 0.26f * swing * arms, 0.34f + how.Elbow + (0.14f * swing + 0.35f * big) * arms, 0.19f, 0.04f);
            half.Shoulder = new(how.Shoulders, 0.09f * swing * arms);
            half.Curl = float.Lerp(0.45f, 1.4f, how.Fist);
        }

        void Leg(ref SideStance leg, int side, float p, in Flight on, out float slack)
        {
            float landed = front - length * p, ankle = s[Skeleton.Side(Joint.LeftFoot, side)].Y;
            Vector2 from = Place(landed, on);
            float push = up ? 0.55f : 0.60f, toes = up ? -0.10f : 0.42f;
            Vector2 at;
            if (p < Standing)
            {
                float u = p / Standing;
                at = from;
                leg.FootPitch = toes * (1 - Terrain.Smooth(0, 0.20f, u)) + push * Terrain.Smooth(0.62f, 1.02f, u);
                slack = 0.06f * Terrain.Smooth(0.7f, 1, u);
            }
            else
            {
                float u = (p - Standing) / (1 - Standing), arc = MathF.Sin(MathF.PI * u);
                Vector2 to = Place(landed + length, on);
                at = up ? new(float.Lerp(from.X, to.X, Terrain.Smooth(0.12f, 1, u)) - 0.07f * MathF.Sin(MathF.PI * MathF.Min(u * 1.6f, 1)), float.Lerp(from.Y, to.Y, Terrain.Smooth(0, 0.62f, u)) + 0.075f * arc)
                    : new(float.Lerp(from.X, to.X, Terrain.Smooth(0, 0.80f, u)), float.Lerp(from.Y, to.Y, Terrain.Smooth(0.22f, 1, u)) + 0.050f * arc);
                leg.FootPitch = float.Lerp(push, toes, Terrain.Smooth(0.05f, 0.75f, u));
                slack = 0.06f * (1 - Terrain.Smooth(0, 0.25f, u)) + 0.35f * arc;
            }
            // While the heel is up the foot stands on its ball.
            float pitch = MathF.Max(leg.FootPitch, 0);
            var pivot = (s[Skeleton.Side(Joint.LeftToes, side)] - s[Skeleton.Side(Joint.LeftFoot, side)]) with { X = 0, Y = -ankle };
            var rolled = pivot + Vector3.Transform(-pivot, Pose.Turn(pitch));
            leg.Toes = -pitch * 0.9f * (p < Standing ? 1 : 0.3f);
            leg.Foot = new(0.082f * side + how.Width * side, at.Y + ankle + rolled.Y, s[Joint.Hips].Z + at.X + rolled.Z);
            leg.Knee = new(0.07f * side, 0, 1);
        }

        // The middle of the step that is so far ahead of the body: how far ahead, and how high.
        Vector2 Place(float ahead, in Flight on)
        {
            float along = on.Along + (up ? ahead : -ahead), heel = up ? -0.09f : 0.075f;
            float height = on.Height(along);
            if (along < 0) along = MathF.Min(along, -0.17f);
            else if (along < on.Run * on.Count) along = (MathF.Floor(along / on.Run) + 0.5f) * on.Run + heel;
            return new((along - on.Along) * (up ? 1 : -1), height);
        }
    }
}
