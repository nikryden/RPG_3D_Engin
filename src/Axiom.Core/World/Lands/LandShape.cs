using System.Numerics;

namespace Axiom.Core.World.Lands;

/// <summary>
/// The ground of a planned land as a formula. The large shapes are worked out once on a coarse grid: how high the land must
/// be to carry its rivers and lakes, the mountains, and where forests grow. Hills, ridges and ragged edges are added at the place itself.
/// </summary>
public sealed class LandShape
{
    private const int Cell = 16;
    private const float Around = 420;

    private readonly Func<float, float, float> old;
    private readonly int across, down;
    private readonly Vector2 corner;
    /// <summary>The land without small hills, how much of that is mountain, and how much room there is for hills.</summary>
    private readonly float[] land, peak, rough, wood, needles;
    internal readonly List<(WaterPlan Plan, Outline Shore)> Waters = [];
    internal readonly List<RiverCourse> Rivers = [];
    internal readonly List<(RoadPlan Plan, Outline Line)> Roads = [];
    internal readonly List<Outline> Fields = [];
    internal readonly List<(Paint Kind, Outline Edge)> Yards = [];

    private readonly Plots? plots;

    public LandPlan Plan { get; }

    /// <summary>Old is the height of the endless hills, which stay where the plan says so.</summary>
    internal LandShape(LandPlan plan, Func<float, float, float> old)
    {
        (Plan, this.old) = (plan, old);
        foreach (var w in plan.Waters) Waters.Add((w, new(w.Shore, true)));
        foreach (var r in plan.Roads) Roads.Add((r, new(r.Line, false, 5)));
        foreach (var f in plan.Fields) Fields.Add(new(f.Edge, true));
        foreach (var y in plan.Yards) Yards.Add((y.Kind, new(y.Edge, true)));
        corner = plan.Sheet.Low - new Vector2(Around);
        var size = plan.Sheet.High - plan.Sheet.Low + new Vector2(2 * Around);
        (across, down) = ((int)(size.X / Cell) + 4, (int)(size.Y / Cell) + 4);
        (land, peak, rough, wood, needles) = (new float[across * down], new float[across * down], new float[across * down], new float[across * down], new float[across * down]);
        Fill();
        foreach (var r in plan.Rivers)
            if (RiverCourse.Along(new Outline(r.Line, false, 5).Points, r.Width, r.Depth, Height, WaterLevel) is { } course) Rivers.Add(course);
        plots = new(plan.Plots, Height);
    }

    /// <summary>How far a place is from a shore: that of the water itself or of an island. In the water it is negative.</summary>
    internal float FromShore(Outline shore, Vector2 p)
    {
        float far = shore.Distance(p);
        if (far < 0) foreach (var (at, radius) in Plan.Islands) far = MathF.Max(far, radius - Vector2.Distance(at, p));
        return far;
    }

    /// <summary>The level of lakes, seas and the rivers known so far, where there is water.</summary>
    private float? WaterLevel(float x, float z)
    {
        foreach (var (plan, shore) in Waters)
            if (shore.Near(new(x, z), 20) && FromShore(shore, new(x, z)) + Ragged(x, z) < -1) return plan.Level;
        foreach (var river in Rivers)
            if (river.LevelAt(x, z) is { } level) return level;
        return null;
    }

    /// <summary>Bays and headlands: how far a shore is moved at a place.</summary>
    internal static float Ragged(float x, float z) =>
        16 * Noise.Gradient(new(x / 71, 5.5f, z / 71)) + 9 * Noise.Gradient(new(x / 23, 15.5f, z / 23)) + 3 * Noise.Gradient(new(x / 8, 25.5f, z / 8));

