using System.Numerics;
using System.Runtime.InteropServices;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>
/// Turns an SDF into triangles with dual contouring: one vertex per grid cell that the surface
/// crosses, placed where the surface planes meet, so sharp edges stay sharp.
/// </summary>
public static class Mesher
{
    private const int BlockSize = 8;
    private const float NormalStep = 0.05f;
    private const long MaxCells = 512L * 512 * 512;

    /// <summary>A cell's vertex with its surface normal, and which of its 8 corners are inside the shape.</summary>
    private readonly record struct CellPoint(Vector3 Position, Vector3 Normal, byte Inside);

    private readonly record struct Grid(Vector3 Origin, float Cell, int X, int Y, int Z)
    {
        public Vector3 Corner(int x, int y, int z) => Origin + new Vector3(x, y, z) * Cell;
        public int BlocksX => (X + BlockSize - 1) / BlockSize;
        public int BlocksY => (Y + BlockSize - 1) / BlockSize;
        public int BlocksZ => (Z + BlockSize - 1) / BlockSize;
    }

    public static Mesh Build(SdfNode shape, float cell)
    {
        if (shape.Bounds.IsEmpty) return new([], []);
        // The odd offset keeps flat faces from landing exactly on grid corners.
        var bounds = shape.Bounds.Grow(cell * 1.37f);
        var size = bounds.Size / cell;
        if ((double)size.X * size.Y * size.Z > MaxCells)
            throw new InvalidOperationException($"cell={cell} is too fine for a shape of {bounds.Size} m");
        var grid = new Grid(bounds.Min, cell,
            (int)MathF.Ceiling(size.X), (int)MathF.Ceiling(size.Y), (int)MathF.Ceiling(size.Z));

        var blocks = new CellPoint?[grid.BlocksX * grid.BlocksY * grid.BlocksZ][];
        Parallel.For(0, blocks.Length, i => blocks[i] = FillBlock(shape, grid, i)!);
        return Connect(shape, grid, blocks);
    }

