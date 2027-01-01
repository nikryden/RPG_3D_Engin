using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>How somebody gets to the next corner of a way.</summary>
public enum Going { Walk, Stairs, Ladder }

/// <summary>A corner of a way. The height counts at the ends of stairs and ladders, elsewhere people follow the floor.</summary>
public readonly record struct Corner(Vector3 At, Going Going)
{
    public Vector2 Flat => new(At.X, At.Z);
}

/// <summary>
/// Finds ways on foot around houses, trees, rocks and water. Knows a rectangle of the world as small squares, and every
/// upper floor of a house as squares of its own. Stairs and ladders join them.
/// </summary>
public sealed class Paths
{
    private readonly record struct Link(int From, int To, Vector3 Foot, Vector3 Top, bool Ladder);

    private readonly List<Floor> floors = [];
    private readonly List<Link> links = [];

    public Paths(Terrain terrain, Vector2 min, Vector2 max, IEnumerable<(Mesh Mesh, Matrix4x4 Place)> solids, IEnumerable<(Rise Rise, Matrix4x4 Place)>? rises = null, Climate? climate = null)
    {
        var all = solids.Select(s => Box(s.Mesh, s.Place) is var box ? (s.Mesh, s.Place, box.Low, box.High) : default).ToList();
        var ways = (rises ?? []).Select(r => (Foot: Vector3.Transform(r.Rise.Foot, r.Place), Top: Vector3.Transform(r.Rise.Top, r.Place), r.Rise.Ladder)).ToList();
        floors.Add(new(terrain, min, max, all, null, climate));
        // The floor that a way leads to reaches no further than its house, and nothing next door belongs to it.
        foreach (var (rise, place) in rises ?? [])
        {
            var house = all.Where(s => s.Place == place && s.Mesh is not null).OrderByDescending(s => (s.High - s.Low).Length()).FirstOrDefault();
            if (house.Mesh is null || !Matrix4x4.Invert(place, out var back)) throw new ArgumentException("a way up needs a house");
            var (low, high) = boxes[house.Mesh];
            bool Inside((Mesh Mesh, Matrix4x4 Place, Vector3 Low, Vector3 High) s)
            {
                var p = Vector3.Transform((s.Low + s.High) / 2, back);
                return s.Place == place || p.X > low.X && p.X < high.X && p.Z > low.Z && p.Z < high.Z;
            }
            floors.Add(new(terrain, Flat(house.Low), Flat(house.High), [.. all.Where(Inside)], Vector3.Transform(rise.Top, place).Y));
        }
        for (int i = 0; i < ways.Count; i++)
        {
            var (foot, top, ladder) = ways[i];
            int low = 0, high = i + 1;
            var ahead = Vector3.Normalize((top - foot) with { Y = 0 });
            int from = floors[low].NearestWithRoom(Flat(foot - ahead * (ladder ? 0.45f : 0.15f))), to = floors[high].NearestWithRoom(Flat(top + ahead * (ladder ? 0.4f : 0.1f)));
            if (from < 0 || to < 0) continue;
            if (ladder) (foot, top) = (new Ladder(foot, top).At(0), new Ladder(foot, top).Landing);
            links.Add(new(Number(low, from), Number(high, to), foot, top, ladder));
        }
        first = [0, .. floors.Select((_, i) => floors.Take(i + 1).Sum(f => f.Size))];
        regions = new(floors, [.. links.Select(l => (l.From, l.To))], first);
    }

    private readonly Dictionary<Mesh, (Vector3 Low, Vector3 High)> boxes = [];

    /// <summary>How far something reaches in the world.</summary>
    private (Vector3 Low, Vector3 High) Box(Mesh mesh, Matrix4x4 place)
    {
        if (!boxes.TryGetValue(mesh, out var box))
        {
            box = (new(float.MaxValue), new(float.MinValue));
            foreach (var v in mesh.Vertices) box = (Vector3.Min(box.Low, v.Position), Vector3.Max(box.High, v.Position));
            boxes[mesh] = box;
        }
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var p = Vector3.Transform(new((i & 1) == 0 ? box.Low.X : box.High.X, (i & 2) == 0 ? box.Low.Y : box.High.Y, (i & 4) == 0 ? box.Low.Z : box.High.Z), place);
            (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        }
        return (low, high);
    }

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    private static int Number(int floor, int cell) => floor << 24 | cell;

    public bool IsFree(Vector2 p) => floors[0].IsFree(p);
    public bool IsFree(Vector3 p) => floors[FloorAt(p)].IsFree(Flat(p));
    /// <summary>True if somebody can walk straight from one place to the other.</summary>
    public bool IsClear(Vector2 a, Vector2 b) => floors[0].IsClear(a, b);

    /// <summary>The highest floor below somebody, which may be the open ground. Beds and steps lift people a little.</summary>
    private int FloorAt(Vector3 p)
    {
        int best = 0;
        for (int i = 1; i < floors.Count; i++)
            if (floors[i].Level is { } level && p.Y > level - 0.3f && floors[i].HasGround(Flat(p)) && (best == 0 || level > floors[best].Level)) best = i;
        return best;
    }

    /// <summary>How high feet stand at a place, on the floor that somebody is on.</summary>
    public float GroundAt(Vector3 p) => floors[FloorAt(p)].GroundAt(Flat(p));

