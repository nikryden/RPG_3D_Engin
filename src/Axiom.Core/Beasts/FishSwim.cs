using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>What a fish does at a moment. Phase counts beats of the tail.</summary>
public readonly record struct FishMotion(float Phase, float Beat, float Bend = 0, float Paddle = 0, float PaddlePhase = 0);

/// <summary>
/// How fish swim: a wave runs down the body from head to tail and gets wider on the way. Its width was measured on real
/// fish (saithe): 0.02 - 0.0825 s + 0.1625 s², where s goes from 0 at the nose to 1 at the tail and everything is counted
/// in body lengths. The tail then moves a fifth of the length from side to side, and the wave is about as long as the fish.
/// </summary>
public static class FishSwim
{
    public const float WaveLength = 1.0f;

    /// <summary>How far the body swings to one side at s.</summary>
    public static float Width(float s) => 0.02f - 0.0825f * s + 0.1625f * s * s;

    /// <summary>Where the middle of the body is, to the left, in body lengths.</summary>
    public static float Wave(float s, float phase) => Width(s) * MathF.Sin(MathF.Tau * (s / WaveLength - phase));

    /// <summary>
    /// Beats of the tail in a second at a speed. While it swims, a fish gets about two thirds of its length ahead with
    /// each of them; to go slower it rests in between, and does not beat much slower.
    /// </summary>
    public static float BeatsAt(float speed, float length) => MathF.Max(speed / (0.65f * length), 1.6f);

    /// <summary>Bends a fish. Its bones lie along Z, the nose in front.</summary>
    public static void Pose(RigPose pose, in FishMotion m)
    {
        var rig = pose.Rig;
        float nose = rig["head"] is var h ? rig[h].To.Z : 0, length = nose - rig[rig["tail"]].To.Z;
        var motion = m;
        // The turn of a piece from one place to another. Bend is how much the whole fish is curved, in radians.
        float Slope(float from, float to)
        {
            float a = (nose - from) / length, b = (nose - to) / length;
            if (a > b) (a, b) = (b, a);
            float wave = (Wave(b, motion.Phase) - Wave(a, motion.Phase)) / (b - a) * motion.Beat;
            return -MathF.Atan(wave) - motion.Bend * ((a + b) / 2 - 0.35f);
        }
        pose.Shift = new(Wave((nose - rig[0].From.Z) / length, m.Phase) * length * m.Beat, 0, 0);
        for (int i = 0; i < rig.Count; i++)
        {
            var bone = rig[i];
            if (bone.Name.StartsWith("fin")) continue;
            float own = Slope(bone.From.Z, bone.To.Z), parent = i == bone.Parent ? 0 : Slope(rig[bone.Parent].From.Z, rig[bone.Parent].To.Z);
            pose[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, own - parent);
        }
        // Resting, the fins at the sides fan the water in turns. Swimming, they lie against the body.
        for (int side = 1; side >= -1; side -= 2)
        {
            float fan = MathF.Sin(MathF.Tau * (m.PaddlePhase + (side > 0 ? 0 : 0.42f)));
            pose[side > 0 ? "finL" : "finR"] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * -(0.25f * (m.Paddle - 1) + (0.35f + 0.35f * fan) * m.Paddle))
                * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * 0.35f * MathF.Cos(MathF.Tau * m.PaddlePhase) * m.Paddle);
        }
    }
}
