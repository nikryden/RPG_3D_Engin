using System.Numerics;
using System.Runtime.CompilerServices;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>The open ground, or one floor in a house, as small squares that are free or blocked.</summary>
internal sealed class Floor
{
    private const float Cell = 0.25f, Body = 0.27f, Shin = 0.25f;
    private readonly Vector2 corner;
    private readonly int width, depth;
    private readonly bool[] blocked;
    /// <summary>How high the floor boards or steps are above the ground, in every square.</summary>
    private readonly float[] raised, land = [];
    /// <summary>How deep the still water is, or 0. Where ice carries, people walk over it.</summary>
    private readonly float[] still = [];
    private readonly Terrain terrain;
    private readonly Climate? climate;

    /// <summary>The height of a floor in a house, or null for the open ground.</summary>
    public float? Level { get; }

    public Floor(Terrain terrain, Vector2 min, Vector2 max, IReadOnlyList<(Mesh Mesh, Matrix4x4 Place, Vector3 Low, Vector3 High)> solids, float? level, Climate? climate = null)
    {
        (this.terrain, corner, Level, this.climate) = (terrain, min, level, climate);
        (width, depth) = ((int)MathF.Ceiling((max.X - min.X) / Cell), (int)MathF.Ceiling((max.Y - min.Y) / Cell));
        blocked = new bool[width * depth];
        raised = new float[width * depth];
        if (level is not null) Array.Fill(raised, float.NaN);
        else
        {
            still = new float[blocked.Length];
            land = new float[(width + 1) * (depth + 1)];
            for (int i = 0; i < land.Length; i++) land[i] = terrain.Height(min.X + i % (width + 1) * Cell, min.Y + i / (width + 1) * Cell);
        }
        // Leaves out what stands somewhere else, or too low or high.
        foreach (var (mesh, place, low, high) in solids)
            if (low.X < max.X && high.X > min.X && low.Z < max.Y && high.Z > min.Y && (level is not { } y || low.Y < y + 2 && high.Y > y - 1)) Mark(mesh, place);
        Widen();
        for (int at = 0; at < blocked.Length; at++)
        {
            if (level is not null) { blocked[at] |= float.IsNaN(raised[at]); continue; }
            var p = Middle(at);
            float here = Land(p);
            bool steep = MathF.Abs(Land(p + new Vector2(0.3f, 0)) - here) + MathF.Abs(Land(p + new Vector2(0, 0.3f)) - here) > 0.32f;
            var water = terrain.WaterAt(p.X, p.Y);
            float deep = water is { } w ? w.Level - here : 0;
            if (deep > 0 && water!.Value.Flow.Length() < 0.05f && !blocked[at]) still[at] = deep;
            else if (steep || deep > 0.3f) blocked[at] = true;
        }
    }

    /// <summary>How high the ground is, from the corners of the squares: working it out anew for every triangle takes seconds.</summary>
    private float Land(Vector2 p)
    {
        var at = Vector2.Clamp((p - corner) / Cell, Vector2.Zero, new(width - 0.001f, depth - 0.001f));
        int x = (int)at.X, z = (int)at.Y, i = z * (width + 1) + x;
        return float.Lerp(float.Lerp(land[i], land[i + 1], at.X - x), float.Lerp(land[i + width + 1], land[i + width + 2], at.X - x), at.Y - z);
    }

    private Vector2 Middle(int x, int z) => corner + new Vector2(x + 0.5f, z + 0.5f) * Cell;
    public Vector2 Middle(int cell) => Middle(cell % width, cell / width);
    private bool Covers(Vector2 p) => p.X >= corner.X && p.Y >= corner.Y && (p - corner).X < width * Cell && (p - corner).Y < depth * Cell;
    private int CellOf(Vector2 p) => Math.Clamp((int)((p.Y - corner.Y) / Cell), 0, depth - 1) * width + Math.Clamp((int)((p.X - corner.X) / Cell), 0, width - 1);
    /// <summary>Deep water is in the way, until there is ice on it.</summary>
    private bool Blocked(int at) => blocked[at] || still.Length > 0 && still[at] > 0.3f && !Frozen(at);
    private bool Frozen(int at) => still.Length > 0 && still[at] > 0 && climate is { Ice: >= Ice.Holds } && Ice.Thickness(climate, still[at], 0) >= Ice.Holds;
    public bool IsFree(Vector2 p) => Covers(p) && !Blocked(CellOf(p));
    private bool Open(int x, int z, bool frozen = false) => x >= 0 && z >= 0 && x < width && z < depth && !(frozen ? blocked[z * width + x] : Blocked(z * width + x));
    public bool HasGround(Vector2 p) => Covers(p) && !float.IsNaN(raised[CellOf(p)]);

    /// <summary>How high feet stand here.</summary>
    public float GroundAt(Vector2 p) => Covers(p) && Frozen(CellOf(p)) && terrain.WaterAt(p.X, p.Y) is { } ice ? MathF.Max(ice.Level, terrain.Height(p.X, p.Y)) : (Level ?? terrain.Height(p.X, p.Y)) + (HasGround(p) ? raised[CellOf(p)] : 0);

