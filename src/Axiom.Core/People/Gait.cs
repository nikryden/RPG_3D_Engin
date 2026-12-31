using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>
/// Walking and running. A foot on the ground moves backwards under the body exactly as fast as the body moves forward,
/// so it stands still in the world. Everything else follows from the feet.
/// </summary>
public static class Gait
{
    /// <summary>
    /// Meters that both feet together carry the body: one step left and one right. People walk faster with longer and
    /// quicker steps, and run faster almost only with longer ones.
    /// </summary>
    public static float StrideLength(float speed, Manner? manner = null)
    {
        float strides = float.Lerp(0.62f + 0.24f * speed, 1.33f + 0.05f * speed, Running(speed)); // per second
        return MathF.Max(speed / strides, 0.32f) * (manner?.Step ?? 1);
    }

    /// <summary>0 for walking and 1 for running.</summary>
    public static float Running(float speed) => Terrain.Smooth(2.1f, 3.2f, speed);

    /// <summary>The part of the time that a foot is on the ground. When it is less than half, there are moments in the air.</summary>
    public static float Standing(float speed) => float.Lerp(0.655f - 0.025f * MathF.Min(speed, 3), 0.455f - 0.030f * MathF.Min(speed, 6.5f), Running(speed));

    /// <summary>The part of the way of a standing foot that lies in front of the hips.</summary>
    private static float Front(float speed, Manner? manner) => StrideLength(speed, manner) * Standing(speed) * float.Lerp(0.42f, 0.40f, Running(speed));

    /// <summary>Where the middle of the sole lands: meters to its own side, and ahead of the body.</summary>
    public static (float Across, float Ahead) Landing(float speed, Manner? manner = null) =>
        (float.Lerp(0.070f, 0.038f, Running(speed)) + (manner?.Width ?? 0), Front(speed, manner) + 0.055f);

