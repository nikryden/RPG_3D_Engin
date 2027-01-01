using System.Numerics;
using static Axiom.Core.World.Terrain;

namespace Axiom.Core.People;

/// <summary>What people do when they come together: a sermon, children who play, and customers in front of a stall. Also the lighting of lamps.</summary>
public static class Gatherings
{
    /// <summary>Seconds to light or put out one lamp, and the moment when it happens.</summary>
    public const float Kindling = 3.4f, Catches = 2.1f;
    /// <summary>How far from the lamp the lamplighter stands, and how high a lamp hangs.</summary>
    public const float Away = 0.80f, Lamp = 2.11f;
    /// <summary>Seconds for one hop.</summary>
    public const float Hopping = 0.62f;

    public static Stance At(Skeleton s, Act act, float time) => act switch
    {
        Act.Kindle => Kindle(s, time), Act.Preach => Preach(s, time), Act.Hop => Hop(s, time), Act.Shop => Shop(s, time), Act.Patrol => Watch(s, time), _ => Play(s, time),
    };

    private static float Wave(float time, float seconds, float shift = 0) => MathF.Sin((time / seconds + shift) * MathF.Tau);
    /// <summary>1 during a part of every round, and 0 during the rest.</summary>
    private static float During(float time, float every, float from, float to, float soft)
    {
        float t = time % every;
        return Smooth(from - soft, from, t) * (1 - Smooth(to, to + soft, t));
    }

    /// <summary>The pole of the lamplighter: upright at first, then up to the lamp and back.</summary>
    public static Acts.Shaft Pole(float time)
    {
        float up = Smooth(0.2f, 1.5f, time) * (1 - Smooth(2.5f, Kindling, time)), poke = 0.03f * Wave(time, 0.55f) * Smooth(1.5f, 1.7f, time) * (1 - Smooth(2.2f, 2.5f, time));
        var low = Vector3.Lerp(new(-0.27f, 0.17f, 0.22f), new(-0.14f, 0.90f, 0.02f), up);
        var way = Vector3.Normalize(Vector3.Lerp(new(0, 1, 0), new Vector3(0, Lamp - 0.08f, Away - 0.05f) - low, up));
        low += way * poke;
        return new(low, low + way * 1.38f, new(0, -0.3f, 1));
    }

    private static Stance Kindle(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        float up = Smooth(0.2f, 1.5f, time) * (1 - Smooth(2.5f, Kindling, time));
        var pole = Pole(time);
        stance.Look = new(0, -0.48f * up);
        stance.Chest.X -= 0.10f * up;
        stance.Spine.X -= 0.05f * up;
        stance.Left.Foot.Z += 0.12f * up;
        stance.Right.Foot.Z -= 0.08f * up;
        // One hand holds the pole below, the other steadies it.
        stance.Right.Hand = Vector3.Lerp(pole.Butt, pole.Head, float.Lerp(0.55f, 0.08f, up)) + new Vector3(-0.035f, 0.01f, -0.07f);
        stance.Left.Hand = Vector3.Lerp(stance.Left.Hand, Vector3.Lerp(pole.Butt, pole.Head, 0.36f) + new Vector3(0.035f, 0.01f, -0.07f), up);
        stance.Right.Curl = 1.3f;
        stance.Left.Curl = float.Lerp(0.3f, 1.3f, up);
        (stance.Left.Elbow, stance.Right.Elbow) = (new(0.8f, -0.8f, -0.4f), new(-0.8f, -0.6f, -0.6f));
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>In a pulpit: the hands on its edge, then one that explains, both that open wide, and one that points up.</summary>
    private static Stance Preach(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        const float round = 23;
        float tell = During(time, round, 4, 7, 0.8f), open = During(time, round, 10, 13.5f, 1.0f), point = During(time, round, 17, 19.5f, 0.7f), beat = 0.030f * Wave(time, 0.95f);
        stance.Spine.X += 0.08f - 0.08f * open;
        stance.Chest.X -= 0.05f * open + 0.03f * point;
        stance.Chest.Y += 0.10f * Wave(time, 15);
        // The eyes go over the benches, from one side to the other.
        stance.Look = new(0.50f * Wave(time, 11), 0.16f + 0.05f * Wave(time, 7) - 0.20f * open);
        Vector3 left = new(0.28f, 1.12f, 0.45f), right = new(-0.28f, 1.12f, 0.45f);
        left = Vector3.Lerp(left, Acts.Before(s, 1, 0.24f, -0.12f + beat, 0.38f), tell);
        left = Vector3.Lerp(left, Acts.Before(s, 1, 0.56f, 0.04f + beat, 0.28f), open);
        right = Vector3.Lerp(right, Acts.Before(s, -1, 0.56f, 0.04f + beat, 0.28f), open);
        right = Vector3.Lerp(right, new(-0.24f, s[Joint.Head].Y + 0.10f + beat, 0.28f), point);
        (stance.Left.Hand, stance.Right.Hand) = (left, right);
        (stance.Left.Flat, stance.Right.Flat) = (0.9f * (1 - MathF.Max(tell, open)), 0.9f * (1 - MathF.Max(point, open)));
        stance.Left.Curl = 0.28f;
        stance.Right.Curl = float.Lerp(0.28f, 0.9f, point);
        (stance.Left.Elbow, stance.Right.Elbow) = (new(0.9f, -0.5f, -0.7f), new(-0.9f, -0.5f, -0.7f));
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>Between two runs: ready to dash, and never quite still.</summary>
    private static Stance Play(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        float bounce = MathF.Abs(Wave(time, 0.9f));
        stance.Shift.Y -= 0.05f + 0.03f * bounce;
        stance.Spine.X += 0.16f;
        stance.Look = new(0.45f * Wave(time, 2.3f), 0);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Foot.X += 0.07f * side;
            half.Hand = Stance.Arm(s, side, 0.35f + 0.10f * Wave(time, 0.9f), 1.0f, 0.55f, 0);
            half.Elbow = new(0.8f * side, -0.4f, -1);
            half.Curl = 0.35f;
        }
        return stance;
    }

    /// <summary>How high somebody is who hops.</summary>
    public static float Height(float time)
    {
        float t = time / Hopping % 1;
        return t < 0.42f ? 0 : 0.19f * MathF.Sin(MathF.PI * (t - 0.42f) / 0.58f);
    }

    /// <summary>Hops for joy, first on both feet, then on one and then on the other, and rests a little.</summary>
    private static Stance Hop(Skeleton s, float time)
    {
        float going = Smooth(0, 0.01f, time % (Hopping * 22) < Hopping * 16 ? 1 : 0);
        var stance = Acts.At(s, Act.Stand, time);
        if (going == 0) return stance;
        float t = time / Hopping % 1, high = Height(time), bend = t < 0.42f ? MathF.Sin(MathF.PI * t / 0.42f) : 0;
        int kind = (int)(time / (Hopping * 4)) % 4;
        float aside = 0.05f * Wave(time, Hopping * 2);
        stance.Shift = new(aside, high - 0.085f * bend - 0.01f, 0);
        stance.Hips = new(0.10f * bend, 0, 0);
        stance.Spine = new(0.05f + 0.12f * bend, 0.10f * Wave(time, Hopping * 2), 0);
        stance.Look = new(0.25f * Wave(time, 3.1f), 0.05f);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            bool up = kind == 1 && side > 0 || kind == 3 && side < 0;
            half.Foot.X += aside;
            half.Foot.Y += high + (up ? 0.20f : 0);
            half.Foot.Z += up ? -0.16f : 0;
            half.FootPitch = 0.55f * MathF.Min(high / 0.12f, 1) + (up ? 0.5f : 0);
            half.Hand = Stance.Arm(s, side, 0.10f + 0.25f * bend, 0.9f, 0.75f + 2.2f * high, 0);
            half.Elbow = new(0.9f * side, -0.3f, -0.8f);
            half.Curl = 0.3f;
        }
        return stance;
    }

