using System.Numerics;

namespace Axiom.Core.World.Lands;

/// <summary>
/// Makes the ground tiles of a planned land when somebody comes near: beds and shores of water, roads and fields. They are the
/// same every time, so they are not saved, and what is changed by hand goes on top.
/// </summary>
internal sealed class LandTiles(LandShape shape)
{
    private const int Side = GroundTile.Side;
    private const float Reach = WaterShaper.Reach, Moved = 26; // no shore is moved further by the bays

    private readonly Dictionary<float, GroundTile> open = [];

    /// <summary>One tile, or null when nothing was planned there.</summary>
    public GroundTile? Make((int X, int Z) key)
    {
        int x0 = key.X * Side, z0 = key.Z * Side;
        var middle = new Vector2(x0 + Side / 2f, z0 + Side / 2f);
        const float corner = Side * 0.7072f;
        GroundTile? tile = null;
        float[]? ground = null;
        float Ground(int i) => (ground ??= Natural(x0, z0))[i] + (tile?.Height[i] ?? 0);

        foreach (var (plan, shore) in shape.Waters)
        {
            if (!shore.Near(middle, corner + Reach + Moved)) continue;
            float far = shape.FromShore(shore, middle), half = plan.Sea ? 90 : 45;
            if (far > corner + Reach + Moved) continue;
            if (plan.Sea && far < -(corner + half + Moved)) return Open(plan.Level);
            tile ??= new();
            for (int i = 0; i < Side * Side; i++)
            {
                int x = x0 + i % Side, z = z0 + i / Side;
                float beyond = shape.FromShore(shore, new(x, z)) + LandShape.Ragged(x, z);
                if (beyond > Reach) continue;
                bool sandy = Noise.Gradient(new(x / 31f, 2.5f, z / 31f)) > (plan.Sea ? -0.35f : -0.12f);
                Put(tile, i, WaterShaper.Shape(Ground(i), (tile.Water[i], tile.Flow[i]), x, z, beyond, plan.Level, plan.Depth, half, Vector2.Zero, sandy ? Paint.Sand : Paint.Earth, keep: true));
            }
        }
        foreach (var river in shape.Rivers)
        {
            if (river.Low.X > x0 + Side || river.Low.Z > z0 + Side || river.High.X < x0 || river.High.Z < z0) continue;
            foreach (var p in river.Within((x0, z0), (x0 + Side - 1, z0 + Side - 1), (x, z) =>
            {
                int i = (z - z0) * Side + x - x0;
                return (Ground(i), tile is null ? default : (tile.Water[i], tile.Flow[i]));
            })) Put(tile ??= new(), (p.Z - z0) * Side + p.X - x0, p);
        }
        foreach (var field in shape.Fields)
            if (field.Near(middle, corner))
                Each((x, z, i) => PaintOver(tile ??= new(), i, Paint.Field, 1 - Terrain.Smooth(-1.5f, 0.5f, field.Distance(new(x, z)) + 0.8f * Noise.Gradient(new(x / 5f, 61.5f, z / 5f)))));
        foreach (var (kind, yard) in shape.Yards)
            if (yard.Near(middle, corner))
                Each((x, z, i) =>
                {
                    float worn = 1 - Terrain.Smooth(-0.9f, 0.7f, yard.Distance(new(x, z)) + 0.9f * Noise.Gradient(new(x / 4f, 67.5f, z / 4f)));
                    if (kind != Paint.Cobble) worn *= 0.92f + 0.45f * Noise.Gradient(new(x / 5f, 69.5f, z / 5f));
                    PaintOver(tile ??= new(), i, kind, worn);
                });
        foreach (var (plan, line) in shape.Roads)
        {
            if (!line.Near(middle, corner + plan.Width) || line.Distance(middle) > corner + plan.Width) continue;
            Each((x, z, i) =>
            {
                float far = line.Distance(new(x, z)) + 1.1f * Noise.Gradient(new(x / 7f, 63.5f, z / 7f));
                if (far > plan.Width / 2 + 1 || tile is not null && tile.Water[i] != 0 && tile.Water[i] > Ground(i)) return;
                // Grass grows back here and there, most of all between the wheels.
                float worn = 1 - Terrain.Smooth(plan.Width / 2 - 0.7f, plan.Width / 2 + 0.7f, far);
                if (!plan.Cobble) worn *= 0.86f + 0.5f * Noise.Gradient(new(x / 4f, 65.5f, z / 4f));
                PaintOver(tile ??= new(), i, plan.Cobble ? Paint.Cobble : Paint.Earth, worn);
            });
        }
        return tile is { IsEmpty: false } ? tile : null;

        void Each(Action<int, int, int> work)
        {
            for (int i = 0; i < Side * Side; i++) work(x0 + i % Side, z0 + i / Side, i);
        }
    }

    /// <summary>Far out at sea every tile is the same one.</summary>
    private GroundTile Open(float level)
    {
        lock (open)
        {
            if (open.TryGetValue(level, out var tile)) return tile;
            tile = new() { IsOpen = true };
            tile.Water.AsSpan().Fill(level);
            tile.Paint.AsSpan().Fill(255ul << (int)Paint.Sand * 8);
            return open[level] = tile;
        }
    }

    private float[] Natural(int x0, int z0)
    {
        var heights = new float[Side * Side];
        for (int i = 0; i < heights.Length; i++) heights[i] = shape.Height(x0 + i % Side, z0 + i / Side);
        return heights;
    }

    private static void Put(GroundTile tile, int i, GroundPoint p)
    {
        tile.Height[i] += p.Lift;
        (tile.Water[i], tile.Flow[i]) = (p.Water, p.Flow);
        PaintOver(tile, i, p.Paint, p.Cover / 255f);
    }

    private static void PaintOver(GroundTile tile, int i, Paint paint, float cover)
    {
        int missing = (int)(Math.Clamp(cover, 0, 1) * 255) - (int)(tile.Paint[i] >> (int)paint * 8 & 255);
        if (missing > 0) tile.Paint[i] = WorldEditor.Mix(tile.Paint[i], (int)paint, missing);
    }
}
