using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.People;

/// <summary>What somebody does at a moment, as far as it can be seen.</summary>
public readonly record struct Motion(Vector3 Position, float Facing)
{
    /// <summary>Goes up by 1 for two steps, or for one stroke while swimming.</summary>
    public float Stride { get; init; }
    public float Speed { get; init; }
    public bool Swimming { get; init; }
    public bool Airborne { get; init; }
    /// <summary>Speed upwards, for jumping and falling.</summary>
    public float Rise { get; init; }
    public Act Act { get; init; }
    /// <summary>Seconds since the act began, or any time that runs on.</summary>
    public float ActTime { get; init; }
    /// <summary>The middle of what is held in both arms, and half its width.</summary>
    public Vector4? Carried { get; init; }
    public Vector3? LookAt { get; init; }
    public bool Speaking { get; init; }
    /// <summary>The height of the ground in the world.</summary>
    public Func<float, float, float>? Ground { get; init; }
}

/// <summary>Turns what somebody does into the pose of a body, with soft changes, breathing, blinking and a cape that swings.</summary>
public sealed class Mover(Skeleton skeleton, int seed)
{
    public Skeleton Skeleton => skeleton;
    private readonly Pose pose = new(skeleton);
    private bool begun;
    private float clock = seed * 7.13f, speed, going, wet, air, carrying, looking, shuffle, afloat, hurry, bank, step, change = 1, facing = float.NaN;
    private float speedBefore;
    private Act act;
    private Stance last;
    private Vector2 look;
    private Vector3 held;
    private readonly float[] cape = new float[3], capeSpeed = new float[3];

    /// <summary>Call once per frame.</summary>
    public Pose Update(in Motion m, float seconds)
    {
        var s = skeleton;
        clock += seconds;
        float rate = float.IsNaN(facing) || seconds <= 0 ? 0 : MathF.IEEERemainder(m.Facing - facing, MathF.Tau) / seconds;
        facing = m.Facing;
        Follow(ref speed, m.Speed, 9);
        Follow(ref going, m.Speed > 0.25f && !m.Swimming ? 1 : 0, 9);
        // Speeding up leans the body forward, braking backward, and it leans into a bend.
        float gain = seconds <= 0 ? 0 : Math.Clamp((m.Speed - speedBefore) / seconds, -9, 9);
        speedBefore = m.Speed;
        Follow(ref hurry, m.Airborne || m.Swimming ? 0 : gain * 0.022f, 7);
        Follow(ref bank, m.Airborne || m.Swimming ? 0 : Math.Clamp(rate * speed * 0.012f, -0.20f, 0.20f), 6);
        Follow(ref wet, m.Swimming ? 1 : 0, 5);
        // Water is slow: it takes a moment to lie down for a stroke.
        Follow(ref afloat, m.Swimming ? MathF.Min(m.Speed, 1.2f) : 0, 2.5f);
        Follow(ref air, m.Airborne && !m.Swimming ? 1 : 0, 10);
        Follow(ref carrying, m.Carried is null ? 0 : 1, 9);
        Follow(ref shuffle, m.Speed < 0.25f ? Math.Clamp(MathF.Abs(rate) / 2.5f, 0, 1) : 0, 8);

        // One activity turns into the next. Whoever is seen for the first time is already busy.
        if (!begun) (begun, act) = (true, m.Act);
        if (m.Act != act) (act, change, still) = (m.Act, 0, last);
        change = MathF.Min(change + seconds / 0.9f, 1);
        var stance = Acts.At(s, act, m.ActTime);
        if (act is Act.Stand or Act.Talk or Act.Warm) Settle(ref stance, m);
        stance = Stance.Mix(still, stance, change * change * (3 - 2 * change));
        step += seconds * 1.7f;
        stance.Left.Foot.Y += shuffle * 0.05f * MathF.Max(MathF.Sin(step * MathF.Tau), 0);
        stance.Right.Foot.Y += shuffle * 0.05f * MathF.Max(-MathF.Sin(step * MathF.Tau), 0);
        last = stance;

        if (going > 0.01f) stance = Stance.Mix(stance, Gait.At(s, m.Stride, MathF.Max(speed, 0.3f), Below(m)), going);
        stance.Hips += new Vector3(hurry, 0, -bank) * 0.5f;
        stance.Spine += new Vector3(hurry, 0, -bank) * 0.5f;
        stance.Shift.X += bank * 0.12f;
        if (air > 0.01f) stance = Stance.Mix(stance, Flying(s, m.Rise), air);
        if (wet > 0.01f) stance = Stance.Mix(stance, Swimming.At(s, m.Stride, afloat), wet);
        if (m.Carried is { } thing) held = Vector3.Transform(thing.AsVector3() - m.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -m.Facing));
        if (carrying > 0.01f) Hold(ref stance, m.Carried?.W ?? 0.15f);
        LookAround(ref stance, m, seconds);

