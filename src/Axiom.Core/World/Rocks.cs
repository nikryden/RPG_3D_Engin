using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// Rock that follows from the shape of the land and the water: walls where the ground is almost upright, broken
/// pieces below them, and boulders along streams. The same ground always gives the same stones.
/// </summary>
public static class Rocks
{
    /// <summary>Between two places where a stone can lie, in meters. A chunk has 32 x 32 of them.</summary>
    internal const int Spacing = 2;
    /// <summary>Added to the X of a cell, so it is never mistaken for one of <see cref="Scenery"/>.</summary>
    internal const int Shift = 1 << 24;

    /// <summary>Only ground that was changed by hand or holds water. Elsewhere the land is too gentle for walls.</summary>
    public static IEnumerable<SceneryItem> ForChunk(Terrain terrain, int chunkX, int chunkZ)
    {
        if (!terrain.Edits.HasTile(chunkX, chunkZ)) yield break;
        const int n = Terrain.ChunkSize / Spacing;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int cellX = chunkX * n + i, cellZ = chunkZ * n + j;
                if (At(terrain, cellX, cellZ) is { } item) yield return item;
            }
    }

    private static SceneryItem? At(Terrain terrain, int cellX, int cellZ)
    {
        float Roll(int k) => Scenery.Random(cellX, cellZ, k + 100);
        float x = (cellX + 0.15f + 0.7f * Roll(0)) * Spacing, z = (cellZ + 0.15f + 0.7f * Roll(1)) * Spacing;
        float ground = terrain.Height(x, z);

        // How the land rises around this place, over a few meters.
        const float d = 1.5f;
        var rise = new Vector2(terrain.Height(x + d, z) - terrain.Height(x - d, z), terrain.Height(x, z + d) - terrain.Height(x, z - d)) / (2 * d);
        float steep = rise.Length();
        var down = steep > 0.01f ? -rise / steep : Vector2.UnitY;
        float turn = MathF.Atan2(down.X, down.Y) * 180 / MathF.PI;

        var (near, speed, fall) = Water(terrain, x, z);
        SceneryItem? Item(SceneryKind kind, float scale, float sink, float turned)
        {
            if (terrain.Land?.IsInTheWay(x, z, scale * 1.5f) == true) return null;
            return new(kind, (cellX + Shift, cellZ), new Vector3(x, Scenery.Rest(terrain, x, z, scale) - sink * scale, z), turned, scale) { Water = near };
        }

        float depth = terrain.WaterAt(x, z) is { } water ? water.Level - ground : -9;
        if (steep > 1.1f && !(fall && depth > -0.6f))
        {
            // One wall for each few meters, turned so that it looks away from the hill.
            if (Roll(2) > 0.46f || depth > 0.3f) return null;
            float scale = MathF.Min(0.36f + 0.15f * steep, 1.05f) * (0.8f + 0.4f * Roll(3));
            return Current(terrain, x, z, 3.6f * scale) ? null : Item(SceneryKind.Cliff, scale, 0.6f, turn + 40 * (Roll(4) - 0.5f));
        }
        if (steep > 0.75f) return Roll(2) < 0.16f && !Current(terrain, x, z, 1.8f) ? Item(SceneryKind.Rock, 0.7f + 0.8f * Roll(3), 0.15f, turn) : null;

        if (BelowWall(terrain, x, z, down, ground) && depth < 0.4f)
            return Roll(5) < 0.14f && !Current(terrain, x, z, 1.5f) ? Item(SceneryKind.Boulder, 0.25f + 0.35f * Roll(7) * Roll(7), 0.1f, Roll(8) * 360) : null;
        if (near is not { } level || ground - level < -0.55f || Roll(6) > (speed > 0.25f ? 0.42f : 0.24f) || Roll(5) > Along(x, z, ground - level, speed)) return null;
        return Current(terrain, x, z, 1.2f) ? null : Item(SceneryKind.Riverstone, 0.35f + 0.95f * Roll(7) * Roll(7), 0.05f, Roll(8) * 360);
    }

    /// <summary>The ground two to five meters uphill is much higher.</summary>
    private static bool BelowWall(Terrain terrain, float x, float z, Vector2 down, float ground)
    {
        for (int k = 2; k <= 5; k += 3)
            if (terrain.Height(x - down.X * k, z - down.Y * k) - ground > 1.4f * k) return true;
        return false;
    }

    /// <summary>How many stones lie along water, 0 to 1. Along streams they are everywhere, along lakes only on some shores.</summary>
    private static float Along(float x, float z, float above, float speed)
    {
        float stony = Noise.Gradient(new(x / 9f, 41.5f, z / 9f)) + MathF.Min(speed, 1.6f) * 0.45f - 0.20f + 0.30f * Terrain.Smooth(0.10f, 0.35f, speed);
        return above is > 1.3f or < -1.6f || stony < 0 ? 0 : MathF.Min(stony * 1.7f, 0.9f) * (1 - Terrain.Smooth(0.4f, 1.3f, above));
    }

    /// <summary>For <see cref="StoneField"/>: how many round and sharp small stones lie at a place, 0 to 1, and the water nearby.</summary>
    internal static (float Round, float Sharp, float? Water) LooseAt(Terrain terrain, float x, float z)
    {
        var (near, speed, _) = Water(terrain, x, z);
        float ground = terrain.Height(x, z);
        const float d = 1.5f;
        var down = new Vector2(terrain.Height(x - d, z) - terrain.Height(x + d, z), terrain.Height(x, z - d) - terrain.Height(x, z + d));
        float sharp = down.LengthSquared() > 0.01f && BelowWall(terrain, x, z, Vector2.Normalize(down), ground) ? 0.35f + 0.6f * Noise.Gradient(new(x / 4f, 51.5f, z / 4f)) : 0;
        return (near is { } level ? Along(x, z, ground - level, speed) : 0, MathF.Max(sharp, 0), near);
    }

    /// <summary>Is there a current this close? Large stones keep out of it, so that things can drift by.</summary>
    private static bool Current(Terrain terrain, float x, float z, float reach)
    {
        int around = (int)MathF.Ceiling(reach);
        for (int dz = -around; dz <= around; dz++)
            for (int dx = -around; dx <= around; dx++)
            {
                if (dx * dx + dz * dz > reach * reach) continue;
                int gx = (int)MathF.Round(x) + dx, gz = (int)MathF.Round(z) + dz;
                var (level, flow) = terrain.Edits.WaterAt(gx, gz);
                if (level != 0 && WaterSpot.Unpack(flow).LengthSquared() > 0.6f && level - terrain.Height(gx, gz) > 0.25f) return true;
            }
        return false;
    }

    /// <summary>The level of water within 3 m, how fast it flows, and if it falls there.</summary>
    private static (float? Level, float Speed, bool Fall) Water(Terrain terrain, float x, float z)
    {
        float? level = null;
        float speed = 0, lowest = float.MaxValue, highest = float.MinValue, nearest = float.MaxValue;
        for (int dz = -3; dz <= 3; dz++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int gx = (int)MathF.Round(x) + dx, gz = (int)MathF.Round(z) + dz, far = dx * dx + dz * dz;
                var (own, flow) = terrain.Edits.WaterAt(gx, gz);
                if (own == 0) continue;
                (lowest, highest) = (MathF.Min(lowest, own), MathF.Max(highest, own));
                speed = MathF.Max(speed, WaterSpot.Unpack(flow).Length());
                if (far < nearest) (nearest, level) = (far, own);
            }
        return (level, speed, highest - lowest > 1.2f);
    }
}
