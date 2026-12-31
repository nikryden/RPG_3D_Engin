using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>Jumping and falling. Rise is the speed upwards, which also says where in the jump the body is.</summary>
public static class Leaping
{
    /// <summary>Lead is the leg that goes first, 1 for the left one, when jumping at a run.</summary>
    public static Stance At(Skeleton s, float rise, float speed, int lead)
    {
        // From 1 at the start over 0 at the top to -1 and further down.
        float way = Math.Clamp(rise / 4.6f, -1.6f, 1), up = MathF.Max(way, 0), down = MathF.Max(-way, 0), top = 1 - Terrain.Smooth(0.15f, 0.95f, MathF.Abs(way)), leap = Terrain.Smooth(1.2f, 4, speed);
        var stance = Stance.Standing(s);
        // Stretched on the way up, folded at the top, and reaching for the ground.
        stance.Hips = new(float.Lerp(-0.06f * up + 0.20f * top + 0.12f * down, 0.16f + 0.12f * top, leap), 0.16f * lead * leap, 0);
        stance.Spine = new(-0.08f * up + 0.16f * top + 0.10f * down, -0.20f * lead * leap, 0);
        stance.Chest = new(-0.08f * up + 0.06f * top, -0.16f * lead * leap, 0);
        stance.Look = new(0, -0.12f * up + 0.10f * top + 0.30f * MathF.Min(down, 1));
        stance.Shift = new(0, 0, 0);
        Vector3 hips = s[Joint.Hips];
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            bool first = side == lead;
            float ankle = half.Foot.Y;
            // Both feet together from a stand: toes last off the ground, knees up at the top, heels down again.
            var together = new Vector3(half.Foot.X * 1.15f, ankle + 0.02f * up + (first ? 0.34f : 0.27f) * top + 0.05f * down, hips.Z - 0.10f * up + (first ? 0.16f : 0.08f) * top + 0.10f * down);
            // From a run: one knee drives up and forward while the other leg trails behind.
            var apart = first
                ? new Vector3(0.09f * side, ankle + 0.46f * up + 0.34f * top + 0.05f * down, hips.Z + 0.26f * up + 0.42f * top + 0.38f * MathF.Min(down, 1))
                : new Vector3(0.08f * side, ankle + 0.10f * up + 0.30f * top + 0.26f * down, hips.Z - 0.46f * up - 0.40f * top - 0.16f * down);
            half.Foot = Vector3.Lerp(together, apart, leap);
            half.FootPitch = float.Lerp(0.95f * up + 0.45f * top - 0.12f * MathF.Min(down, 1), first ? 0.30f * up + 0.05f * top - 0.20f * down : 1.15f * up + 0.95f * top + 0.4f * down, leap);
            half.Toes = -0.25f * up;
            half.Knee = new(0.14f * side, 0.1f, 1);
            // Arms swing up with the jump, open like wings at the top, and come down for balance.
            float forward = 1.75f * up + 1.05f * top + 0.45f * MathF.Min(down, 1), bend = 0.75f * up + 0.65f * top + 0.75f * MathF.Min(down, 1), wide = 0.22f * up + 0.65f * top + 0.95f * MathF.Min(down, 1.3f);
            float run = first ? -0.75f + 0.35f * down : 0.95f - 0.30f * down;
            half.Hand = Stance.Arm(s, side, float.Lerp(forward, run, leap), float.Lerp(bend, first ? 0.75f : 1.25f, leap), float.Lerp(wide, 0.42f + 0.35f * top + 0.3f * down, leap), 0);
            half.Elbow = new(0.7f * side, -0.2f, -1);
            half.Shoulder = new(0.10f * up + 0.10f * top + 0.05f * down, 0.10f);
            half.Curl = 0.25f + 0.4f * leap;
        }
        return stance;
    }
}
