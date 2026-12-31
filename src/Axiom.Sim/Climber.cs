using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>Moves somebody up onto things, over them, and along walls of rock. Physics waits meanwhile.</summary>
internal sealed class Climber(Feeler feeler)
{
    /// <summary>The part of the speed that is left after jumping over something.</summary>
    public const float Kept = 0.85f;
    private const float FromWall = 0.36f, WallSpeed = 0.95f;

    private Vector3 start, forward;
    private Hold hold;
    private float length, seconds, speed, reach, lean;
    private ClimbKind kind;
    private int look;

    /// <summary>What the body does now, or null when both feet are free.</summary>
    public Climb? Now { get; private set; }
    /// <summary>The speed at the start of the climb.</summary>
    public float Pace => speed;
    /// <summary>How fast to go on when the climb is over.</summary>
    public Vector3 After { get; private set; }
    /// <summary>A hand or a foot takes a new hold in this step.</summary>
    public bool Grip { get; private set; }

    /// <summary>What could be climbed from here.</summary>
    public ClimbKind? Look(Vector3 feet, Vector3 ahead, float pace) =>
        feeler.Find(feet, ahead, pace) is { } found ? found.Thin ? ClimbKind.Over : ClimbKind.Up : feeler.FindWall(feet, ahead) ? ClimbKind.Wall : null;

    public bool TryStart(Vector3 feet, Vector3 ahead, float pace)
    {
        if (feeler.Find(feet, ahead, pace) is { } found) Begin(feet, ahead, found, pace);
        else if (feeler.FindWall(feet, ahead))
        {
            (kind, forward, reach, lean, look, After) = (ClimbKind.Wall, ahead, 0, 0, 0, default);
            Now = new(kind, 0, feet, 0);
        }
        else return false;
        return true;
    }

    private void Begin(Vector3 feet, Vector3 ahead, Hold found, float pace)
    {
        (start, forward, hold, speed, seconds) = (feet, ahead, found, pace, 0);
        kind = found.Thin ? ClimbKind.Over : ClimbKind.Up;
        length = found.Thin ? Math.Clamp(found.Ahead / MathF.Max(pace, 1.9f), 0.55f, 1.0f) : (0.45f + 0.60f * found.Height) * (pace > 3 ? 0.82f : 1);
        Now = Moment(0);
    }

    private Climb Moment(float time) => new(kind, time, start + forward * hold.Edge + new Vector3(0, hold.Height, 0), kind == ClimbKind.Up ? hold.Rise : hold.Height);

    public void Stop() => Now = null;

    /// <summary>Moves one step and returns where the feet are. Wish is the wanted way over the ground.</summary>
    public Vector3 Advance(Vector3 feet, Vector3 wish, bool jump, ref float facing)
    {
        Grip = false;
        if (kind == ClimbKind.Wall) return Along(feet, wish, jump, ref facing);
        float before = seconds / length;
        seconds += Physics.Step;
        float time = MathF.Min(seconds / length, 1);
        facing += Math.Clamp(Walker.Turn(facing, MathF.Atan2(forward.X, forward.Z)), -9 * Physics.Step, 9 * Physics.Step);
        foreach (float moment in (ReadOnlySpan<float>)[0.12f, 0.45f, 0.90f]) Grip |= before < moment && time >= moment;
        Now = Moment(time);
        var (ahead, up) = Climbing.Way(kind, time, hold.Edge, hold.Thick, kind == ClimbKind.Up ? hold.Rise : hold.Height, hold.Near);
        if (kind == ClimbKind.Over) up += hold.Rise * Terrain.Smooth(0.5f, 1, time);
        if (time >= 1)
        {
            Now = null;
            // Whoever ran keeps most of the speed.
            After = forward * (kind == ClimbKind.Over ? speed * Kept : 0);
        }
        return start + forward * ahead + new Vector3(0, up, 0);
    }

    private Vector3 Along(Vector3 feet, Vector3 wish, bool jump, ref float facing)
    {
        const float low = 0.35f, high = 1.45f, back = 0.35f;
        After = default;
        if (jump)
        {
            // Push off.
            (Now, After) = (null, forward * -2.4f + new Vector3(0, 2.6f, 0));
            return feet;
        }
        float? Wall(float up, float across) => feeler.Ray(feet + new Vector3(0, up, 0) + new Vector3(forward.Z, 0, -forward.X) * across - forward * back, forward, 2.6f + back) - back;
        float want = MathF.Min(wish.Length(), 1.9f) / 1.9f, along = 0, across = 0;
        if (want > 0.05f)
        {
            var way = Vector3.Normalize(wish);
            (along, across) = (Vector3.Dot(way, forward) * want, Vector3.Dot(way, new(forward.Z, 0, -forward.X)) * want);
        }

        // Close to the top the ordinary way up takes over.
        if (along > 0.2f && look++ % 5 == 0 && feeler.Find(feet, forward, 0) is { Thin: false } found && found.Height < 1.95f)
        {
            Begin(feet, forward, found, 0);
            return feet;
        }
        if (Wall(low, 0) is not { } near) { Now = null; return feet; }
        float far = Wall(high, 0) ?? near + 1.1f;
        lean += (Math.Clamp(MathF.Atan2(far - near, high - low), -0.10f, 1.0f) - lean) * 5 * Physics.Step;
        // Not steep any more: walk on. Or back down on the ground.
        bool floor = feeler.Ray(feet + new Vector3(0, 0.4f, 0), -Vector3.UnitY, 0.45f) is not null;
        if (MathF.PI / 2 - lean < Feeler.Steepest - 0.10f && along >= 0 || floor && along < -0.1f) {Now = null; return feet; }

        if (Wall(0.9f, 0.22f) is { } left && Wall(0.9f, -0.22f) is { } right)
        {
            // The body turns with the wall, along corners and into bays.
            float turn = Math.Clamp(-MathF.Atan2(left - right, 0.44f), -0.8f, 0.8f);
            float to = MathF.Atan2(forward.X, forward.Z) + turn * 3 * Physics.Step;
            forward = new(MathF.Sin(to), 0, MathF.Cos(to));
        }
        facing += Math.Clamp(Walker.Turn(facing, MathF.Atan2(forward.X, forward.Z)), -6 * Physics.Step, 6 * Physics.Step);

        // Pull, then reach: people climb in jerks.
        float jerk = 1 + 0.45f * MathF.Sin(reach * 2 * MathF.Tau), move = WallSpeed * jerk * Physics.Step;
        // Nothing to hold on to at the side or above: stay.
        if (MathF.Abs(across) > 0.05f && Wall(0.9f, MathF.Sign(across) * 0.45f) is null) across = 0;
        if (along > 0 && Wall(high, 0) is null) along = 0;
        var step = (new Vector3(0, MathF.Cos(lean), 0) + forward * MathF.Sin(lean)) * along * move + new Vector3(forward.Z, 0, -forward.X) * across * move * 0.8f;
        float gap = near - low * MathF.Tan(lean) - FromWall / MathF.Cos(lean);
        step += forward * Math.Clamp(gap * 7 * Physics.Step, -1.6f * Physics.Step, 1.6f * Physics.Step);

        float before = reach * 2;
        reach += (along + MathF.Abs(across) * (along < 0 ? -0.6f : 0.6f)) * move / Climbing.WallStride;
        Grip = MathF.Floor(reach * 2) != MathF.Floor(before);
        Now = new(ClimbKind.Wall, 0, feet, 0, reach, lean);
        return feet + step;
    }
}