    private static CellPoint?[]? FillBlock(SdfNode shape, Grid grid, int index)
    {
        int x0 = index % grid.BlocksX * BlockSize;
        int y0 = index / grid.BlocksX % grid.BlocksY * BlockSize;
        int z0 = index / (grid.BlocksX * grid.BlocksY) * BlockSize;

        // Most of space is far from the surface: one sample rules out a whole block.
        const float half = BlockSize / 2f;
        var center = grid.Origin + new Vector3(x0 + half, y0 + half, z0 + half) * grid.Cell;
        float reach = half * MathF.Sqrt(3) * grid.Cell * shape.Slope;
        if (MathF.Abs(shape.Distance(center)) > reach * 1.01f) return null;

        const int n = BlockSize + 1;
        Span<float> d = stackalloc float[n * n * n];
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    d[(z * n + y) * n + x] = shape.Distance(grid.Corner(x0 + x, y0 + y, z0 + z));

        CellPoint?[]? result = null;
        Span<float> corners = stackalloc float[8];
        for (int z = 0; z < BlockSize; z++)
            for (int y = 0; y < BlockSize; y++)
                for (int x = 0; x < BlockSize; x++)
                {
                    int inside = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        corners[c] = d[((z + (c >> 2)) * n + y + (c >> 1 & 1)) * n + x + (c & 1)];
                        if (corners[c] < 0) inside |= 1 << c;
                    }
                    if (inside is 0 or 255) continue;
                    result ??= new CellPoint?[BlockSize * BlockSize * BlockSize];
                    var origin = grid.Corner(x0 + x, y0 + y, z0 + z);
                    var point = PlacePoint(shape, origin, grid.Cell, corners, inside);
                    result[(z * BlockSize + y) * BlockSize + x] =
                        new(point, shape.Normal(point, grid.Cell * NormalStep), (byte)inside);
                }
        return result;
    }

    /// <summary>Finds the point that best fits the surface planes at every crossed cell edge.</summary>
    private static Vector3 PlacePoint(SdfNode shape, Vector3 origin, float cell, ReadOnlySpan<float> corners, int inside)
    {
        Span<Vector3> points = stackalloc Vector3[12];
        int count = 0;
        for (int axis = 0; axis < 3; axis++)
            for (int a = 0; a < 8; a++)
            {
                int b = a | 1 << axis;
                if (a == b || (inside >> a & 1) == (inside >> b & 1)) continue;
                points[count++] = FindCrossing(shape,
                    origin + CornerOffset(a) * cell, origin + CornerOffset(b) * cell, corners[a], corners[b]);
            }

        var mean = Vector3.Zero;
        foreach (var p in points[..count]) mean += p;
        mean /= count;

        // Least squares: minimize the distance to all planes, pulled gently towards the mean point.
        const float pull = 0.002f;
        float xx = pull, yy = pull, zz = pull, xy = 0, xz = 0, yz = 0;
        var rhs = Vector3.Zero;
        foreach (var p in points[..count])
        {
            var n = shape.Normal(p, cell * 0.01f);
            xx += n.X * n.X; yy += n.Y * n.Y; zz += n.Z * n.Z;
            xy += n.X * n.Y; xz += n.X * n.Z; yz += n.Y * n.Z;
            rhs += n * Vector3.Dot(n, (p - mean) / cell);
        }
        Vector3 r0 = new(xx, xy, xz), r1 = new(xy, yy, yz), r2 = new(xz, yz, zz);
        var c12 = Vector3.Cross(r1, r2);
        float det = Vector3.Dot(r0, c12);
        var offset = (rhs.X * c12 + rhs.Y * Vector3.Cross(r2, r0) + rhs.Z * Vector3.Cross(r0, r1)) / det;
        return Vector3.Clamp(mean + offset * cell, origin, origin + new Vector3(cell));
    }

    private static Vector3 CornerOffset(int c) => new(c & 1, c >> 1 & 1, c >> 2 & 1);

    private static Vector3 FindCrossing(SdfNode shape, Vector3 a, Vector3 b, float da, float db)
    {
        for (int i = 0; i < 4; i++)
        {
            float t = Math.Clamp(da / (da - db), 0.05f, 0.95f);
            var m = Vector3.Lerp(a, b, t);
            float dm = shape.Distance(m);
            if (dm < 0 == da < 0) (a, da) = (m, dm); else (b, db) = (m, dm);
        }
        return Vector3.Lerp(a, b, da / (da - db));
    }

    private static Mesh Connect(SdfNode shape, Grid grid, CellPoint?[]?[] blocks)
    {
        CellPoint? Find(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0) return null;
            int bx = x / BlockSize, by = y / BlockSize, bz = z / BlockSize;
            if (bx >= grid.BlocksX || by >= grid.BlocksY || bz >= grid.BlocksZ) return null;
            return blocks[(bz * grid.BlocksY + by) * grid.BlocksX + bx]
                ?[(z % BlockSize * BlockSize + y % BlockSize) * BlockSize + x % BlockSize];
        }

        // Blocks are independent, so join them in parallel and merge in a fixed order.
        var corners = new List<Vertex>?[blocks.Length];
        Parallel.For(0, blocks.Length, b =>
        {
            if (blocks[b] is not { } block) return;
            var triangles = new Triangles(shape, grid.Cell);
            corners[b] = triangles.Corners;
            int x0 = b % grid.BlocksX * BlockSize;
            int y0 = b / grid.BlocksX % grid.BlocksY * BlockSize;
            int z0 = b / (grid.BlocksX * grid.BlocksY) * BlockSize;
            for (int i = 0; i < block.Length; i++)
            {
                if (block[i] is not { } self) continue;
                int x = x0 + i % BlockSize, y = y0 + i / BlockSize % BlockSize, z = z0 + i / (BlockSize * BlockSize);
                bool startInside = (self.Inside & 1) != 0;
                for (int axis = 0; axis < 3; axis++)
                {
                    // Each crossed grid edge gets one quad joining the 4 cells around it.
                    if ((self.Inside >> (1 << axis) & 1) != 0 == startInside) continue;
                    var (p, q, r) = axis switch
                    {
                        0 => (Find(x, y - 1, z), Find(x, y - 1, z - 1), Find(x, y, z - 1)),
                        1 => (Find(x, y, z - 1), Find(x - 1, y, z - 1), Find(x - 1, y, z)),
                        _ => (Find(x - 1, y, z), Find(x - 1, y - 1, z), Find(x, y - 1, z)),
                    };
                    if (p is null || q is null || r is null) continue;
                    if (startInside) triangles.Quad(self, p.Value, q.Value, r.Value);
                    else triangles.Quad(self, r.Value, q.Value, p.Value);
                }
            }
        });
        return Share(corners);
    }

    /// <summary>Stores each distinct vertex once.</summary>
    private static Mesh Share(List<Vertex>?[] corners)
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>(corners.Sum(c => c?.Count ?? 0));
        var known = new Dictionary<Vertex, uint>();
        foreach (var block in corners)
            foreach (var vertex in block ?? [])
            {
                ref uint index = ref CollectionsMarshal.GetValueRefOrAddDefault(known, vertex, out bool exists);
                if (!exists) { index = (uint)vertices.Count; vertices.Add(vertex); }
                indices.Add(index);
            }
        return new([.. vertices], [.. indices]);
    }

    /// <summary>Collects triangle corners: smooth normals on curves, separate ones on sharp edges.</summary>
    private sealed class Triangles(SdfNode shape, float cell)
    {
        public List<Vertex> Corners { get; } = [];

        public void Quad(CellPoint a, CellPoint b, CellPoint c, CellPoint d)
        {
            if (Vector3.DistanceSquared(a.Position, c.Position) <= Vector3.DistanceSquared(b.Position, d.Position))
            {
                Triangle(a, b, c);
                Triangle(a, c, d);
            }
            else
            {
                Triangle(b, c, d);
                Triangle(b, d, a);
            }
        }

        private void Triangle(CellPoint a, CellPoint b, CellPoint c)
        {
            if (a.Position == b.Position || b.Position == c.Position || c.Position == a.Position) return;
            var facing = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            float length = facing.Length();
            if (length < 1e-20f) return;
            facing /= length;
            var middle = (a.Position + b.Position + c.Position) / 3;
            Corners.Add(Corner(a, middle, facing));
            Corners.Add(Corner(b, middle, facing));
            Corners.Add(Corner(c, middle, facing));
        }

        private Vertex Corner(CellPoint p, Vector3 middle, Vector3 facing)
        {
            // On a sharp edge the normal at the point itself is ambiguous, so look slightly into the triangle.
            var inward = shape.Normal(Vector3.Lerp(p.Position, middle, 0.35f), cell * NormalStep);
            if (Vector3.Dot(p.Normal, inward) > 0.94f && Vector3.Dot(p.Normal, facing) > 0.5f) return new(p.Position, p.Normal);
            // On a thin rim even that can land on the far side; then the triangle's own direction is right.
            return new(p.Position, Snap(Vector3.Dot(inward, facing) > 0.7f ? inward : facing));
        }

        private static Vector3 Snap(Vector3 n) => Vector3.Normalize(
            new Vector3(MathF.Round(n.X * 64), MathF.Round(n.Y * 64), MathF.Round(n.Z * 64)));
    }
}
