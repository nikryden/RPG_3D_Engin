using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// The villages and farms of a land, each with ways of its own for those who live there. The one with people is made at the
/// start. The others are made in the background when the player comes closer, and live while the player is near.
/// </summary>
public sealed class Quarters
{
    private const float Together = 60, Largest = 260, Margin = 14, Soon = 330, Near = 190;

    private sealed class Quarter(Vector2 min, Vector2 max)
    {
        public Vector2 Min = min, Max = max;
        public Task<Paths>? Paths;

        public float Distance(Vector2 p) => Vector2.Distance(p, Vector2.Clamp(p, Min, Max));
        /// <summary>Takes something in, if it is near and the ground does not become too large.</summary>
        public bool Takes(Vector2 p)
        {
            Vector2 low = Vector2.Min(Min, p), high = Vector2.Max(Max, p);
            if (Distance(p) > Together || MathF.Max(high.X - low.X, high.Y - low.Y) > Largest - 2 * Margin) return false;
            (Min, Max) = (low, high);
            return true;
        }
    }

    private readonly List<Quarter> all = [];
    private readonly Dictionary<string, Quarter> homes = [];
    private readonly Func<Vector2, Vector2, Task<Paths>> prepare;

    /// <summary>Where people are at work and at home comes first, so that they never have to wait.</summary>
    internal Quarters(IEnumerable<Vector2> people, IEnumerable<KeyValuePair<string, Animal>> animals, Func<Vector2, Vector2, Task<Paths>> prepare)
    {
        this.prepare = prepare;
        foreach (var p in people)
        {
            if (all.Count == 0) all.Add(new(p, p));
            (all[0].Min, all[0].Max) = (Vector2.Min(all[0].Min, p), Vector2.Max(all[0].Max, p));
        }
        foreach (var (name, animal) in animals)
        {
            var at = new Vector2(animal.X, animal.Z);
            var home = all.Find(q => q.Takes(at));
            if (home is null) all.Add(home = new(at, at));
            homes[name] = home;
        }
        if (all.Count > 0) Prepare(all[0]);
    }

    /// <summary>The ways of the first village.</summary>
    public Paths? First => all.Count > 0 ? all[0].Paths!.GetAwaiter().GetResult() : null;

    private void Prepare(Quarter q) => q.Paths ??= prepare(q.Min - new Vector2(Margin), Vector2.Min(q.Max + new Vector2(Margin), q.Min + new Vector2(Largest - Margin)));

    /// <summary>Begins with the ways of places that the player comes near to.</summary>
    internal void Approach(Vector2 player)
    {
        foreach (var q in all)
            if (q.Paths is null && q.Distance(player) < Soon) Prepare(q);
    }

    /// <summary>The ways around the home of an animal, or null while the player is far away.</summary>
    public Paths? Around(string animal, Vector2 player) =>
        homes.TryGetValue(animal, out var q) && (q == all[0] || q.Distance(player) < Near) ? q.Paths?.GetAwaiter().GetResult() : null;
}
