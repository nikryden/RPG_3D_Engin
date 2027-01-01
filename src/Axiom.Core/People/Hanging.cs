namespace Axiom.Core.People;

/// <summary>What hangs on the back and swings: a cape in three parts, or a sword. Both use the joints of the cape.</summary>
internal sealed class Hanging(bool sword)
{
    private readonly float[] at = new float[3], speed = new float[3];

    /// <summary>
    /// Lean is how far the back is bent forward, Roll and Yaw how it is turned, Drift how the air pushes, and Jolt the
    /// change of the speed upwards, in m/s².
    /// </summary>
    public void Swing(Pose pose, float lean, float roll, float yaw, float drift, float wave, float jolt, float seconds)
    {
        // A sword hangs from its strap: it stays plumb while the back sways under it, and knocks at every step.
        ReadOnlySpan<float> wanted = sword
            ? [0.02f + 0.10f * MathF.Max(lean - 0.25f, 0) + Math.Clamp(jolt * 0.004f, 0, 0.08f), -0.75f * roll - 0.16f * yaw, 0]
            : [drift * 0.75f - lean + wave, drift * 0.35f + wave * 1.6f, drift * 0.15f + wave * 2.2f];
        float left = MathF.Min(seconds, 0.1f);
        for (int n = 0; left > 0 && n < 12; n++, left -= 1 / 120f)
        {
            float dt = MathF.Min(left, 1 / 120f);
            for (int i = 0; i < 3; i++)
            {
                speed[i] += ((wanted[i] - at[i]) * (sword ? 130 : 70 - 14 * i) - speed[i] * (sword ? 8 : 9 - i)) * dt;
                at[i] += speed[i] * dt;
            }
        }
        if (sword)
        {
            // It bounces off the back, and never swings into the left arm.
            if (at[0] < 0) (at[0], speed[0]) = (0, MathF.Abs(speed[0]) * 0.3f);
            at[0] = MathF.Min(at[0], 0.11f);
            at[1] = Math.Clamp(at[1], -0.12f, 0.07f);
            pose[Joint.Cape] = Pose.Turn(at[0], 0, at[1]);
            return;
        }
        // Never into the back or the legs. It was made to lie close, so the three parts together may not bend inwards.
        pose[Joint.Cape] = Pose.Turn(MathF.Max(at[0], 0.03f - MathF.Max(lean - 0.06f, 0) * 0.4f));
        pose[Joint.CapeMiddle] = Pose.Turn(MathF.Max(at[1], 0.01f));
        pose[Joint.CapeHem] = Pose.Turn(MathF.Max(at[2], 0));
    }
}
