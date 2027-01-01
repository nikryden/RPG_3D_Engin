using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>Something to do outside the daily plan: go there, turn that way and do this.</summary>
internal sealed record Errand(Vector3 At, float Turn, Act Act, float Haste = 1);

/// <summary>Somebody who lives in the world and follows a daily plan. Position is between the feet.</summary>
public sealed class Villager
{
    private readonly BodyID body;
    private readonly HashSet<string> known = [.. PersonCard.Always];
    private Duty? duty;
    private List<Corner> way = [];
    private int next;
    private float waited, facingBefore, strideBefore, raised;
    private Vector3 before;

    /// <summary>The name of the .person file, and of the body.</summary>
    public string Key { get; }
    public PersonCard Card { get; }
    public Vector3 Position { get; private set; }
    public float Facing { get; private set; }
    public float Speed { get; private set; }
    public float Stride { get; private set; }
    public Act Act { get; private set; }
    /// <summary>Seconds since the act began.</summary>
    public float ActTime { get; private set; }
    public bool Walking => next < way.Count;
    public bool Footfall { get; private set; }
    /// <summary>Seconds of talking that are left.</summary>
    public float Speaking { get; private set; }
    public bool Listening { get; internal set; }
    /// <summary>Until it is done the daily plan waits.</summary>
    internal Errand? Errand { get; private set; }
    public bool OnErrand => Errand is not null;
    /// <summary>1 for adults, less for children.</summary>
    public float Size => Card.Size;
    /// <summary>A game says where to run.</summary>
    public bool Playing { get; internal set; }
    internal bool OnStairs => Walking && way[next].Going != Going.Walk || Climbing is not null;
    /// <summary>The model that is carried on the way.</summary>
    public string? Load => Walking && Errand is null && Climbing is null ? duty?.With : null;
    /// <summary>The mood of the hour, as it shows in the body.</summary>
    public Manner Manner { get; private set; }
    /// <summary>On a ladder, how it is climbed.</summary>
    public Climb? Climbing { get; private set; }
    /// <summary>What the player may ask, in the order it came up.</summary>
    public IReadOnlyList<string> Topics => [.. known.Where(t => Card.Answers.Any(a => a.Topic == t))];

    /// <summary>Everybody walks a little differently.</summary>
    private int Lag => Key.Sum(c => c) % 31 * 3;
    private int waiting;
    /// <summary>Children have short legs, and whoever goes from lamp to lamp is in a hurry.</summary>
    private float Pace => (1.18f + 0.08f * (Key.Sum(c => c) % 5)) * Manner.Pace * MathF.Sqrt(Size) * (Errand?.Act == Act.Kindle ? 1.9f : Errand?.Haste ?? 1);

    internal Villager(string key, PersonCard card, BodyID body, WorldMap map, float hour)
    {
        (Key, Card, this.body) = (key, card, body);
        // At the start everybody is already where they should be.
        duty = card.DutyAt(hour);
        var place = Goal(map) ?? new Place(map.Start.X + 1, map.Start.Y);
        (Position, Facing, Act) = (map.PositionOf(place), place.Turn * MathF.PI / 180, duty?.Act ?? Act.Stand);
        ActTime = key.Sum(c => c) % 7;
        Manner = Manner.Of(card.MoodAt(hour));
        raised = Position.Y - map.Terrain.Height(Position.X, Position.Z);
        (before, facingBefore) = (Position, Facing);
    }

    /// <summary>Nobody is near. Then people are simply where they should be at this hour.</summary>
    internal void Doze(WorldMap map, float hour, BodyInterface bodies)
    {
        var now = Card.DutyAt(hour);
        if (now == duty && !Walking && Errand is null && Speed == 0) return;
        duty = now;
        (way, next, waited, Errand, Climbing, Listening) = ([], 0, 0, null, null, false);
        (Speed, Speaking, Footfall) = (0, 0, false);
        if (Goal(map) is { } place) (Position, Facing) = (map.PositionOf(place), place.Turn * MathF.PI / 180);
        raised = Position.Y - map.Terrain.Height(Position.X, Position.Z);
        Begin(duty?.Act ?? Act.Stand);
        (before, facingBefore, strideBefore) = (Position, Facing, Stride);
        bodies.SetPosition(body, Position + new Vector3(0, Walker.Height / 2 * Size, 0), Activation.DontActivate);
    }

    private Place? Goal(WorldMap map) => duty is not null && map.Places.TryGetValue(duty.Place, out var place) ? place : null;

