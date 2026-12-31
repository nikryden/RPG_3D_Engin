using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.World;

/// <summary>Water at one place: the height of its calm surface, and how it flows over the land in m/s.</summary>
public readonly record struct WaterSpot(float Level, Vector2 Flow)
{
    private const float FlowScale = 32; // steps of 3 cm/s, up to 4 m/s

    public static ushort Pack(Vector2 flow)
    {
        static byte Part(float v) => (byte)(sbyte)Math.Clamp(MathF.Round(v * FlowScale), -127, 127);
        return (ushort)(Part(flow.X) | Part(flow.Y) << 8);
    }

    public static Vector2 Unpack(ushort flow) => new Vector2((sbyte)(flow & 255), (sbyte)(flow >> 8)) / FlowScale;
}

/// <summary>Long waves that lift the surface of a lake. waves.hlsl has the same formula, so things float where they are drawn.</summary>
public static class Swell
{
    /// <summary>Direction compared to the wind in radians, length in meters, share of the height.</summary>
    private static readonly (float Turn, float Length, float Share)[] Waves = [(0, 13, 0.4f), (0.55f, 8.5f, 0.3f), (-0.75f, 5.9f, 0.2f), (1.2f, 4.1f, 0.1f)];

    /// <summary>The highest a wave can rise above the calm surface.</summary>
    public static float Size(float wind) => 0.012f + 0.10f * wind * wind;

    /// <summary>Waves die out in shallow water.</summary>
    public static float Height(float x, float z, float depth, float time, float wind)
    {
        float sum = 0;
        foreach (var (turn, length, share) in Waves)
        {
            var (sin, cos) = MathF.SinCos(turn);
            var w = Weather.WindDirection;
            float along = x * (w.X * cos - w.Y * sin) + z * (w.X * sin + w.Y * cos), k = MathF.Tau / length;
            sum += share * MathF.Sin(along * k - time * MathF.Sqrt(9.8f * k));
        }
        return sum * Size(wind) * Math.Clamp(depth / 1.6f, 0, 1);
    }
}

