using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// A river from end to end: where it runs, how high its surface is, how fast and how deep. The ground around it can then be worked
/// out piece by piece, and the pieces always fit together.
/// </summary>
internal sealed class RiverCourse
{
    private const float Reach = WaterShaper.Reach;

    private readonly Vector2[] path;
    private readonly float[] levels, speeds, depths, plunge, away, bends;
    private readonly float[] drops;
    private readonly bool[] wet;
    private readonly float width, depth, half, reach;
    private readonly int last;

    /// <summary>The square around everything it changes.</summary>
    public (int X, int Z) Low { get; }
    public (int X, int Z) High { get; }
    public IReadOnlyList<Vector2> Path => path;

    /// <summary>Height asks for the ground, and visible for the level of other water where there is some. A line that is too short gives null.</summary>
    public static RiverCourse? Along(IReadOnlyList<Vector2> line, float width, float depth, Func<float, float, float> height, Func<float, float, float?> visible) =>
        RiverLine.Even(line, width) is { Length: >= 4 } path ? new(path, width, depth, height, visible) : null;

    private RiverCourse(Vector2[] path, float width, float depth, Func<float, float, float> height, Func<float, float, float?> visible)
    {
        (this.path, this.width, this.depth, half) = (path, width, depth, width / 2);
        float End(Vector2 p) => visible(p.X, p.Y) ?? height(p.X, p.Y);
        if (End(path[^1]) > End(path[0])) Array.Reverse(path);
        (levels, wet) = Levels(height, visible, path, half);
        drops = Waterfalls.Carve(levels, wet, path);
        last = path.Length - 1;
        (speeds, depths, plunge) = (new float[path.Length], new float[path.Length], new float[path.Length]);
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
        away = new float[path.Length];
        for (int i = 0; i <= last; i++) away[i] = wet[i] ? (i > 0 ? away[i - 1] : 99) + 1 : 0;
        for (int i = last; i >= 0; i--) away[i] = wet[i] ? MathF.Min(away[i], (i < last ? away[i + 1] : 99) + 1) : 0;

        bends = RiverLine.Bends(path, width);
        reach = half * 1.2f + Reach;
        Low = ((int)MathF.Floor(path.Min(p => p.X) - reach), (int)MathF.Floor(path.Min(p => p.Y) - reach));
        High = ((int)MathF.Ceiling(path.Max(p => p.X) + reach), (int)MathF.Ceiling(path.Max(p => p.Y) + reach));
    }

    /// <summary>The surface at a place on it, or null when the place is not in the river.</summary>
    public float? LevelAt(float x, float z)
    {
        if (x < Low.X || z < Low.Z || x > High.X || z > High.Z) return null;
        int best = 0;
        float nearest = float.MaxValue;
        for (int i = 0; i < path.Length; i++)
            if (Vector2.DistanceSquared(path[i], new(x, z)) is var far && far < nearest) (best, nearest) = (i, far);
        return nearest < half * half * 0.8f ? levels[best] : null;
    }

    /// <summary>What it does to the ground from one corner to the other. Now tells how high the ground is without it, and the water there.</summary>
    public IEnumerable<GroundPoint> Within((int X, int Z) low, (int X, int Z) high, Func<int, int, (float Ground, (float Level, ushort Flow) Water)> now)
    {
        // For every grid point the nearest place on the line, as a distance and a position along it.
        int x0 = low.X, z0 = low.Z, x1 = high.X, z1 = high.Z;
        int wide = x1 - x0 + 1;
        var near = new (float Square, float Along)[wide * (z1 - z0 + 1)];
        Array.Fill(near, (float.MaxValue, 0));
        for (int s = 0; s < last; s++)
        {
            Vector2 a = path[s], along = path[s + 1] - a;
            if (a.X < x0 - reach || a.Y < z0 - reach || a.X > x1 + reach || a.Y > z1 + reach) continue;
            for (int z = Math.Max((int)MathF.Floor(a.Y - reach), z0); z <= Math.Min((int)(a.Y + reach) + 1, z1); z++)
                for (int x = Math.Max((int)MathF.Floor(a.X - reach), x0); x <= Math.Min((int)(a.X + reach) + 1, x1); x++)
                {
                    var p = new Vector2(x, z) - a;
                    float t = Math.Clamp(Vector2.Dot(p, along) / along.LengthSquared(), 0, 1);
                    float square = (p - along * t).LengthSquared();
                    ref var best = ref near[(z - z0) * wide + x - x0];
                    if (square < best.Square) best = (square, s + t);
                }
        }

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
                // The same water has to pass everywhere: it is faster where the bed is narrow.
                float speed = Mix(speeds) * Math.Clamp(half * 0.95f / MathF.Max(size, 0.1f), 0.75f, 1.4f) * MathF.Max(1 - Mix(away) / (width * 2.5f), 0);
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
                // Inside a bend gravel is left behind, outside the bank is steep.
                Vector2 way = path[i + 1] - path[i], off = new Vector2(x, z) - path[i];
                float inside = Mix(bends) * MathF.Sign(way.X * off.Y - way.Y * off.X);
                var (ground, water) = now(x, z);
                yield return WaterShaper.Shape(ground, water, x, z, beyond, level, deep, size, flow, bed, keep: true, wall, inside);
            }
    }

    private static float Sum(ReadOnlySpan<float> values)
    {
        float sum = 0;
        foreach (float v in values) sum += v;
        return sum;
    }

    /// <summary>The surface along the line, never rising, and which points already are under water.</summary>
    private static (float[] Levels, bool[] Wet) Levels(Func<float, float, float> height, Func<float, float, float?> visible, Vector2[] path, float half)
    {
        int count = path.Length;
        var levels = new float[count];
        var wet = new bool[count];
        for (int i = 0; i < count; i++)
        {
            if (visible(path[i].X, path[i].Y) is { } own) { (levels[i], wet[i]) = (own, true); continue; }
            var along = Vector2.Normalize(path[Math.Min(i + 1, count - 1)] - path[Math.Max(i - 1, 0)]);
            var side = new Vector2(-along.Y, along.X) * half;
            float Ground(Vector2 p) => height(p.X, p.Y);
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
}
