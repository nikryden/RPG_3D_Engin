using System.Numerics;

namespace Axiom.Core.World.Lands;

/// <summary>Ground that was leveled before something was built on it. It is as high as the land there is on average, and goes over into it within a few meters.</summary>
internal sealed class Plots
{
    private const float Cell = 32, Edge = 4;

    private readonly record struct Level(Vector2 At, Vector2 Half, Vector2 Ahead, float Height)
    {
        /// <summary>How far a place is outside of the rectangle.</summary>
        public float Distance(Vector2 p)
        {
            var d = p - At;
            var own = new Vector2(MathF.Abs(d.X * Ahead.Y - d.Y * Ahead.X), MathF.Abs(Vector2.Dot(d, Ahead)));
            return Vector2.Max(own - Half, Vector2.Zero).Length();
        }
    }

    private readonly Dictionary<(int, int), List<Level>> near = [];

    public Plots(IEnumerable<PlotPlan> plans, Func<float, float, float> land)
    {
        foreach (var (at, size, turn) in plans)
        {
            var (sin, cos) = MathF.SinCos(turn * MathF.PI / 180);
            Vector2 ahead = new(sin, cos), side = new(cos, -sin);
            float sum = 0;
            for (int i = 0; i < 25; i++)
            {
                var p = at + side * size.X * ((i % 5 - 2) / 4f) + ahead * size.Y * ((i / 5 - 2) / 4f);
                sum += land(p.X, p.Y);
            }
            var level = new Level(at, size / 2, ahead, sum / 25);
            float reach = size.Length() / 2 + Edge;
            var (low, high) = (Of(at - new Vector2(reach)), Of(at + new Vector2(reach)));
            for (int z = low.Z; z <= high.Z; z++)
                for (int x = low.X; x <= high.X; x++)
                    (near.TryGetValue((x, z), out var list) ? list : near[(x, z)] = []).Add(level);
        }
    }

    private static (int X, int Z) Of(Vector2 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell));

    /// <summary>The ground with its plots. Where two meet, each counts the more the closer it is.</summary>
    public float On(float x, float z, float height)
    {
        var p = new Vector2(x, z);
        if (near.Count == 0 || !near.TryGetValue(Of(p), out var list)) return height;
        float sum = height, total = 1;
        foreach (var plot in list)
        {
            float there = 1 - Terrain.Smooth(0, Edge, plot.Distance(p));
            if (there <= 0) continue;
            float weight = there / (1.0001f - there);
            (sum, total) = (sum + weight * plot.Height, total + weight);
        }
        return sum / total;
    }
}
