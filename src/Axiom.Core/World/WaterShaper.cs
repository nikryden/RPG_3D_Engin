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
    private const float Reach = 14, Hidden = 2.5f;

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
                row.Add(Shape(terrain, x, z, beyond, level, depth, radius, Vector2.Zero, sandy ? Paint.Sand : Paint.Earth, keep: false));
            }
        });
        return [.. rows.SelectMany(r => r)];
    }

    /// <summary>
    /// A river along a drawn line. It always runs from the higher end to the lower one, never uphill: where the
    /// land rises it cuts through, and where it is steep it falls. An end in other water joins it at the same level.
    /// </summary>
    public static GroundPoint[] River(Terrain terrain, IReadOnlyList<Vector2> line, float width, float depth)
    {
        var path = Even(line, width);
        if (path.Length < 4) return [];
        float half = width / 2;
        float End(Vector2 p) => Visible(terrain, p.X, p.Y) ?? terrain.Height(p.X, p.Y);
        if (End(path[^1]) > End(path[0])) Array.Reverse(path);
        var (levels, wet) = Levels(terrain, path, half);
        var drops = Waterfalls.Carve(levels, wet, path);
        int last = path.Length - 1;
        var (speeds, depths, plunge) = (new float[path.Length], new float[path.Length], new float[path.Length]);
        for (int i = 0; i <= last; i++)
        {
            int a = Math.Max(i - 4, 0), b = Math.Min(i + 4, last);
            float running = levels[a] - levels[b] - Sum(drops.AsSpan(a, b - a));
            speeds[i] = Math.Clamp(0.35f + 5 * MathF.Sqrt(MathF.Max(running, 0) / (b - a)), 0.35f, 3.6f);
            depths[i] = 1;
        }
        for (int i = 0; i <= last; i++)
        {
            if (drops[i] == 0) continue;
            // Water gets thin and fast towards the ledge, and digs a hole where it lands.
            for (int k = Math.Max(i - 4, 0); k <= Math.Min(i + 12, last); k++)
            {
                bool above = k <= i;
                float close = above ? (k - i + 5) / 5f : MathF.Max(1 - (k - i - 1) / 5f, 0);
                speeds[k] = MathF.Max(speeds[k], (above ? 3.9f : 3) * close);
                if (above) depths[k] = MathF.Min(depths[k], 1 - 0.35f * close);
                else plunge[k] = MathF.Max(plunge[k], MathF.Min(drops[i] * 0.35f, 1.6f) * Terrain.Smooth(0, 2, k - i) * (1 - Terrain.Smooth(3, 12, k - i)));
            }
        }
        // In a lake the current gets weaker with the distance from the mouth.
        var away = new float[path.Length];
        for (int i = 0; i <= last; i++) away[i] = wet[i] ? (i > 0 ? away[i - 1] : 99) + 1 : 0;
        for (int i = last; i >= 0; i--) away[i] = wet[i] ? MathF.Min(away[i], (i < last ? away[i + 1] : 99) + 1) : 0;

        // For every grid point the nearest place on the line, as a distance and a position along it.
        float reach = half * 1.2f + Reach;
        int x0 = (int)MathF.Floor(path.Min(p => p.X) - reach), x1 = (int)MathF.Ceiling(path.Max(p => p.X) + reach);
        int z0 = (int)MathF.Floor(path.Min(p => p.Y) - reach), z1 = (int)MathF.Ceiling(path.Max(p => p.Y) + reach);
        int wide = x1 - x0 + 1;
        var near = new (float Square, float Along)[wide * (z1 - z0 + 1)];
        Array.Fill(near, (float.MaxValue, 0));
        for (int s = 0; s < last; s++)
        {
            Vector2 a = path[s], along = path[s + 1] - a;
            for (int z = Math.Max((int)(a.Y - reach), z0); z <= Math.Min((int)(a.Y + reach) + 1, z1); z++)
                for (int x = Math.Max((int)(a.X - reach), x0); x <= Math.Min((int)(a.X + reach) + 1, x1); x++)
                {
                    var p = new Vector2(x, z) - a;
                    float t = Math.Clamp(Vector2.Dot(p, along) / along.LengthSquared(), 0, 1);
                    float square = (p - along * t).LengthSquared();
                    ref var best = ref near[(z - z0) * wide + x - x0];
                    if (square < best.Square) best = (square, s + t);
                }
        }

        var points = new List<GroundPoint>();
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var (square, along) = near[(z - z0) * wide + x - x0];
                if (square == float.MaxValue) continue;
                int i = Math.Min((int)along, last - 1);
                float Mix(float[] values) => float.Lerp(values[i], values[i + 1], along - i);
                // It starts as a small stream, and its banks are never quite parallel.
                float size = half * (wet[0] ? 1 : float.Lerp(0.4f, 1, Terrain.Smooth(0, 25, along)))
                    * (0.98f + 0.45f * Noise.Gradient(new(x / 8f, 3.5f, z / 8f)) + 0.2f * Noise.Gradient(new(x / 3f, 6.5f, z / 3f)));
                // Pools are wider, and ledges have broken edges.
                float pool = Mix(plunge), steep = drops[Math.Max(i - 2, 0)..Math.Min(i + 3, path.Length)].Max();
                size *= (1 + 0.28f * pool) * (0.45f + 0.55f * Mix(depths));
                float distance = MathF.Sqrt(square), beyond = distance - size;
                float broken = steep > 0 ? 3.4f * Noise.Gradient(new(x / 4.3f, 17.5f, z / 4.3f)) : 0;
                float Level(float at)
                {
                    at = Math.Clamp(at, 0, last - 0.001f);
                    int k = (int)at;
                    // At a ledge it is the one pool or the other, nothing in between.
                    return drops[k] > 0 ? levels[at - k < 0.5f ? k : k + 1] : float.Lerp(levels[k], levels[k + 1], at - k);
                }
                float level = Level(along + broken);
                if (beyond > Reach) continue;
                float speed = Mix(speeds) * MathF.Max(1 - Mix(away) / (width * 2.5f), 0);
                float slower = MathF.Min(distance / MathF.Max(size, 0.1f), 1.3f);
                var flow = Vector2.Normalize(path[i + 1] - path[i]) * speed * MathF.Max(1 - 0.6f * slower * slower, 0);
                var bed = steep > 0 || Mix(speeds) > 1.5f ? Paint.Rock : Noise.Gradient(new(x / 15f, 7.5f, z / 15f)) > 0.15f ? Paint.Sand : Paint.Earth;
                float deep = (MathF.Min(depth, size * 0.5f) * Mix(depths) + pool) * MathF.Max(1 - Mix(away) / 6, 0);
                // Rocks stick out of a fall and split it. The middle stays open, so things can drift over the edge.
                float rock = steep > 0 && distance > size * 0.62f ? Noise.Gradient(new(x / 4.6f, 27.5f, z / 4.6f)) - 0.04f : 0;
                // Gradually, or a single grid point would become a sharp pyramid.
                if (rock > 0) deep = float.Lerp(deep, -0.45f, Terrain.Smooth(0, 0.28f, rock));
                // Next to a high fall the rock stands upright.
                float wall = Terrain.Smooth(2, 6, drops[Math.Max(i - 6, 0)..Math.Min(i + 3, path.Length)].Max());
                points.Add(Shape(terrain, x, z, beyond, level, deep, size, flow, bed, keep: true, wall));
            }
        return [.. points];
    }

    private static float Sum(ReadOnlySpan<float> values)
    {
        float sum = 0;
        foreach (float v in values) sum += v;
        return sum;
    }

    /// <summary>One point at a distance beyond the shore, negative inside. Keep leaves other water at its own level.</summary>
    private static GroundPoint Shape(Terrain terrain, int x, int z, float beyond, float level, float depth, float half, Vector2 flow, Paint bed, bool keep, float wall = 0)
    {
        float ground = terrain.Height(x, z), wanted = ground;
        var (water, was) = terrain.Edits.WaterAt(x, z);
        bool wet = water != 0 && water > ground;
        if (wet && beyond >= 0) return new(x, z, 0, water, was, bed, 0);

        if (beyond < 0) wanted = MathF.Min(ground, level - 0.04f - depth * Terrain.Smooth(0, half * 0.85f, -beyond));
        else
        {
            float highest = level + 0.05f + beyond * 0.30f + beyond * beyond * (0.06f + 0.9f * wall);
            float lowest = beyond < 4 ? level + MathF.Min(0.05f + beyond * 0.2f, 0.4f) : level + 0.4f - (beyond - 4) * 0.5f;
            wanted = Math.Clamp(ground, lowest, highest);
        }
        ushort flows = WaterSpot.Pack(flow);
        if (wet && keep) (level, flows) = (water, WaterSpot.Pack(flow + WaterSpot.Unpack(was)));
        // In some places a wide beach, in others grass down to the water.
        float beach = 1.3f + 4.5f * Noise.Gradient(new(x / 11f, 12.5f, z / 11f)) + 1.5f * Noise.Gradient(new(x / 3f, 14.5f, z / 3f));
        int cover = (int)(255 * (1 - Terrain.Smooth(beach - 1.5f, beach + 1.5f, beyond)));
        if (wet && keep) cover = 0; // the lake keeps its own bed
        // 0 means dry, so a surface at exactly 0 is moved by a millimeter.
        if (MathF.Abs(level) < 0.001f) level = 0.001f;
        return beyond < Hidden ? new(x, z, wanted - ground, level, flows, bed, cover) : new(x, z, wanted - ground, water, was, bed, cover);
    }

    /// <summary>The surface along the line, never rising, and which points already are under water.</summary>
    private static (float[] Levels, bool[] Wet) Levels(Terrain terrain, Vector2[] path, float half)
    {
        int count = path.Length;
        var levels = new float[count];
        var wet = new bool[count];
        for (int i = 0; i < count; i++)
        {
            if (Visible(terrain, path[i].X, path[i].Y) is { } own) { (levels[i], wet[i]) = (own, true); continue; }
            var along = Vector2.Normalize(path[Math.Min(i + 1, count - 1)] - path[Math.Max(i - 1, 0)]);
            var side = new Vector2(-along.Y, along.X) * half;
            float Ground(Vector2 p) => terrain.Height(p.X, p.Y);
            levels[i] = MathF.Min(Ground(path[i]), MathF.Min(Ground(path[i] + side), Ground(path[i] - side))) - 0.3f;
        }
        var original = (float[])levels.Clone();
        void Fall()
        {
            for (int i = 1; i < count; i++) levels[i] = MathF.Min(levels[i], levels[i - 1]);
            // Not below the water it runs into.
            float floor = float.MinValue;
            for (int i = count - 1; i >= 0; i--)
            {
                if (wet[i]) floor = MathF.Max(floor, original[i]);
                levels[i] = MathF.Max(levels[i], floor);
            }
        }
        Fall();
        var falling = (float[])levels.Clone();
        for (int i = 0; i < count; i++)
        {
            int around = Math.Min(6, Math.Min(i, count - 1 - i));
            float sum = 0;
            for (int k = i - around; k <= i + around; k++) sum += falling[k];
            levels[i] = sum / (2 * around + 1);
        }
        Fall();
        return (levels, wet);
    }

    /// <summary>Rounds off a line drawn by hand and puts its points one meter apart.</summary>
    private static Vector2[] Even(IReadOnlyList<Vector2> line, float width)
    {
        var even = new List<Vector2>();
        foreach (var p in line)
        {
            if (even.Count == 0) { even.Add(p); continue; }
            for (var from = even[^1]; Vector2.Distance(from, p) >= 1; from = even[^1]) even.Add(from + Vector2.Normalize(p - from));
        }
        int smooth = (int)Math.Clamp(width, 3, 12);
        Vector2[] path = [.. even];
        for (int i = 0; i < path.Length; i++)
        {
            int around = Math.Min(smooth, Math.Min(i, path.Length - 1 - i));
            var sum = Vector2.Zero;
            for (int k = i - around; k <= i + around; k++) sum += even[k];
            path[i] = sum / (2 * around + 1);
        }
        return path;
    }
}
