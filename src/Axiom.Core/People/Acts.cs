using System.Numerics;

namespace Axiom.Core.People;

/// <summary>What somebody can be doing. The names are used in people files.</summary>
public enum Act { Stand, Sit, Sleep, Knead, Hoe, Chop, Warm, Talk, Mend, Lift }

/// <summary>The movements that belong to work and rest. Time is in seconds. Everything repeats.</summary>
public static class Acts
{
    /// <summary>How high a bench is. People sit at the place of the bench, facing away from it.</summary>
    public const float SeatHeight = 0.45f, TableHeight = 0.90f;

    public static Stance At(Skeleton s, Act act, float time) => act switch
    {
        Act.Sit => Sit(s, time), Act.Sleep => Sleep(s, time), Act.Knead => Knead(s, time), Act.Hoe => Hoe(s, time), Act.Chop => Chop(s, time),
        Act.Warm => Warm(s, time), Act.Talk => Talk(s, time), Act.Mend => Mend(s, time), Act.Lift => Lift(s, time), _ => Stand(s, time),
    };

    private static float Wave(float time, float seconds, float shift = 0) => MathF.Sin((time / seconds + shift) * MathF.Tau);

    /// <summary>Stands and breathes, with the weight slowly going from one leg to the other.</summary>
    public static Stance Stand(Skeleton s, float time)
    {
        var stance = Stance.Standing(s);
        float lean = MathF.Tanh(2.2f * Wave(time, 13)), breath = Wave(time, 4.1f);
        stance.Shift += new Vector3(0.026f * lean, -0.006f - 0.004f * MathF.Abs(lean), 0.004f * Wave(time, 7));
        stance.Hips.Z = 0.045f * lean;
        stance.Spine = new(0.01f, 0.02f * Wave(time, 9), -0.05f * lean);
        stance.Chest = new(-0.012f * breath, 0, -0.01f * lean);
        stance.Left.Hand += new Vector3(0.004f, 0.005f * breath, 0.006f * lean);
        stance.Right.Hand += new Vector3(-0.004f, 0.005f * breath, -0.006f * lean);
        return stance;
    }

    public static Stance Talk(Skeleton s, float time)
    {
        var stance = Stand(s, time);
        // Now one hand explains something, now the other, now none.
        float a = Lift(time, 7.3f, 0), b = Lift(time, 7.3f, 0.45f);
        stance.Left.Hand = Vector3.Lerp(stance.Left.Hand, Before(s, 1, 0.17f, -0.22f + 0.035f * Wave(time, 0.9f), 0.30f + 0.03f * Wave(time, 1.3f)), a);
        stance.Right.Hand = Vector3.Lerp(stance.Right.Hand, Before(s, -1, 0.15f, -0.18f + 0.035f * Wave(time, 1.1f), 0.30f + 0.03f * Wave(time, 0.8f)), b);
        stance.Look = new(0.04f * Wave(time, 3.1f), 0.05f * Wave(time, 1.7f));
        return stance;

        static float Lift(float time, float every, float shift)
        {
            float t = time / every + shift;
            t -= MathF.Floor(t);
            return World.Terrain.Smooth(0, 0.10f, t) * (1 - World.Terrain.Smooth(0.36f, 0.50f, t));
        }
    }

    public static Stance Warm(Skeleton s, float time)
    {
        var stance = Stand(s, time);
        stance.Spine.X += 0.12f;
        stance.Look = new(0.10f * Wave(time, 11), 0.32f);
        float rub = 0.02f * Wave(time, 0.7f) * MathF.Max(Wave(time, 9), 0);
        stance.Left.Hand = Before(s, 1, 0.12f, -0.20f + rub, 0.42f);
        stance.Right.Hand = Before(s, -1, 0.12f, -0.20f - rub, 0.42f);
        stance.Left.Curl = stance.Right.Curl = 0.12f;
        return stance;
    }

