using System.Numerics;

namespace Axiom.Core.World;

/// <summary>What should change at one grid point. Lift is in meters. The paint is raised to Cover, 0 to 255.</summary>
public readonly record struct GroundPoint(int X, int Z, float Lift, float Water, ushort Flow, Paint Paint, int Cover);

/// <summary>
/// Works out how the ground must change to hold a lake or a river: a bed that gets deeper towards the middle,
/// flat shores, and banks that keep the water in where the land around is lower.
/// </summary>
public static class WaterShaper
{
    /// <summary>How far from the shore the land is adapted, and how far the surface continues below the ground.</summary>
    internal const float Reach = 14, Hidden = 2.5f;

    /// <summary>The level a lake gets when it is started here: that of the water, or just below the ground.</summary>
    public static float LevelAt(Terrain terrain, Vector2 at) =>
        Visible(terrain, at.X, at.Y) ?? terrain.Height(at.X, at.Y) - 0.25f;

    private static float? Visible(Terrain terrain, float x, float z) =>
        terrain.WaterAt(x, z) is { } w && w.Level > terrain.Height(x, z) ? w.Level : null;

    /// <summary>One round part of a lake. Several that overlap become one lake, in any order.</summary>
    public static GroundPoint[] Lake(Terrain terrain, Vector2 center, float radius, float depth, float level)
    {
        int x0 = (int)MathF.Ceiling(center.X - radius - Reach), z0 = (int)MathF.Ceiling(center.Y - radius - Reach);
        int side = (int)(2 * (radius + Reach));
        var rows = new List<GroundPoint>[side];
        Parallel.For(0, side, j =>
        {
            var row = rows[j] = [];
            for (int i = 0; i < side; i++)
            {
                int x = x0 + i, z = z0 + j;
                // Bays and headlands. They depend on the place only, so dragging does not wash them away.
                float shore = radius * (0.90f + 0.30f * Noise.Gradient(new(x / 13f, 5.5f, z / 13f)) + 0.14f * Noise.Gradient(new(x / 5f, 9.5f, z / 5f)));
                float beyond = Vector2.Distance(center, new(x, z)) - shore;
                if (beyond > Reach) continue;
                bool sandy = Noise.Gradient(new(x / 17f, 2.5f, z / 17f)) > -0.12f;
                row.Add(Shape(terrain.Height(x, z), terrain.Edits.WaterAt(x, z), x, z, beyond, level, depth, radius, Vector2.Zero, sandy ? Paint.Sand : Paint.Earth, keep: false));
            }
        });
        return [.. rows.SelectMany(r => r)];
    }

    /// <summary>
    /// A river along a drawn line. It always runs from the higher end to the lower one, never uphill: where the
    /// land rises it cuts through, and where it is steep it falls. An end in other water joins it at the same level.
    /// </summary>
    public static GroundPoint[] River(Terrain terrain, IReadOnlyList<Vector2> line, float width, float depth) =>
        RiverCourse.Along(line, width, depth, terrain.Height, (x, z) => Visible(terrain, x, z)) is not { } course ? []
            : [.. course.Within(course.Low, course.High, (x, z) => (terrain.Height(x, z), terrain.Edits.WaterAt(x, z)))];

    /// <summary>One point at a distance beyond the shore, negative inside. Keep leaves other water at its own level.</summary>
    internal static GroundPoint Shape(float ground, (float Level, ushort Flow) now, int x, int z, float beyond, float level, float depth, float half, Vector2 flow, Paint bed, bool keep, float wall = 0, float inside = 0)
    {
        float wanted = ground;
        var (water, was) = now;
        bool wet = water != 0 && water > ground;
        if (wet && beyond >= 0) return new(x, z, 0, water, was, bed, 0);

        if (beyond < 0) wanted = MathF.Min(ground, level - 0.04f - depth * Terrain.Smooth(0, half * 0.85f, -beyond));
        else
        {
            float highest = level + 0.05f + beyond * (0.30f - 0.16f * inside) + beyond * beyond * (0.06f + 0.9f * wall);
            float lowest = beyond < 4 ? level + MathF.Min(0.05f + beyond * 0.2f, 0.4f) : level + 0.4f - (beyond - 4) * 0.5f;
            wanted = Math.Clamp(ground, MathF.Min(lowest, highest), highest);
        }
        ushort flows = WaterSpot.Pack(flow);
        if (wet && keep) (level, flows) = (water, WaterSpot.Pack(flow + WaterSpot.Unpack(was)));
        // In some places a wide beach, in others grass down to the water.
        float beach = 1.3f + 2.2f * inside + 4.5f * Noise.Gradient(new(x / 11f, 12.5f, z / 11f)) + 1.5f * Noise.Gradient(new(x / 3f, 14.5f, z / 3f));
        int cover = (int)(255 * (1 - Terrain.Smooth(beach - 2, beach + 2, beyond)));
        if (wet && keep) cover = 0; // the lake keeps its own bed
        // 0 means dry, so a surface at exactly 0 is moved by a millimeter.
        if (MathF.Abs(level) < 0.001f) level = 0.001f;
        return beyond < Hidden ? new(x, z, wanted - ground, level, flows, bed, cover) : new(x, z, wanted - ground, water, was, bed, cover);
    }
}
