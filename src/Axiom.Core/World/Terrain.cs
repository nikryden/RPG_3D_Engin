using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.World;

/// <summary>Endless ground: one height formula, plus changes made by hand.</summary>
public sealed class Terrain(int seed = 1)
{
    /// <summary>Side of a chunk in meters.</summary>
    public const int ChunkSize = 64;

    private readonly Vector3 offset = new(seed * 17.3f, seed * 5.7f, seed * -11.9f);

    public GroundEdits Edits { get; } = new();

    public float Height(float x, float z) => NaturalHeight(x, z) + Edits.Height(x, z);

    /// <summary>The height formula alone, without changes made by hand.</summary>
    public float NaturalHeight(float x, float z)
    {
        // A calm meadow around the start, blending into the real hills.
        float away = Smooth(12, 80, MathF.Sqrt(x * x + z * z));
        float height = Hills(x, z);
        if (away >= 1) return height;
        float middle = Hills(0, 0);
        return float.Lerp(middle + (height - middle) * 0.08f, height, away);
    }

    public Vector3 Normal(float x, float z) => Normal(Height, x, z);
    public Vector3 NaturalNormal(float x, float z) => Normal(NaturalHeight, x, z);

    private static Vector3 Normal(Func<float, float, float> height, float x, float z)
    {
        const float d = 0.5f;
        return Vector3.Normalize(new(height(x - d, z) - height(x + d, z), 2 * d, height(x, z - d) - height(x, z + d)));
    }

    /// <summary>Finds where a line of sight meets the ground, or null.</summary>
    public Vector3? Hit(Vector3 origin, Vector3 direction, float range = 1000)
    {
        float Gap(float t)
        {
            var p = origin + direction * t;
            return p.Y - Height(p.X, p.Z);
        }
        float near = 0, gap = Gap(0);
        if (gap < 0) return null;
        while (near < range)
        {
            // Small steps close to the ground, large ones high above it.
            float far = near + Math.Clamp(gap * 0.4f, 0.1f, 8);
            float next = Gap(far);
            if (next < 0)
            {
                for (int i = 0; i < 16; i++)
                {
                    float middle = (near + far) / 2;
                    if (Gap(middle) < 0) far = middle; else near = middle;
                }
                return origin + direction * near;
            }
            (near, gap) = (far, next);
        }
        return null;
    }

    /// <summary>
    /// Builds one chunk in world coordinates. Step is the triangle size in meters. The skirt hangs
    /// down along the border and hides the cracks between chunks of different detail.
    /// </summary>
    public Mesh BuildChunk(int chunkX, int chunkZ, int step, bool skirt = true)
    {
        int n = ChunkSize / step, side = n + 1;
        float x0 = chunkX * ChunkSize, z0 = chunkZ * ChunkSize;
        var vertices = new List<Vertex>(side * side + 8 * side);
        var indices = new List<uint>(n * n * 6 + n * 24);
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float x = x0 + i * step, z = z0 + j * step;
                vertices.Add(new(new(x, Height(x, z), z), Normal(x, z), Edits.PaintAt((int)x, (int)z)));
            }
        uint At(int i, int j) => (uint)(j * side + i);
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                indices.AddRange([At(i, j), At(i, j + 1), At(i + 1, j + 1), At(i, j), At(i + 1, j + 1), At(i + 1, j)]);
        if (!skirt) return new([.. vertices], [.. indices]);

        void Wall(uint a, uint b)
        {
            // Seen from outside, a is to the left of b.
            uint first = (uint)vertices.Count;
            var down = new Vector3(0, -step * 1.5f, 0);
            vertices.Add(vertices[(int)a] with { Position = vertices[(int)a].Position + down });
            vertices.Add(vertices[(int)b] with { Position = vertices[(int)b].Position + down });
            indices.AddRange([a, first, first + 1, a, first + 1, b]);
        }
        for (int i = 0; i < n; i++)
        {
            Wall(At(i, n), At(i + 1, n));
            Wall(At(i + 1, 0), At(i, 0));
            Wall(At(n, i + 1), At(n, i));
            Wall(At(0, i), At(0, i + 1));
        }
        return new([.. vertices], [.. indices]);
    }

    private float Hills(float x, float z)
    {
        float broad = Layers(x / 330, z / 330, 2);
        float hills = Layers(x / 105 + 31, z / 105, 4);
        float crest = Layers(x / 520, z / 520 + 77, 3);
        float ridge = MathF.Max(1 - MathF.Sqrt(crest * crest + 0.002f) * 3, 0); // rounded, not a knife edge
        return broad * 30 + hills * (10 + 14 * Smooth(-0.2f, 0.4f, broad)) + ridge * ridge * 34;
    }

    private float Layers(float x, float z, int count)
    {
        float sum = 0, size = 1;
        for (int i = 0; i < count; i++)
        {
            sum += size * Noise.Gradient(new Vector3(x, i * 9.1f, z) + offset);
            (x, z, size) = (x * 2.03f, z * 2.03f, size * 0.47f);
        }
        return sum;
    }

    internal static float Smooth(float from, float to, float v)
    {
        float t = Math.Clamp((v - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
