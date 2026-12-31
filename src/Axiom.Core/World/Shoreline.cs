using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// How far each place in a chunk is from the edge of the water, in meters: above 0 in the water, below 0 on land. The
/// ground is stored once per meter, so its own waterline is jagged. This one follows a smoothed ground instead, and
/// the shaders let waves run up and down along it.
/// </summary>
internal sealed class Shoreline
{
    /// <summary>Distances are not measured further than this.</summary>
    public const float Far = 4;
    /// <summary>The waves reach this far up on land at most.</summary>
    public const float Reach = 1.7f;

    /// <summary>A beach may rise this much per meter. On steeper land the waves get less far.</summary>
    private const float Slope = 0.16f, Bank = 0.26f;
    private const int Margin = 6, Side = Terrain.ChunkSize + 2 * Margin + 1, Block = 4, Blocks = Side / Block + 1;

    private readonly Terrain terrain;
    private readonly int x0, z0;
    private readonly float[] depth = new float[Side * Side], smooth = new float[Side * Side];
    private readonly List<(Vector2 A, Vector2 B)>?[] lines = new List<(Vector2, Vector2)>?[Blocks * Blocks];

    public Shoreline(Terrain terrain, int chunkX, int chunkZ)
    {
        (this.terrain, x0, z0) = (terrain, chunkX * Terrain.ChunkSize - Margin, chunkZ * Terrain.ChunkSize - Margin);
        for (int j = 0; j < Side; j++)
            for (int i = 0; i < Side; i++)
                depth[j * Side + i] = LevelAt(x0 + i, z0 + j) is { } level ? Math.Clamp(level - terrain.Height(x0 + i, z0 + j), -1, terrain.Edits.WaterAt(x0 + i, z0 + j).Level != 0 ? 1 : -0.3f) : -1;
        for (int j = 0; j < Side; j++)
            for (int i = 0; i < Side; i++)
            {
                float sum = 0;
                for (int k = 0; k < 9; k++)
                {
                    int x = Math.Clamp(i + k % 3 - 1, 0, Side - 1), z = Math.Clamp(j + k / 3 - 1, 0, Side - 1);
                    sum += depth[z * Side + x] * (2 - Math.Abs(k % 3 - 1)) * (2 - Math.Abs(k / 3 - 1));
                }
                smooth[j * Side + i] = sum / 16;
            }
        FindLines();
    }

    /// <summary>The level of the water here, or right beside it, as the waves go a little further than the water.</summary>
    public float? LevelAt(int x, int z)
    {
        if (terrain.Edits.WaterAt(x, z).Level is not 0 and var own) return own;
        for (int ring = 1; ring <= 2; ring++)
            for (int j = -ring; j <= ring; j++)
                for (int i = -ring; i <= ring; i++)
                    if (Math.Max(Math.Abs(i), Math.Abs(j)) == ring && terrain.Edits.WaterAt(x + i, z + j).Level is not 0 and var level) return level;
        return null;
    }

    /// <summary>The line where the smoothed ground meets the water, a short piece in each cell.</summary>
    private void FindLines()
    {
        Span<Vector2> ends = stackalloc Vector2[4];
        for (int j = 0; j < Side - 1; j++)
            for (int i = 0; i < Side - 1; i++)
            {
                float a = smooth[j * Side + i], b = smooth[j * Side + i + 1], c = smooth[(j + 1) * Side + i + 1], d = smooth[(j + 1) * Side + i];
                int count = 0;
                if (a > 0 != b > 0) ends[count++] = new(i + a / (a - b), j);
                if (b > 0 != c > 0) ends[count++] = new(i + 1, j + b / (b - c));
                if (d > 0 != c > 0) ends[count++] = new(i + d / (d - c), j + 1);
                if (a > 0 != d > 0) ends[count++] = new(i, j + a / (a - d));
                for (int k = 0; k + 1 < count; k += 2) (lines[j / Block * Blocks + i / Block] ??= []).Add((ends[k], ends[k + 1]));
            }
    }

    /// <summary>The distance at a place. True depth is that of the ground as it is drawn: real water is never hidden.</summary>
    public float At(float x, float z, float trueDepth)
    {
        var p = new Vector2(x - x0, z - z0);
        int bx = (int)p.X / Block, bz = (int)p.Y / Block;
        float best = Far * Far;
        for (int j = Math.Max(bz - 1, 0); j <= Math.Min(bz + 1, Blocks - 1); j++)
            for (int i = Math.Max(bx - 1, 0); i <= Math.Min(bx + 1, Blocks - 1); i++)
                foreach (var (a, b) in lines[j * Blocks + i] ?? [])
                {
                    var way = b - a;
                    float t = Math.Clamp(Vector2.Dot(p - a, way) / MathF.Max(way.LengthSquared(), 1e-8f), 0, 1);
                    best = MathF.Min(best, Vector2.DistanceSquared(p, a + way * t));
                }
        int x1 = Math.Min((int)p.X, Side - 2), z1 = Math.Min((int)p.Y, Side - 2), at = z1 * Side + x1;
        float u = p.X - x1, v = p.Y - z1;
        float soft = float.Lerp(float.Lerp(smooth[at], smooth[at + 1], u), float.Lerp(smooth[at + Side], smooth[at + Side + 1], u), v);
        float distance = soft > 0 ? MathF.Sqrt(best) : MathF.Min(-MathF.Sqrt(best), soft / Slope);
        if (trueDepth < 0) distance = MathF.Min(distance, trueDepth / Bank);
        return MathF.Max(distance, MathF.Min((trueDepth - 0.16f) * 4, Far));
    }

    /// <summary>As it is stored in a vertex. 0 is left for water that is not near a shore.</summary>
    public static ulong Pack(float distance) => (ulong)Math.Clamp(MathF.Round((distance + Far) * 2048), 1, 65535);
    public static float Unpack(ulong stored) => (stored & 0xFFFF) == 0 ? Far : (stored & 0xFFFF) / 2048f - Far;
}
