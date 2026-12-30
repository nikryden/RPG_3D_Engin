using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// Rock that follows from the shape of the land and the water: walls where the ground is almost upright, broken
/// pieces below them, and stones along streams. The same ground always gives the same stones.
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
        SceneryItem Item(SceneryKind kind, float scale, float sink, float turned, bool lies = false)
        {
            // Loose stones lie on the slope. Walls stand upright.
            var up = lies ? Vector3.Normalize(new(-rise.X, 1, -rise.Y)) : Vector3.UnitY;
            return new(kind, (cellX + Shift, cellZ), new Vector3(x, ground, z) - up * sink * scale, turned, scale) { Up = up, Water = near };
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

        // Below a wall: the ground two to five meters uphill is much higher.
        for (int k = 2; k <= 5; k += 3)
            if (terrain.Height(x - down.X * k, z - down.Y * k) - ground > 1.4f * k && depth < 0.4f && Roll(5) < 0.65f)
                return Roll(6) < 0.22f && !Current(terrain, x, z, 1.5f) ? Item(SceneryKind.Boulder, 0.25f + 0.35f * Roll(7) * Roll(7), 0.1f, Roll(8) * 360)
                    : Item(SceneryKind.Scree, 0.8f + 0.5f * Roll(7), 0, Roll(8) * 360, lies: true);

        if (near is not { } level) return null;
        // Along streams there are stones everywhere, along lakes only on some shores.
        float above = ground - level, stony = Noise.Gradient(new(x / 9f, 41.5f, z / 9f)) + MathF.Min(speed, 1.6f) * 0.45f - 0.20f;
        if (above > 1.3f || above < -0.75f || stony < 0) return null;
        float chance = MathF.Min(stony * 1.6f, 0.75f) * (1 - Terrain.Smooth(0.5f, 1.3f, above));
        if (Roll(5) > chance) return null;
        if (Roll(6) < 0.24f && above > -0.55f && !Current(terrain, x, z, 1.2f)) return Item(SceneryKind.Riverstone, 0.35f + 0.95f * Roll(7) * Roll(7), 0.05f, Roll(8) * 360);
        return Item(SceneryKind.Cobbles, 0.75f + 0.45f * Roll(7), 0.02f, Roll(8) * 360, lies: true);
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