    /// <summary>True if there is a way from one place to another.</summary>
    public bool Leads(Vector3 from, Vector3 to)
    {
        int here = FloorAt(from), there = FloorAt(to), start = Nearest(here, Flat(from)), goal = Nearest(there, Flat(to));
        if (start < 0 || goal < 0) return false;
        (start, goal) = (Number(here, start), Number(there, goal));
        return Search(start, goal, Flat(to)) is not null;
    }

    /// <summary>The corners of the way from one place to another. The last one is always the goal, also when it is a bench or a bed.</summary>
    public List<Corner> Find(Vector3 from, Vector3 to)
    {
        int here = FloorAt(from), there = FloorAt(to);
        int start = Nearest(here, Flat(from)), goal = Nearest(there, Flat(to));
        if (start < 0 || goal < 0) return [new(to, Going.Walk)];
        (start, goal) = (Number(here, start), Number(there, goal));
        if (Search(start, goal, Flat(to)) is not { } steps) return [new(to, Going.Walk)]; // no way: straight ahead, rather than never
        var way = new List<Corner>();
        var at = Flat(from);
        for (int i = 0; i < steps.Count;)
        {
            // Everything on one floor in one go, then the stairs.
            int number = steps[i] >> 24, first = i;
            while (i < steps.Count && steps[i] >> 24 == number) i++;
            var floor = floors[number];
            var end = i == steps.Count ? Flat(to) : floor.Middle(steps[i - 1] & 0xffffff);
            foreach (var corner in floor.Straighten(at, end, steps[first..i].ConvertAll(n => n & 0xffffff))) way.Add(new(new(corner.X, floor.GroundAt(corner), corner.Y), Going.Walk));
            if (i == steps.Count) break;
            var link = links.First(l => (l.From, l.To) == (steps[i - 1], steps[i]) || (l.To, l.From) == (steps[i - 1], steps[i]));
            var (near, far) = link.From == steps[i - 1] ? (link.Foot, link.Top) : (link.Top, link.Foot);
            way.Add(new(near, Going.Walk));
            way.Add(new(far, link.Ladder ? Going.Ladder : Going.Stairs));
            at = Flat(far);
        }
        way[^1] = way[^1] with { At = to };
        return way;
    }

    /// <summary>Notes of one search, kept for the next one. A square counts only if it has the round of this search.</summary>
    private sealed class Notes(int size)
    {
        public readonly float[] Cost = new float[size];
        public readonly int[] Before = new int[size], Reached = new int[size], Done = new int[size];
        public readonly PriorityQueue<int, float> Queue = new();
        public int Round;
    }
    private readonly ConcurrentBag<Notes> notes = [];
    /// <summary>Where the squares of each floor begin in the notes, and how many there are in all.</summary>
    private readonly int[] first;
    private readonly Regions regions;

    /// <summary>The nearest free square. Not one in a closed corner behind a bed, if there is a better one.</summary>
    private int Nearest(int floor, Vector2 p) => floors[floor].NearestFree(p, cell => regions.HasRoom(first[floor] + cell)) is >= 0 and var cell ? cell : floors[floor].NearestFree(p);

    /// <summary>The squares from the start to the goal, or null if there is no way.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private List<int>? Search(int start, int goal, Vector2 towards)
    {
        if (!regions.Joined(Index(start), Index(goal))) return null;
        if (!notes.TryTake(out var n)) n = new(first[^1]);
        n.Round++;
        n.Queue.Clear();
        Reach(start, start, 0);
        Span<(int Cell, float Far)> around = stackalloc (int, float)[8];
        while (n.Queue.TryDequeue(out int at, out _) && at != goal)
        {
            if (n.Done[Index(at)] == n.Round) continue;
            n.Done[Index(at)] = n.Round;
            float cost = n.Cost[Index(at)];
            int count = floors[at >> 24].Around(at & 0xffffff, around);
            foreach (var (next, far) in around[..count]) Reach(at >> 24 << 24 | next, at, cost + far);
            foreach (var link in links)
                if (link.From == at) Reach(link.To, at, cost + 6);
                else if (link.To == at) Reach(link.From, at, cost + 6);
        }
        List<int>? steps = null;
        if (n.Reached[Index(goal)] == n.Round)
        {
            steps = [goal];
            while (steps[^1] != start) steps.Add(n.Before[Index(steps[^1])]);
            steps.Reverse();
        }
        notes.Add(n);
        return steps;

        int Index(int number) => first[number >> 24] + (number & 0xffffff);
        void Reach(int next, int from, float total)
        {
            int i = Index(next);
            if (n.Reached[i] == n.Round && n.Cost[i] <= total) return;
            (n.Reached[i], n.Cost[i], n.Before[i]) = (n.Round, total, from);
            // Squares are left in eight directions, so this is the shortest that the rest can be. The little more
            // prefers what is closer to the goal: ways become hardly longer, and are found much sooner.
            var rest = Vector2.Abs(floors[next >> 24].Middle(next & 0xffffff) - towards);
            n.Queue.Enqueue(next, total + 1.1f * (MathF.Max(rest.X, rest.Y) + 0.4142f * MathF.Min(rest.X, rest.Y)));
        }
    }
}
