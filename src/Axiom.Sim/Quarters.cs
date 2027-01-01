using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// The villages and farms of a land, each with ways of its own for the people and animals who live there. They are made in
/// the background when the player comes closer, and a village lives while the player is near.
/// </summary>
public sealed class Quarters
{
    private const float Together = 60, Largest = 300, Margin = 14, Soon = 330, Near = 190;

    private sealed class Quarter(Vector2 min, Vector2 max)
    {
        public Vector2 Min = min, Max = max;
        public Task<Paths>? Paths;

        public float Distance(Vector2 p) => Vector2.Distance(p, Vector2.Clamp(p, Min, Max));
        /// <summary>Takes a part of the land in, if it is near and the ground does not become too large.</summary>
        public bool Takes(Vector2 from, Vector2 to)
        {
            Vector2 low = Vector2.Min(Min, from), high = Vector2.Max(Max, to), gap = Vector2.Max(Vector2.Max(Min - to, from - Max), Vector2.Zero);
            if (gap.Length() > Together || MathF.Max(high.X - low.X, high.Y - low.Y) > Largest - 2 * Margin) return false;
            (Min, Max) = (low, high);
            return true;
        }
    }

    private readonly List<Quarter> all = [];
    private readonly Dictionary<string, Quarter> homes = [], pets = [];
    private readonly Func<Vector2, Vector2, Task<Paths>> prepare;

    /// <summary>For everybody all places of the day, which have to be in one village.</summary>
    internal Quarters(IEnumerable<(string Name, IReadOnlyList<Vector2> Places)> people, IEnumerable<KeyValuePair<string, Animal>> animals, Vector2 start, Func<Vector2, Vector2, Task<Paths>> prepare)
    {
        this.prepare = prepare;
        foreach (var (name, places) in people) homes[name] = Home(places.Aggregate(Vector2.Min), places.Aggregate(Vector2.Max));
        foreach (var (name, animal) in animals) pets[name] = Home(new(animal.X, animal.Z), new(animal.X, animal.Z));
        Approach(start);

        Quarter Home(Vector2 low, Vector2 high)
        {
            var home = all.Find(q => q.Takes(low, high));
            if (home is null) all.Add(home = new(low, high));
            return home;
        }
    }

    /// <summary>The ways of the first village.</summary>
    public Paths? First
    {
        get
        {
            if (all.Count == 0) return null;
            Prepare(all[0]);
            return all[0].Paths!.GetAwaiter().GetResult();
        }
    }

    private void Prepare(Quarter q) => q.Paths ??= prepare(q.Min - new Vector2(Margin), Vector2.Min(q.Max + new Vector2(Margin), q.Min + new Vector2(Largest - Margin)));

    /// <summary>Begins with the ways of places that the player comes near to.</summary>
    internal void Approach(Vector2 player)
    {
        foreach (var q in all)
            if (q.Paths is null && q.Distance(player) < Soon) Prepare(q);
    }

    /// <summary>The ways around the home of an animal, or null while the player is far away.</summary>
    public Paths? Around(string animal, Vector2 player) => Of(pets, animal, player);
    /// <summary>The ways in the village of somebody, or null while the player is far away.</summary>
    public Paths? AroundPerson(string person, Vector2 player) => Of(homes, person, player);

    private Paths? Of(Dictionary<string, Quarter> from, string name, Vector2 player)
    {
        if (!from.TryGetValue(name, out var q) || q.Distance(player) >= Near) return null;
        Prepare(q);
        return q.Paths!.GetAwaiter().GetResult();
    }
}
