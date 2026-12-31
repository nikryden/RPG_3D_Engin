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
    public static float StrideLength(float speed)
    {
        float strides = float.Lerp(0.62f + 0.24f * speed, 1.33f + 0.05f * speed, Running(speed)); // per second
        return MathF.Max(speed / strides, 0.32f);
    }

    /// <summary>0 for walking and 1 for running.</summary>
    public static float Running(float speed) => Terrain.Smooth(2.1f, 3.2f, speed);

    /// <summary>The part of the time that a foot is on the ground. When it is less than half, there are moments in the air.</summary>
    public static float Standing(float speed) => float.Lerp(0.655f - 0.025f * MathF.Min(speed, 3), 0.455f - 0.030f * MathF.Min(speed, 6.5f), Running(speed));

    /// <summary>The part of the way of a standing foot that lies in front of the hips.</summary>
    private static float Front(float speed) => StrideLength(speed) * Standing(speed) * float.Lerp(0.45f, 0.41f, Running(speed));

    /// <summary>Where the middle of the sole lands: meters to its own side, and ahead of the body.</summary>
    public static (float Across, float Ahead) Landing(float speed) => (float.Lerp(0.075f, 0.040f, Running(speed)), Front(speed) + 0.055f);

    /// <summary>The stride goes up by 1 for two steps, and the left foot lands at whole numbers. Ground gives the height at x and z.</summary>
    public static Stance At(Skeleton s, float stride, float speed, Func<float, float, float>? ground = null)
    {
        float phase = stride - MathF.Floor(stride), turn = phase * MathF.Tau, run = Running(speed);
        float brisk = Math.Clamp(speed / 1.9f, 0, 1.1f), sprint = Terrain.Smooth(3, 6, speed), onGround = Standing(speed);
        var stance = Stance.Standing(s);
        stance.Left = Leg(s, stance.Left, 1, phase, speed, run, ground, out float leftSlack);
        stance.Right = Leg(s, stance.Right, -1, (phase + 0.5f) % 1, speed, run, ground, out float rightSlack);

        // Hips and shoulders turn against each other, and both follow the legs a little late. Wave is 1 when a leg stands
        // below the body: walking is highest there, and running lowest.
        float swingTurn = turn - 0.20f, cos = MathF.Cos(swingTurn), middle = turn - onGround * MathF.PI, wave = MathF.Cos(2 * middle), over = MathF.Cos(middle);
        // Over is 1 when the left leg carries and -1 when the right one does. The free side of the hips sinks.
        stance.Hips = new(float.Lerp(0.03f, 0.11f + 0.05f * sprint, run), float.Lerp(-0.075f, -0.13f, run) * brisk * cos, (0.055f + 0.02f * run) * brisk * over);
        stance.Spine = new(float.Lerp(0.015f, 0.05f, run) + 0.012f * wave * brisk, float.Lerp(0.07f, 0.16f, run) * brisk * cos, -0.045f * brisk * over);
        stance.Chest = new(0.015f, float.Lerp(0.11f, 0.20f, run) * brisk * MathF.Cos(swingTurn - 0.15f), -0.022f * brisk * over);
        stance.Shift = new(float.Lerp(0.022f, 0.008f, run) * brisk * over, -0.010f + 0.014f * wave * brisk * (1 - run) - run * (0.050f + 0.040f * wave), 0);
        stance.Look = new(0, 0.02f + 0.04f * run);

        // The hips are only as high as the legs that carry them can reach.
        float high = stance.Shift.Y;
        high = SmoothLeast(high, Highest(s, 1, stance.Left.Foot, stance.Shift.X) + leftSlack);
        high = SmoothLeast(high, Highest(s, -1, stance.Right.Foot, stance.Shift.X) + rightSlack);
        stance.Shift.Y = high;

        stance.Left.Hand = Hand(1, -MathF.Cos(turn - 0.28f), -MathF.Cos(turn - 0.75f));
        stance.Right.Hand = Hand(-1, MathF.Cos(turn - 0.28f), MathF.Cos(turn - 0.75f));
        stance.Left.Curl = stance.Right.Curl = float.Lerp(0.42f, 1.15f, run);
        return stance;

        // Late is where the lower arm is: it trails behind the upper arm like the end of a whip.
        Vector3 Hand(int side, float forward, float late)
        {
            // Walking, an arm swings further to the front than to the back. Running, elbows go back and hands come up.
            float walk = (0.29f * forward + 0.05f) * brisk, race = (0.60f + 0.22f * sprint) * forward - 0.24f;
            float bend = float.Lerp(0.20f + brisk * (0.16f + 0.17f * late), 1.62f + 0.34f * late - 0.22f * MathF.Max(-forward, 0), run);
            return Stance.Arm(s, side, float.Lerp(walk, race, run), bend, float.Lerp(0.13f, 0.21f, run), float.Lerp(0.05f + 0.06f * MathF.Max(late, 0), 0.20f + 0.26f * MathF.Max(late, 0), run));
        }
    }

    private static SideStance Leg(Skeleton s, SideStance leg, int side, float p, float speed, float run, Func<float, float, float>? ground, out float slack)
    {
        float length = StrideLength(speed), down = Standing(speed), way = length * down, eager = MathF.Min(speed / 1.4f, 1), sprint = Terrain.Smooth(3, 6, speed);
        float front = Front(speed), back = front - way;
        // Walkers land on the heel with the toes up, runners almost flat.
        float strike = float.Lerp(-0.34f, -0.05f, run) * eager, push = float.Lerp(0.42f + 0.42f * eager, 1.05f, run);
        float z, lift = 0, pitch;
        if (p < down)
        {
            float u = p / down;
            z = front - length * p;
            // The heel comes off the ground halfway, long before the foot leaves it.
            pitch = strike * (1 - Terrain.Smooth(0, 0.17f, u)) + push * MathF.Pow(Terrain.Smooth(0.49f, 1.04f, u), 1.35f);
            leg.Toes = -MathF.Max(pitch, 0) * 0.92f;
            slack = 0;
        }
        else
        {
            // Through the air, starting and ending with the speed of the ground.
            float u = (p - down) / (1 - down), slope = -(1 - down) / down;
            float u2 = u * u, u3 = u2 * u, off = push * MathF.Pow(Terrain.Smooth(0.49f, 1.04f, 1), 1.35f);
            z = back + way * ((u3 - 2 * u2 + u) * slope + 3 * u2 - 2 * u3 + (u3 - u2) * slope);
            // First the knee bends and the heel swings up behind, higher the faster. Then the shin swings out to the front.
            float fold = MathF.Sin(MathF.PI * MathF.Pow(u, 0.66f)), late = MathF.Sin(MathF.PI * u);
            pitch = float.Lerp(off, strike, Terrain.Smooth(0.05f, 0.86f, u)) + run * (0.50f + 0.45f * sprint) * MathF.Sin(MathF.PI * MathF.Pow(u, 0.72f)) - 0.10f * eager * (1 - run) * late * u;
            lift = float.Lerp(0.050f * eager, 0.20f + 0.17f * sprint, run) * MathF.Pow(MathF.Max(fold, 0), 1.15f) + 0.014f * late;
            leg.Toes = -off * 0.92f * (1 - Terrain.Smooth(0, 0.3f, u));
            slack = 0.35f * late;
        }

        Joint J(Joint left) => Skeleton.Side(left, side);
        Vector3 ankle = s[J(Joint.LeftFoot)], ball = s[J(Joint.LeftToes)];
        float x = Landing(speed).Across * side;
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
