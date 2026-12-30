using System.Numerics;

namespace Axiom.Core.World;

/// <summary>One meter or so of a waterfall: where it lands, how far it fell, and which way it came.</summary>
public readonly record struct Waterfall(Vector3 Foot, float Height, Vector2 Way);

/// <summary>Rivers do not slide down a steep hill. They gather behind a ledge, fall, and gather again.</summary>
public static class Waterfalls
{
    /// <summary>Where a river loses this much height per meter it starts to fall, and it goes on until the land is calmer.</summary>
    private const float Steep = 0.30f, Calm = 0.20f;
    /// <summary>Between two grid points, in meters. More than any stream that only runs fast.</summary>
    internal const float Drop = 0.7f;

    /// <summary>
    /// Turns the steep parts of a river into calm stretches with falls between them. Levels are the surface, one per
    /// meter, never rising. Returns how far the water falls between each point and the next.
    /// </summary>
    internal static float[] Carve(float[] levels, bool[] wet, Vector2[] path)
    {
        int last = levels.Length - 1;
        var slope = (float[])levels.Clone();
        var drops = new float[levels.Length];
        float Steepness(int i)
        {
            int a = Math.Max(i - 4, 0), b = Math.Min(i + 4, last);
            return (slope[a] - slope[b]) / (b - a);
        }

        void Stairs(int from, int to)
        {
            float now = slope[from];
            for (int at = from; at < to;)
            {
                float left = now - slope[to];
                if (left < 0.8f)
                {
                    for (int k = at; k <= to; k++) levels[k] = float.Lerp(now, slope[to], (k - at) / (float)(to - at));
                    return;
                }
                // Steeper land has higher falls, and no two are the same.
                var place = path[at];
                float Dice(float y) => Math.Clamp(0.5f + 0.9f * Noise.Gradient(new(place.X / 3.1f, y, place.Y / 3.1f)), 0, 1);
                float steepest = 0;
                for (int k = at; k <= Math.Min(at + 10, to); k++) steepest = MathF.Max(steepest, Steepness(k));
                float height = steepest * (4 + 11 * Dice(21.5f));
                height = MathF.Min(Math.Clamp(height, 1.2f, 18), left);
                if (left - height < 1) height = left;
                int next = at + 1;
                while (next < to && (slope[next] > now - height || next < at + 6)) next++;
                height = MathF.Max(height, now - slope[next]);
                // The ledge sticks out of the hill a little, but most of the pool below is cut into it.
                int lip = Math.Min(at + Math.Max((int)((next - at) * 0.35f), 1), next - 1);
                // Behind some ledges the water stands almost still, others are reached through rapids.
                float rapid = 0.02f + 0.30f * MathF.Max(Dice(33.5f) - 0.35f, 0);
                for (int k = at; k <= lip; k++) levels[k] = now - rapid * (k - at);
                now -= height;
                rapid = MathF.Min(rapid, height * 0.4f / (next - lip));
                for (int k = lip + 1; k <= next; k++) levels[k] = now + rapid * (next - k);
                drops[lip] = levels[lip] - levels[lip + 1];
                at = next;
            }
        }

        for (int i = 0; i < last; i++)
        {
            if (wet[i] || Steepness(i) < Steep) continue;
            int end = i;
            while (end < last && !wet[end] && Steepness(end) >= Calm) end++;
            if (slope[i] - slope[end] >= 1.4f) Stairs(i, end);
            i = end;
        }
        return drops;
    }

    /// <summary>The falls that land between two corners, both included.</summary>
    public static List<Waterfall> Between(Terrain terrain, int x0, int z0, int x1, int z1)
    {
        var found = new List<Waterfall>();
        float? Level(int x, int z) => terrain.Edits.WaterAt(x, z).Level is not 0 and var l && l > terrain.Height(x, z) - 0.05f ? l : null;
        // The neighbor with the largest step up (1) or down (-1).
        (int X, int Z, float Step) Next(int x, int z, float level, int sign)
        {
            (int X, int Z, float Step) best = (x, z, 0);
            foreach (var (dx, dz) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
                if (terrain.Edits.WaterAt(x + dx, z + dz).Level is not 0 and var raw && (raw - level) * sign > Drop
                    && Level(x + dx, z + dz) is { } own && (own - level) * sign > best.Step) best = (x + dx, z + dz, (own - level) * sign);
            return best;
        }
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (terrain.Edits.WaterAt(x, z).Level is 0 || Level(x, z) is not { } foot) continue;
                if (Next(x, z, foot, 1).Step == 0 || Next(x, z, foot, -1).Step > 0) continue;
                var (topX, topZ, top) = (x, z, foot);
                for (int i = 0; i < 12 && Next(topX, topZ, top, 1) is { Step: > 0 } up; i++) (topX, topZ, top) = (up.X, up.Z, top + up.Step);
                found.Add(new(new(x, foot, z), top - foot, Vector2.Normalize(new(x - topX, z - topZ))));
            }
        return found;
    }

    /// <summary>How loud falls are at a place, from 0 to 1.</summary>
    public static float Roar(IEnumerable<Waterfall> falls, Vector3 ear)
    {
        float sum = 0;
        foreach (var fall in falls) sum += fall.Height / (1 + Vector3.DistanceSquared(ear, fall.Foot) / 40);
        return 1 - MathF.Exp(-sum * 0.2f);
    }
}
