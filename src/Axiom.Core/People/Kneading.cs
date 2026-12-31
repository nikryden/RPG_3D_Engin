using System.Numerics;
using static Axiom.Core.World.Terrain;

namespace Axiom.Core.People;

/// <summary>
/// The shape of the dough at a moment. Press is how flat the hands have made it, Fold how far its far side is pulled up
/// and over, Turn how far it was turned on the table. The vertex shader bends the dough by these numbers.
/// </summary>
public readonly record struct Dough(Vector3 At, float Press, float Fold, float Turn);

/// <summary>
/// Working dough on a table: take it out of the trough, then fold it over, push it away with the heels of the hands
/// and give it a quarter turn, again and again. Places are in the space of the body.
/// </summary>
public static class Kneading
{
    /// <summary>How long it takes to fetch the dough or to put it back, and one round of folding, pushing and turning.</summary>
    public const float Fetch = 2.6f, Round = 2.8f;

    /// <summary>Where the dough lies while it is worked, and in the trough. The height is that of the table.</summary>
    public static readonly Vector3 Board = new(0, Acts.TableHeight, 0.45f), Trough = new(-0.44f, Acts.TableHeight + 0.045f, 0.44f);

    /// <summary>The dough that somebody works on, or null when it is in the trough below the cloth.</summary>
    public static Dough? DoughAt(Act act, float time)
    {
        if (act == Act.Cover) time = Fetch - time;
        else if (act != Act.Knead) return null;
        if (time < 0.2f) return null;
        if (time < Fetch)
        {
            float k = Smooth(0.9f, 2.2f, time);
            return new(Vector3.Lerp(Trough, Board, k) + new Vector3(0, 0.15f * MathF.Sin(k * MathF.PI), 0), 0, 0, 0);
        }
        float rounds = (time - Fetch) / Round, t = rounds % 1, whole = MathF.Floor(rounds);
        float press = (whole > 0 ? 0.45f * (1 - Smooth(0, 0.30f, t)) : 0) + Smooth(0.38f, 0.60f, t) * (1 - 0.55f * Smooth(0.68f, 1, t));
        float fold = Smooth(0.07f, 0.32f, t) * (1 - Smooth(0.38f, 0.60f, t));
        return new(Board, press, fold, (whole % 4 + Smooth(0.76f, 0.97f, t)) * MathF.PI / 2);
    }

    /// <summary>Where the middle of the left hand is, seen from the dough, and how far it is bent back. The right one does the same.</summary>
    private static readonly (float Time, Vector3 At, float Back, float Curl)[] Hands =
    [
        (0.00f, new(0.150f, 0.050f, 0.060f), 0.10f, 0.45f), (0.08f, new(0.075f, 0.050f, 0.150f), 0.05f, 0.75f), (0.20f, new(0.075f, 0.130f, 0.100f), 0.05f, 0.85f),
        (0.32f, new(0.065f, 0.165f, 0.005f), 0.20f, 0.70f), (0.40f, new(0.055f, 0.125f, 0.000f), 0.75f, 0.25f), (0.60f, new(0.060f, 0.052f, 0.080f), 1.00f, 0.15f),
        (0.67f, new(0.065f, 0.075f, 0.070f), 0.75f, 0.25f), (0.77f, new(0.150f, 0.050f, -0.010f), 0.10f, 0.45f), (1.00f, new(0.150f, 0.050f, 0.060f), 0.10f, 0.45f),
    ];

    private static (Vector3 At, float Back, float Curl) Hand(int side, float t)
    {
        int i = 1;
        while (Hands[i].Time < t) i++;
        var (a, b) = (Hands[i - 1], Hands[i]);
        float k = Smooth(a.Time, b.Time, t);
        var at = Vector3.Lerp(a.At, b.At, k);
        // To turn the dough one hand pushes away while the other pulls.
        float turn = Smooth(0.70f, 0.77f, t) * (1 - Smooth(0.97f, 1, t)) + (t < 0.08f ? 1 - Smooth(0, 0.08f, t) : 0);
        if (side < 0) at.Z = float.Lerp(at.Z, 0.05f - at.Z, turn);
        return (at with { X = at.X * side }, float.Lerp(a.Back, b.Back, k), float.Lerp(a.Curl, b.Curl, k));
    }

    internal static Stance At(Skeleton s, Act act, float time)
    {
        if (act == Act.Cover) time = MathF.Max(Fetch - time, 0);
        var stance = Stance.Standing(s);
        bool working = time >= Fetch;
        float t = working ? (time - Fetch) / Round % 1 : 0;
        float push = Smooth(0.36f, 0.60f, t) * (1 - Smooth(0.62f, 0.80f, t)), pull = Smooth(0.08f, 0.32f, t) * (1 - Smooth(0.34f, 0.50f, t));
        var at = working ? Board : Vector3.Lerp(Trough, Board, Smooth(0.9f, 2.2f, time)) + new Vector3(0, 0.15f * MathF.Sin(Smooth(0.9f, 2.2f, time) * MathF.PI), 0);
        float aside = -at.X, hold = working ? 1 : Smooth(0, 0.8f, time);
        stance.Shift = new(-0.08f * aside, -0.035f - 0.02f * push, 0.01f + 0.055f * push - 0.03f * pull);
        stance.Hips = new(0.13f + 0.09f * push - 0.03f * pull, -0.25f * aside, 0.03f * aside);
        stance.Spine = new(0.17f + 0.10f * push - 0.04f * pull, -0.35f * aside, 0.05f * aside);
        stance.Chest = new(0.12f + 0.05f * push, -0.30f * aside, 0);
        stance.Look = new(-0.8f * aside, 0.62f - 0.05f * push);
        stance.Left.Foot.Z += 0.10f;
        stance.Right.Foot.Z -= 0.13f;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            var (hand, back, curl) = working ? Hand(side, t) : (new Vector3(0.150f * side, 0.050f, 0.02f), 0.10f, 0.45f);
            // The wrist is behind and above the palm. While pushing the weight comes from the shoulders, on straight arms.
            var wrist = at + hand + new Vector3(0.020f * side, 0.040f - 0.030f * back, -0.085f + 0.010f * back);
            half.Hand = Vector3.Lerp(half.Hand, wrist, hold);
            half.Elbow = new(0.9f * side, -0.35f + 0.1f * push, -0.55f);
            half.Flat = hold;
            half.Raised = 0.45f * back - 0.25f;
            half.Curl = curl;
            half.Shoulder = new(-0.02f * push, 0.10f * push);
        }
        stance.HandsFixed = hold;
        return stance;
    }
}
