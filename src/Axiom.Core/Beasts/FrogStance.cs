using System.Numerics;

namespace Axiom.Core.Beasts;

public enum FrogAct { Sit, Hop, Swim, Float }

/// <summary>
/// How a frog holds itself. Places of hands and heels are in the space of the frog, for its left side; the right side
/// mirrors them. A hop has the phases seen on real frogs: crouch, a push in which all joints of the hind legs open, flight
/// with the legs trailing, and a landing on the hands. Swimming goes in kicks: push, glide, draw the legs up again.
/// </summary>
public readonly record struct FrogStance(float Height, float Pitch, Vector3 Hand, Vector3 Palm, Vector3 Heel, Vector3 Sole, Vector3 Toes, Vector3 Knee)
{
    private static readonly FrogStance
        Sitting = new(0.022f, -0.48f, new(0.024f, 0.004f, 0.030f), new(0.5f, -0.15f, 1), new(0.027f, 0.004f, -0.036f), new(0.10f, -0.05f, 1), new(0.55f, -0.05f, 1), new(1, 0.55f, 0.9f)),
        Pushing = new(0.052f, -0.72f, new(0.020f, 0.028f, 0.040f), new(0.2f, -1, 0.3f), new(0.020f, 0.024f, -0.064f), new(0.10f, -0.9f, -0.5f), new(0.3f, -0.25f, 1), new(1, 0.1f, 0.3f)),
        Flying = new(0.030f, -0.10f, new(0.020f, 0.020f, 0.002f), new(0.1f, -0.2f, -1), new(0.017f, 0.020f, -0.092f), new(0.12f, -0.1f, -1), new(0.15f, -0.05f, -1), new(1, 0.1f, 0)),
        Landing = new(0.030f, 0.22f, new(0.022f, 0.004f, 0.044f), new(0.4f, -0.3f, 1), new(0.036f, 0.020f, -0.052f), new(0.3f, -0.4f, -0.4f), new(0.5f, -0.1f, 0.6f), new(1, 0.3f, 0.6f)),
        Drawn = new(0, 0, new(0.026f, -0.012f, 0.030f), new(0.2f, -0.4f, 1), new(0.028f, -0.004f, -0.036f), new(1, 0, -0.1f), new(1, 0, 0.25f), new(1, 0.1f, 0.8f)),
        Kicking = new(0, -0.05f, new(0.032f, -0.010f, 0.010f), new(0.5f, -0.4f, 0.2f), new(0.058f, -0.004f, -0.062f), new(0.9f, 0, -0.7f), new(0.7f, 0, -1), new(1, 0.1f, 0.2f)),
        Gliding = new(0, 0, new(0.022f, -0.008f, -0.008f), new(0.1f, -0.1f, -1), new(0.016f, -0.004f, -0.096f), new(0.08f, 0, -1), new(0.10f, 0, -1), new(1, 0.1f, 0)),
        Resting = new(-0.010f, -0.55f, new(0.040f, -0.020f, 0.022f), new(0.8f, -0.4f, 0.5f), new(0.062f, -0.018f, -0.046f), new(0.6f, -0.5f, -0.8f), new(0.8f, -0.4f, -0.8f), new(1, 0.2f, 0.4f));

    /// <summary>How long the push of a hop takes, and the time from landing until it sits again, in seconds.</summary>
    public const float Push = 0.11f, Settle = 0.22f;
    /// <summary>Seconds from one kick to the next, and the part of it in which the legs push.</summary>
    public const float Kick = 1.05f, Power = 0.24f;

    private static FrogStance Mix(FrogStance a, FrogStance b, float t) => new(float.Lerp(a.Height, b.Height, t), float.Lerp(a.Pitch, b.Pitch, t), Vector3.Lerp(a.Hand, b.Hand, t),
        Vector3.Lerp(a.Palm, b.Palm, t), Vector3.Lerp(a.Heel, b.Heel, t), Vector3.Lerp(a.Sole, b.Sole, t), Vector3.Lerp(a.Toes, b.Toes, t), Vector3.Lerp(a.Knee, b.Knee, t));

    /// <summary>Time is in seconds since the act began, air the length of the flight of a hop.</summary>
    public static FrogStance At(FrogAct act, float time, float air = 0.3f)
    {
        static float S(float a, float b, float v) => BeastGait.Smooth(a, b, v);
        if (act == FrogAct.Swim)
        {
            float t = time % Kick;
            var s = Mix(Drawn, Kicking, S(0, Power * 0.55f, t));
            s = Mix(s, Gliding, S(Power * 0.45f, Power, t));
            return Mix(s, Drawn, S(Kick * 0.62f, Kick * 0.97f, t));
        }
        if (act == FrogAct.Float) return Resting with { Heel = Resting.Heel + new Vector3(0, 0.003f * MathF.Sin(time * 1.3f), 0.003f * MathF.Sin(time * 0.9f)) };
        if (act == FrogAct.Sit) return Sitting;
        if (time < Push) return Mix(Sitting, Pushing, S(0, Push, time));
        float fly = (time - Push) / air;
        if (fly < 1) return Mix(Mix(Pushing, Flying, S(0, 0.28f, fly)), Landing, S(0.55f, 0.97f, fly));
        return Mix(Landing, Sitting, S(0, Settle, time - Push - air));
    }

    /// <summary>Bends the bones. Sac is how full of air the throat is, 0 to 1.</summary>
    public void Pose(RigPose pose, float breath, float sac)
    {
        var rig = pose.Rig;
        pose.Shift = new(0, Height - rig[0].From.Y, 0);
        pose[0] = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch);
        pose["head"] = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch * -0.35f);
        pose["rump"] = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch * -0.30f);
        pose.Size("throat", 1 + 0.10f * breath + 1.15f * sac);
        pose.Move(rig["throat"], new Vector3(0, -0.007f, 0.004f) * sac);
        pose.Place();
        foreach (var (side, end) in (ReadOnlySpan<(float, string)>)[(1, "L"), (-1, "R")])
        {
            Vector3 Own(Vector3 v) => v with { X = v.X * side };
            pose.Reach(rig["arm" + end], rig["fore" + end], Own(Hand), new(side, 0.1f, -0.6f));
            pose.Point(rig["hand" + end], Own(Palm));
            pose.Reach(rig["thigh" + end], rig["shin" + end], Own(Heel), Own(Knee));
            pose.Point(rig["heel" + end], Own(Sole));
            pose.Point(rig["foot" + end], Own(Toes));
        }
    }
}