        stance.Solve(pose);
        Face(m);
        Swing(m, stance, seconds, rate);
        return pose;

        void Follow(ref float value, float target, float quick) => value = begun ? value + (target - value) * (1 - MathF.Exp(-seconds * quick)) : target;
    }

    private Stance still = Stance.Standing(skeleton);

    /// <summary>The ground seen from the body: how much higher it is than the place between the feet.</summary>
    private static Func<float, float, float>? Below(Motion m)
    {
        if (m.Ground is not { } ground) return null;
        float sin = MathF.Sin(m.Facing), cos = MathF.Cos(m.Facing), level = m.Position.Y;
        // On a rock or a floor the ground below does not count.
        if (level - ground(m.Position.X, m.Position.Z) > 0.10f) return null;
        return (x, z) => Math.Clamp(ground(m.Position.X + x * cos + z * sin, m.Position.Z - x * sin + z * cos) - level, -0.35f, 0.35f);
    }

    private void Settle(ref Stance stance, in Motion m)
    {
        if (Below(m) is not { } ground) return;
        Put(ref stance.Left);
        Put(ref stance.Right);
        stance.Shift.Y = MathF.Min(stance.Shift.Y, MathF.Min(Gait.Highest(skeleton, 1, stance.Left.Foot, stance.Shift.X), Gait.Highest(skeleton, -1, stance.Right.Foot, stance.Shift.X)));

        void Put(ref SideStance leg)
        {
            leg.Foot.Y += ground(leg.Foot.X, leg.Foot.Z + 0.05f);
            leg.FootPitch -= MathF.Atan((ground(leg.Foot.X, leg.Foot.Z + 0.13f) - ground(leg.Foot.X, leg.Foot.Z - 0.05f)) / 0.18f);
        }
    }

    /// <summary>In the air: one knee up while rising, both legs down for landing.</summary>
    private static Stance Flying(Skeleton s, float rise)
    {
        var stance = Stance.Standing(s);
        float up = Math.Clamp(rise / 4, -1, 1), tuck = 0.5f + 0.5f * up;
        stance.Spine = new(0.12f, 0, 0);
        stance.Shift = new(0, -0.02f, 0);
        stance.Left.Foot += new Vector3(0, 0.12f + 0.22f * tuck, 0.18f);
        stance.Right.Foot += new Vector3(0, 0.06f + 0.10f * tuck, -0.20f);
        (stance.Left.FootPitch, stance.Right.FootPitch) = (0.25f, 0.55f);
        stance.Left.Hand = Stance.Arm(s, 1, -0.25f + 0.2f * up, 0.7f, 0.65f, 0);
        stance.Right.Hand = Stance.Arm(s, -1, 0.35f + 0.2f * up, 0.8f, 0.65f, 0);
        return stance;
    }

    private void Hold(ref Stance stance, float width)
    {
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            var at = held + new Vector3((MathF.Min(width, 0.30f) + 0.02f) * side, -0.03f, -0.07f);
            half.Hand = Vector3.Lerp(half.Hand, at, carrying);
            half.Elbow = Vector3.Lerp(half.Elbow, new(0.8f * side, -0.5f, -1), carrying);
            half.Curl = float.Lerp(half.Curl, 0.45f, carrying);
        }
        stance.HandsFixed = float.Lerp(stance.HandsFixed, 1, carrying);
        stance.Spine.X -= 0.06f * carrying;
    }

    private void LookAround(ref Stance stance, in Motion m, float seconds)
    {
        bool can = m.LookAt is not null && act != Act.Sleep;
        looking += ((can ? 1 : 0) - looking) * (1 - MathF.Exp(-seconds * 4));
        if (can)
        {
            var to = Vector3.Transform(m.LookAt!.Value - m.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -m.Facing)) - new Vector3(0, skeleton[Joint.Lids].Y + stance.Shift.Y, 0);
            float yaw = MathF.Atan2(to.X, to.Z);
            // Nobody turns the head to look behind.
            if (MathF.Abs(yaw) > 2) yaw = 0;
            var wanted = new Vector2(Math.Clamp(yaw, -1.15f, 1.15f), Math.Clamp(-MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()), -0.5f, 0.6f));
            look += (wanted - look) * (1 - MathF.Exp(-seconds * 5));
        }
        stance.Look = Vector2.Lerp(stance.Look, look, looking);
        stance.Chest.Y += stance.Look.X * 0.22f;
        if (act == Act.Sleep) return;
        // Small nods while speaking.
        if (m.Speaking) stance.Look += new Vector2(0.05f * MathF.Sin(clock * 1.3f), 0.05f * MathF.Sin(clock * 3.7f) * MathF.Sin(clock * 0.9f));
    }

    /// <summary>Blinks, lets the eyes wander and moves the mouth.</summary>
    private void Face(in Motion m)
    {
        float slot = MathF.Floor(clock / 3.7f), into = clock - slot * 3.7f - 2.2f * Chance(slot);
        float shut = act == Act.Sleep ? 1 : MathF.Max(1 - MathF.Abs(into - 0.09f) / 0.085f, 0);
        pose[Joint.Lids] = Pose.Turn(0.72f * shut);
        float glance = MathF.Floor(clock / 1.3f);
        var eyes = looking > 0.5f ? new Vector2(Chance(glance) - 0.5f, Chance(glance + 50) - 0.5f) * 0.05f : new Vector2(Chance(glance) - 0.5f, (Chance(glance + 50) - 0.5f) * 0.4f) * 0.30f;
        pose[Joint.LeftEye] = pose[Joint.RightEye] = Pose.Turn(eyes.Y, eyes.X);
        float word = MathF.Abs(MathF.Sin(clock * 8.3f) * MathF.Sin(clock * 5.1f + 1)) * (MathF.Sin(clock * 1.9f) > -0.7f ? 1 : 0);
        pose[Joint.Jaw] = Pose.Turn(m.Speaking ? 0.02f + 0.13f * word : 0);
    }

    private float Chance(float n) => MathF.Abs(MathF.Sin((n + seed * 17) * 12.9898f) * 43758.547f) % 1;

    /// <summary>The cape hangs down, lags behind when walking off and swings with the steps.</summary>
    private void Swing(in Motion m, in Stance stance, float seconds, float rate)
    {
        float lean = stance.Hips.X + stance.Spine.X + stance.Chest.X, drift = MathF.Min(speed * 0.085f, 0.55f) * (1 - wet) + MathF.Min(MathF.Abs(rate) * 0.04f, 0.2f);
        float wave = 0.035f * going * MathF.Sin(m.Stride * 2 * MathF.Tau) + 0.02f * MathF.Sin(clock * 1.7f);
        ReadOnlySpan<float> wanted = [drift * 0.75f - lean * (1 - wet) + wave, drift * 0.35f + wave * 1.6f, drift * 0.15f + wave * 2.2f + 0.10f * Math.Clamp(-m.Rise * air / 3, 0, 3)];
        float left = MathF.Min(seconds, 0.1f);
        for (int n = 0; left > 0 && n < 12; n++, left -= 1 / 120f)
        {
            float dt = MathF.Min(left, 1 / 120f);
            for (int i = 0; i < 3; i++)
            {
                capeSpeed[i] += ((wanted[i] - cape[i]) * (70 - 14 * i) - capeSpeed[i] * (9 - i)) * dt;
                cape[i] += capeSpeed[i] * dt;
            }
        }
        // Never into the legs.
        pose[Joint.Cape] = Pose.Turn(MathF.Max(cape[0], -lean * 0.4f - 0.02f));
        pose[Joint.CapeMiddle] = Pose.Turn(MathF.Max(cape[1], -0.03f));
        pose[Joint.CapeHem] = Pose.Turn(MathF.Max(cape[2], -0.05f));
    }
}