/// <summary>What the graphics and the ears need to know about the water in a world.</summary>
public static class Waters
{
    /// <summary>The surface far out at sea, where nothing is in the way. Step is the size of its squares in meters.</summary>
    public static Mesh? Open(Terrain terrain, int chunkX, int chunkZ, int step)
    {
        int n = Terrain.ChunkSize / step, x0 = chunkX * Terrain.ChunkSize, z0 = chunkZ * Terrain.ChunkSize;
        float level = terrain.Edits.WaterAt(x0, z0).Level;
        var grid = new Lands.FarLand.Grid(n);
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++) grid.Put(i, j, new(new(x0 + i * step, level, z0 + j * step), Vector3.UnitY, 128 | 128 << 8 | 255ul << 16));
        return grid.Close();
    }

    /// <summary>
    /// The surface of the water in one chunk, or null when it is dry. Data holds the flow (offset 128, 32 per m/s)
    /// the depth (0 to 255 is 0 to 5.1 m), how wild the water is below a fall,
    /// how far it has fallen (two bytes, 1/2048 m), in which layer of the fall it is, and how rough
    /// rapids are. In calm water the two bytes hold how far away the shore is (see <see cref="Shoreline"/>). There the
    /// surface goes on over the beach, just above the sand, so that waves can run up.
    /// The length of a normal is 1, and more or less by half of how much muddier or clearer this water is than all other.
    /// </summary>
    public static Mesh? Build(Terrain terrain, int chunkX, int chunkZ, float mud = WorldMap.UsualMud)
    {
        if (!terrain.Edits.HasWater(chunkX, chunkZ)) return null;
        const int n = Terrain.ChunkSize, side = n + 1;
        int x0 = chunkX * n, z0 = chunkZ * n;
        var vertices = new Vertex[side * side];
        const int far = 8;
        var falls = Waterfalls.Between(terrain, x0 - far, z0 - far, x0 + n + far, z0 + n + far);
        var falling = new FallingWater(terrain);
        var shore = new Shoreline(terrain, chunkX, chunkZ);
        var near = new bool[side * side]; // the shore is close by, and no fall
        var land = new float[side * side];
        var above = new bool[side * side]; // the water is, or almost is, above the ground here
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                int x = x0 + i, z = z0 + j;
                var (level, flow) = terrain.Edits.WaterAt(x, z);
                land[j * side + i] = terrain.Height(x, z);
                if (level == 0)
                {
                    if (shore.LevelAt(x, z) is not { } beside || beside > land[j * side + i]) continue; // never out over lower land
                    vertices[j * side + i] = new(new(x, beside, z), Vector3.UnitY, 128 | 128 << 8);
                    near[j * side + i] = shore.At(x, z, beside - land[j * side + i]) > -Shoreline.Reach;
                    continue;
                }
                // Close to a fall the levels in between belong to one of the two pools.
                var spot = falling.At(x, z);
                level = spot.Level;
                float depth = level - land[j * side + i];
                near[j * side + i] = !spot.Falls && MathF.Abs(shore.At(x, z, depth)) < 3;
                float At(int dx, int dz) => terrain.Edits.WaterAt(x + dx, z + dz).Level is not 0 and var l ? l : level;
                ulong data = (ulong)(byte)((sbyte)(flow & 255) + 128) | (ulong)(byte)((sbyte)(flow >> 8) + 128) << 8 | (ulong)Math.Clamp(depth * 50, 0, 255) << 16;
                float wild = 0;
                foreach (var fall in falls)
                    if (level < fall.Foot.Y + 0.5f)
                        wild = MathF.Max(wild, MathF.Min(fall.Height / 2.5f, 1) * (1 - Vector3.Distance(fall.Foot, new(x, level, z)) / MathF.Min(2.5f + fall.Height, far)));
                data |= (ulong)(wild * 255) << 24;
                // Not in shallow water, where waves would lift the hidden part of the surface out of the bank.
                if (!spot.Falls) data |= (ulong)(Math.Clamp((WaterSpot.Unpack(flow).Length() - Rapid) / 1.9f, 0, 1) * Terrain.Smooth(0.05f, 0.5f, depth) * 255) << 56;
                vertices[j * side + i] = new(new(x, level, z), spot.Falls ? Vector3.UnitY : Vector3.Normalize(new(At(-1, 0) - At(1, 0), 2, At(0, -1) - At(0, 1))), data);
                above[j * side + i] = depth > -0.3f;
            }

        if (HasOwnMud(terrain.Edits, chunkX, chunkZ))
            Parallel.For(0, vertices.Length, k => vertices[k] = vertices[k] with { Normal = vertices[k].Normal * (1 + 0.5f * Muddier(terrain.Edits, x0 + k % side, z0 + k / side, mud)) });

        // Only cells that can be seen are kept, with only the points they need.
        var used = new Dictionary<int, uint>();
        var points = new List<Vertex>();
        var indices = new List<uint>();
        uint Use(int at)
        {
            if (used.TryGetValue(at, out uint index)) return index;
            points.Add(vertices[at]);
            return used[at] = (uint)points.Count - 1;
        }
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * side + i, b = a + 1, c = a + side, d = c + 1;
                float Level(int k) => vertices[k].Position.Y;
                // Not beside a fall, where the two pools would be joined by a wall of water.
                bool beach = (near[a] || near[b] || near[c] || near[d])
                    && MathF.Max(MathF.Max(Level(a), Level(b)), MathF.Max(Level(c), Level(d))) - MathF.Min(MathF.Min(Level(a), Level(b)), MathF.Min(Level(c), Level(d))) < 0.35f;
                if (!(above[a] || above[b] || above[c] || above[d] || beach)) continue;
                if (vertices[a].Normal == default || vertices[b].Normal == default || vertices[c].Normal == default || vertices[d].Normal == default) continue;
                bool Real(int di, int dj) => terrain.Edits.WaterAt(x0 + i + di, z0 + j + dj).Level != 0;
                bool real = Real(0, 0) && Real(1, 0) && Real(0, 1) && Real(1, 1);
                if (real && falling.Add(x0 + i, z0 + j, [vertices[a].Data, vertices[c].Data, vertices[d].Data, vertices[b].Data], points, indices)) continue;
                if (beach) AddFine(vertices[a], vertices[b], vertices[c], vertices[d], points, indices, shore, new(land[a], land[b], land[c], land[d]));
                else if (!real) continue;
                else if ((vertices[a].Data | vertices[b].Data | vertices[c].Data | vertices[d].Data) >> 56 != 0) AddFine(vertices[a], vertices[b], vertices[c], vertices[d], points, indices);
                else indices.AddRange([Use(a), Use(c), Use(d), Use(a), Use(d), Use(b)]);
            }
        return indices.Count == 0 ? null : new([.. points], [.. indices]);
    }

    /// <summary>Faster water than this, in m/s, stands in waves.</summary>
    private const float Rapid = 1.1f;

    /// <summary>
    /// A cell with 4 x 4 parts, so that the waves of rapids and the edge of the water have room. Corners along X first,
    /// then along Z. Land is the height of the ground at the corners.
    /// </summary>
    private static void AddFine(Vertex a, Vertex b, Vertex c, Vertex d, List<Vertex> points, List<uint> indices, Shoreline? shore = null, Vector4 land = default)
    {
        const int n = 4;
        uint first = (uint)points.Count;
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, v = j / (float)n;
                // The same two triangles as an ordinary cell, so neighbors fit.
                Vector3 weights = v > u ? new(1 - v, u, v - u) : new(1 - u, v, u - v);
                var other = v > u ? c : b;
                ulong data = 0;
                for (int shift = 0; shift < 64; shift += shift == 24 ? 32 : 8)
                    data |= (ulong)MathF.Round((a.Data >> shift & 255) * weights.X + (d.Data >> shift & 255) * weights.Y + (other.Data >> shift & 255) * weights.Z) << shift;
                var at = a.Position * weights.X + d.Position * weights.Y + other.Position * weights.Z;
                if (shore is not null)
                {
                    float ground = land.X * weights.X + land.W * weights.Y + (v > u ? land.Z : land.Y) * weights.Z;
                    data |= Shoreline.Pack(shore.At(at.X, at.Z, at.Y - ground)) << 32;
                    at.Y = MathF.Max(at.Y, ground + 0.015f);
                }
                points.Add(new(at,
                    Vector3.Normalize(a.Normal * weights.X + d.Normal * weights.Y + other.Normal * weights.Z) * (a.Normal.Length() * weights.X + d.Normal.Length() * weights.Y + other.Normal.Length() * weights.Z), data));
            }
        for (uint j = 0; j < n; j++)
            for (uint i = 0; i < n; i++)
            {
                uint p = first + j * (n + 1) + i, q = p + 1, r = p + n + 1, s = r + 1;
                indices.AddRange([p, r, s, p, s, q]);
            }
    }

    private static bool HasOwnMud(GroundEdits edits, int chunkX, int chunkZ)
    {
        for (int i = 0; i < 9; i++)
            if (edits[(chunkX + i % 3 - 1, chunkZ + i / 3 - 1)] is { HasMud: true }) return true;
        return false;
    }

    /// <summary>How much muddier water is here than elsewhere, -1 to 1. Where two waters meet they mix within a few meters.</summary>
    private static float Muddier(GroundEdits edits, int x, int z, float mud)
    {
        float sum = 0, weights = 0;
        for (int j = -4; j <= 4; j++)
            for (int i = -4; i <= 4; i++)
            {
                if (i * i + j * j > 18 || edits.WaterAt(x + i, z + j).Level == 0) continue;
                float weight = 1 / (1 + 0.2f * (i * i + j * j));
                sum += weight * ((edits.MudAt(x + i, z + j) ?? mud) - mud);
                weights += weight;
            }
        return weights > 0 ? sum / weights : 0;
    }

    /// <summary>How loud flowing water and lapping lakes are at a place, each from 0 to 1.</summary>
    public static (float Stream, float Lake) Loudness(Terrain terrain, Vector3 ear)
    {
        float stream = 0, lake = 0;
        for (int j = -10; j <= 10; j++)
            for (int i = -10; i <= 10; i++)
            {
                float x = ear.X + i * 3, z = ear.Z + j * 3;
                if (terrain.WaterAt(x, z) is not { } water || water.Level < terrain.Height(x, z)) continue;
                float near = 1 / (1 + Vector3.DistanceSquared(ear, new(x, water.Level, z)) / 30);
                float speed = water.Flow.Length();
                stream += near * speed * speed;
                lake += near * MathF.Max(1 - speed * 3, 0);
            }
        return (1 - MathF.Exp(-stream * 0.35f), 1 - MathF.Exp(-lake * 0.06f));
    }
}
