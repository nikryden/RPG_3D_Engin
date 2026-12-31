using System.Numerics;

namespace Axiom.Core.World;

public enum SceneryKind { Pine, Birch, Oak, Shrub, Rock, Boulder, Stones, Cliff, Riverstone }

/// <summary>A tree or rock that grows by itself. Turn is in degrees. Its cell identifies it.</summary>
public readonly record struct SceneryItem(SceneryKind Kind, (int X, int Z) Cell, Vector3 Position, float Turn, float Scale)
{
    /// <summary>How deep its foot is in the ground.</summary>
    public float Depth => 0.05f * Scale;
    /// <summary>The level of water close by. Stones are wet up to there.</summary>
    public float? Water { get; init; }
    public string Model => Kind.ToString().ToLowerInvariant();
    public Matrix4x4 Transform => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateRotationY(Turn * MathF.PI / 180)
        * Matrix4x4.CreateTranslation(Position);
}

/// <summary>Decides where trees and rocks stand. The same chunk always gives the same result.</summary>
public static class Scenery
{
    private const int Spacing = 8;

    public static (int X, int Z) ChunkOf((int X, int Z) cell) =>
        cell.X >= Rocks.Shift / 2 ? ((cell.X - Rocks.Shift) >> 5, cell.Z >> 5) : (cell.X >> 3, cell.Z >> 3); // 32 or 8 cells per side

    public static List<SceneryItem> ForChunk(Terrain terrain, int chunkX, int chunkZ)
    {
        var items = new List<SceneryItem>();
        const int perSide = Terrain.ChunkSize / Spacing;
        for (int j = 0; j < perSide; j++)
            for (int i = 0; i < perSide; i++)
            {
                int cellX = chunkX * perSide + i, cellZ = chunkZ * perSide + j;
                float Roll(int k) => Random(cellX, cellZ, k);
                float x = (cellX + 0.1f + 0.8f * Roll(0)) * Spacing, z = (cellZ + 0.1f + 0.8f * Roll(1)) * Spacing;
                if (x * x + z * z < 14 * 14) continue; // keep the starting meadow open

                float forest = Noise.Gradient(new(x / 70, 3.3f, z / 70)) + 0.5f * Noise.Gradient(new(x / 23, 8.1f, z / 23));
                float pines = 0;
                if (terrain.Land is { } land)
                {
                    var (thick, needles, old) = land.WoodAt(x, z);
                    if (old < 1 && land.IsKept(x, z)) continue;
                    // Outside the forests single trees and small groves are left.
                    float planned = thick > 0.02f ? thick * (0.62f + 0.3f * forest) : forest * 0.45f - 0.10f;
                    forest = float.Lerp(planned, forest, old);
                    pines = needles * (1 - old);
                }
                // Decided by the natural ground, so sculpting never makes trees come and go.
                float steep = 1 - terrain.NaturalNormal(x, z).Y;
                SceneryKind? kind =
                    steep < 0.16f && Roll(2) < 0.05f + forest * 1.5f
                        ? pines > 0 ? Roll(3) < pines + 0.35f * Noise.Gradient(new(x / 60, 9.1f, z / 60)) ? SceneryKind.Pine : Roll(7) < 0.4f ? SceneryKind.Birch : SceneryKind.Oak
                        : forest + Roll(3) * 0.3f < 0.17f ? SceneryKind.Oak : forest + Roll(3) * 0.3f < 0.31f ? SceneryKind.Birch : SceneryKind.Pine
                    : Roll(4) < 0.035f + steep * 0.35f ? Roll(7) < 0.14f ? SceneryKind.Boulder : Roll(7) < 0.62f ? SceneryKind.Rock : SceneryKind.Stones
                    : steep < 0.2f && Roll(8) < 0.05f + 0.10f * MathF.Max(1 - MathF.Abs(forest) * 6, 0) ? SceneryKind.Shrub
                    : null;
                if (kind is not { } k) continue;

                float scale = k switch
                {
                    SceneryKind.Rock => 0.4f + 1.1f * Roll(5) * Roll(5),
                    SceneryKind.Boulder => 0.7f + 0.8f * Roll(5) * Roll(5),
                    _ => 0.75f + 0.55f * Roll(5),
                };
                var ground = new Vector3(x, (k >= SceneryKind.Rock ? Rest(terrain, x, z, scale) : terrain.Height(x, z)) - 0.05f * scale, z);
                items.Add(new(k, (cellX, cellZ), ground, Roll(6) * 360, scale));
            }
        return items;
    }

    /// <summary>The height where a wide stone rests: low enough that no side hangs in the air on a slope.</summary>
    internal static float Rest(Terrain terrain, float x, float z, float reach)
    {
        float lowest = terrain.Height(x, z), sum = lowest;
        for (int i = 0; i < 4; i++)
        {
            float h = terrain.Height(x + (i < 2 ? (i * 2 - 1) * reach * 0.7f : 0), z + (i < 2 ? 0 : (i * 2 - 5) * reach * 0.7f));
            (lowest, sum) = (MathF.Min(lowest, h), sum + h);
        }
        return (lowest + sum / 5) / 2;
    }

    internal static float Random(int x, int z, int k)
    {
        uint h = unchecked((uint)x * 0x9E3779B1u ^ (uint)z * 0x85EBCA77u ^ (uint)k * 0xC2B2AE3Du);
        h = unchecked((h ^ (h >> 15)) * 0x2C1B3C6Du);
        h = unchecked((h ^ (h >> 13)) * 0x297A2D39u);
        return (h ^ (h >> 16)) / 4294967296f;
    }
}
