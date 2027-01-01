using System.Numerics;

namespace Axiom.Core.World;

/// <summary>A leaf of a water lily on the water, or a flower. Own is a number from 0 to 1: its age and color.</summary>
public readonly record struct Lily(Vector3 Position, float Depth, float Turn, float Scale, float Own, bool Flower)
{
    /// <summary>
    /// Where it is now. The stem holds it, but lets it drift slowly to and fro and turn a little. Neighbors drift
    /// together. The waves lift and tilt it, as high as they are drawn.
    /// </summary>
    public (Vector3 Place, float Turn, Vector3 Up) At(float time, float wind)
    {
        float slack = MathF.Min(0.035f + 0.045f * Depth, 0.09f) * (0.6f + 0.4f * MathF.Min(wind, 1)), phase = Position.X * 0.31f + Position.Z * 0.23f;
        float along = slack * (0.5f * MathF.Min(wind, 1) + 0.7f * MathF.Sin(time * 0.33f + phase)), aside = slack * 0.6f * MathF.Sin(time * 0.21f + phase * 1.7f + 2);
        var w = Weather.WindDirection;
        var at = Position + new Vector3(w.X * along - w.Y * aside, 0, w.Y * along + w.X * aside);
        const float d = 0.25f;
        float x = at.X, z = at.Z, depth = Depth, here = Swell.Height(x, z, depth, time, wind);
        var up = new Vector3(here - Swell.Height(x + d, z, depth, time, wind), d, here - Swell.Height(x, z + d, depth, time, wind));
        // Small waves rock each one on its own.
        float rock = 0.012f + 0.03f * MathF.Min(wind, 1.2f);
        up += d * rock * new Vector3(MathF.Sin(time * 1.9f + Own * 40), 0, MathF.Sin(time * 1.6f + Own * 71));
        return (at with { Y = at.Y + here }, Turn + 0.11f * MathF.Sin(time * 0.17f + Own * 25), Vector3.Normalize(up));
    }
}

/// <summary>Where water lilies grow: in patches, on calm water that is not too deep. That follows from the place alone.</summary>
public static class Lilies
{
    /// <summary>Of a leaf with scale 1.</summary>
    public const float Radius = 0.12f;
    private const float Cell = 0.24f, Shallow = 0.28f, Deep = 1.5f;

    public static List<Lily> In(Terrain terrain, float fromX, float fromZ, float size)
    {
        var found = new List<Lily>();
        // Most ground is dry, and asking every place for its leaf takes long.
        bool wet = false;
        for (float z = 0; z <= size && !wet; z += 1)
            for (float x = 0; x <= size && !wet; x += 1) wet = terrain.WaterAt(fromX + x, fromZ + z) is not null;
        if (!wet) return found;
        for (int z = (int)MathF.Ceiling(fromZ / Cell); z * Cell < fromZ + size; z++)
            for (int x = (int)MathF.Ceiling(fromX / Cell); x * Cell < fromX + size; x++)
            {
                if (Candidate(x, z) is not { } own) continue;
                var (at, scale, _, flower) = own;
                if (terrain.WaterAt(at.X, at.Y) is not { } water || water.Flow.LengthSquared() > 0.12f * 0.12f) continue;
                float depth = water.Level - terrain.Height(at.X, at.Y);
                if (depth is < Shallow or > Deep || !Wins(own, x, z)) continue;
                var random = Chance.At(32, x, z);
                found.Add(new(new(at.X, water.Level, at.Y), depth, random.NextSingle() * MathF.Tau, scale, random.NextSingle(), flower));
            }
        return found;
    }

    /// <summary>What wants to grow in a cell. Leaves are largest in the middle of a patch, and there are always some small ones.</summary>
    private static (Vector2 At, float Scale, float Rank, bool Flower)? Candidate(int x, int z)
    {
        var random = Chance.At(31, x, z);
        var at = new Vector2(x + 0.9f * (random.NextSingle() - 0.5f), z + 0.9f * (random.NextSingle() - 0.5f)) * Cell;
        float patch = Patch(at.X, at.Y);
        if (patch < 0.58f + 0.24f * random.NextSingle()) return null;
        bool flower = random.NextSingle() < 0.09f;
        float large = random.NextSingle(), scale = flower ? 0.8f + 0.45f * large : float.Lerp(0.42f, 0.80f + 0.95f * Terrain.Smooth(0.58f, 0.80f, patch), MathF.Sqrt(large));
        return (at, scale, flower ? 2 + large : scale, flower);
    }

    /// <summary>The larger one gets the place. Leaves may touch, but never lie on each other.</summary>
    private static bool Wins((Vector2 At, float Scale, float Rank, bool Flower) own, int x, int z)
    {
        for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
                if ((i, j) != (0, 0) && Candidate(x + i, z + j) is { } other && other.Rank > own.Rank && Vector2.Distance(own.At, other.At) < Radius * ((own.Flower ? 0.55f : 1) * own.Scale + (other.Flower ? 0.55f : 1) * other.Scale) * 1.04f) return false;
        return true;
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