    /// <summary>Marks what is in the way between the shins and the top of the head, and how high the floor is.</summary>
    private void Mark(Mesh mesh, Matrix4x4 place)
    {
        // Below a roof people duck a little.
        float head = Level is null ? 1.8f : 1.5f;
        var points = Array.ConvertAll(mesh.Vertices, v => Vector3.Transform(v.Position, place));
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 a = points[mesh.Indices[i]], b = points[mesh.Indices[i + 1]] - a, c = points[mesh.Indices[i + 2]] - a;
            if (Level is { } level && (a.Y > level + 4 || a.Y + b.Y < level - 1 && a.Y < level - 1 && a.Y + c.Y < level - 1)) continue;
            bool flat = Vector3.Cross(b, c) is var up && up.Y > 0.7f * up.Length();
            int steps = Math.Clamp((int)(MathF.Max(MathF.Max(b.Length(), c.Length()), (b - c).Length()) / (Cell * 0.45f)) + 1, 1, 60);
            for (int u = 0; u <= steps; u++)
                for (int v = 0; v <= steps - u; v++)
                {
                    var p = a + b * u / steps + c * v / steps;
                    int x = (int)MathF.Floor((p.X - corner.X) / Cell), z = (int)MathF.Floor((p.Z - corner.Y) / Cell);
                    if (x < 0 || z < 0 || x >= width || z >= depth) continue;
                    int at = z * width + x;
                    float above = p.Y - (Level ?? Land(new(p.X, p.Z)));
                    if (above > Shin && above < head) blocked[at] = true;
                    else if (flat && above <= Shin && above > (Level is null ? 0 : -0.1f)) raised[at] = float.IsNaN(raised[at]) ? above : MathF.Max(raised[at], above);
                }
        }
    }

    /// <summary>People are not points.</summary>
    private void Widen()
    {
        var before = (bool[])blocked.Clone();
        int reach = (int)MathF.Ceiling(Body / Cell);
        for (int z = 0; z < depth; z++)
            for (int x = 0; x < width; x++)
            {
                if (!before[z * width + x]) continue;
                for (int dz = -reach; dz <= reach; dz++)
                    for (int dx = -reach; dx <= reach; dx++)
                        if ((dx * dx + dz * dz) * Cell * Cell <= Body * Body && x + dx >= 0 && z + dz >= 0 && x + dx < width && z + dz < depth)
                            blocked[(z + dz) * width + x + dx] = true;
            }
    }

    /// <summary>How many squares it has.</summary>
    public int Size => width * depth;

    /// <summary>The free squares next to one, and how far they are. At most eight; returns how many. Lakes can count as frozen.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public int Around(int at, Span<(int Cell, float Far)> free, bool frozen = false)
    {
        int x = at % width, z = at / width, count = 0;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if ((dx, dz) != (0, 0) && Open(x + dx, z + dz, frozen) && Open(x + dx, z, frozen) && Open(x, z + dz, frozen))
                    free[count++] = ((z + dz) * width + x + dx, dx != 0 && dz != 0 ? Cell * 1.4142f : Cell);
        return count;
    }

    /// <summary>Straight lines where nothing is in between.</summary>
    public List<Vector2> Straighten(Vector2 from, Vector2 to, List<int> cells)
    {
        var way = new List<Vector2>();
        var here = from;
        if (!IsFree(from)) way.Add(here = Middle(cells[0]));
        for (int i = 0; i < cells.Count;)
        {
            int far = i;
            while (far + 1 < cells.Count && IsClear(here, Middle(cells[far + 1]))) far++;
            way.Add(here = Middle(cells[far]));
            i = far + 1;
        }
        if (IsFree(to) && way.Count > 0) way[^1] = to;
        else way.Add(to);
        return way;
    }

    public bool IsClear(Vector2 a, Vector2 b)
    {
        int steps = (int)(Vector2.Distance(a, b) / (Cell * 0.4f)) + 1;
        for (int i = 0; i <= steps; i++)
            if (!IsFree(Vector2.Lerp(a, b, i / (float)steps))) return false;
        return true;
    }

    /// <summary>The nearest free square that is good enough, or -1.</summary>
    public int NearestFree(Vector2 p, Predicate<int>? good = null)
    {
        int cx = CellOf(p) % width, cz = CellOf(p) / width, best = -1;
        float least = float.MaxValue;
        for (int r = 0; r <= 14 && best < 0; r++)
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (Open(x, z) && (good is null || good(z * width + x)) && Vector2.DistanceSquared(Middle(x, z), p) is var far && far < least) (best, least) = (z * width + x, far);
        return best;
    }

    /// <summary>The nearest free square from which one gets further, for the ends of stairs. Corners beside them are often free, but closed in.</summary>
    public int NearestWithRoom(Vector2 p)
    {
        const int reach = 8, room = 50;
        int cx = CellOf(p) % width, cz = CellOf(p) / width;
        var closed = new HashSet<int>();
        Span<(int Cell, float Far)> around = stackalloc (int, float)[8];
        var near = from z in Enumerable.Range(cz - reach, 2 * reach + 1) from x in Enumerable.Range(cx - reach, 2 * reach + 1)
                   where Open(x, z) orderby Vector2.DistanceSquared(Middle(x, z), p) select z * width + x;
        foreach (int start in near)
        {
            if (closed.Contains(start)) continue;
            var seen = new HashSet<int> { start };
            var next = new Queue<int>([start]);
            while (seen.Count < room && next.TryDequeue(out int at))
                foreach (var (cell, _) in around[..Around(at, around)]) if (seen.Add(cell)) next.Enqueue(cell);
            if (seen.Count >= room) return start;
            closed.UnionWith(seen);
        }
        return NearestFree(p);
    }
}