    private void Fill()
    {
        // What the land has to fit to: the levels of water, and the old hills.
        var posts = new List<(Vector2 At, float Height)>();
        var lines = new List<Outline>();
        foreach (var (plan, shore) in Waters)
            foreach (var p in new Outline(plan.Shore, true, 60).Points) posts.Add((p, plan.Level + 0.8f));
        foreach (var plan in Plan.Rivers)
        {
            var line = new Outline(plan.Line, false, 30);
            float? At(Vector2 p) => Waters.Where(w => w.Shore.Distance(p) < 5).Select(w => (float?)w.Plan.Level).FirstOrDefault()
                ?? posts.Where(q => Vector2.Distance(q.At, p) < 45).OrderBy(q => Vector2.Distance(q.At, p)).Select(q => (float?)q.Height - 0.8f).FirstOrDefault();
            float mouth = At(plan.Line[^1]) ?? 0, source = At(plan.Line[0]) ?? mouth + plan.Rise;
            int n = line.Points.Count;
            var own = new List<(Vector2, float)>();
            for (int i = 0; i < n; i++)
            {
                // A stream from the mountains falls fast at first.
                float t = i / (float)(n - 1), left = At(plan.Line[0]) is null ? (1 - t) * (1 - t) : 1 - t;
                if (!Waters.Any(w => w.Shore.Distance(line.Points[i]) < 0)) own.Add((line.Points[i], mouth + (source - mouth) * left + 1));
            }
            posts.AddRange(own);
            lines.Add(line);
        }
        var (middle, radius) = Plan.Old;
        for (int k = 0; radius > 0 && k < 72; k++)
        {
            var p = middle + new Vector2(MathF.Cos(k * 2.4f), MathF.Sin(k * 2.4f)) * radius * MathF.Sqrt((k + 1) / 72f);
            posts.Add((p, old(p.X, p.Y)));
        }

        Parallel.For(0, down, j =>
        {
            for (int i = 0; i < across; i++)
            {
                var p = corner + new Vector2(i - 1, j - 1) * Cell;
                float sum = 0, total = 1e-9f;
                foreach (var (at, high) in posts)
                {
                    float weight = 1 / (Vector2.DistanceSquared(at, p) + 300);
                    weight *= weight;
                    (sum, total) = (sum + weight * high, total + weight);
                }
                float height = sum / total, water = 900;
                float? bottom = null;
                foreach (var (plan, shore) in Waters)
                {
                    float far = FromShore(shore, p);
                    water = MathF.Min(water, far);
                    if (far < 0) bottom = MathF.Min(bottom ?? 0, plan.Level - 0.5f - (plan.Depth + 1) * Terrain.Smooth(0, plan.Sea ? 90 : 45, -far));
                }
                foreach (var line in lines) water = MathF.Min(water, line.Distance(p));
                float dry = MathF.Max(water, 0);
                float mountain = 0, cube = 0;
                foreach (var (at, high, wide) in Plan.Peaks)
                {
                    float t = 1 - Vector2.Distance(at, p) / wide;
                    if (t > 0) cube += MathF.Pow(high * MathF.Pow(t, 1.25f), 3);
                }
                // Neighbors join in a ridge, but water keeps its valley.
                if (cube > 0) mountain = MathF.Cbrt(cube) * Terrain.Smooth(14, 120, dry);
                float room = Terrain.Smooth(10, 170, dry), at0 = height + 9 * (1 - MathF.Exp(-dry / 260)), level = 1;
                foreach (var (at, wide, lift) in Plan.Sites)
                {
                    float inside = 1 - Terrain.Smooth(wide * 0.75f, wide * 1.5f, Vector2.Distance(at, p));
                    room *= 1 - 0.93f * inside;
                    level *= 1 - 0.92f * inside;
                    at0 += lift * (1 - Terrain.Smooth(wide * 0.55f, wide * 1.15f, Vector2.Distance(at, p)));
                }
                // Villages lie at the foot of a mountain, and not on its slope.
                mountain *= level;
                at0 += mountain;
                int k = j * across + i;
                (land[k], peak[k], rough[k]) = (bottom ?? at0, bottom is null ? mountain : 0, bottom is null ? room : 0);
                // Forests have bays and tongues, and end below the tops of mountains.
                float wander = 45 * Noise.Gradient(new(p.X / 130, 35.5f, p.Y / 130)) + 28 * Noise.Gradient(new(p.X / 52, 45.5f, p.Y / 52));
                float bare = Terrain.Smooth(30, 62, mountain + 0.5f * wander);
                foreach (var plan in woods)
                {
                    float inside = (1 - Terrain.Smooth(-30, 25, plan.Edge.Distance(p) + 1.4f * wander)) * (1 - bare);
                    if (inside <= 0) continue;
                    if (inside * plan.Plan.Thick > wood[k]) needles[k] = plan.Plan.Needles;
                    wood[k] = MathF.Max(wood[k], inside * plan.Plan.Thick);
                }
            }
        });
    }

    private List<(WoodPlan Plan, Outline Edge)> woods => field ??= [.. Plan.Woods.Select(w => (w, new Outline(w.Edge, true, 25)))];

    /// <summary>How much the endless hills count at a place, 0 to 1.</summary>
    private float OldAt(float x, float z) => Plan.Old.Radius <= 0 ? 0
        : 1 - Terrain.Smooth(Plan.Old.Radius * 0.72f, Plan.Old.Radius * 1.25f, Vector2.Distance(Plan.Old.At, new(x, z)));