    /// <summary>In front of a stall: looks over the goods, thinks with a hand at the chin, and points at something.</summary>
    private static Stance Shop(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        const float round = 17;
        float think = During(time, round, 3, 7.5f, 0.8f), point = During(time, round, 10, 12.5f, 0.6f);
        stance.Spine.X += 0.07f + 0.08f * point;
        stance.Look = new(0.38f * Wave(time, 8.3f) * (1 - point) + 0.10f * point, 0.40f - 0.12f * think);
        stance.Right.Hand = Vector3.Lerp(stance.Right.Hand, new(-0.045f, s[Joint.Jaw].Y - 0.115f, s[Joint.Jaw].Z + 0.075f), think);
        stance.Right.Hand = Vector3.Lerp(stance.Right.Hand, Acts.Before(s, -1, 0.10f, -0.30f + 0.02f * Wave(time, 0.8f), 0.52f), point);
        stance.Right.Curl = float.Lerp(float.Lerp(0.32f, 0.85f, think), 0.7f, point);
        stance.Right.Elbow = Vector3.Lerp(stance.Right.Elbow, new(-0.35f, -1, 0.1f), think);
        // The other arm lies across the body and carries the elbow.
        stance.Left.Hand = Vector3.Lerp(stance.Left.Hand, new(-0.07f, s[Joint.Chest].Y - 0.10f, 0.24f), think);
        stance.Left.Elbow = Vector3.Lerp(stance.Left.Elbow, new(0.9f, -0.6f, -0.3f), think);
        return stance;
    }

    /// <summary>Where a guard on watch turns the head, in radians: a while ahead, then slowly to one side and to the other.</summary>
    public static float Sweep(float time) => 0.85f * (During(time, 9, 1.6f, 3.6f, 0.9f) - During(time, 9, 5.2f, 7.2f, 0.9f));

    /// <summary>The spear of a guard stands on the ground beside the right foot.</summary>
    public static readonly Acts.Shaft Spear = new(new(-0.33f, 0.01f, 0.17f), new(-0.31f, 1.96f, 0.13f), new(0, 0, 1));

    private static Stance Watch(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        float turn = Sweep(time);
        stance.Look = new(turn, -0.03f);
        stance.Chest.Y += 0.18f * turn;
        stance.Left.Foot.X += 0.05f;
        stance.Right.Foot.X -= 0.05f;
        stance.Right.Hand = Vector3.Lerp(Spear.Butt, Spear.Head, 0.58f) + new Vector3(-0.024f, 0, -0.108f);
        stance.Right.Post = 1;
        stance.Right.Curl = 1.3f;
        stance.Right.Elbow = new(-0.45f, -1, -0.35f);
        stance.HandsFixed = 1;
        return stance;
    }
}