    public Vector3 PositionAt(float between) => Vector3.Lerp(before, Position, between);
    public float FacingAt(float between) => facingBefore + Walker.Turn(facingBefore, Facing) * between;
    public float StrideAt(float between) => float.Lerp(strideBefore, Stride, between);

    internal void Advance(WorldMap map, Paths paths, float hour, Walker player, IReadOnlyList<Villager> others, BodyInterface bodies)
    {
        (before, facingBefore, strideBefore, Footfall) = (Position, Facing, Stride, false);
        // Whoever is spoken to rests the axe.
        if (!Listening || Act is not (Act.Chop or Act.Forge)) ActTime += Physics.Step;
        var mood = Manner.Of(Card.MoodAt(hour));
        if (Manner != mood) Manner = Manner.Mix(Manner, mood, 0.02f);
        Speaking = MathF.Max(Speaking - Physics.Step, 0);
        // Nobody turns back in the middle of the stairs.
        // And not everybody sets off in the same moment.
        if (Card.DutyAt(hour) is { } now && now != duty && Errand is null && !Listening && !(Walking && way[next].Going != Going.Walk) && ++waiting > Lag)
        {
            // Dough goes back into the trough first.
            if (Act == Act.Knead && ActTime > Kneading.Fetch) Begin(Act.Cover);
            if (Act == Act.Cover && ActTime < Kneading.Fetch) return;
            (duty, waiting) = (now, 0);
            if (Goal(map) is { } to) (way, next, waited) = (paths.Find(Position, map.PositionOf(to)), 0, 0);
            Begin(Act.Stand);
        }

        float wanted = 0;
        var place = Goal(map);
        bool running = Playing && Act == Act.Play && !Listening && !Walking;
        if (running) { }
        else if (Listening)
        {
            if (Act != Act.Sleep) FaceTo(Flat(player.Position) - Flat(Position), 4);
        }
        else if (Walking && way[next].Going == Going.Stairs) Rise();
        else if (Walking && way[next].Going == Going.Ladder) Climb();
        else if (Walking)
        {
            var gap = way[next].Flat - Flat(Position);
            bool last = next == way.Count - 1;
            wanted = last ? MathF.Min(Pace, 0.35f + gap.Length() * 1.6f) : Pace;
            var ahead = Avoid(gap.Length() > 0.001f ? Vector2.Normalize(gap) : Forward(), player, others, paths, ref wanted);
            float off = FaceTo(ahead, 5);
            wanted *= Math.Clamp(1.25f - MathF.Abs(off), 0.12f, 1);
            Speed += Math.Clamp(wanted - Speed, -5 * Physics.Step, 2.5f * Physics.Step);
            // Close to a corner the way itself counts, not where the nose points.
            var step = Vector2.Normalize(Vector2.Lerp(Forward(), ahead, 0.6f) + Forward() * 0.001f) * Speed * Physics.Step;
            if (step.Length() >= gap.Length()) step = gap;
            Position = Position with { X = Position.X + step.X, Z = Position.Z + step.Y };
            // The foot of the stairs has to be met, a corner may be cut.
            bool exact = last || way[next + 1].Going != Going.Walk;
            if ((way[next].Flat - Flat(Position)).Length() < (last ? 0.02f : exact ? 0.06f : 0.18f)) next++;
            Tread(step.Length());
        }
        else if (Errand is not null || place is not null)
        {
            var (to, act) = Errand is { } errand ? (errand.Turn, errand.Act) : (place!.Turn * MathF.PI / 180, duty!.Act);
            float turn = FaceTo(new(MathF.Sin(to), MathF.Cos(to)), 4);
            if (MathF.Abs(turn) < 0.15f && Act != act) Begin(act);
        }
        if (!running && (!Walking || Listening)) Speed = MathF.Max(Speed - 5 * Physics.Step, 0);
        float land = map.Terrain.Height(Position.X, Position.Z);
        if (Walking && way[next].Going != Going.Walk) raised = Position.Y - land;
        else
        {
            // Beds are higher than the floor, and the floor is higher than the ground.
            float to = !Walking && Act == Act.Sleep && place is not null ? map.PositionOf(place).Y : paths.GroundAt(Position);
            raised += Math.Clamp(to - land - raised, -1.2f * Physics.Step, 1.2f * Physics.Step);
        }
        Position = Position with { Y = land + raised };
        bodies.MoveKinematic(body, Position + new Vector3(0, Walker.Height / 2 * Size, 0), Quaternion.Identity, Physics.Step);
    }

