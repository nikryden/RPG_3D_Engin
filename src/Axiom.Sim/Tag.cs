using System.Numerics;
using Axiom.Core.People;

namespace Axiom.Sim;

/// <summary>
/// Children who play catch. One is it and runs after the nearest, all others run away, but never far from the middle of
/// the game. Whoever is caught stands still for a moment, and is it then. Now and then everybody has to catch breath.
/// </summary>
public sealed class Tag
{
    private const float Around = 6.5f, Touch = 0.75f, Count = 1.6f, Running = 24, Resting = 6;

    private readonly List<Villager> children;
    private readonly Vector2 middle;
    private float counting, clock;

    /// <summary>Who has to catch the others, or null while nobody plays.</summary>
    public Villager? It { get; private set; }
    /// <summary>How often somebody was caught.</summary>
    public int Catches { get; private set; }
    public IReadOnlyList<Villager> Children => children;

    private Tag(List<Villager> children, Vector2 middle) => (this.children, this.middle) = (children, middle);

    /// <summary>Those who play at places of the same name play together: play-1, play-2 and so on.</summary>
    internal static List<Tag> Of(Core.World.WorldMap map, IEnumerable<Villager> people) =>
        [.. people.Select(p => (Person: p, Duty: p.Card.Day.FirstOrDefault(d => d.Act == Act.Play))).Where(x => x.Duty is not null && map.Places.ContainsKey(x.Duty.Place))
            .GroupBy(x => x.Duty!.Place[..(x.Duty.Place.LastIndexOf('-') + 1)])
            .Select(g => new Tag([.. g.Select(x => x.Person)], g.Aggregate(Vector2.Zero, (sum, x) => sum + new Vector2(map.Places[x.Duty!.Place].X, map.Places[x.Duty.Place].Z)) / g.Count()))];

    internal void Advance(Paths paths, IReadOnlyList<Villager> people, Vector2 player, Village village)
    {
        var playing = children.Where(c => c.Act == Act.Play && !c.Walking && !c.Listening && c.Errand is null).ToList();
        foreach (var child in children) child.Playing = playing.Count > 1 && playing.Contains(child);
        if (playing.Count < 2) { It = null; return; }
        if (It is null || !playing.Contains(It)) (It, counting) = (playing[0], Count);
        clock = (clock + Physics.Step) % (Running + Resting);
        counting = MathF.Max(counting - Physics.Step, 0);
        var it = Flat(It);
        foreach (var child in playing)
        {
            var at = Flat(child);
            float quick = 3.5f * MathF.Sqrt(child.Size) * (0.94f + 0.03f * (child.Key.Sum(c => c) % 5));
            if (clock > Running) { child.Run(default, 0, paths); continue; }
            if (child == It)
            {
                var goal = playing.Where(c => c != It).MinBy(c => Vector2.DistanceSquared(Flat(c), at))!;
                var to = Flat(goal) - at;
                if (counting == 0 && to.Length() < Touch)
                {
                    (It, counting) = (goal, Count);
                    Catches++;
                    village.Tell(new(SoundKind.Giggle, child.Position + new Vector3(0, 1, 0), 0.5f, child.Size));
                    break;
                }
                child.Run(counting > 0 ? default : Aside(child, to, people, player), counting > 0 ? 0 : quick * 1.10f, paths);
                continue;
            }
            // Away from the one who is it, more the closer it is, and back to the middle from too far out.
            var away = at - it;
            float near = away.Length(), fear = Math.Clamp((5.5f - near) / 3.5f, 0, 1);
            var home = middle - at;
            float out_ = MathF.Max(home.Length() - Around * 0.55f, 0) / (Around * 0.45f);
            var way = Unit(away) * fear + Unit(home) * out_ * out_ * 1.5f + new Vector2(-away.Y, away.X) / MathF.Max(near, 0.1f) * (child.Key[0] % 2 == 0 ? 0.55f : -0.55f);
            child.Run(Aside(child, way, people, player), quick * (0.42f + 0.43f * fear), paths);
        }
    }

    private static Vector2 Flat(Villager p) => new(p.Position.X, p.Position.Z);
    private static Vector2 Unit(Vector2 v) => v.LengthSquared() > 1e-6f ? Vector2.Normalize(v) : Vector2.Zero;

    /// <summary>Nobody runs into the grown-ups who stand around, nor into each other.</summary>
    private static Vector2 Aside(Villager child, Vector2 way, IReadOnlyList<Villager> people, Vector2 player)
    {
        var at = Flat(child);
        way = Unit(way);
        foreach (var other in people) if (other != child && !other.Playing) Push(Flat(other), 1.1f);
        Push(player, 1.1f);
        return way;

        void Push(Vector2 from, float reach)
        {
            var gap = at - from;
            float far = gap.Length();
            if (far < reach && far > 0.01f) way += gap / far * (reach - far) / reach * 2.2f;
        }
    }
}
