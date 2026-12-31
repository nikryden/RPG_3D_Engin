using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>Somebody who lives in the world and follows a daily plan. Position is between the feet.</summary>
public sealed class Villager
{
    private readonly BodyID body;
    private readonly HashSet<string> known = [.. PersonCard.Always];
    private Duty? duty;
    private List<Vector2> way = [];
    private int next;
    private float waited, facingBefore, strideBefore, bed;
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
    /// <summary>The mood of the hour, as it shows in the body.</summary>
    public Manner Manner { get; private set; }
    /// <summary>What the player may ask, in the order it came up.</summary>
    public IReadOnlyList<string> Topics => [.. known.Where(t => Card.Answers.Any(a => a.Topic == t))];

    /// <summary>Everybody walks a little differently.</summary>
    private float Pace => (1.18f + 0.08f * (Key.Sum(c => c) % 5)) * Manner.Pace;

    internal Villager(string key, PersonCard card, BodyID body, WorldMap map, float hour)
    {
        (Key, Card, this.body) = (key, card, body);
        // At the start everybody is already where they should be.
        duty = card.DutyAt(hour);
        var place = Goal(map) ?? new Place(map.Start.X + 1, map.Start.Y);
        (Position, Facing, Act) = (map.PositionOf(place), place.Turn * MathF.PI / 180, duty?.Act ?? Act.Stand);
        ActTime = key.Sum(c => c) % 7;
        Manner = Manner.Of(card.MoodAt(hour));
        (before, facingBefore) = (Position, Facing);
    }

    private Place? Goal(WorldMap map) => duty is not null && map.Places.TryGetValue(duty.Place, out var place) ? place : null;

    public Vector3 PositionAt(float between) => Vector3.Lerp(before, Position, between);
    public float FacingAt(float between) => facingBefore + Walker.Turn(facingBefore, Facing) * between;
    public float StrideAt(float between) => float.Lerp(strideBefore, Stride, between);

    internal void Advance(WorldMap map, Paths paths, float hour, Walker player, IReadOnlyList<Villager> others, BodyInterface bodies)
    {
        (before, facingBefore, strideBefore, Footfall) = (Position, Facing, Stride, false);
        ActTime += Physics.Step;
        var mood = Manner.Of(Card.MoodAt(hour));
        if (Manner != mood) Manner = Manner.Mix(Manner, mood, 0.02f);
        Speaking = MathF.Max(Speaking - Physics.Step, 0);
        if (Card.DutyAt(hour) is { } now && now != duty && !Listening)
        {
            duty = now;
            if (Goal(map) is { } to) (way, next, waited) = (paths.Find(Flat(Position), new(to.X, to.Z)), 0, 0);
            Begin(Act.Stand);
        }

        float wanted = 0, height = map.Terrain.Height(Position.X, Position.Z);
        var place = Goal(map);
        if (Listening)
        {
            if (Act != Act.Sleep) FaceTo(Flat(player.Position) - Flat(Position), 4);
        }
        else if (Walking)
        {
            var gap = way[next] - Flat(Position);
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
            if ((way[next] - Flat(Position)).Length() < (last ? 0.02f : 0.18f)) next++;
            float half = Stride * 2;
            Stride += step.Length() / Gait.StrideLength(Speed, Manner);
            Footfall = MathF.Floor(Stride * 2) > MathF.Floor(half);
        }
        else if (place is not null)
        {
            float turn = FaceTo(new(MathF.Sin(place.Turn * MathF.PI / 180), MathF.Cos(place.Turn * MathF.PI / 180)), 4);
            if (MathF.Abs(turn) < 0.15f && Act != duty!.Act) Begin(duty.Act);
        }
        if (!Walking || Listening) Speed = MathF.Max(Speed - 5 * Physics.Step, 0);
        // Beds are higher than the ground.
        bed += Math.Clamp((!Walking && Act == Act.Sleep && place is not null ? place.Above : 0) - bed, -Physics.Step, Physics.Step);
        Position = Position with { Y = map.Terrain.Height(Position.X, Position.Z) + bed };
        bodies.MoveKinematic(body, Position + new Vector3(0, Walker.Height / 2, 0), Quaternion.Identity, Physics.Step);
    }

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    private Vector2 Forward() => new(MathF.Sin(Facing), MathF.Cos(Facing));

    private void Begin(Act act)
    {
        if (Act == act) return;
        (Act, ActTime) = (act, 0);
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
        Look(Flat(player.Position), true);
        foreach (var other in others)
            if (other != this) Look(Flat(other.Position), false);
        waited = stop ? waited + Physics.Step : MathF.Max(waited - Physics.Step, 0);
        if (stop && waited < 1.6f) speed = 0;
        if (aside == Vector2.Zero) return ahead;
        var around = Vector2.Normalize(ahead + aside);
        return paths.IsFree(Flat(Position) + around * 0.4f) ? around : ahead;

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

    internal Conversation(Villager with, float hour)
    {
        With = with;
        With.Listening = true;
        Line = With.Say(With.Card.AnswerTo(With.Act == Act.Sleep ? PersonCard.Asleep : PersonCard.Hello, hour) ?? "...");
    }

    internal void Ask(string topic, float hour)
    {
        if (!With.Topics.Contains(topic) || With.Card.AnswerTo(topic, hour) is not { } answer) return;
        asked.Add(topic);
        Line = With.Say(answer);
    }

    internal void End() => With.Listening = false;
}