    /// <summary>Runs freely in a direction, or stands still. Turns away from what is in the way.</summary>
    internal void Run(Vector2 to, float speed, Paths paths)
    {
        float off = to.LengthSquared() > 1e-4f ? FaceTo(to, 7) : 0;
        if (to.LengthSquared() < 1e-4f) speed = 0;
        speed *= Math.Clamp(1.35f - 0.6f * MathF.Abs(off), 0.25f, 1);
        Speed += Math.Clamp(speed - Speed, -7 * Physics.Step, 4.5f * Physics.Step);
        if (Speed <= 0) return;
        foreach (float turn in (ReadOnlySpan<float>)[0, 0.5f, -0.5f, 1, -1, 1.6f, -1.6f, 2.4f, -2.4f])
        {
            var way = new Vector2(MathF.Sin(Facing + turn), MathF.Cos(Facing + turn));
            if (!paths.IsFree(Flat(Position) + way * 0.35f) || turn != 0 && !paths.IsFree(Flat(Position) + way * 0.7f)) continue;
            if (turn != 0) { Facing += Math.Clamp(turn, -7 * Physics.Step, 7 * Physics.Step); way = Forward(); }
            if (!paths.IsFree(Flat(Position) + way * (Speed * Physics.Step + 0.05f))) { Speed *= 0.8f; return; }
            Position = Position with { X = Position.X + way.X * Speed * Physics.Step, Z = Position.Z + way.Y * Speed * Physics.Step };
            Tread(Speed * Physics.Step);
            return;
        }
        Speed = 0;
    }

    private void Tread(float far, float? length = null)
    {
        float half = Stride * 2;
        // A child sees everything larger: more steps for the same way.
        Stride += far / (length ?? Gait.StrideLength(Speed / Size, Manner) * Size);
        Footfall = MathF.Floor(Stride * 2) > MathF.Floor(half);
    }

    /// <summary>Goes straight up or down the stairs, step by step.</summary>
    private void Rise()
    {
        Vector3 from = way[next - 1].At, to = way[next].At;
        Vector2 along = Flat(to) - Flat(from), left = Flat(to) - Flat(Position);
        float off = FaceTo(along, 5);
        Speed += Math.Clamp(Pace * 0.55f * Math.Clamp(1.25f - MathF.Abs(off), 0, 1) - Speed, -5 * Physics.Step, 2.5f * Physics.Step);
        float far = MathF.Min(Speed * Physics.Step, left.Length());
        if (left.Length() > 1e-4f) left -= Vector2.Normalize(left) * far;
        var at = Flat(to) - left;
        Position = new(at.X, float.Lerp(to.Y, from.Y, left.Length() / along.Length()), at.Y);
        Tread(far, Stepping.StrideLength(along.Length() / Core.Sdf.Rise.Steps(MathF.Abs(to.Y - from.Y)), Speed / Size));
        if (left.Length() < 0.01f) next++;
    }

    /// <summary>Turns to the ladder, takes hold of it, climbs, and steps off.</summary>
    private void Climb()
    {
        Vector3 from = way[next - 1].At, to = way[next].At;
        bool up = to.Y > from.Y;
        // The way ends at the ladder below and on the floor above.
        var (low, high) = up ? (from, to) : (to, from);
        var ladder = Ladder.Between(low, high);
        Speed = 0;
        float turn = FaceTo(Flat(ladder.Ahead), 5);
        if (Climbing is null && MathF.Abs(turn) > 0.35f) return;
        // Three straight pieces: on the ladder, and from its top to the floor.
        float total = ladder.Length, now = Math.Clamp((Position.Y - low.Y) / (high.Y - low.Y), 0, 1);
        float step = Ladder.Speed * (Manner.Pace * 0.5f + 0.5f) * Physics.Step, rung = MathF.Floor(now * total / Core.People.Climbing.Rung);
        var top = ladder.At(1);
        if (up && now >= 0.9999f || !up && now >= 0.9999f && Vector3.Distance(Position, top) > 0.01f)
        {
            var goal = up ? to : top;
            var rest = goal - Position;
            Position = rest.Length() <= step ? goal : Position + Vector3.Normalize(rest) * step;
            float off = Math.Clamp(1 - rest.Length() / Vector3.Distance(to, top), 0, 1);
            Climbing = ladder.Pose(Position, 1, up ? off : 0);
            Speed = Ladder.Speed;
            Tread(step);
            if (up && Position == goal) Finish();
            return;
        }
        now = Math.Clamp(now + (up ? step : -step) / total, 0, 1);
        Position = ladder.At(now);
        Climbing = ladder.Pose(Position, now);
        Footfall = MathF.Floor(now * total / Core.People.Climbing.Rung) != rung;
        if (!up && now <= 0) Finish();

        void Finish() => (Climbing, next) = (null, next + 1);
    }

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    private Vector2 Forward() => new(MathF.Sin(Facing), MathF.Cos(Facing));