    /// <summary>Bends down to the lid of a chest and moves it with both hands. Takes about a second, once.</summary>
    private static Stance Lift(Skeleton s, float time)
    {
        var stance = Stand(s, time);
        float down = World.Terrain.Smooth(0, 0.30f, time) * (1 - World.Terrain.Smooth(0.45f, 1.15f, time)), up = World.Terrain.Smooth(0.30f, 0.95f, time);
        stance.Shift += new Vector3(0, -0.10f * down, -0.03f - 0.05f * down);
        stance.Hips.X = 0.12f + 0.38f * down;
        stance.Spine.X = 0.08f + 0.24f * down;
        stance.Chest.X = 0.05f + 0.10f * down;
        stance.Look = new(0, 0.55f);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Foot.Z += side > 0 ? 0.10f : -0.08f;
            half.Hand = new(0.20f * side, 0.52f + 0.50f * up, s[Joint.Hips].Z + 0.50f - 0.04f * up);
            half.Elbow = new(0.8f * side, -0.5f, -1);
            half.Curl = 0.7f;
        }
        stance.HandsFixed = 1;
        return stance;
    }

    public static Stance Sit(Skeleton s, float time)
    {
        var stance = Stand(s, time);
        // The middle of the hips is a hand above the seat.
        stance.Shift = new(0, SeatHeight + 0.115f - s[Joint.Hips].Y, -0.02f);
        stance.Hips = new(-0.10f, 0, 0);
        stance.Spine = new(0.14f, 0.03f * Wave(time, 8), 0);
        stance.Chest = new(0.10f - 0.014f * Wave(time, 4.3f), 0, 0);
        stance.Look = new(0.25f * Wave(time, 17) * MathF.Max(Wave(time, 29), 0), 0.10f);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Foot = new(0.13f * side, s[Joint.LeftFoot].Y, s[Joint.Hips].Z + (side > 0 ? 0.46f : 0.40f));
            half.Knee = new(0.25f * side, 1, 0.6f);
            half.Hand = new(0.11f * side, SeatHeight + 0.20f, s[Joint.Hips].Z + 0.33f);
            half.Elbow = new(0.7f * side, -0.2f, -1);
            half.Curl = 0.45f;
        }
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>Sits and pulls a needle through a net.</summary>
    public static Stance Mend(Skeleton s, float time)
    {
        var stance = Sit(s, time);
        float pull = time / 2.4f % 1, away = World.Terrain.Smooth(0.15f, 0.5f, pull) - World.Terrain.Smooth(0.65f, 0.95f, pull);
        stance.Look = new(0, 0.52f);
        stance.Left.Hand += new Vector3(-0.05f, 0.12f, 0.00f);
        stance.Right.Hand += new Vector3(0.05f - 0.14f * away, 0.13f + 0.16f * away, 0.02f - 0.03f * away);
        stance.Left.Curl = stance.Right.Curl = 0.8f;
        return stance;
    }

    /// <summary>On the back, at the height of the ground. The place is in the middle of the bed, with the feet forward.</summary>
    public static Stance Sleep(Skeleton s, float time)
    {
        var stance = Stand(s, 0);
        float down = 0.13f, middle = s[Joint.Hips].Y, breath = Wave(time, 5.5f);
        stance.Shift = new(0, down - middle, -s[Joint.Hips].Z);
        stance.Hips = new(-MathF.PI / 2, 0, 0);
        stance.Spine = stance.Chest = new(0.008f * breath, 0, 0);
        stance.Look = new(0.25f, -MathF.PI / 2 + 0.22f);
        float leg = s[Joint.LeftLeg].Y - s[Joint.LeftFoot].Y;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Foot = new(0.10f * side, down - 0.03f, leg * 0.985f);
            half.FootPitch = -MathF.PI / 2 + 0.45f;
            half.Knee = new(0.3f * side, 1, 0);
            half.Hand = new(0.06f * side, down + 0.155f + 0.006f * breath, -0.12f - 0.03f * side);
            half.Elbow = new(1f * side, -0.1f, -0.3f);
        }
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>Pushes dough on a table in front.</summary>
    public static Stance Knead(Skeleton s, float time)
    {
        var stance = Stance.Standing(s);
        float t = time / 1.5f % 1, push = 0.5f - 0.5f * MathF.Cos(t * MathF.Tau), side = Wave(time, 6);
        stance.Shift = new(0.01f * side, -0.03f - 0.012f * push, 0.02f + 0.035f * push);
        stance.Hips = new(0.10f + 0.04f * push, 0, 0);
        stance.Spine = new(0.16f + 0.05f * push, 0.04f * side, 0);
        stance.Chest = new(0.10f + 0.03f * push, 0, 0);
        stance.Look = new(0.05f * side, 0.50f);
        stance.Left.Foot.Z += 0.06f;
        stance.Right.Foot.Z -= 0.10f;
        float forward = s[Joint.Hips].Z + 0.36f + 0.13f * push, height = TableHeight + 0.075f + 0.045f * (1 - push);
        stance.Left.Hand = new(0.075f + 0.01f * side, height, forward);
        stance.Right.Hand = new(-0.075f + 0.01f * side, height + 0.01f, forward - 0.02f);
        stance.Left.Curl = stance.Right.Curl = 0.55f - 0.25f * push;
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>Where a long tool is: its two ends, in the space of the body.</summary>
    public readonly record struct Shaft(Vector3 Butt, Vector3 Head);

    /// <summary>The hoe or the axe that belongs to a kind of work.</summary>
    public static Shaft? Tool(Skeleton s, Act act, float time)
    {
        float z = s[Joint.Hips].Z;
        if (act == Act.Hoe)
        {
            float t = time / 2.1f % 1, up = World.Terrain.Smooth(0, 0.35f, t) - World.Terrain.Smooth(0.42f, 0.60f, t), pull = World.Terrain.Smooth(0.62f, 0.95f, t);
            return new(new(-0.22f, 0.93f + 0.10f * up, z + 0.10f - 0.10f * pull), new(0.12f, 0.02f + 0.50f * up, z + 1.12f - 0.22f * pull * (1 - up) - 0.05f * up));
        }
        if (act == Act.Chop)
        {
            // Up over the shoulder, down fast, and a rest.
            float t = time / 3.2f % 1, up = World.Terrain.Smooth(0.10f, 0.48f, t) - MathF.Pow(World.Terrain.Smooth(0.52f, 0.68f, t), 1.6f);
            float turn = float.Lerp(-0.22f, 2.35f, up);
            var butt = Vector3.Lerp(new(0, 0.80f, z + 0.34f), new(0.02f, 1.42f, z + 0.24f), up);
            return new(butt, butt + new Vector3(-0.10f * up, MathF.Sin(turn), MathF.Cos(turn)) * 0.74f);
        }
        return null;
    }

    private static Stance Hoe(Skeleton s, float time)
    {
        var stance = Stance.Standing(s);
        var tool = Tool(s, Act.Hoe, time)!.Value;
        float up = Math.Clamp(tool.Head.Y / 0.5f, 0, 1);
        stance.Shift = new(0, -0.05f - 0.02f * (1 - up), -0.02f);
        stance.Hips = new(0.16f, -0.18f, 0);
        stance.Spine = new(0.30f - 0.18f * up, -0.10f, 0);
        stance.Chest = new(0.22f - 0.12f * up, -0.10f, 0);
        stance.Look = new(0.05f, 0.62f);
        (stance.Left.Foot.Z, stance.Right.Foot.Z) = (stance.Left.Foot.Z + 0.20f, stance.Right.Foot.Z - 0.14f);
        return Holding(stance, tool, right: 0.05f, left: 0.24f);
    }

    private static Stance Chop(Skeleton s, float time)
    {
        var stance = Stance.Standing(s);
        var tool = Tool(s, Act.Chop, time)!.Value;
        float up = Math.Clamp((tool.Head.Y - 0.7f) / 1.1f, 0, 1);
        stance.Shift = new(0, -0.03f - 0.05f * (1 - up), -0.03f * (1 - up));
        stance.Hips = new(float.Lerp(0.20f, -0.02f, up), 0, 0);
        stance.Spine = new(float.Lerp(0.24f, -0.08f, up), 0, 0);
        stance.Chest = new(float.Lerp(0.18f, -0.06f, up), 0, 0);
        stance.Look = new(0, 0.42f);
        stance.Left.Foot.X += 0.09f;
        stance.Right.Foot.X -= 0.09f;
        return Holding(stance, tool, right: 0.62f - 0.42f * (1 - up), left: 0.06f);
    }

    /// <summary>Puts the hands on a shaft, each at a share of its length.</summary>
    private static Stance Holding(Stance stance, Shaft tool, float right, float left)
    {
        // The wrist is a little beside the shaft, because the fingers close around it.
        stance.Left.Hand = Vector3.Lerp(tool.Butt, tool.Head, left) + new Vector3(0.035f, 0.02f, -0.075f);
        stance.Right.Hand = Vector3.Lerp(tool.Butt, tool.Head, right) + new Vector3(-0.035f, 0.02f, -0.075f);
        stance.Left.Curl = stance.Right.Curl = 1.25f;
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>A place for a hand, seen from the shoulders.</summary>
    internal static Vector3 Before(Skeleton s, int side, float apart, float up, float forward) =>
        new(apart * side, s[Joint.LeftArm].Y + up, s[Joint.LeftArm].Z + forward);
}