    public float Height(float x, float z)
    {
        float before = OldAt(x, z);
        if (before >= 1) return old(x, z);
        var mix = new Mix(this, x, z);
        float height = mix.Of(land), room = mix.Of(rough), high = mix.Of(peak);
        if (room > 0.001f)
            height += room * (7 * Layers(x / 160, 3.3f, z / 160, 3) + 1.2f * Noise.Gradient(new(x / 21, 7.7f, z / 21)));
        if (high > 0.5f)
        {
            // Rocky ridges run down from the peaks.
            float a = Noise.Gradient(new(x / 74, 11.3f, z / 74)), b = Noise.Gradient(new(x / 31, 13.3f, z / 31)), c = Noise.Gradient(new(x / 12, 17.3f, z / 12));
            float ridge = 1 - 2.2f * MathF.Sqrt(a * a + 0.003f), small = 1 - 2.2f * MathF.Sqrt(b * b + 0.004f);
            height += MathF.Min(high, 60) * (0.38f * (ridge - 0.55f) + 0.16f * (small - 0.5f) * MathF.Max(ridge, 0) + 0.035f * c);
        }
        if (before > 0) height = float.Lerp(height, old(x, z), before);
        return plots?.On(x, z, height) ?? height;
    }

    private static float Layers(float x, float y, float z, int count)
    {
        float sum = 0, size = 1;
        for (int i = 0; i < count; i++, x *= 2.07f, z *= 2.07f, size *= 0.45f) sum += size * Noise.Gradient(new(x, y + i * 5.1f, z));
        return sum;
    }

    /// <summary>How thick the forest is, 0 to 1, how many of its trees are pines, and how much the old woods count.</summary>
    internal (float Thick, float Needles, float Old) WoodAt(float x, float z)
    {
        var mix = new Mix(this, x, z);
        // Around the old village nothing changes, but its woods go over into those of the plan.
        float before = Plan.Old.Radius <= 0 ? 0 : 1 - Terrain.Smooth(Plan.Old.Radius * 0.3f, Plan.Old.Radius * 0.62f, Vector2.Distance(Plan.Old.At, new(x, z)));
        return (mix.Of(wood), mix.Of(needles), before);
    }

    /// <summary>True if a stone of this size would lie on a road or beside a bridge, which is wider.</summary>
    internal bool IsInTheWay(float x, float z, float size)
    {
        var p = new Vector2(x, z);
        foreach (var (plan, line) in Roads) if (line.Near(p, 9) && line.Distance(p) < plan.Width / 2 + 2.6f + size) return true;
        return false;
    }

    /// <summary>True where people keep the ground free of trees: on roads, on fields and in villages.</summary>
    internal bool IsKept(float x, float z)
    {
        var p = new Vector2(x, z);
        foreach (var site in Plan.Sites) if (Vector2.DistanceSquared(site.At, p) < site.Radius * site.Radius) return true;
        foreach (var (plan, line) in Roads) if (line.Near(p, 9) && line.Distance(p) < plan.Width / 2 + 2.2f) return true;
        foreach (var field in Fields) if (field.Near(p, 6) && field.Distance(p) < 5) return true;
        foreach (var (_, yard) in Yards) if (yard.Near(p, 4) && yard.Distance(p) < 3) return true;
        return false;
    }

    /// <summary>How far a place is up a mountain, in meters.</summary>
    public float PeakAt(float x, float z) => new Mix(this, x, z).Of(peak);

    /// <summary>Reads the coarse grid smoothly, without corners at its cells. Outside it goes on as at the edge.</summary>
    private readonly struct Mix
    {
        private readonly int i0, j0, side, rows;
        private readonly Vector4 a, b;

        public Mix(LandShape shape, float x, float z)
        {
            (side, rows) = (shape.across, shape.down);
            float u = Math.Clamp((x - shape.corner.X) / Cell + 1, 1, side - 2.01f), v = Math.Clamp((z - shape.corner.Y) / Cell + 1, 1, rows - 2.01f);
            (i0, j0) = ((int)u, (int)v);
            (a, b) = (Spline(u - i0), Spline(v - j0));
        }

        private static Vector4 Spline(float t)
        {
            float s = 1 - t;
            return new Vector4(s * s * s, 3 * t * t * t - 6 * t * t + 4, 3 * s * s * s - 6 * s * s + 4, t * t * t) / 6;
        }

        public float Of(float[] values)
        {
            int at = (j0 - 1) * side + i0 - 1;
            return b.X * Vector4.Dot(a, new(values.AsSpan(at, 4))) + b.Y * Vector4.Dot(a, new(values.AsSpan(at + side, 4)))
                + b.Z * Vector4.Dot(a, new(values.AsSpan(at + 2 * side, 4))) + b.W * Vector4.Dot(a, new(values.AsSpan(at + 3 * side, 4)));
        }
    }
}