    private void Begin(Act act)
    {
        if (Act == act) return;
        (Act, ActTime) = (act, 0);
    }

    /// <summary>Starts an act in the middle.</summary>
    internal void Begin(Act act, float time) => (Act, ActTime) = (act, time);

    internal void Send(Errand errand, Paths paths)
    {
        Errand = errand;
        (way, next, waited) = (paths.Find(Position, errand.At), 0, 0);
        Begin(Act.Stand);
    }

    /// <summary>Back to the daily plan, whatever that is by now.</summary>
    internal void Release()
    {
        (Errand, duty) = (null, null);
        Begin(Act.Stand);
    }

    /// <summary>Turns towards a direction and returns what is left to turn.</summary>
    private float FaceTo(Vector2 way, float quick)
    {
        if (way.LengthSquared() < 1e-6f) return 0;
        float turn = Walker.Turn(Facing, MathF.Atan2(way.X, way.Y));
        Facing += Math.Clamp(turn * 6 * Physics.Step, -quick * Physics.Step, quick * Physics.Step);
        return turn;
    }

    /// <summary>Walks around people. In front of the player, somebody first stops for a moment, as if to say hello.</summary>
    private Vector2 Avoid(Vector2 ahead, Walker player, IReadOnlyList<Villager> others, Paths paths, ref float speed)
    {
        var aside = Vector2.Zero;
        bool stop = false;
        // Whoever is on another floor is not in the way.
        if (MathF.Abs(player.Position.Y - Position.Y) < 1.5f) Look(Flat(player.Position), true);
        foreach (var other in others)
            if (other != this && MathF.Abs(other.Position.Y - Position.Y) < 1.5f) Look(Flat(other.Position), false);
        waited = stop ? waited + Physics.Step : MathF.Max(waited - Physics.Step, 0);
        if (stop && waited < 1.6f) speed = 0;
        if (aside == Vector2.Zero) return ahead;
        var around = Vector2.Normalize(ahead + aside);
        return paths.IsFree(Position + new Vector3(around.X, 0, around.Y) * 0.4f) ? around : ahead;

        void Look(Vector2 at, bool isPlayer)
        {
            var to = at - Flat(Position);
            float far = to.Length(), front = Vector2.Dot(to, ahead);
            if (far is > 1.5f or < 0.01f || front < 0.1f) return;
            var right = new Vector2(-ahead.Y, ahead.X);
            float side = Vector2.Dot(to, right);
            if (MathF.Abs(side) > 0.65f) return;
            if (isPlayer && far < 1.0f) stop = true;
            // Everybody passes on the same side when it could go either way.
            aside += right * (side > 0.12f ? -1 : 1) * (1.5f - far) * 1.6f;
        }
    }

    /// <summary>Says something. New topics become known.</summary>
    internal string Say(string text)
    {
        foreach (string topic in PersonCard.TopicsIn(text)) known.Add(topic);
        text = PersonCard.Plain(text);
        Speaking = Act == Act.Sleep ? 0 : 0.6f + text.Length / 17f;
        return text;
    }
}

/// <summary>The player talks with somebody.</summary>
public sealed class Conversation
{
    public Villager With { get; }
    /// <summary>What was said last.</summary>
    public string Line { get; private set; }
    /// <summary>What has been asked before.</summary>
    public IReadOnlySet<string> Asked => asked;
    private readonly HashSet<string> asked = [];

    internal Conversation(Villager with, float hour, string? about = null)
    {
        With = with;
        With.Listening = true;
        Line = With.Say(With.Card.AnswerTo(about ?? (With.Act == Act.Sleep ? PersonCard.Asleep : PersonCard.Hello), hour) ?? "...");
    }

    internal void Ask(string topic, float hour)
    {
        if (!With.Topics.Contains(topic) || With.Card.AnswerTo(topic, hour) is not { } answer) return;
        asked.Add(topic);
        Line = With.Say(answer);
    }

    internal void End() => With.Listening = false;
}
