using System.Numerics;

namespace Axiom.Core.World;

/// <summary>A leaf of a water lily on the water, or a flower.</summary>
public readonly record struct Lily(Vector3 Position, float Depth, float Turn, float Scale, bool Flower);

/// <summary>Where water lilies grow: in patches, on calm water that is not too deep. That follows from the place alone.</summary>
public static class Lilies
{
    public const float Radius = 0.12f;
    private const float Cell = 0.42f, Shallow = 0.28f, Deep = 1.5f;

    public static List<Lily> In(Terrain terrain, float fromX, float fromZ, float size)
    {
        var found = new List<Lily>();
        for (int z = (int)MathF.Ceiling(fromZ / Cell); z * Cell < fromZ + size; z++)
            for (int x = (int)MathF.Ceiling(fromX / Cell); x * Cell < fromX + size; x++)
            {
                var random = Chance.At(31, x, z);
                float px = (x + 0.75f * (random.NextSingle() - 0.5f)) * Cell, pz = (z + 0.75f * (random.NextSingle() - 0.5f)) * Cell;
                if (terrain.WaterAt(px, pz) is not { } water || water.Flow.LengthSquared() > 0.12f * 0.12f) continue;
                float depth = water.Level - terrain.Height(px, pz);
                if (depth is < Shallow or > Deep || Patch(px, pz) < 0.60f + 0.25f * random.NextSingle()) continue;
                bool flower = random.NextSingle() < 0.10f;
                found.Add(new(new(px, water.Level, pz), depth, random.NextSingle() * MathF.Tau, flower ? 0.9f + 0.4f * random.NextSingle() : 0.75f + 0.75f * random.NextSingle(), flower));
            }
        return found;
    }

    /// <summary>Smooth lumps about 6 m wide, from 0 to 1.</summary>
    private static float Patch(float x, float z)
    {
        const float wide = 6;
        float gx = MathF.Floor(x / wide), gz = MathF.Floor(z / wide), fx = Terrain.Smooth(0, 1, x / wide - gx), fz = Terrain.Smooth(0, 1, z / wide - gz);
        static float At(float a, float b) => Chance.At(77, (int)a, (int)b).NextSingle();
        return float.Lerp(float.Lerp(At(gx, gz), At(gx + 1, gz), fx), float.Lerp(At(gx, gz + 1), At(gx + 1, gz + 1), fx), fz);
    }
}
