using System.Numerics;
using static Axiom.Core.World.Terrain;

namespace Axiom.Core.People;

/// <summary>
/// Splitting wood, over and over: swing the axe, take the next log with the right hand, and put it on the block. Places
/// are in the space of the body, seconds count from the start of a round.
/// </summary>
public static class Chopping
{
    /// <summary>A round, and in it: the axe hits, a log is taken from the ground, and it stands on the block.</summary>
    public const float Round = 7.4f, Hit = 2.16f, Free = 2.75f, Taken = 4.15f, Placed = 5.55f;

    /// <summary>The top of the block where the log stands, and where the next log lies.</summary>
    public static readonly Vector3 Block = new(0, 0.44f, 0.90f), Supply = new(-0.52f, 0.085f, 0.36f);
    /// <summary>Half the length of a log, and its thickness.</summary>
    public const float Half = 0.17f, Radius = 0.082f;

    private static Quaternion Lying => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.35f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);

    /// <summary>The middle of the log in the hand, or null.</summary>
    public static (Vector3 At, Quaternion Turn)? Log(float time)
    {
        float t = time % Round;
        if (t is < Taken or >= Placed) return null;
        float k = Smooth(Taken, Placed - 0.1f, t);
        var at = Vector3.Lerp(Supply, Block + new Vector3(0, Half, 0), k) + new Vector3(-0.05f, 0.24f, 0) * MathF.Sin(k * MathF.PI);
        return (at, Quaternion.Slerp(Lying, Quaternion.Identity, Smooth(0.1f, 0.85f, k)));
    }

    /// <summary>The logs that wait on the ground, the one that is taken first last.</summary>
    public static (Vector3 At, Quaternion Turn) Waiting(int number) =>
        (Supply + new Vector3(-0.19f * (number % 2) - 0.02f * number, 0.15f * (number / 2), 0.03f * number), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.17f * (number % 3)) * Lying);

    /// <summary>The axe. In between it hangs from the left hand, unless both hands are asked for.</summary>
    internal static Acts.Shaft Axe(float time, bool both = false)
    {
        float t = time % Round;
        float up = Smooth(0.30f, 1.54f, t) * (1 - MathF.Pow(Smooth(1.66f, 2.18f, t), 1.6f)), down = Smooth(1.66f, 2.18f, t), aside = both ? 0 : Smooth(Free, 3.5f, t) * (1 - Smooth(5.9f, 6.9f, t)), ready = 1 - down + Smooth(5.9f, 6.9f, t);
        float turn = float.Lerp(float.Lerp(-0.28f, 0.95f, MathF.Min(ready, 1)), 2.35f, up);
        var butt = Vector3.Lerp(Vector3.Lerp(new(0, 0.86f, 0.22f), new(0.03f, 0.84f, 0.27f), MathF.Min(ready, 1)), new(0.02f, 1.42f, 0.25f), up);
        var way = new Vector3(-0.10f * up, MathF.Sin(turn), MathF.Cos(turn));
        butt = Vector3.Lerp(butt, new(0.27f, 0.82f, 0.13f), aside);
        way = Vector3.Normalize(Vector3.Lerp(way, new(0.50f, -0.66f, 0.46f), aside));
        return new(butt, butt + way * 0.74f);
    }

    internal static Stance At(Skeleton s, float time)
    {
        float t = time % Round;
        var stance = Stance.Standing(s);
        var axe = Axe(t);
        float up = Math.Clamp((axe.Head.Y - 0.7f) / 1.1f, 0, 1), aside = Smooth(Free + 0.2f, 3.8f, t) * (1 - Smooth(5.8f, 6.7f, t));
        // Down to the right for the log, then forward to the block.
        float low = Smooth(Free, Taken - 0.45f, t) * (1 - Smooth(Taken + 0.1f, Placed - 0.35f, t)), far = Smooth(Taken + 0.4f, Placed - 0.1f, t) * (1 - Smooth(Placed + 0.05f, 6.5f, t));
        float work = 1 - MathF.Max(low, far);
        stance.Shift = new Vector3(0, -0.03f - 0.05f * (1 - up), -0.03f * (1 - up)) * work + low * new Vector3(-0.08f, -0.40f, 0.02f) + far * new Vector3(-0.02f, -0.09f, 0.10f);
        stance.Hips = new Vector3(float.Lerp(0.20f, -0.02f, up), 0, 0) * work + low * new Vector3(0.62f, -0.20f, 0.10f) + far * new Vector3(0.50f, 0.10f, 0);
        stance.Spine = new Vector3(float.Lerp(0.24f, -0.08f, up), 0, 0) * work + low * new Vector3(0.34f, -0.14f, 0.12f) + far * new Vector3(0.30f, 0.12f, 0.04f);
        stance.Chest = new Vector3(float.Lerp(0.18f, -0.06f, up), 0, 0) * work + low * new Vector3(0.18f, -0.10f, 0.08f) + far * new Vector3(0.18f, 0.12f, 0.04f);
        stance.Look = new Vector2(0, 0.42f) * work + low * new Vector2(-0.45f, 0.95f) + far * new Vector2(0, 0.60f);
        stance.Left.Foot.X += 0.09f;
        stance.Right.Foot.X -= 0.09f;
        stance = Acts.Holding(stance, axe, right: 0.62f - 0.42f * (1 - up), left: 0.06f);

        // The right hand leaves the axe for the log: on top of it on the ground, beside it on the block.
        var (at, turn) = t < Taken ? (Supply, Lying) : t < Placed ? Log(t)!.Value : (Block + new Vector3(-0.10f, Half + 0.10f, -0.12f) * Smooth(Placed, 6.1f, t) + new Vector3(0, Half, 0), Quaternion.Identity);
        float upright = MathF.Abs(Vector3.Transform(Vector3.UnitY, turn).Y);
        var hand = at + Vector3.Lerp(new(0.01f, Radius + 0.045f, -0.075f), new(-Radius - 0.035f, 0.065f, -0.075f), upright);
        // It leaves the place where the axe was, and does not follow it to the left.
        if (aside > 0) stance.Right.Hand = Vector3.Lerp(Acts.Holding(stance, Axe(t, both: true), right: 0.62f - 0.42f * (1 - up), left: 0.06f).Right.Hand, hand, aside);
        stance.Right.Curl = float.Lerp(1.25f, 0.62f, aside);
        stance.Right.Elbow = Vector3.Lerp(stance.Right.Elbow, new(-0.9f, -0.2f, -0.6f), aside);
        return stance;
    }
}

