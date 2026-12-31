using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.World.Lands;

/// <summary>
/// The land in the distance: a few large triangles for the ground, the lakes, and the tops of forests. Everything comes
/// from the plan, so the tiles in between need not exist.
/// </summary>
public static class FarLand
{
    /// <summary>Side of a block, in chunks and in meters.</summary>
    public const int Chunks = 4, Block = Chunks * Terrain.ChunkSize;
    private const int Step = 16, Crown = 8;

    public static (Mesh Ground, Mesh? Water, Mesh? Woods) Build(LandShape land, int blockX, int blockZ)
    {
        const int n = Block / Step, side = n + 3; // one more on each side, for the slopes
        int x0 = blockX * Block, z0 = blockZ * Block;
        var heights = new float[side * side];
        for (int k = 0; k < heights.Length; k++) heights[k] = land.Height(x0 + (k % side - 1) * Step, z0 + (k / side - 1) * Step);
        var middle = new Vector2(x0 + Block / 2f, z0 + Block / 2f);
        var waters = land.Waters.Where(w => w.Shore.Near(middle, Block)).ToList();
        var fields = land.Fields.Where(f => f.Near(middle, Block * 0.75f)).ToList();
        var ground = new Grid(n);
        var water = new Grid(n);
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                int k = (j + 1) * side + i + 1;
                var p = new Vector2(x0 + i * Step, z0 + j * Step);
                float height = heights[k];
                ulong data = 0;
                foreach (var field in fields) if (field.Distance(p) < 0) data = 255ul << 56;
                foreach (var (plan, shore) in waters)
                {
                    float far = land.FromShore(shore, p);
                    if (far > 45) continue;
                    // Here the tiles would have dug the bed, so it is done roughly.
                    if (far < 0) height = MathF.Min(height, plan.Level - 0.4f - plan.Depth * Terrain.Smooth(0, 45, -far));
                    else height = MathF.Max(height, plan.Level + MathF.Min(far * 0.04f, 0.6f));
                    if (far < 10) data = 255ul << (int)Paint.Sand * 8;
                    data |= (ulong)Math.Clamp((plan.Level + 1 - height) * 127.5f, 0, 255) << 40;
                    water.Put(i, j, new(new(p.X, plan.Level, p.Y), Vector3.UnitY, 128 | 128 << 8 | (ulong)Math.Clamp((plan.Level - height) * 50, 0, 255) << 16));
                }
                var normal = Vector3.Normalize(new(heights[k - 1] - heights[k + 1], 2 * Step, heights[k - side] - heights[k + side]));
                ground.Put(i, j, new(new(p.X, height, p.Y), normal, data));
            }
        return (ground.Close(skirt: 12)!, water.Close(), Woods(land, x0, z0, Block));
    }

    /// <summary>
    /// The tops of a forest seen from far away, or null where there is none. Data holds the share of pines, a tone, and how high
    /// between the crowns it is.
    /// </summary>
    public static Mesh? Woods(LandShape land, int x0, int z0, int size)
    {
        int n = size / Crown;
        bool any = false;
        for (int k = 0; k < 25 && !any; k++) any = land.WoodAt(x0 + k % 5 * size / 4f, z0 + k / 5 * size / 4f) is var w && w.Thick * (1 - w.Old) > 0.1f;
        if (!any) return null;
        var grid = new Grid(n);
        var tops = new float[(n + 3) * (n + 3)];
        var rises = new float[tops.Length];
        for (int k = 0; k < tops.Length; k++)
        {
            float x = x0 + (k % (n + 3) - 1) * Crown, z = z0 + (k / (n + 3) - 1) * Crown;
            var (thick, _, old) = land.WoodAt(x, z);
            // Each point is a crown or a gap. The forest thins out towards its edge.
            float own = Scenery.Random((int)x, (int)z, 77), full = thick * (1 - old) * 1.35f - 0.25f - 0.35f * own;
            rises[k] = full < 0 || land.IsKept(x, z) ? -3 : 3.5f + 6 * own * MathF.Min(1, 0.5f + full);
            tops[k] = land.Height(x, z) + rises[k];
        }
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                int k = (j + 1) * (n + 3) + i + 1;
                if (rises[k] < 0 && rises[k - 1] < 0 && rises[k + 1] < 0 && rises[k - n - 3] < 0 && rises[k + n + 3] < 0
                    && rises[k - n - 4] < 0 && rises[k - n - 2] < 0 && rises[k + n + 2] < 0 && rises[k + n + 4] < 0) continue;
                float x = x0 + i * Crown, z = z0 + j * Crown;
                var normal = Vector3.Normalize(new(tops[k - 1] - tops[k + 1], 2 * Crown, tops[k - n - 3] - tops[k + n + 3]));
                ulong data = (ulong)(Math.Clamp(land.WoodAt(x, z).Needles, 0, 1) * 255) | (ulong)(Scenery.Random((int)x, (int)z, 78) * 255) << 8 | (ulong)(Math.Clamp(rises[k] / 9.5f, 0, 1) * 255) << 16;
                grid.Put(i, j, new(new(x, tops[k], z), normal, data));
            }
        return grid.Close();
    }

    /// <summary>Points of a square, some of which may be missing.</summary>
    internal sealed class Grid(int n)
    {
        private readonly Vertex[] all = new Vertex[(n + 1) * (n + 1)];
        private readonly bool[] has = new bool[(n + 1) * (n + 1)];

        public void Put(int i, int j, Vertex vertex) => (all[j * (n + 1) + i], has[j * (n + 1) + i]) = (vertex, true);

        /// <summary>Joins them where all four corners are there. The skirt hangs down along the border and hides cracks.</summary>
        public Mesh? Close(float skirt = 0)
        {
            var used = new int[all.Length];
            var points = new List<Vertex>();
            var indices = new List<uint>();
            uint Use(int k)
            {
                if (used[k] == 0) { points.Add(all[k]); used[k] = points.Count; }
                return (uint)used[k] - 1;
            }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                    if (has[a] && has[b] && has[c] && has[d]) indices.AddRange([Use(a), Use(c), Use(d), Use(a), Use(d), Use(b)]);
                }
            for (int i = 0; i < n && skirt > 0; i++)
            {
                Wall(n * (n + 1) + i, n * (n + 1) + i + 1);
                Wall(i + 1, i);
                Wall((i + 1) * (n + 1) + n, i * (n + 1) + n);
                Wall(i * (n + 1), (i + 1) * (n + 1));
            }
            return indices.Count == 0 ? null : new([.. points], [.. indices]);

            void Wall(int a, int b)
            {
                uint first = (uint)points.Count, left = Use(a), right = Use(b);
                first = (uint)points.Count;
                points.Add(all[a] with { Position = all[a].Position - new Vector3(0, skirt, 0) });
                points.Add(all[b] with { Position = all[b].Position - new Vector3(0, skirt, 0) });
                indices.AddRange([left, first, first + 1, left, first + 1, right]);
            }
        }
    }
}
