using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>Up onto something, over something thin, along a steep wall of rock, or on a ladder.</summary>
public enum ClimbKind { Up, Over, Wall, Ladder }

/// <summary>
/// One moment of a climb. Time goes from 0 to 1. Edge is the place in the world where the hands hold on, and Height how
/// far it was above the feet at the start. On a wall or a ladder Reach counts pairs of holds, and Lean is how far the wall leans away.
/// On a ladder Height is its length, and Time goes from 0 to 1 while stepping off onto the floor above.
/// </summary>
public readonly record struct Climb(ClimbKind Kind, float Time, Vector3 Edge, float Height, float Reach = 0, float Lean = 0);

/// <summary>Poses for climbing. Hands and feet hold on to places that stand still while the body moves past them.</summary>
public static class Climbing
{
    /// <summary>Meters that the body moves along a wall for one hold with each hand.</summary>
    public const float WallStride = 0.62f;
    /// <summary>From one rung of a ladder to the next, along the ladder. The first is as far from its foot.</summary>
    public const float Rung = 0.2756f;
    /// <summary>The same for a ladder: two rungs.</summary>
    public const float LadderStride = 2 * Rung;
    /// <summary>How far the feet of somebody on a ladder are behind it.</summary>
    public const float LadderAway = 0.36f;

    /// <summary>How close to an edge the body comes before it goes up.</summary>
    public const float Near = 0.42f;

    /// <summary>Edge is seen from the feet, with +Z ahead.</summary>
    public static Stance At(Skeleton s, in Climb climb, Vector3 edge) => climb.Kind switch
    {
        ClimbKind.Wall => Wall(s, climb.Reach, climb.Lean),
        ClimbKind.Ladder => Ladder(s, climb.Reach, climb.Lean, climb.Height),
        ClimbKind.Over => Over(s, climb.Time, edge),
        _ => Up(s, climb.Time, edge, climb.Height),
    };

    /// <summary>
    /// Where the feet are in a climb, ahead of and above the start. The edge is so far ahead, thick and high. Over
    /// something thin the ground behind may be higher or lower than here, which the caller adds.
    /// </summary>
    public static (float Ahead, float Up) Way(ClimbKind kind, float t, float ahead, float thick, float height, float close = Near)
    {
        if (kind == ClimbKind.Over) return (float.Lerp(t, Terrain.Smooth(0, 1, t), 0.35f) * (2 * MathF.Max(ahead, 0.45f) + thick), (0.10f + 0.36f * height) * Bump(Terrain.Smooth(0.04f, 0.98f, t)));
        // First close to the wall, then up along it, and in over the edge.
        float near = MathF.Min(ahead, close);
        return (Terrain.Smooth(0, 0.24f, t) * (ahead - near) + Terrain.Smooth(0.42f, 0.98f, t) * (near + MathF.Min(thick / 2, 0.28f)), Terrain.Smooth(0.08f, 0.84f, t) * height);
    }

    private static float Bump(float t) => MathF.Sin(MathF.PI * Math.Clamp(t, 0, 1));

