using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.Charts;

/// <summary>What is around the land on a chart: a compass, a scale and burnt edges, or a grid with numbers and heights.</summary>
public sealed partial class Chart
{
    private void Ruler(Vector2 at, string name, float most)
    {
        // The longest round number that fits.
        float meters = new[] { 5f, 10, 20, 50, 100, 200, 500, 1000, 2000 }.Last(m => m / land.Meters < most * unit || m == 5), long_ = meters / land.Meters;
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = at + new Vector2(long_ * i / 4, 0), b = at + new Vector2(long_ * (i + 1) / 4, 0), high = new(0, 4 * unit);
            pen.Fill([a, b, b + high, a + high], i % 2 == 0 ? Ink : Paper, 0.9f);
            foreach (var (p, q) in (ReadOnlySpan<(Vector2, Vector2)>)[(a, b), (b, b + high), (b + high, a + high), (a + high, a)]) pen.Line(p, q, unit, unit, Ink, 0.9f);
        }
        Letters.Write(pen, Letters.Lay($"{meters:0} {name}", at + new Vector2(long_ / 2, -5 * unit), 10 * unit), 1.2f * unit, Ink, Paper, 0.5f);
    }

    private Vector2 compass, ruler;

    /// <summary>The compass goes to the corner where it covers the least, and the scale to the one below or above.</summary>
    private void ChooseCorner()
    {
        float edge = 118 * unit;
        Vector2[] corners = [new(pen.Width - edge, edge), new(edge, edge), new(pen.Width - edge, pen.Height - edge), new(edge, pen.Height - edge)];
        float Full(Vector2 at)
        {
            float sum = 0;
            for (int i = 0; i < 400; i++)
            {
                var p = at + new Vector2(i % 20 - 9.5f, i / 20 - 9.5f) * 7 * unit;
                sum += (land.At(land.Wet, p) > -0.2f ? 1 : 0) + (Kept(p, 0) ? 1 : 0) + (land.Things.Any(t => t.Model.EndsWith("-roof") && Vector2.Distance(land.Pixel(new(t.X, t.Z)), p) < 20 * unit) ? 1 : 0);
            }
            return sum;
        }
        compass = corners.MinBy(Full);
        ruler = new(compass.X - 45 * unit, compass.Y < pen.Height / 2f ? pen.Height - 66 * unit : 74 * unit);
        kept.Add((compass - new Vector2(62, 66) * unit, compass + new Vector2(62, 66) * unit));
        kept.Add((ruler - new Vector2(4, 18) * unit, ruler + new Vector2(100, 6) * unit));
    }

    private void Corner()
    {
        symbols.Compass(compass, 44);
        Ruler(ruler, "paces", 100);
    }

    /// <summary>Age: folds, a dark rim, and an edge that is torn.</summary>
    private void Tear() => Parallel.For(0, pen.Height, y =>
    {
        for (int x = 0; x < pen.Width; x++)
        {
            float u = x / unit, v = y / unit, wide = pen.Width / unit;
            float edge = MathF.Min(MathF.Min(u, wide - u), MathF.Min(v, 1000 - v));
            ref var p = ref pen.Sheet[y * pen.Width + x];
            var color = p.AsVector3();
            foreach (float fold in (ReadOnlySpan<float>)[u - wide * 0.335f, u - wide * 0.668f, v - 500])
            {
                float off = fold + 1.5f * Noise.Gradient(new(u / 30, v / 30, 80));
                color *= 1 - 0.10f * MathF.Exp(-off * off / 3) + 0.05f * MathF.Exp(-(off - 3) * (off - 3) / 6);
            }
            if (edge < 150)
            {
                float burnt = edge - 34 * Cloud(u / 75, v / 75, 90), rough = 9 + 9 * Cloud(u / 34, v / 34, 95) + 3.5f * Noise.Gradient(new(u / 4, v / 4, 97));
                // Now and then a tear goes further in.
                float tear = Noise.Gradient(new(u / 26, v / 26, 99));
                rough += 26 * Terrain.Smooth(0.42f, 0.62f, tear);
                color = Vector3.Lerp(color, new(0.50f, 0.33f, 0.17f), 0.62f * Terrain.Smooth(75, 0, burnt));
                color = Vector3.Lerp(color, new(0.16f, 0.09f, 0.05f), 0.85f * Terrain.Smooth(17, 0, edge - rough));
                p = new(color, Math.Clamp((edge - rough) * unit * 0.7f + 0.5f, 0, 1));
            }
            else p = new(color, 1);
        }
    });

    /// <summary>The distance between two lines of the grid: a round number, or the 64 m of a chunk.</summary>
    private float Step => land.Area.High switch { < 90 => 8, < 180 => 16, < 700 => 64, < 1500 => 128, _ => 256 };

    private void Grid()
    {
        for (float x = MathF.Ceiling(land.Area.Corner.X / Step) * Step; x < land.Area.Corner.X + land.Area.Wide; x += Step)
            pen.Line(new(land.Pixel(new(x, 0)).X, 0), new(land.Pixel(new(x, 0)).X, pen.Height), unit, unit, x == 0 ? Red : Blue, x == 0 ? 0.55f : 0.28f);
        for (float z = MathF.Ceiling(land.Area.Corner.Y / Step) * Step; z < land.Area.Corner.Y + land.Area.High; z += Step)
            pen.Line(new(0, land.Pixel(new(0, z)).Y), new(pen.Width, land.Pixel(new(0, z)).Y), unit, unit, z == 0 ? Red : Blue, z == 0 ? 0.55f : 0.28f);
    }

    /// <summary>Lines of the same height, every fifth one stronger and with its number in meters.</summary>
    private void Heights()
    {
        float step = land.Area.High switch { < 180 => 1, < 700 => 2, < 1500 => 5, _ => 10 };
        var brown = new Vector3(0.52f, 0.36f, 0.22f);
        Parallel.For(0, pen.Height, y =>
        {
            for (int x = 0; x < pen.Width; x++)
            {
                if (land.At(land.Wet, x, y) > 0) continue;
                float level = MathF.Round(land.At(land.Ground, x, y) / step);
                bool strong = (int)level % 5 == 0;
                float line = Edge(land.Ground, level * step, x, y, strong ? 1.3f : 0.7f);
                if (line > 0) pen.Dab(x, y, brown, line * (strong ? 0.8f : 0.42f));
            }
        });
        var written = new List<Vector2>();
        Everywhere(125, 31, (at, _) =>
        {
            // Slides to the nearest strong line.
            float level = MathF.Round(land.At(land.Ground, at) / step / 5) * step * 5;
            for (int i = 0; i < 40; i++)
            {
                var slope = land.Slope(land.Ground, at.X, at.Y);
                float gap = level - land.At(land.Ground, at);
                if (slope.LengthSquared() < 1e-9f) return;
                var way = slope * gap / slope.LengthSquared();
                at += way * MathF.Min(1, 4 * unit / MathF.Max(way.Length(), 1e-3f));
            }
            if (MathF.Abs(land.At(land.Ground, at) - level) > step / 4 || land.At(land.Wet, at) > -0.2f || written.Exists(w => Vector2.Distance(w, at) < 80 * unit) || Kept(at, 8)) return;
            written.Add(at);
            Letters.Write(pen, Letters.Lay($"{level + 0f:0}", at + new Vector2(0, 4 * unit), 8.5f * unit), 1.05f * unit, brown * 0.8f, new(0.95f, 0.92f, 0.83f));
        });
    }

    /// <summary>Arrows along streams, longer where the water is faster. And spots with a name, when they are far enough apart.</summary>
    private void Streams()
    {
        Everywhere(26, 41, (at, _) =>
        {
            var p = land.World(at);
            if (land.At(land.Depth, at) < 0.05f || land.Terrain.WaterAt(p.X, p.Y) is not { } water || water.Flow.Length() is not (> 0.15f and var speed)) return;
            Vector2 way = water.Flow / speed * Math.Clamp(6 + 7 * speed, 8, 20) * unit, side = new Vector2(-way.Y, way.X) * 0.22f;
            pen.Line(at - way / 2, at + way / 2, 1.4f * unit, 1.4f * unit, Blue, 0.9f);
            pen.Line(at + way / 2, at + way * 0.1f + side, 1.4f * unit, 1.2f * unit, Blue, 0.9f);
            pen.Line(at + way / 2, at + way * 0.1f - side, 1.4f * unit, 1.2f * unit, Blue, 0.9f);
        });
        if (land.Area.High > 110) return;
        var written = new List<(Vector2 Low, Vector2 High)>();
        foreach (var (name, place) in land.Places)
        {
            var at = land.Pixel(new(place.X, place.Z));
            float turn = place.Turn * MathF.PI / 180;
            symbols.Ring(at, 2.4f, 1.2f);
            pen.Line(at, at + new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * 9 * unit, 1.2f * unit, 1.2f * unit, Red);
            // Above the spot, below it, or not at all.
            foreach (float side in (ReadOnlySpan<float>)[-5, 13])
            {
                var strokes = Letters.Lay(name, at + new Vector2(0, side * unit), 8 * unit);
                var all = strokes.SelectMany(p => p).ToList();
                if (all.Count == 0) break;
                var (low, high) = (all.Aggregate(Vector2.Min) - new Vector2(2 * unit), all.Aggregate(Vector2.Max) + new Vector2(2 * unit));
                if (written.Exists(w => low.X < w.High.X && high.X > w.Low.X && low.Y < w.High.Y && high.Y > w.Low.Y)) continue;
                written.Add((low, high));
                Letters.Write(pen, strokes, unit, Red, new(0.95f, 0.92f, 0.83f));
                break;
            }
        }
    }

    /// <summary>The numbers of the grid along two sides, and a scale.</summary>
    private void Margins()
    {
        var paper = new Vector3(0.95f, 0.92f, 0.83f);
        for (float x = MathF.Ceiling((land.Area.Corner.X + 40 * unit * land.Meters) / Step) * Step; x < land.Area.Corner.X + land.Area.Wide; x += Step)
            Letters.Write(pen, Letters.Lay($"{x:0}", new(land.Pixel(new(x, 0)).X, 15 * unit), 9.5f * unit), 1.2f * unit, Blue, paper, 0.9f);
        for (float z = MathF.Ceiling((land.Area.Corner.Y + 30 * unit * land.Meters) / Step) * Step; z < land.Area.Corner.Y + land.Area.High; z += Step)
            Letters.Write(pen, Letters.Lay($"{z:0}", new(17 * unit, land.Pixel(new(0, z)).Y + 5 * unit), 9.5f * unit), 1.2f * unit, Blue, paper, 0.9f);
        Ruler(new(pen.Width - 170 * unit, pen.Height - 26 * unit), "m", 140);
    }
}
