using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.World;

/// <summary>
/// The surface of water where it falls. Water is stored once per meter, much too coarse for a ledge. So the edge is
/// drawn as a smooth line through the grid, and from that line a curtain of water falls freely in front of the rock.
/// </summary>
internal sealed class FallingWater(Terrain terrain)
{
    /// <summary>How fast water leaves a ledge, in m/s, and how fast it speeds up on its way down.</summary>
    private const float Leaving = 1.5f, Gravity = 9.8f;

    /// <summary>Two places that differ less than this are the same pool.</summary>
    private const float Same = 0.55f;

    /// <summary>One grid point: is there a fall close by, on which side of it is this (above 0 is the upper one), and the calm level on both.</summary>
    internal readonly record struct Spot(bool Falls, float Side, float Upper, float Lower)
    {
        public float Level => Side > 0 ? Upper : Lower;
    }

    private readonly Dictionary<(int X, int Z), Spot> spots = [];

    private float Raw(int x, int z) => terrain.Edits.WaterAt(x, z).Level;

    public Spot At(int x, int z)
    {
        if (spots.TryGetValue((x, z), out var known)) return known;
        float own = Raw(x, z), top = own, foot = own;
        bool falls = false;
        for (int j = -2; j <= 2 && own != 0; j++)
            for (int i = -2; i <= 2; i++)
            {
                if (Raw(x + i, z + j) is not 0 and var level) (top, foot) = (MathF.Max(top, level), MathF.Min(foot, level));
                else continue;
                falls |= i < 2 && Raw(x + i + 1, z + j) is not 0 and var right && MathF.Abs(right - level) > Waterfalls.Drop
                    || j < 2 && Raw(x + i, z + j + 1) is not 0 and var next && MathF.Abs(next - level) > Waterfalls.Drop;
            }
        if (!falls) return spots[(x, z)] = new(false, 1, own, own);
        float middle = (top + foot) / 2;
        // Pools are almost level, so what is far from both is on its way down.
        return spots[(x, z)] = new(true, Soft(x, z) - middle, top - own < Same ? own : top, own - foot < Same ? own : foot);
    }

    /// <summary>The level averaged with that of its neighbors, which rounds off the steps of the grid.</summary>
    private float Soft(int x, int z)
    {
        float sum = 0, total = 0;
        for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
            {
                if (Raw(x + i, z + j) is not (not 0 and var level)) continue;
                float weight = MathF.Exp(-(i * i + j * j) * 0.45f);
                (sum, total) = (sum + level * weight, total + weight);
            }
        return total > 0 ? sum / total : 0;
    }

    /// <summary>A place on the edge, between two neighboring grid points.</summary>
    private readonly record struct EdgePoint(Vector3 At, float Foot, Vector2 Way, float Depth);

    private EdgePoint Cross((int X, int Z) a, (int X, int Z) b)
    {
        // Always from the same end, so that two cells find exactly the same point.
        if (a.X > b.X || a.Z > b.Z) (a, b) = (b, a);
        var (first, second) = (At(a.X, a.Z), At(b.X, b.Z));
        float t = Math.Clamp(first.Side / (first.Side - second.Side), 0.02f, 0.98f);
        var (up, upper, lower) = first.Side > 0 ? (a, first, second) : (b, second, first);
        Vector2 Down((int X, int Z) p) => new(Soft(p.X - 1, p.Z) - Soft(p.X + 1, p.Z), Soft(p.X, p.Z - 1) - Soft(p.X, p.Z + 1));
        var way = Vector2.Lerp(Down(a), Down(b), t);
        way = way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : new(b.X - a.X, b.Z - a.Z);
        var at = Vector2.Lerp(new(a.X, a.Z), new(b.X, b.Z), t);
        return new(new(at.X, upper.Upper, at.Y), MathF.Min(lower.Lower, upper.Upper - 0.1f), way, upper.Upper - terrain.Height(up.X, up.Z));
    }

    /// <summary>
    /// Adds the cell with this lowest corner, if the edge of a fall runs through it. The data of the corner is used for
    /// the current. Returns false when it is an ordinary cell.
    /// </summary>
    public bool Add(int x, int z, ulong data, List<Vertex> points, List<uint> indices)
    {
        (int X, int Z)[] corners = [(x, z), (x, z + 1), (x + 1, z + 1), (x + 1, z)];
        int upper = corners.Count(c => At(c.X, c.Z).Side > 0);
        if (upper is 0 or 4 || !corners.All(c => At(c.X, c.Z).Falls)) return false;

        void Fan(IReadOnlyList<Vector3> around)
        {
            uint first = (uint)points.Count;
            foreach (var p in around)
            {
                ulong depth = (ulong)Math.Clamp((p.Y - terrain.Height(p.X, p.Z)) * 50, 0, 255);
                points.Add(new(p, Vector3.UnitY, data & 0xFF00FFFF | depth << 16));
            }
            for (uint i = 2; i < around.Count; i++) indices.AddRange([first, first + i - 1, first + i]);
        }
        // The lower pool goes on behind the curtain. The upper one ends at the edge.
        Fan([.. corners.Select(c => new Vector3(c.X, At(c.X, c.Z).Lower, c.Z))]);
        var above = new List<Vector3>();
        var edge = new List<EdgePoint>();
        int start = Array.FindIndex(corners, c => At(c.X, c.Z).Side <= 0); // so the edge points come in pairs: in, out
        for (int i = 0; i < 4; i++)
        {
            var (from, to) = (corners[(start + i) % 4], corners[(start + i + 1) % 4]);
            bool high = At(from.X, from.Z).Side > 0;
            if (high) above.Add(new(from.X, At(from.X, from.Z).Upper, from.Z));
            if (high == At(to.X, to.Z).Side > 0) continue;
            edge.Add(Cross(from, to));
            above.Add(edge[^1].At);
        }
        Fan(above);
        for (int i = 0; i + 1 < edge.Count; i += 2) Curtain(edge[i], edge[i + 1], data, points, indices);
        return true;
    }

    private static void Curtain(EdgePoint a, EdgePoint b, ulong data, List<Vertex> points, List<uint> indices)
    {
        int rows = Math.Clamp((int)((a.At.Y - a.Foot) * 1.5f), 4, 16);
        uint first = (uint)points.Count;
        for (int j = 0; j <= rows; j++)
            foreach (var p in (EdgePoint[])[a, b])
            {
                float height = p.At.Y - p.Foot, time = MathF.Sqrt(2 * height / Gravity) * j / rows, fallen = Gravity / 2 * time * time;
                var at = p.At + new Vector3(p.Way.X * Leaving * time, -fallen, p.Way.Y * Leaving * time);
                var normal = Vector3.Normalize(new(p.Way.X * Gravity * time, Leaving, p.Way.Y * Gravity * time));
                points.Add(new(at, normal, data & 0xFFFF | (ulong)Math.Clamp(p.Depth * 50, 0, 255) << 16 | (ulong)Math.Clamp(fallen * 2048, 0, 65535) << 32));
            }
        // Seen from the front, the edge runs from one side to the other.
        bool turned = (b.At.X - a.At.X) * a.Way.Y - (b.At.Z - a.At.Z) * a.Way.X < 0;
        for (uint j = 0; j < rows; j++)
        {
            uint p = first + j * 2, q = p + 1, r = p + 2, s = p + 3;
            indices.AddRange(turned ? [p, s, r, p, q, s] : [p, r, s, p, s, q]);
        }
    }
}