    private static Stance Up(Skeleton s, float t, Vector3 edge, float height)
    {
        // Low things are stepped on. Higher ones need the arms: hold on, pull, push down, and bring the legs up.
        float gap = edge.Y, risen = MathF.Max(height - gap, 0), arms = Terrain.Smooth(0.50f, 0.85f, height), work = Bump(t * 1.04f);
        var stance = Stance.Standing(s);
        stance.Hips = new((0.22f + 0.22f * arms) * work, 0, -0.10f * Bump(t * 1.6f) + 0.10f * Bump(t * 2 - 1));
        stance.Spine = new((0.16f + 0.10f * arms) * work, 0.10f * Bump(t * 1.5f), 0.05f * Bump(t * 1.6f));
        stance.Chest = new(0.06f * work, 0.08f * Bump(t * 1.5f), 0.04f * Bump(t * 1.6f));
        stance.Shift = new(-0.05f * Bump(t * 1.7f), -0.05f * work, 0.07f * work);
        stance.Look = new(0, float.Lerp(0.35f, -0.25f, Terrain.Smooth(0.7f, 1.7f, gap)) * work);

        float ankle = stance.Left.Foot.Y, late = Terrain.Smooth(0.86f, 1, t);
        Step(ref stance.Right, -1, Terrain.Smooth(0.10f, 0.44f, t) * (1 - Terrain.Smooth(0.62f, 0.85f, gap)), Terrain.Smooth(0.12f, 0.34f, t));
        Step(ref stance.Left, 1, Terrain.Smooth(0.56f, 0.92f, t) * (1 - Terrain.Smooth(0.50f, 0.75f, gap)), Terrain.Smooth(0.28f, 0.50f, t));
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            float hold = arms * Terrain.Smooth(0, 0.15f, t) * Terrain.Smooth(0.18f, 0.50f, gap);
            var free = Stance.Arm(s, side, 0.05f + (side > 0 ? 0.75f : -0.35f) * work, 0.30f + 0.5f * work, 0.18f + 0.30f * work, 0);
            half.Hand = Vector3.Lerp(free, new(0.21f * side, gap + 0.035f, edge.Z + 0.05f), hold);
            half.Elbow = Vector3.Lerp(half.Elbow, new(0.75f * side, gap < 1 ? 0.35f : -0.6f, -0.7f), hold);
            half.Wrist = -0.55f * hold * (1 - Terrain.Smooth(1.0f, 1.5f, gap));
            half.Curl = float.Lerp(0.35f, gap > 1.2f ? 0.95f : 0.30f, hold);
            half.Shoulder = new(0.16f * hold * Terrain.Smooth(0.9f, 1.6f, gap), 0.12f * hold);
            stance.HandsFixed = MathF.Max(stance.HandsFixed, hold);
        }
        return stance;

