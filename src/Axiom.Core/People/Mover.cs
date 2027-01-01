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
    /// <summary>Something hangs from the right hand.</summary>
    public bool Handle { get; init; }
    /// <summary>How the air moves around the head, in m/s. It plays with hair and capes.</summary>
    public Vector3 Air { get; init; }
    /// <summary>What hangs from the hand is a pole that is carried upright, with the arm half bent.</summary>
    public bool Upright { get; init; }
    public Vector3? LookAt { get; init; }
    public bool Speaking { get; init; }
    /// <summary>How a mood shows, or null for calm.</summary>
    public Manner? Manner { get; init; }
    /// <summary>0 is rested and 1 out of breath.</summary>
    public float Effort { get; init; }
    /// <summary>Bent knees before a jump, 0 to 1.</summary>
    public float Crouch { get; init; }
    public Climb? Climb { get; init; }
    /// <summary>The stairs below the feet.</summary>
    public Flight? Flight { get; init; }
    /// <summary>The height in the world of what a foot stands on, at x and z.</summary>
    public Func<float, float, float>? Ground { get; init; }

    /// <summary>The same as a child sees it, for whom everything is larger and further away. Size is 1 for adults.</summary>
    public Motion For(float size)
    {
        if (size == 1) return this;
        var (ground, carried) = (Ground, Carried);
        return this with
        {
            Position = Position / size, Speed = Speed / size, Rise = Rise / size, LookAt = LookAt / size,
            Carried = carried is { } c ? c / size : null,
            Flight = Flight is { } f ? new(f.Along / size, f.Toward, f.Run / size, f.Rise / size, f.Count, f.Base / size) : null,
            Ground = ground is null ? null : (x, z) => ground(x * size, z * size) / size,
        };
    }
}

/// <summary>Turns what somebody does into the pose of a body, with soft changes, breathing, blinking and a cape or a sword that swings.</summary>
public sealed class Mover(Skeleton skeleton, int seed, bool sword = false)
{
    public Skeleton Skeleton => skeleton;
    private readonly Pose pose = new(skeleton);
    private bool begun;
    private float clock = seed * 7.13f, speed, going, wet, air, carrying, gripping, looking, upright, shuffle, afloat, hurry, bank, step, change = 1, facing = float.NaN;
    private float stairs, speedBefore, breath, dip, dipSpeed, fell, hold, height, climbing;
    private int lead = 1;
    private Climb climb;
    private Flight flight;
    private Vector3 edge;
    private readonly Hanging hanging = new(sword);
    private readonly Tresses tresses = new();
    private Act act;
    private Stance last;
    private Vector2 look;
    private Vector3 held;

    /// <summary>What the left (1) or right (-1) hand holds now. See <see cref="Pose.Palm"/>.</summary>
    public (Vector3 At, Vector3 Along) Hand(int side) => pose.Palm(side);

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
        Follow(ref gripping, m.Handle ? 1 : 0, 9);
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