/// <summary>Taking something up from the ground and putting it down again, with both arms.</summary>
public static class Lifting
{
    /// <summary>How long it takes, and the moment when the thing changes from the ground to the arms or back.</summary>
    public const float Seconds = 1.5f, Moment = 0.65f;

    private static float Down(float time) => Smooth(0, Moment, time) * (1 - Smooth(Moment + 0.10f, Seconds, time));

    /// <summary>The middle of an armful of wood, in the space of the body.</summary>
    public static Vector3 Arms(Act act, float time) => Vector3.Lerp(new(0, 1.02f, 0.30f), new(0, 0.40f, 0.50f), act is Act.Pick or Act.Put ? Down(time) : 0);

    internal static Stance At(Skeleton s, Act act, float time)
    {
        float down = Down(time);
        var stance = Stance.Standing(s);
        stance.Shift = new(0, -0.01f - 0.30f * down, -0.12f * down);
        stance.Hips = new(0.68f * down, 0, 0);
        stance.Spine = new(0.02f + 0.34f * down, 0, 0);
        stance.Chest = new(0.22f * down, 0, 0);
        stance.Look = new(0, 0.2f + 0.7f * down);
        stance.Left.Foot.Z += 0.10f * down;
        stance.Right.Foot.Z -= 0.10f * down;
        var at = Arms(act, time);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Hand = Vector3.Lerp(half.Hand, at + new Vector3(0.15f * side, -0.03f, -0.07f), down);
            half.Curl = 0.32f + 0.3f * down;
        }
        stance.HandsFixed = down;
        return stance;
    }
}
