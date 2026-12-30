using System.Numerics;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>Finds ways on foot around houses, trees, rocks and water. Knows a rectangle of the world as small squares.</summary>
public sealed class Paths
{
    private const float Cell = 0.25f, Body = 0.27f;
    private readonly Vector2 corner;
    private readonly int width, depth;
    private readonly bool[] blocked;
    private readonly Terrain terrain;

    public Paths(Terrain terrain, Vector2 min, Vector2 max, IEnumerable<(Mesh Mesh, Matrix4x4 Place)> solids)
    {
        (this.terrain, corner) = (terrain, min);
        (width, depth) = ((int)MathF.Ceiling((max.X - min.X) / Cell), (int)MathF.Ceiling((max.Y - min.Y) / Cell));
        blocked = new bool[width * depth];
        foreach (var (mesh, place) in solids) Mark(mesh, place);
        Widen();
        Parallel.For(0, depth, z =>
        {
            for (int x = 0; x < width; x++)
            {
                var p = Middle(x, z);
                float here = terrain.Height(p.X, p.Y);
                bool steep = MathF.Abs(terrain.Height(p.X + 0.3f, p.Y) - here) + MathF.Abs(terrain.Height(p.X, p.Y + 0.3f) - here) > 0.32f;
                if (steep || terrain.WaterAt(p.X, p.Y) is { } water && water.Level - here > 0.3f) blocked[z * width + x] = true;
            }
        });
    }

    private Vector2 Middle(int x, int z) => corner + new Vector2(x + 0.5f, z + 0.5f) * Cell;
    private (int X, int Z) CellOf(Vector2 p) => (Math.Clamp((int)((p.X - corner.X) / Cell), 0, width - 1), Math.Clamp((int)((p.Y - corner.Y) / Cell), 0, depth - 1));
    public bool IsFree(Vector2 p) => p.X >= corner.X && p.Y >= corner.Y && CellOf(p) is var (x, z) && (p - corner).X < width * Cell && (p - corner).Y < depth * Cell && !blocked[z * width + x];

    /// <summary>Marks what is in the way between the shins and the top of the head.</summary>
    private void Mark(Mesh mesh, Matrix4x4 place)
    {
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 a = At(i), b = At(i + 1) - a, c = At(i + 2) - a;
            int steps = Math.Clamp((int)(MathF.Max(MathF.Max(b.Length(), c.Length()), (b - c).Length()) / (Cell * 0.45f)) + 1, 1, 60);
            for (int u = 0; u <= steps; u++)
                for (int v = 0; v <= steps - u; v++)
                {
                    var p = a + b * u / steps + c * v / steps;
                    int x = (int)MathF.Floor((p.X - corner.X) / Cell), z = (int)MathF.Floor((p.Z - corner.Y) / Cell);
                    if (x < 0 || z < 0 || x >= width || z >= depth || blocked[z * width + x]) continue;
                    if (p.Y - terrain.Height(p.X, p.Z) is > 0.25f and < 1.8f) blocked[z * width + x] = true;
                }
        }
        Vector3 At(int i) => Vector3.Transform(mesh.Vertices[mesh.Indices[i]].Position, place);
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

    /// <summary>The corners of the way from one place to another. The last one is always the goal, also when it is a bench or a bed.</summary>
    public List<Vector2> Find(Vector2 from, Vector2 to)
    {
        int start = NearestFree(from), goal = NearestFree(to);
        if (start < 0 || goal < 0) return [to];
        var cost = new Dictionary<int, float> { [start] = 0 };
        var before = new Dictionary<int, int>();
        var queue = new PriorityQueue<int, float>();
        queue.Enqueue(start, 0);
        var done = new HashSet<int>();
        while (queue.TryDequeue(out int at, out _))
        {
            if (at == goal) break;
            if (!done.Add(at)) continue;
            int x = at % width, z = at / width;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx, dz) == (0, 0) || !Open(x + dx, z + dz) || !Open(x + dx, z) || !Open(x, z + dz)) continue;
                    int next = (z + dz) * width + x + dx;
                    float total = cost[at] + (dx != 0 && dz != 0 ? 1.4142f : 1);
                    if (cost.TryGetValue(next, out float known) && known <= total) continue;
                    (cost[next], before[next]) = (total, at);
                    queue.Enqueue(next, total + Vector2.Distance(new(x + dx, z + dz), new(goal % width, goal / width)));
                }
        }
        if (start != goal && !before.ContainsKey(goal)) return [to]; // no way: straight ahead, rather than never
        var cells = new List<Vector2>();
        for (int at = goal; at != start; at = before[at]) cells.Add(Middle(at % width, at / width));
        cells.Reverse();

        // Straight lines where nothing is in between.
        var way = new List<Vector2>();
        var here = IsFree(from) ? from : Middle(start % width, start / width);
        if (!IsFree(from)) way.Add(here);
        for (int i = 0; i < cells.Count;)
        {
            int far = i;
            while (far + 1 < cells.Count && IsClear(here, cells[far + 1])) far++;
            way.Add(here = cells[far]);
            i = far + 1;
        }
        if (IsFree(to) && way.Count > 0) way[^1] = to;
        else way.Add(to);
        return way;
    }

    private bool Open(int x, int z) => x >= 0 && z >= 0 && x < width && z < depth && !blocked[z * width + x];

    /// <summary>True if somebody can walk straight from one place to the other.</summary>
    public bool IsClear(Vector2 a, Vector2 b)
    {
        int steps = (int)(Vector2.Distance(a, b) / (Cell * 0.4f)) + 1;
        for (int i = 0; i <= steps; i++)
            if (!IsFree(Vector2.Lerp(a, b, i / (float)steps))) return false;
        return true;
    }

    private int NearestFree(Vector2 p)
    {
        var (cx, cz) = CellOf(p);
        int best = -1;
        float least = float.MaxValue;
        for (int r = 0; r <= 14 && best < 0; r++)
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (Open(x, z) && Vector2.DistanceSquared(Middle(x, z), p) is var far && far < least) (best, least) = (z * width + x, far);
        return best;
    }
}