    /// <summary>
    /// The stride goes up by 1 for two steps, and the left foot lands at whole numbers. Ground gives the height at x and z.
    /// Each step has four moments, an eighth of a stride apart: contact (the heel lands), down (the knee gives way and
    /// the body is lowest), passing (one leg swings past the other) and up (the body is highest, on a stretched leg).
    /// </summary>
    public static Stance At(Skeleton s, float stride, float speed, Manner? how = null, Func<float, float, float>? ground = null)
    {
        how ??= Manner.Calm;
        float phase = stride - MathF.Floor(stride), turn = phase * MathF.Tau, run = Running(speed), walk = 1 - run;
        float brisk = Math.Clamp(speed / 1.7f, 0, 1.15f), sprint = Terrain.Smooth(3, 6, speed), onGround = Standing(speed);
        var stance = Stance.Standing(s);
        stance.Left = Leg(s, stance.Left, 1, phase, speed, run, how, ground, out float leftSlack);
        stance.Right = Leg(s, stance.Right, -1, (phase + 0.5f) % 1, speed, run, how, ground, out float rightSlack);

        // Bob is -1 at "down" and 1 at "up". A runner is lowest on the bent leg and highest in the air.
        float bob = float.Lerp(-MathF.Sin(2 * turn - 0.12f), -MathF.Cos(2 * (turn - onGround * MathF.PI * 0.85f)), run) * how.Bounce;
        // Late follows it a little behind: it is how the chest and the head get what the hips already did.
        float late = float.Lerp(-MathF.Sin(2 * turn - 0.85f), -MathF.Cos(2 * (turn - onGround * MathF.PI * 0.85f) - 0.8f), run) * how.Bounce;
        // Ahead is 1 when the left foot is in front. Over is 1 when the left leg carries, and -1 for the right one.
        float ahead = MathF.Cos(turn - 0.10f), over = MathF.Sin(turn + 0.45f), twist = brisk * how.Twist, sway = brisk * how.Sway;

        // The hips turn with the leg in front, and sink on the side of the free leg. The shoulders do the opposite of
        // both, a little later, so the back bends into a soft S and back again with every step.
        stance.Hips = new(float.Lerp(0.030f - 0.022f * bob * brisk, 0.17f + 0.09f * sprint - 0.035f * bob, run), -float.Lerp(0.125f, 0.17f, run) * twist * ahead, float.Lerp(0.078f, 0.070f, run) * sway * over);
        stance.Spine = new(float.Lerp(0.020f - 0.020f * late * brisk, 0.06f + 0.03f * sprint - 0.03f * late, run), float.Lerp(0.15f, 0.22f, run) * twist * MathF.Cos(turn - 0.30f), -float.Lerp(0.070f, 0.060f, run) * sway * MathF.Sin(turn + 0.25f));
        stance.Chest = new(float.Lerp(0.010f - 0.022f * late * brisk, 0.02f - 0.03f * late, run), float.Lerp(0.19f, 0.27f, run) * twist * MathF.Cos(turn - 0.48f), -float.Lerp(0.045f, 0.050f, run) * sway * MathF.Sin(turn + 0.05f));
        // The weight moves over the foot that carries, falls into each step and is slowed by it.
        stance.Shift = new(float.Lerp(0.028f, 0.012f, run) * sway * over, float.Lerp((-0.050f + 0.030f * bob) * MathF.Min(brisk, 1), -0.075f + 0.045f * bob, run), 0.014f * walk * brisk * MathF.Cos(2 * turn + 0.5f));
        // The eyes stay on the way, but the head is not a rock: it nods after each step, and leans with the shoulders.
        stance.Look = new(0.05f * twist * MathF.Cos(turn - 0.6f), 0.02f + 0.05f * run - float.Lerp(0.030f, 0.045f, run) * late * brisk);
        stance.Tilt = -float.Lerp(0.035f, 0.045f, run) * sway * MathF.Sin(turn - 0.15f);

        // The hips are only as high as the legs that carry them can reach.
        float high = stance.Shift.Y;
        high = SmoothLeast(high, Highest(s, 1, stance.Left.Foot, stance.Shift.X, stance.Shift.Z) + leftSlack);
        high = SmoothLeast(high, Highest(s, -1, stance.Right.Foot, stance.Shift.X, stance.Shift.Z) + rightSlack);
        stance.Shift.Y = high;

        Arm(ref stance.Left, 1, turn + MathF.PI);
        Arm(ref stance.Right, -1, turn);
        return stance;

        // Arms are pendulums that hang from moving shoulders: shoulder first, then elbow, then hand, like a whip.
        // The turn is 0 when this arm is about to be in front.
        void Arm(ref SideStance half, int side, float at)
        {
            float shoulder = MathF.Cos(at - 0.20f), upper = MathF.Cos(at - 0.34f), lower = MathF.Cos(at - 0.95f), hand = -MathF.Sin(at - 1.1f), arms = how.Arms * MathF.Min(brisk, 1.05f);
            // Walking, an arm swings further to the front than to the back. Running, elbows go back and hands come up.
            float slow = (0.43f * upper + 0.06f) * arms, fast = (0.68f + 0.27f * sprint) * MathF.Min(how.Arms, 1.2f) * upper - 0.30f;
            float bend = float.Lerp(MathF.Max(0.20f + how.Elbow + arms * (0.20f + 0.24f * lower), 0.06f), 1.72f + 0.42f * lower - 0.18f * MathF.Max(-upper, 0), run);
            half.Hand = Stance.Arm(s, side, float.Lerp(slow, fast, run), bend, float.Lerp(0.16f, 0.24f + 0.16f * MathF.Max(-upper, 0), run), float.Lerp(0.05f + 0.13f * MathF.Max(lower, 0) * arms, 0.16f + 0.34f * MathF.Max(lower, 0), run));
            half.Shoulder = new(how.Shoulders + 0.022f * brisk * late + float.Lerp(0.02f, 0.05f, run) * MathF.Abs(shoulder) * brisk, float.Lerp(0.13f, 0.24f, run) * shoulder * MathF.Min(how.Arms, 1.2f) * brisk);
            half.Wrist = float.Lerp(0.05f + 0.24f * hand * arms, 0.12f * hand, run);
            half.Curl = float.Lerp(float.Lerp(0.42f + 0.10f * hand * arms, 1.4f, how.Fist), 1.15f + 0.25f * how.Fist, run);
        }
    }

