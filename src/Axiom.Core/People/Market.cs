using System.Numerics;
using static Axiom.Core.World.Terrain;

namespace Axiom.Core.People;

/// <summary>Behind a stall: leaning on it, putting the goods in order, showing them, and calling to people who pass.</summary>
public static class Market
{
    /// <summary>How high the table of a stall is.</summary>
    public const float Table = 0.825f;
    private const float Round = 22;

    /// <summary>1 during a part of the round, 0 during the rest, with soft changes.</summary>
    private static float During(float t, float from, float to, float soft = 0.6f) => Smooth(from - soft, from, t) * (1 - Smooth(to, to + soft, t));
    private static float Wave(float time, float seconds) => MathF.Sin(time / seconds * MathF.Tau);

    public static Stance Sell(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        float t = time % Round, tidy = During(t, 5, 10), show = During(t, 11.5f, 14.5f), call = During(t, 16, 19.5f), lean = MathF.Max(1 - tidy - show - call, 0);
        stance.Spine.X += 0.14f * lean + 0.17f * tidy + 0.05f * show;
        stance.Chest.X += 0.05f * lean + 0.10f * tidy - 0.05f * call;
        stance.Chest.Y += 0.16f * show - 0.10f * call;
        stance.Look = new(0.35f * Wave(time, 9) * (lean + call) + 0.15f * show, 0.06f * lean + 0.55f * tidy + 0.10f * show - 0.04f * call);

        // Both hands on the edge of the table.
        Vector3 left = new(0.27f, Table + 0.045f, 0.33f), right = new(-0.27f, Table + 0.045f, 0.33f);
        float flatLeft = 0.9f, flatRight = 0.9f;
        // One thing after the other is moved a little.
        Vector3 Over(int side, float shift) => new(side * 0.15f + 0.13f * Wave(time + shift, 3.1f), Table + 0.17f + 0.035f * Wave(time + shift, 1.55f), 0.45f + 0.05f * Wave(time + shift, 2.3f));
        left = Vector3.Lerp(left, Over(1, 0), tidy);
        right = Vector3.Lerp(right, Over(-1, 1.1f), tidy);
        // An open hand over the goods: look at this.
        left = Vector3.Lerp(left, new(0.34f + 0.05f * Wave(time, 2.2f), 1.06f, 0.46f), show);
        // The arm goes up and waves somebody closer.
        right = Vector3.Lerp(right, new(-0.31f, s[Joint.Head].Y - 0.06f + 0.05f * Wave(time, 0.85f), 0.30f + 0.06f * Wave(time, 0.85f)), call);
        flatRight *= 1 - call;
        (stance.Left.Hand, stance.Right.Hand) = (left, right);
        (stance.Left.Flat, stance.Right.Flat) = (flatLeft * (1 - 0.5f * show), flatRight);
        stance.Left.Curl = float.Lerp(0.25f, 0.5f, tidy);
        stance.Right.Curl = float.Lerp(float.Lerp(0.25f, 0.5f, tidy), 0.15f, call);
        (stance.Left.Elbow, stance.Right.Elbow) = (new(0.9f, -0.4f, -0.8f), new(-0.9f, -0.5f, -0.6f));
        stance.HandsFixed = 1;
        return stance;
    }
}