        // Nobody takes the same step twice.
        var how = m.Manner ?? Manner.Calm;
        float whim = MathF.Sin(clock * 0.83f) * MathF.Sin(clock * 0.31f + seed), other = MathF.Sin(clock * 0.57f + 2) * MathF.Sin(clock * 0.23f + seed);
        var manner = how with { Arms = how.Arms * (1 + 0.10f * whim), Sway = how.Sway * (1 + 0.15f * other), Twist = how.Twist * (1 - 0.08f * other) };
        if (m.Flight is { } steps) flight = steps;
        Follow(ref stairs, m.Flight is null || m.Airborne ? 0 : 1, 14);
        if (going > 0.01f)
        {
            var walk = Gait.At(s, m.Stride, MathF.Max(speed, 0.3f), manner, Below(m));
            if (stairs > 0.01f) walk = Stance.Mix(walk, Stepping.At(s, m.Stride, m.Speed, flight, manner), stairs);
            stance = Stance.Mix(stance, walk, going);
        }
        // Feet are lifted between standing and walking, they do not glide.
        float between = going * (1 - going) * 4;
        stance.Left.Foot.Y += between * MathF.Min(0.12f * MathF.Abs(stance.Left.Foot.Z - last.Left.Foot.Z), 0.05f);
        stance.Right.Foot.Y += between * MathF.Min(0.12f * MathF.Abs(stance.Right.Foot.Z - last.Right.Foot.Z), 0.05f);
        stance.Hips += new Vector3(hurry, 0, -bank) * 0.5f;
        stance.Spine += new Vector3(hurry, 0, -bank) * 0.5f;
        stance.Shift.X += bank * 0.12f;
        Feel(ref stance, how, m.Effort, seconds);
        if (air < 0.05f) lead = m.Stride - MathF.Floor(m.Stride) is > 0.15f and < 0.65f ? -1 : 1;
        if (air > 0.01f) stance = Stance.Mix(stance, Leaping.At(s, m.Rise, m.Speed, lead), air);
        Give(ref stance, m, seconds);
        if (wet > 0.01f) stance = Stance.Mix(stance, Swimming.At(s, m.Stride, afloat), wet);
        // Climbing says where hands and feet are, whatever the rest was doing.
        Follow(ref hold, m.Climb switch { null => 0, { Kind: ClimbKind.Ladder } on => 1 - Terrain.Smooth(0, 0.6f, on.Time), _ => 1 }, m.Climb is null ? 9 : 16);
        if (m.Climb is { } now) (climb, edge) = (now, Vector3.Transform(now.Edge - m.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -m.Facing)));
        if (hold > 0.01f) stance = Stance.Mix(stance, Climbing.At(s, climb, edge), hold * hold * (3 - 2 * hold));
        if (hold < 0.01f && air < 0.05f && wet < 0.01f && Below(m) is { } floor)
        {
            // Between one way of walking and another a foot might take a short cut through a step or a floor.
            float ankle = s[Joint.LeftFoot].Y, ball = s[Joint.LeftToes].Z - s[Joint.LeftFoot].Z;
            Above(ref stance.Left);
            Above(ref stance.Right);

            void Above(ref SideStance leg) => leg.Foot.Y = MathF.Max(leg.Foot.Y, floor(leg.Foot.X, leg.Foot.Z + 0.06f) + ankle * MathF.Cos(leg.FootPitch) + ball * MathF.Max(MathF.Sin(leg.FootPitch), 0) - 0.012f);
        }
        if (m.Carried is { } thing) held = Vector3.Transform(thing.AsVector3() - m.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -m.Facing));
        if (carrying > 0.01f) Hold(ref stance, m.Carried?.W ?? 0.15f);
        if (gripping > 0.01f) Grip(ref stance, m, seconds);
        LookAround(ref stance, m, seconds);

        stance.Solve(pose);
        Face(m);
        Swing(m, stance, seconds, rate);
        pose.Place();
        var head = pose.At(Joint.Head);
        var back = Vector3.Transform(new Vector3(0, 0.02f, -0.06f) + s[Joint.Head], head);
        // A head that is bent forward has its hair hanging down, not along the neck.
        var lean = Vector3.TransformNormal(Vector3.UnitY, head);
        tresses.Advance(Vector3.Transform(back, Quaternion.CreateFromAxisAngle(Vector3.UnitY, m.Facing)) + m.Position, new Vector3(lean.X, 0, lean.Z) * 0.16f, m.Air, m.Facing, seconds);
        pose.Hair = act == Act.Sleep ? default : tresses.Away * (1 - wet);
        return pose;

        void Follow(ref float value, float target, float quick) => value = begun ? value + (target - value) * (1 - MathF.Exp(-seconds * quick)) : target;
    }

    /// <summary>The mood and the breath show in every pose of somebody who stands or walks.</summary>
    private void Feel(ref Stance stance, Manner how, float effort, float seconds)
    {
        breath += seconds * float.Lerp(0.24f, 0.85f, effort) * MathF.Tau;
        float dry = act == Act.Sleep ? 0 : 1 - wet, still = dry * (1 - going), deep = MathF.Sin(breath) * float.Lerp(0.010f, 0.055f, effort) * dry;
        stance.Spine.X += (0.55f * how.Stoop + 0.10f * effort * (1 - going)) * dry;
        stance.Chest.X += 0.45f * how.Stoop * dry - deep;
        stance.Shift.Z -= 0.09f * how.Stoop * dry;
        stance.Look.Y += how.Head * dry * (1 - 0.6f * Gait.Running(speed)) - 0.4f * deep;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Shoulder.X += how.Shoulders * still + deep * 0.9f;
            half.Curl = float.Lerp(half.Curl, MathF.Max(half.Curl, 1.35f), how.Fist * still);
        }
    }

    /// <summary>Knees and back bend before a jump, and catch the weight after a fall.</summary>
    private void Give(ref Stance stance, in Motion m, float seconds)
    {
        if (m.Airborne) fell = MathF.Max(fell, -m.Rise);
        else if (fell > 0)
        {
            if (!m.Swimming && m.Climb is null) dipSpeed -= MathF.Min(fell * 0.42f, 3.2f);
            fell = 0;
        }
        for (float left = MathF.Min(seconds, 0.1f); left > 1e-5f; left -= 1 / 120f)
        {
            float dt = MathF.Min(left, 1 / 120f);
            dipSpeed += ((-0.17f * m.Crouch - dip) * (m.Crouch > 0 ? 420 : 150) - dipSpeed * (m.Crouch > 0 ? 34 : 19)) * dt;
            dip = Math.Clamp(dip + dipSpeed * dt, -0.34f, 0.02f);
        }
        float low = -dip * (1 - wet) * (1 - air);
        if (low < 0.002f) return;
        stance.Shift += new Vector3(0, -low, -0.22f * low);
        stance.Hips.X += 1.5f * low;
        stance.Spine.X += 0.9f * low;
        stance.Look.Y += 0.5f * low;
        // Arms go back to gather a swing, or out for balance.
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Hand = Vector3.Lerp(half.Hand, m.Crouch > 0 ? Stance.Arm(skeleton, side, -0.85f, 0.35f, 0.30f, 0) : Stance.Arm(skeleton, side, 0.35f, 0.75f, 0.65f, 0), MathF.Min(low * 4.5f, 1) * (1 - stance.HandsFixed));
        }
    }

    private Stance still = Stance.Standing(skeleton);

    /// <summary>The ground seen from the body: how much higher it is than the place between the feet.</summary>
    private static Func<float, float, float>? Below(Motion m)
    {
        if (m.Ground is not { } ground) return null;
        float sin = MathF.Sin(m.Facing), cos = MathF.Cos(m.Facing), level = m.Position.Y;
        // Over an edge there is nothing to stand on.
        if (level - ground(m.Position.X, m.Position.Z) > 0.20f) return null;
        return (x, z) => Math.Clamp(ground(m.Position.X + x * cos + z * sin, m.Position.Z - x * sin + z * cos) - level, -0.35f, 0.35f);
    }

    private void Settle(ref Stance stance, in Motion m)
    {
        if (Below(m) is not { } ground) return;
        // On two steps the body is as high as the lower foot, or the knees would be bent all the time.
        stance.Shift.Y += MathF.Max(MathF.Min(ground(stance.Left.Foot.X, stance.Left.Foot.Z), ground(stance.Right.Foot.X, stance.Right.Foot.Z)), 0);
        Put(ref stance.Left);
        Put(ref stance.Right);
        stance.Shift.Y = MathF.Min(stance.Shift.Y, MathF.Min(Gait.Highest(skeleton, 1, stance.Left.Foot, stance.Shift.X), Gait.Highest(skeleton, -1, stance.Right.Foot, stance.Shift.X)));

        void Put(ref SideStance leg)
        {
            leg.Foot.Y += ground(leg.Foot.X, leg.Foot.Z + 0.05f);
            leg.FootPitch -= MathF.Atan((ground(leg.Foot.X, leg.Foot.Z + 0.13f) - ground(leg.Foot.X, leg.Foot.Z - 0.05f)) / 0.18f);
        }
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

    /// <summary>One arm hangs down with a weight in the hand. It swings less than an empty one.</summary>
    private void Grip(ref Stance stance, in Motion m, float seconds)
    {
        float swing = going * MathF.Min(0.05f + 0.02f * speed, 0.12f) * MathF.Sin(m.Stride * MathF.Tau), t = gripping * gripping * (3 - 2 * gripping);
        // The wrist is above the fingers, and a palm away from the handle.
        stance.Right.Hand = Vector3.Lerp(stance.Right.Hand, Acts.Handle + new Vector3(0.012f, 0.088f + 0.4f * MathF.Abs(swing) * going, -0.012f + swing) + stance.Shift with { Z = 0 }, t);
        stance.Right.Elbow = Vector3.Lerp(stance.Right.Elbow, new(-0.6f, 0, -1), t);
        stance.Right.Curl = float.Lerp(stance.Right.Curl, 1.35f, t);
        upright += ((m.Upright ? 1 : 0) - upright) * (1 - MathF.Exp(-seconds * 8));
        if (upright > 0.01f)
        {
            stance.Right.Hand += new Vector3(-0.02f, 0.20f, 0.13f) * (t * upright);
            stance.Right.Post = MathF.Max(stance.Right.Post, t * upright);
        }
        stance.Right.Shoulder.X -= 0.05f * t;
        stance.Spine.Z -= 0.03f * t;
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

    /// <summary>What hangs on the back lags behind when walking off and swings with the steps.</summary>
    private void Swing(in Motion m, in Stance stance, float seconds, float rate)
    {
        float lean = stance.Hips.X + stance.Spine.X + stance.Chest.X, drift = MathF.Min(speed * 0.085f, 0.55f) * (1 - wet) + MathF.Min(MathF.Abs(rate) * 0.04f, 0.2f)
            + Math.Clamp(-(m.Air.X * MathF.Sin(m.Facing) + m.Air.Z * MathF.Cos(m.Facing)) * 0.05f, -0.05f, 0.45f);
        float wave = 0.035f * going * MathF.Sin(m.Stride * 2 * MathF.Tau) + 0.02f * MathF.Sin(clock * 1.7f) + 0.04f * Math.Clamp(-m.Rise * air / 3, 0, 3);
        float rising = seconds > 0 ? (stance.Shift.Y - height) / seconds + m.Rise * air : 0, jolt = seconds > 0 ? Math.Clamp((rising - climbing) / seconds, -30, 30) : 0;
        (height, climbing) = (stance.Shift.Y, rising);
        hanging.Swing(pose, lean * (1 - wet), stance.Hips.Z + stance.Spine.Z + stance.Chest.Z, stance.Hips.Y + stance.Spine.Y + stance.Chest.Y, drift, wave, jolt, seconds);
    }
}