    private static SideStance Leg(Skeleton s, SideStance leg, int side, float p, float speed, float run, Manner how, Func<float, float, float>? ground, out float slack)
    {
        float length = StrideLength(speed, how), down = Standing(speed), way = length * down, eager = MathF.Min(speed / 1.4f, 1), sprint = Terrain.Smooth(3, 6, speed);
        float front = Front(speed, how), back = front - way;
        // Walkers land on the heel with the toes up, runners almost flat.
        float strike = float.Lerp(-0.36f * MathF.Min(how.Lift, 1), -0.05f, run) * eager, push = float.Lerp((0.42f + 0.45f * eager) * float.Lerp(1, how.Lift, 0.3f), 1.10f, run);
        float z, lift = 0, pitch;
        if (p < down)
        {
            float u = p / down;
            z = front - length * p;
            // The heel comes off the ground halfway, long before the foot leaves it.
            pitch = strike * (1 - Terrain.Smooth(0, 0.17f, u)) + push * HeelOff(u);
            leg.Toes = -MathF.Max(pitch, 0) * 0.92f;
            slack = 0;
        }
        else
        {
            // Through the air, starting and ending with the speed of the ground.
            float u = (p - down) / (1 - down), slope = -(1 - down) / down;
            // Walking, the foot hurries to pass the other one and then reaches out.
            float v = u + 1.6f * (1 - run) * u * u * (1 - u) * (1 - u), u2 = v * v, u3 = u2 * v, off = push * HeelOff(1);
            z = back + way * ((u3 - 2 * u2 + v) * slope + 3 * u2 - 2 * u3 + (u3 - u2) * slope);
            // First the knee bends and the heel swings up behind, higher the faster. Then the shin swings out to the front.
            float fold = MathF.Sin(MathF.PI * MathF.Pow(u, 0.66f)), late = MathF.Sin(MathF.PI * u);
            pitch = float.Lerp(off, strike, Terrain.Smooth(0.05f, 0.86f, u)) + (run * (0.50f + 0.45f * sprint) + (1 - run) * 0.30f * eager * how.Lift) * MathF.Sin(MathF.PI * MathF.Pow(u, 0.72f)) - 0.10f * eager * (1 - run) * late * u;
            lift = float.Lerp(0.080f * eager * how.Lift, 0.21f + 0.19f * sprint, run) * MathF.Pow(MathF.Max(fold, 0), 1.15f) + 0.014f * late;
            leg.Toes = -off * 0.92f * (1 - Terrain.Smooth(0, 0.3f, u));
            slack = 0.35f * late;
        }

        Joint J(Joint left) => Skeleton.Side(left, side);
        Vector3 ankle = s[J(Joint.LeftFoot)], ball = s[J(Joint.LeftToes)];
        float x = Landing(speed, how).Across * side;
        z += s[Joint.Hips].Z;
        // The foot rolls over the heel when it lands, and over the ball of the foot when it leaves.
        var pivot = pitch < 0 ? new Vector3(0, -ankle.Y, -0.055f) : (ball - ankle) with { Y = -ankle.Y };
        var place = new Vector3(x, ankle.Y, z) + pivot + Vector3.Transform(-pivot, Pose.Turn(pitch));
        if (ground is not null)
        {
            // The foot follows the ground, more or less steep.
            float here = ground(x, z), ahead = ground(x, z + 0.12f), behind = ground(x, z - 0.08f);
            place.Y += here;
            pitch -= MathF.Atan((ahead - behind) / 0.20f) * 0.9f;
        }
        leg.Foot = place + new Vector3(0, lift, 0);
        leg.FootPitch = pitch;
        leg.Knee = new(float.Lerp(0.10f, 0.05f, run) * side, 0, 1);
        return leg;
    }

    /// <summary>How far a foot has rolled onto its toes, over the time it stands.</summary>
    private static float HeelOff(float u) => MathF.Pow(Terrain.Smooth(0.47f, 1.04f, u), 1.08f);

    /// <summary>How far the hips can be shifted up before a leg is stretched.</summary>
    public static float Highest(Skeleton s, int side, Vector3 foot, float sideways, float ahead = 0)
    {
        var hip = s[Skeleton.Side(Joint.LeftLeg, side)];
        float leg = (s.Length(Joint.LeftLeg, Joint.LeftKnee) + s.Length(Joint.LeftKnee, Joint.LeftFoot)) * 0.993f;
        float dx = foot.X - hip.X - sideways, dz = foot.Z - hip.Z - ahead;
        return foot.Y + MathF.Sqrt(MathF.Max(leg * leg - dx * dx - dz * dz, 0.05f)) - hip.Y;
    }

    private static float SmoothLeast(float a, float b)
    {
        const float soft = 0.025f;
        float h = MathF.Max(soft - MathF.Abs(a - b), 0) / soft;
        return MathF.Min(a, b) - h * h * soft / 4;
    }
}
