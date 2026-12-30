using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;

namespace Axiom.Core.World;

/// <summary>
/// Loose stones, from the size of a fist to that of a bucket: round ones along water and sharp ones below rock walls.
/// Each lies on the ground by itself. They are only there to be seen; people and things pass through them.
/// </summary>
public static class StoneField
{
    /// <summary>Side of one model in meters. Small, so that only near ones need all their detail.</summary>
    private const int Block = 16;
    private static readonly Material Pebble = new("pebble", MaterialKind.Rock, new(0.33f, 0.32f, 0.30f), 0.72f, 5);
    private static readonly float[] Reach = [20, 55];

    internal readonly record struct Stone(Vector3 At, Vector3 Up, float Size, float Turn, int Kind, bool Sharp, float? Water, float Tone);

    /// <summary>The stones of one chunk, in world coordinates, or nothing.</summary>
    public static List<BakedModel> Build(Terrain terrain, int chunkX, int chunkZ)
    {
        if (!terrain.Edits.HasTile(chunkX, chunkZ)) return [];
        var stones = Scatter(terrain, chunkX, chunkZ);
        return [.. stones.GroupBy(s => ((int)MathF.Floor(s.At.X / Block), (int)MathF.Floor(s.At.Z / Block))).OrderBy(g => g.Key)
            .Select(g => new BakedModel("stones", Pebble, [Join(g, 0, 0), Join(g, 1, 0.13f), Join(g, 2, 0.24f)], Reach))];
    }

    internal static List<Stone> Scatter(Terrain terrain, int chunkX, int chunkZ)
    {
        const int n = Terrain.ChunkSize;
        int x0 = chunkX * n, z0 = chunkZ * n;
        // How many stones lie at each meter, round and sharp.
        var places = new (float Round, float Sharp, float? Water)[n * n];
        bool any = false;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var (round, sharp, water) = Rocks.LooseAt(terrain, x0 + x + 0.5f, z0 + z + 0.5f);
                places[z * n + x] = (round, sharp, water);
                any |= round > 0 || sharp > 0;
            }
        var stones = new List<Stone>();
        if (!any) return stones;
        // Large ones first. Smaller ones fill the gaps.
        var taken = new Dictionary<(int, int), List<Stone>>();
        Span<(float Spacing, float Small, float Large, float Share)> sizes = [(1.1f, 0.30f, 0.62f, 0.42f), (0.46f, 0.16f, 0.32f, 0.75f), (0.23f, 0.08f, 0.17f, 0.60f)];
        for (int s = 0; s < sizes.Length; s++)
        {
            var (spacing, small, large, share) = sizes[s];
            for (int cz = (int)(z0 / spacing) - 1; cz <= (z0 + n) / spacing; cz++)
                for (int cx = (int)(x0 / spacing) - 1; cx <= (x0 + n) / spacing; cx++)
                {
                    float Roll(int k) => Scenery.Random(cx, cz, k + 300 + s * 20);
                    float x = (cx + Roll(0)) * spacing, z = (cz + Roll(1)) * spacing;
                    if (x < x0 || z < z0 || x >= x0 + n || z >= z0 + n) continue;
                    var (round, sharp, water) = places[((int)z - z0 + ((int)z > z ? -1 : 0)) * n + (int)x - x0 + ((int)x > x ? -1 : 0)];
                    bool broken = sharp > round;
                    if (Roll(2) > MathF.Max(round, sharp) * share) continue;
                    float size = float.Lerp(small, large, Roll(3) * Roll(3));
                    if (Overlaps(taken, x, z, size)) continue;

                    // It rests on the ground around it, a quarter of it sunk in. So no side hangs in the air.
                    float r = size * 0.4f, west = terrain.Height(x - r, z), east = terrain.Height(x + r, z), north = terrain.Height(x, z - r), south = terrain.Height(x, z + r);
                    float middle = terrain.Height(x, z), rest = MathF.Min(middle, (west + east + north + south) / 4);
                    var up = Vector3.Normalize(new(west - east, 2 * r, north - south));
                    if (up.Y < 0.6f) continue; // it would roll down
                    var stone = new Stone(new Vector3(x, rest, z) + up * size * 0.10f, Vector3.Normalize(up + new Vector3(Roll(4) - 0.5f, 0, Roll(5) - 0.5f) * 0.45f),
                        size, Roll(6) * MathF.Tau, (int)(Roll(7) * StoneShapes.Kinds) % StoneShapes.Kinds, broken, water, Roll(8));
                    stones.Add(stone);
                    var key = ((int)MathF.Floor(x), (int)MathF.Floor(z));
                    if (!taken.TryGetValue(key, out var list)) taken[key] = list = [];
                    list.Add(stone);
                }
        }
        return stones;
    }

    private static bool Overlaps(Dictionary<(int, int), List<Stone>> taken, float x, float z, float size)
    {
        int cx = (int)MathF.Floor(x), cz = (int)MathF.Floor(z);
        for (int i = 0; i < 9; i++)
            if (taken.TryGetValue((cx + i % 3 - 1, cz + i / 3 - 1), out var list))
                foreach (var other in list)
                    if (Vector2.DistanceSquared(new(x, z), new(other.At.X, other.At.Z)) is var far && far < (size + other.Size) * (size + other.Size) * 0.17f) return true;
        return false;
    }

    /// <summary>
    /// One mesh for many stones. Data: 1 for a stone of its own tone, that tone, and then 1 when water is near and the
    /// height over it (128 is the surface, 64 per meter).
    /// </summary>
    private static Mesh Join(IEnumerable<Stone> stones, int level, float smallest)
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        foreach (var s in stones)
        {
            if (s.Size < smallest) continue;
            var mesh = StoneShapes.Get(s.Sharp, level == 2 ? 0 : s.Size > 0.28f && level == 0 ? 2 : s.Size > 0.13f || level == 0 && s.Size > 0.10f ? 1 : 0, s.Kind);
            var axis = Vector3.Cross(Vector3.UnitY, s.Up);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, s.Turn);
            if (axis.LengthSquared() > 1e-6f) turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(s.Up.Y, -1, 1))) * turn;
            uint first = (uint)vertices.Count;
            foreach (var v in mesh.Vertices)
            {
                var at = Vector3.Transform(v.Position * s.Size, turn) + s.At;
                ulong data = 255 | (ulong)(s.Tone * 255) << 8;
                if (s.Water is { } level0) data |= 255ul << 32 | (ulong)Math.Clamp((at.Y - level0) * 64 + 128, 0, 255) << 40 | 255ul << 48;
                vertices.Add(new(at, Vector3.Transform(v.Normal, turn), data));
            }
            foreach (uint i in mesh.Indices) indices.Add(first + i);
        }
        return new([.. vertices], [.. indices]);
    }
}
