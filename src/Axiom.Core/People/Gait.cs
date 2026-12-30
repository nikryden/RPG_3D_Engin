using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>
/// Walking and running. A foot on the ground moves backwards under the body exactly as fast as the body moves forward,
/// so it stands still in the world. Everything else follows from the feet.
/// </summary>
public static class Gait
{
    /// <summary>Meters that both feet together carry the body: one step left and one right.</summary>
    public static float StrideLength(float speed) => 1.1f + 0.28f * speed;

    /// <summary>0 for walking and 1 for running.</summary>
    public static float Running(float speed) => Terrain.Smooth(2.2f, 4.2f, speed);

    /// <summary>The part of the time that a foot is on the ground.</summary>
    public static float Standing(float speed) => float.Lerp(0.62f, 0.35f, Math.Clamp((speed - 1) / 4.5f, 0, 1));

    /// <summary>The stride goes up by 1 for two steps, and the left foot lands at whole numbers. Ground gives the height at x and z.</summary>
    public static Stance At(Skeleton s, float stride, float speed, Func<float, float, float>? ground = null)
    {
        float phase = stride - MathF.Floor(stride), turn = phase * MathF.Tau, run = Running(speed);
        float brisk = Math.Clamp(speed / 2.6f, 0, 1.2f), onGround = Standing(speed);
        var stance = Stance.Standing(s);
        stance.Left = Leg(s, stance.Left, 1, phase, speed, run, ground, out float leftSlack);
        stance.Right = Leg(s, stance.Right, -1, (phase + 0.5f) % 1, speed, run, ground, out float rightSlack);

        // The hip on the side of the forward leg goes forward, and the shoulders turn the other way.
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn), wave = MathF.Cos((phase - onGround / 2) * 2 * MathF.Tau);
        stance.Hips = new(0.02f + 0.10f * run, -0.11f * brisk * cos, 0.045f * brisk * sin);
        stance.Spine = new(0.02f * brisk + 0.06f * run, 0.12f * brisk * cos, -0.04f * brisk * sin);
        stance.Chest = new(0.02f * brisk, 0.12f * brisk * cos, -0.015f * brisk * sin);
        stance.Shift = new(0.016f * sin * (1 - run), -0.012f - 0.012f * brisk - 0.045f * run - 0.032f * run * wave, 0);
        stance.Look = new(0, 0.03f + 0.05f * run);

        // The hips are only as high as the legs that carry them can reach.
        float high = stance.Shift.Y;
        high = SmoothLeast(high, Highest(s, 1, stance.Left.Foot, stance.Shift.X) + leftSlack);
        high = SmoothLeast(high, Highest(s, -1, stance.Right.Foot, stance.Shift.X) + rightSlack);
        stance.Shift.Y = high;

        float swing = (0.18f + 0.36f * brisk) * float.Lerp(1, 1.15f, run), late = MathF.Cos(turn - 0.25f);
        stance.Left.Hand = Hand(1, -late);
        stance.Right.Hand = Hand(-1, late);
        stance.Left.Curl = stance.Right.Curl = float.Lerp(0.4f, 1.1f, run);
        return stance;

        Vector3 Hand(int side, float forward)
        {
            float bend = float.Lerp(0.30f + 0.22f * brisk * (0.5f + 0.5f * forward), 1.45f + 0.25f * forward, run);
            return Stance.Arm(s, side, swing * forward - 0.04f - 0.05f * run, bend, 0.15f + 0.05f * run, 0.10f + 0.34f * run * (0.5f + 0.5f * forward));
        }
    }

    private static SideStance Leg(Skeleton s, SideStance leg, int side, float p, float speed, float run, Func<float, float, float>? ground, out float slack)
    {
        float length = StrideLength(speed), down = Standing(speed), way = length * down;
        float front = way * 0.43f, back = front - way, strike = -0.32f * (1 - run) * MathF.Min(speed / 1.2f, 1), push = 0.55f + 0.30f * MathF.Min(speed / 2, 1);
        float z, lift = 0, pitch;
        if (p < down)
        {
            float u = p / down;
            z = front - length * p;
            pitch = strike * (1 - Terrain.Smooth(0, 0.18f, u)) + push * MathF.Pow(Terrain.Smooth(0.50f, 1, u), 1.3f);
            leg.Toes = -MathF.Max(pitch, 0);
            slack = 0;
        }
        else
        {
            // Through the air, starting and ending with the speed of the ground.
            float u = (p - down) / (1 - down), slope = -(1 - down) / down;
            float u2 = u * u, u3 = u2 * u;
            z = back + way * ((u3 - 2 * u2 + u) * slope + 3 * u2 - 2 * u3 + (u3 - u2) * slope);
            pitch = float.Lerp(push, strike, Terrain.Smooth(0, 0.8f, u)) + 0.35f * run * MathF.Sin(MathF.PI * u);
            lift = float.Lerp(0.035f + 0.02f * speed, 0.30f, run) * MathF.Sin(MathF.PI * MathF.Pow(u, 0.8f));
            leg.Toes = -MathF.Max(push, 0) * (1 - Terrain.Smooth(0, 0.35f, u));
            slack = 0.35f * MathF.Sin(MathF.PI * u);
        }

        Joint J(Joint left) => Skeleton.Side(left, side);
        Vector3 ankle = s[J(Joint.LeftFoot)], ball = s[J(Joint.LeftToes)];
        float x = s[Joint.LeftLeg].X * float.Lerp(0.82f, 0.45f, run) * side;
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
        leg.Knee = new(0.08f * side, 0, 1);
        return leg;
    }

    /// <summary>How far the hips can be shifted up before a leg is stretched.</summary>
    public static float Highest(Skeleton s, int side, Vector3 foot, float sideways)
    {
        var hip = s[Skeleton.Side(Joint.LeftLeg, side)];
        float leg = (s.Length(Joint.LeftLeg, Joint.LeftKnee) + s.Length(Joint.LeftKnee, Joint.LeftFoot)) * 0.993f;
        float dx = foot.X - hip.X - sideways, dz = foot.Z - hip.Z;
        return foot.Y + MathF.Sqrt(MathF.Max(leg * leg - dx * dx - dz * dz, 0.05f)) - hip.Y;
    }

    private static float SmoothLeast(float a, float b)
    {
        const float soft = 0.025f;
        float h = MathF.Max(soft - MathF.Abs(a - b), 0) / soft;
        return MathF.Min(a, b) - h * h * soft / 4;
    }
}
