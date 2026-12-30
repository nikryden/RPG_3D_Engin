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
    /// <summary>Clumps of water that leave a little faster fall in front of the rest, so a fall is thick.</summary>
    private const int Layers = 3;

    /// <summary>Two places next to each other that differ less than this are the same pool.</summary>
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
        // The pools can slope too. So each side has the level of the water closest by, not the highest or lowest.
        float upper = top, lower = foot, nearUpper = 99, nearLower = 99;
        for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
            {
                if (Raw(x + i, z + j) is not (not 0 and var level)) continue;
                int away = i * i + j * j;
                if (level > middle && away < nearUpper) (upper, nearUpper) = (level, away);
                if (level <= middle && away < nearLower) (lower, nearLower) = (level, away);
            }
        return spots[(x, z)] = new(true, Soft(x, z) - middle, upper, lower);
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
    private readonly record struct EdgePoint(Vector3 At, float Foot, Vector2 Way, ulong Data);

    private EdgePoint Cross((int X, int Z) a, (int X, int Z) b, ulong ofA, ulong ofB)
    {
        // Always from the same end, so that two cells find exactly the same point.
        if (a.X > b.X || a.Z > b.Z) (a, b, ofA, ofB) = (b, a, ofB, ofA);
        var (first, second) = (At(a.X, a.Z), At(b.X, b.Z));
        // Between two ledges close to each other the sides do not tell which one is higher. The levels do.
        bool down = first.Level > second.Level;
        float t = down == first.Side > 0 && down != second.Side > 0 ? Math.Clamp(first.Side / (first.Side - second.Side), 0.02f, 0.98f) : 0.5f;
        var (upper, lower) = down ? (first, second) : (second, first);
        // The current changes gradually from one side to the other, but it is as deep as the upper pool.
        ulong deep = (down ? ofA : ofB) & 0xFFFF0000, data = deep;
        for (int shift = 0; shift < 16; shift += 8) data |= (ulong)MathF.Round(float.Lerp(ofA >> shift & 255, ofB >> shift & 255, t)) << shift;
        Vector2 Down((int X, int Z) p) => new(Soft(p.X - 1, p.Z) - Soft(p.X + 1, p.Z), Soft(p.X, p.Z - 1) - Soft(p.X, p.Z + 1));
        var way = Vector2.Lerp(Down(a), Down(b), t);
        way = way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : new(b.X - a.X, b.Z - a.Z);
        var at = Vector2.Lerp(new(a.X, a.Z), new(b.X, b.Z), t);
        return new(new(at.X, upper.Level, at.Y), MathF.Min(lower.Level, upper.Level - 0.1f), way, data);
    }

    /// <summary>
    /// Adds the cell with this lowest corner, if the edge of a fall runs through it. Data belongs to its corners: this
    /// one, the next along Z, the opposite one, the next along X. Returns false when it is an ordinary cell.
    /// </summary>
    public bool Add(int x, int z, ReadOnlySpan<ulong> data, List<Vertex> points, List<uint> indices)
    {
        (int X, int Z)[] corners = [(x, z), (x, z + 1), (x + 1, z + 1), (x + 1, z)];
        float[] levels = [.. corners.Select(c => At(c.X, c.Z).Level)];
        float lowest = levels.Min(), middle = (levels.Max() + lowest) / 2;
        if (middle - lowest < Same / 2 || !corners.All(c => At(c.X, c.Z).Falls)) return false;
        bool High(int corner) => levels[corner] > middle;

        void Fan(List<Vertex> around)
        {
            uint first = (uint)points.Count;
            points.AddRange(around);
            for (uint i = 2; i < around.Count; i++) indices.AddRange([first, first + i - 1, first + i]);
        }
        List<Vertex> above = [], below = [];
        var edge = new List<EdgePoint>();
        ulong wildest = 0;
        for (int i = 0; i < 4; i++) if (!High(i)) wildest = Math.Max(wildest, data[i] >> 24 & 255);
        for (int i = 0; i < 4; i++)
        {
            // The lower pool goes on behind the curtain, just as wild as in front of it.
            var (cx, cz) = corners[i];
            var spot = At(cx, cz);
            ulong own = data[i];
            float level = !High(i) ? levels[i] : spot.Side > 0 ? spot.Lower : lowest;
            if (High(i)) own = own & 0xFFFF | (ulong)Math.Clamp((level - terrain.Height(cx, cz)) * 50, 0, 255) << 16 | wildest << 24;
            below.Add(new(new(cx, level, cz), Vector3.UnitY, own));
        }
        Fan(below);
        int start = Array.FindIndex([0, 1, 2, 3], i => !High(i)); // so the edge points come in pairs: in, out
        for (int i = 0; i < 4; i++)
        {
            int f = (start + i) % 4, t = (f + 1) % 4;
            var (from, to) = (corners[f], corners[t]);
            bool high = High(f);
            if (high) above.Add(new(new(from.X, levels[f], from.Z), Vector3.UnitY, data[f]));
            if (high == High(t)) continue;
            edge.Add(Cross(from, to, data[f], data[t]));
            above.Add(new(edge[^1].At, Vector3.UnitY, edge[^1].Data));
        }
        Fan(above);
        for (int i = 0; i + 1 < edge.Count; i += 2)
            for (int layer = 0; layer < Layers; layer++) Curtain(edge[i], edge[i + 1], layer, points, indices);
        return true;
    }

    /// <summary>The seventh byte of the data tells the layer, 1 to 3. The shader moves the points in and out.</summary>
    private static void Curtain(EdgePoint a, EdgePoint b, int layer, List<Vertex> points, List<uint> indices)
    {
        const int across = 4;
        int rows = Math.Clamp((int)((a.At.Y - a.Foot) * 2.5f), 5, 26);
        float leaving = Leaving * (1 + 0.28f * layer);
        uint first = (uint)points.Count;
        for (int j = 0; j <= rows; j++)
            for (int i = 0; i <= across; i++)
            {
                float t = i / (float)across, foot = float.Lerp(a.Foot, b.Foot, t);
                var top = Vector3.Lerp(a.At, b.At, t);
                var way = Vector2.Normalize(Vector2.Lerp(a.Way, b.Way, t));
                float time = MathF.Sqrt(2 * (top.Y - foot) / Gravity) * j / rows, fallen = Gravity / 2 * time * time;
                var at = top + new Vector3(way.X * leaving * time, -fallen, way.Y * leaving * time);
                var normal = Vector3.Normalize(new(way.X * Gravity * time, leaving, way.Y * Gravity * time));
                ulong data = 0;
                for (int shift = 0; shift < 24; shift += 8) data |= (ulong)MathF.Round(float.Lerp(a.Data >> shift & 255, b.Data >> shift & 255, t)) << shift;
                points.Add(new(at, normal, data | (ulong)Math.Clamp(fallen * 2048, 0, 65535) << 32 | (ulong)(layer + 1) << 48));
            }
        // Seen from the front, the edge runs from one side to the other.
        bool turned = (b.At.X - a.At.X) * a.Way.Y - (b.At.Z - a.At.Z) * a.Way.X < 0;
        for (uint j = 0; j < rows; j++)
            for (uint i = 0; i < across; i++)
            {
                uint p = first + j * (across + 1) + i, q = p + 1, r = p + across + 1, s = r + 1;
                indices.AddRange(turned ? [p, s, r, p, q, s] : [p, r, s, p, s, q]);
            }
    }
}
