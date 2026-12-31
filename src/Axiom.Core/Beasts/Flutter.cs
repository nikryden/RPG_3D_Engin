using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>
/// The wings of a butterfly. They beat about ten times a second, nearly from one end to the other. With every beat down
/// the body is thrown up and nods, and with every beat up it sinks: that is why their flight dances.
/// </summary>
public static class Flutter
{
    public const float Beats = 10;
    private const float Middle = 0.42f, Reach = 1.02f;

    /// <summary>How high the wings are, in radians from level.</summary>
    public static float Beat(float phase) => Middle + Reach * MathF.Cos(MathF.Tau * phase);
    /// <summary>How far the body is above its middle way, in meters, and how much its nose points up, in radians.</summary>
    public static (float Up, float Nose) Body(float phase, float strength) =>
        (-0.011f * MathF.Cos(MathF.Tau * (phase - 0.08f)) * strength, 0.30f * MathF.Sin(MathF.Tau * phase) * strength);

    public static void Pose(RigPose pose, float wings, float nose)
    {
        // Hind wings follow the front ones a little later and not quite as far. The tail swings against the wings.
        pose["foreL"] = Lean(wings);
        pose["foreR"] = Lean(-wings);
        pose["hindL"] = Lean(wings * 0.94f - 0.03f);
        pose["hindR"] = Lean(-wings * 0.94f + 0.03f);
        pose["abdomen"] = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.5f * nose);
        static Quaternion Lean(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
    }
}