        void Step(ref SideStance leg, int side, float onTop, float onWall)
        {
            Vector3 stand = leg.Foot, ground = stand - new Vector3(0, risen, 0);
            // Against the wall below the edge the toes push up.
            var wall = new Vector3(0.10f * side, MathF.Max(MathF.Min(gap - 0.55f, 0.32f), ground.Y) + (side > 0 ? 0.02f : 0.22f), edge.Z - 0.13f);
            var foot = Vector3.Lerp(ground, wall, onWall * arms);
            var top = Vector3.Lerp(new(0.10f * side, gap + ankle, side > 0 ? stand.Z : edge.Z + 0.30f), stand with { Y = gap + ankle }, late);
            foot = Vector3.Lerp(foot, top, onTop) + new Vector3(0.05f * side * Bump(onTop), 0.13f * Bump(onTop), -0.04f * Bump(onTop));
            leg.Foot = foot;
            leg.FootPitch = float.Lerp(0.55f * Terrain.Smooth(0.02f, 0.3f, risen), 0, onTop) - 0.45f * onWall * arms * (1 - onTop) + 0.5f * Bump(onTop);
            leg.Knee = new((0.18f + 0.5f * Bump(onTop) * arms) * side, 0.2f, 1);
        }
    }

    /// <summary>One hand on top, and both legs swing past beside it.</summary>
    private static Stance Over(Skeleton s, float t, Vector3 edge)
    {
        float gap = edge.Y, fly = Terrain.Smooth(0.10f, 0.40f, t) * (1 - Terrain.Smooth(0.62f, 0.92f, t)), ready = Bump(t / 0.3f), land = Bump((t - 0.78f) / 0.22f);
        var stance = Stance.Standing(s);
        stance.Hips = new(0.16f * ready + 0.30f * fly + 0.14f * land, 0.12f * fly, 0.42f * fly);
        stance.Spine = new(0.14f * ready + 0.12f * fly + 0.12f * land, -0.10f * fly, -0.28f * fly);
        stance.Chest = new(0.05f * fly, -0.08f * fly, -0.16f * fly);
        stance.Shift = new(-0.06f * fly, -0.13f * ready - 0.11f * land, 0.02f);
        stance.Look = new(0, 0.18f * fly + 0.10f * land);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            float first = side > 0 ? fly : Terrain.Smooth(0.16f, 0.46f, t) * (1 - Terrain.Smooth(0.66f, 0.95f, t));
            half.Foot = Vector3.Lerp(half.Foot, new(side > 0 ? 0.44f : 0.24f, MathF.Max(gap, 0.25f) + (side > 0 ? 0.24f : 0.17f), side > 0 ? 0.20f : 0.02f), first);
            half.FootPitch = 0.55f * first - 0.1f * land;
            half.Knee = Vector3.Lerp(half.Knee, new(0.5f, 0.35f, 0.9f), first);
            half.Hand = Stance.Arm(s, side, side > 0 ? 0.5f * fly : 0.3f, 0.35f + 0.4f * fly, 0.2f + 0.9f * fly + 0.4f * land, 0);
        }
        float hold = Terrain.Smooth(0.06f, 0.24f, t) * (1 - Terrain.Smooth(0.60f, 0.78f, t));
        var hand = new Vector3(-0.27f, gap + 0.035f, edge.Z);
        // The other hand keeps moving with the chest, so only this one is told where to go in the world.
        stance.HandsFixed = hold;
        stance.Left.Hand = Vector3.Lerp(stance.Left.Hand, stance.Left.Hand + new Vector3(0.10f, 0.05f, 0.05f), hold);
        stance.Right.Hand = Vector3.Lerp(stance.Right.Hand, hand, hold);
        stance.Right.Elbow = Vector3.Lerp(stance.Right.Elbow, new(-1, 0.1f, -0.6f), hold);
        stance.Right.Wrist = -0.6f * hold;
        return stance;
    }

    /// <summary>On a wall, one hand and the opposite foot move while the other two hold.</summary>
    private static Stance Wall(Skeleton s, float reach, float lean)
    {
        const float away = 0.36f, stride = WallStride, high = 1.72f, low = 0.60f;
        var stance = Stance.Standing(s);
        float turn = (reach - MathF.Floor(reach)) * MathF.Tau;
        stance.Hips = new(0.02f, 0.10f * MathF.Cos(turn), 0.09f * MathF.Sin(turn));
        stance.Spine = new(0.06f, -0.12f * MathF.Cos(turn), -0.07f * MathF.Sin(turn));
        stance.Chest = new(0.02f, -0.10f * MathF.Cos(turn), -0.05f * MathF.Sin(turn));
        stance.Shift = new(0.035f * MathF.Sin(turn), -0.10f, 0.04f);
        stance.Look = new(0.18f * MathF.Cos(turn), -0.38f);
        stance.HandsFixed = 1;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            float hand = Hold(reach + (side > 0 ? 0 : 0.5f), out float handOff), foot = Hold(reach + (side > 0 ? 0.5f : 0), out float footOff);
            half.Hand = new(0.24f * side, high - stride * hand, away - 0.02f - 0.13f * handOff);
            half.Foot = new(0.17f * side, low - stride * foot, away - 0.15f - 0.10f * footOff);
            half.FootPitch = -0.35f + 0.5f * footOff;
            half.Knee = new(0.55f * side, 0.3f, 1);
            half.Elbow = new(0.8f * side, -0.8f, -0.5f);
            half.Curl = 0.9f - 0.5f * handOff;
            half.Shoulder = new(0.14f - 0.16f * hand, 0.10f);
        }
        if (lean > 0) Lean(ref stance, s, lean, 1);
        return stance;
    }

    /// <summary>
    /// Up a ladder: each hand and foot goes from the rung it is on to the second one above, a hand together with the
    /// opposite foot. The knees stay in front of the body and the back upright, with the hips close to the ladder.
    /// </summary>
    private static Stance Ladder(Skeleton s, float reach, float lean, float length)
    {
        var stance = Stance.Standing(s);
        float turn = (reach - MathF.Floor(reach)) * MathF.Tau, away = LadderAway * MathF.Cos(lean), ankle = stance.Left.Foot.Y;
        stance.Hips = new(0.02f, 0.05f * MathF.Cos(turn), 0.05f * MathF.Sin(turn));
        stance.Spine = new(0.03f, -0.06f * MathF.Cos(turn), -0.04f * MathF.Sin(turn));
        stance.Chest = new(0.01f, -0.05f * MathF.Cos(turn), -0.03f * MathF.Sin(turn));
        stance.Shift = new(0.022f * MathF.Sin(turn), 0.02f, -0.10f);
        stance.Look = new(0.08f * MathF.Cos(turn), -0.22f);
        stance.HandsFixed = 1;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            float hand = Hold(side > 0 ? 0 : 0.5f, 1.74f, 0.70f, out float handOff), foot = Hold(side > 0 ? 0.5f : 0, 0.50f, 0, out float footOff);
            half.Hand = new(0.17f * side, hand + 0.01f, away - 0.045f - 0.10f * handOff);
            half.Foot = new(0.10f * side, foot + ankle + 0.02f, away - 0.135f - 0.13f * footOff);
            half.FootPitch = -0.10f + 0.40f * footOff;
            half.Knee = new(0.26f * side, 0.1f, 1);
            half.Elbow = new(0.35f * side, -1, -0.35f);
            half.Curl = 1.15f - 0.7f * handOff;
            half.Shoulder = new(0.05f * (hand - 1.3f), 0.06f);
        }
        Lean(ref stance, s, lean, 0.30f);
        return stance;

        // How high the rung is that a hand or foot holds, and how far it is off the ladder on its way to the next.
        // Seen along the ladder, the feet of the body are a little lower than the place of the ladder in front of them.
        // The poles go on above the last rung, where hands can hold on but feet cannot.
        float Hold(float later, float high, float beyond, out float off)
        {
            float p = reach + later - MathF.Floor(reach + later), u = Math.Clamp((p - holding) / (1 - holding), 0, 1), at = reach * LadderStride - LadderAway * MathF.Sin(lean);
            off = Bump(u);
            float rung = MathF.Round((at + high) / Rung - 2 * p) + 2 * u * u * (3 - 2 * u);
            return MathF.Min(rung * Rung, length + beyond) - at;
        }
    }

    private const float holding = 0.66f;

    /// <summary>On a slope everything turns forward around the feet. Body says how much of that the back does.</summary>
    private static void Lean(ref Stance stance, Skeleton s, float lean, float body)
    {
        var turned = Pose.Turn(lean);
        stance.Shift = Vector3.Transform(s[Joint.Hips] + stance.Shift, turned) - s[Joint.Hips];
        stance.Hips.X += lean * body;
        stance.Look.Y -= 0.5f * lean * body;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            (half.Hand, half.Foot) = (Vector3.Transform(half.Hand, turned), Vector3.Transform(half.Foot, turned));
            (half.Knee, half.Elbow) = (Vector3.Transform(half.Knee, turned), Vector3.Transform(half.Elbow, turned));
            half.FootPitch += lean * 0.6f * body;
        }
    }

    /// <summary>How far below its highest place a hold is, in strides, and how far the hand is off the wall.</summary>
    private static float Hold(float at, out float off)
    {
        float p = at - MathF.Floor(at), u = Math.Clamp((p - holding) / (1 - holding), 0, 1);
        off = Bump(u);
        return MathF.Min(p, holding) * (1 - u * u * (3 - 2 * u));
    }
}
