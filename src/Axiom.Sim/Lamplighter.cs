using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// The round of somebody who looks after the lamps in the street: shortly before sunset from one to the next to light
/// them, and before sunrise again to put them out. A day without lamps to look after goes as the card says.
/// </summary>
public sealed class Lamplighter
{
    /// <summary>A round begins so many hours before sunset and before sunrise, and a lamp takes about so many.</summary>
    private const float Evenings = 1.5f, Mornings = 2.9f, Each = 0.22f;
    /// <summary>How far from the middle of the work a lamp may be.</summary>
    private const float Reach = 62;

    private readonly Lamps lamps;
    /// <summary>In the order of the round.</summary>
    private readonly List<(int Id, Vector3 Place)> round = [];
    private readonly HashSet<int> burning = [], unreachable = [];
    private (int Id, Vector3 Place)? next;
    private bool done;

    public Villager Person { get; }
    /// <summary>The pole is in the hand, and in the evening a small flame is at its end.</summary>
    public bool Carries => next is not null;
    public bool Evening { get; private set; }
    /// <summary>The lamps of the round.</summary>
    public IReadOnlyList<int> Lamps => [.. round.Select(l => l.Id)];

    private Lamplighter(Villager person, Vector3 middle, Lamps lamps)
    {
        (Person, this.lamps) = (person, lamps);
        var left = lamps.Street.Where(l => Vector3.Distance(l.Place, middle) < Reach).ToList();
        for (var at = middle; left.Count > 0; left.Remove(round[^1]))
        {
            round.Add(left.MinBy(l => Vector3.DistanceSquared(l.Place, at)));
            at = round[^1].Place;
        }
    }

    /// <summary>For everybody who has a place called lamps-NAME: the middle of the round.</summary>
    internal static List<Lamplighter> Of(WorldMap map, IEnumerable<Villager> people, Lamps lamps) =>
        [.. people.Where(p => map.Places.ContainsKey("lamps-" + p.Key)).Select(p => new Lamplighter(p, map.PositionOf(map.Places["lamps-" + p.Key]), lamps))];

    /// <summary>Hours since the last round began. The one in the evening lights, the one in the morning puts out.</summary>
    private float Since(float hour)
    {
        float evening = (hour - (lamps.Sunset - Evenings) + 24) % 24, morning = (hour - (lamps.Sunrise - Mornings) + 24) % 24;
        Evening = evening < morning;
        return MathF.Min(evening, morning);
    }

    /// <summary>Nobody is near, or time flies: the lamps are as they would be by now.</summary>
    internal void Pause(float hour)
    {
        float since = Since(hour);
        for (int i = 0; i < round.Count; i++) Set(round[i].Id, since > i * Each == Evening);
        if (next is not null && Person.Errand is not null) Person.Release();
        next = null;
    }

    private void Set(int id, bool lit)
    {
        if (lit) burning.Add(id); else burning.Remove(id);
        lamps.Tend(id, lit);
    }

    internal void Advance(float hour, Paths paths)
    {
        Since(hour);
        if (Person.Listening || Person.OnStairs) return;
        if (next is { } lamp)
        {
            if (Person.Errand is null) next = null;
            else if (Person.Act == Act.Kindle && !Person.Walking)
            {
                if (Person.ActTime < 0.1f) done = false;
                if (!done && Person.ActTime >= Gatherings.Catches) { Set(lamp.Id, Evening); done = true; }
                if (Person.ActTime >= Gatherings.Kindling) next = null;
            }
            if (next is not null) return;
        }
        foreach (var (id, place) in round.Where(l => burning.Contains(l.Id) != Evening && !unreachable.Contains(l.Id)).OrderBy(l => Vector3.DistanceSquared(l.Place, Person.Position)).ToList())
        {
            if (Stand(place, paths) is not { } at)
            {
                // Behind a stall or a bush. Somebody of the house nearby does it.
                unreachable.Add(id);
                continue;
            }
            next = (id, place);
            Person.Send(new(at, MathF.Atan2(place.X - at.X, place.Z - at.Z), Act.Kindle), paths);
            return;
        }
        foreach (int id in unreachable) Set(id, lamps.ByTheClock(id));
        if (Person.Errand is not null) Person.Release();
    }

    /// <summary>A free place around a lamp, the closest one to where the lamplighter comes from.</summary>
    private Vector3? Stand(Vector3 lamp, Paths paths)
    {
        Vector3? best = null;
        for (int i = 0; i < 16; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 16);
            var at = new Vector3(lamp.X + sin * Gatherings.Away, lamp.Y - Gatherings.Lamp, lamp.Z + cos * Gatherings.Away);
            if (!paths.IsFree(new Vector2(at.X, at.Z)) || best is { } b && Vector3.DistanceSquared(at, Person.Position) >= Vector3.DistanceSquared(b, Person.Position)) continue;
            if (paths.Leads(Person.Position, at)) best = at;
        }
        return best;
    }
}
