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
    private Ladder ladder;
    private float up, reaching;
    private Vector3 from;

    /// <summary>All ladders in the world.</summary>
    public IReadOnlyList<Ladder> Ladders { get; set; } = [];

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

    /// <summary>Whoever walks to a ladder, or on the floor above towards its top, takes hold of it.</summary>
    public bool TakeLadder(Vector3 feet, Vector3 wish)
    {
        if (wish.LengthSquared() < 0.05f) return false;
        var way = Vector3.Normalize(wish);
        foreach (var one in Ladders)
        {
            float towards = Vector3.Dot(way, one.Ahead);
            bool below = towards > 0.6f && Near(one.At(0), 0.45f), above = towards < -0.6f && Near(one.Landing, 0.45f);
            if (!below && !above) continue;
            (kind, ladder, up, reaching, from, forward, After) = (ClimbKind.Ladder, one, below ? 0 : 1, 0, feet, one.Ahead, default);
            Now = one.Pose(feet, up);
            return true;
        }
        return false;

        bool Near(Vector3 place, float far) => MathF.Abs(place.Y - feet.Y) < 0.35f && ((place - feet) with { Y = 0 }).Length() < far;
    }

    private Vector3 OnLadder(Vector3 feet, Vector3 wish, bool jump, ref float facing)
    {
        facing += Math.Clamp(Walker.Turn(facing, ladder.Facing), -7 * Physics.Step, 7 * Physics.Step);
        if (jump)
        {
            (Now, After) = (null, forward * -1.4f);
            return feet;
        }
        // First the hands and feet have to get there. Up is 1.x while stepping off onto the floor.
        reaching = MathF.Min(reaching + Physics.Step / 0.45f, 1);
        float want = Math.Clamp(Vector3.Dot(wish, forward) / 1.9f, -1, 1) * (reaching < 1 ? 0 : 1), before = up;
        up += want * Ladder.Speed * (1 + 0.3f * MathF.Sin(up * ladder.Length / Climbing.LadderStride * 2 * MathF.Tau)) * Physics.Step / ladder.Length;
        if (up <= 0 && want < 0) (Now, up) = (null, 0);
        else if (up > 1 && up >= 1 + (ladder.Landing - ladder.At(1)).Length() / ladder.Length) Now = null;
        else Now = ladder.Pose(feet, MathF.Min(up, 1), MathF.Max(up - 1, 0) * ladder.Length / (ladder.Landing - ladder.At(1)).Length());
        up = MathF.Max(up, 0);
        Grip = MathF.Floor(MathF.Min(up, 1) * ladder.Length / Climbing.Rung) != MathF.Floor(MathF.Min(before, 1) * ladder.Length / Climbing.Rung);
        var at = up <= 1 ? ladder.At(up) : ladder.At(1) + forward * ((up - 1) * ladder.Length);
        return Vector3.Lerp(from, at, Terrain.Smooth(0, 1, reaching));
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
        if (kind == ClimbKind.Ladder) return OnLadder(feet, wish, jump, ref facing);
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
