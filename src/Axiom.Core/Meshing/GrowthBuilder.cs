using System.Numerics;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>Covers a form with leaves or blossoms.</summary>
internal static class GrowthBuilder
{
    /// <summary>One in this many is left at each level of detail.</summary>
    private static readonly int[] Thinning = [1, 5, 26];

    /// <summary>A roof that loses its straw would look bald.</summary>
    private static readonly int[] StrawThinning = [1, 2, 8];

    /// <summary>Distances in meters where the coarser levels start.</summary>
    public static readonly float[] Reach = [9, 42];

    private readonly record struct Spot(Vector3 At, Vector3 Out, float Deep, float Tint);

    public static BakedPart[] Build(Growth growth, bool levels)
    {
        var dice = new Dice(growth.Seed);
        var spots = Scatter(growth, dice);
        return [.. (growth.Material.Leaf == LeafShape.Straw ? StrawThinning : Thinning).Take(levels ? 3 : 1).Select(thin => new BakedPart(growth.Material, growth.Shape is { } shape
            ? Blooms(growth, shape, spots, thin) : growth.Material.Leaf == LeafShape.Straw ? Straw(growth, spots, thin) : Leaves(growth, spots, thin)))];
    }

    /// <summary>Places on the form, in random order, so that the first part of the list is a thinner version of the whole.</summary>
    private static List<Spot> Scatter(Growth growth, Dice dice)
    {
        var size = growth.Form.Bounds.Size;
        float cell = Math.Clamp(MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / 60, 0.03f, 0.12f);
        var mesh = Mesher.Build(growth.Form, cell);
        var sums = new double[mesh.TriangleCount];
        double area = 0;
        for (int t = 0; t < sums.Length; t++)
        {
            var (a, b, c) = Corners(mesh, t);
            sums[t] = area += Vector3.Cross(b.Position - a.Position, c.Position - a.Position).Length() / 2;
        }
        int count = (int)(area * growth.Density);
        var spots = new List<Spot>(count);
        var away = new Vector3(growth.Seed * 3.7f, growth.Seed * 1.3f, growth.Seed * 7.1f);
        for (int i = 0; i < count; i++)
        {
            int t = Array.BinarySearch(sums, dice.Next() * area);
            var (a, b, c) = Corners(mesh, Math.Min(t < 0 ? ~t : t, sums.Length - 1));
            float u = MathF.Sqrt(dice.Next()), v = dice.Next(), deep = dice.Next(), own = dice.Next();
            var at = a.Position * (1 - u) + b.Position * (u * (1 - v)) + c.Position * (u * v);
            var outward = Vector3.Normalize(a.Normal * (1 - u) + b.Normal * (u * (1 - v)) + c.Normal * (u * v) + new Vector3(0, 1e-4f, 0));
            float lump = 0.5f + 0.5f * Noise.Gradient(at / growth.Patch + away), fine = Noise.Gradient(at * (2.7f / growth.Patch) + away);
            float grows = growth.Cover >= 1 ? 1 : (growth.Cover * 1.3f - 0.09f - lump - 0.13f * fine) / 0.16f;
            if (growth.Within is { } within) grows = MathF.Min(grows, (0.10f * fine - within.Distance(at)) / 0.12f);
            if (grows < own) continue;
            // Lumps stand further out, and the edge of a patch lies flat.
            float high = growth.Depth * (0.35f + 0.65f * (1 - lump)) * Math.Clamp(grows, 0.2f, 1);
            spots.Add(new(at + outward * (high * (1 - deep * deep)), outward, deep, own * 0.5f + dice.Next() * 0.5f));
        }
        return spots;

        static (Vertex, Vertex, Vertex) Corners(Mesh m, int t) => (m.Vertices[m.Indices[t * 3]], m.Vertices[m.Indices[t * 3 + 1]], m.Vertices[m.Indices[t * 3 + 2]]);
    }

    /// <summary>
    /// Straw on a roof: strips that lie down the slope. leaf.hlsl cuts each into a few stalks. The body below curves away
    /// at the lower edge and they do not, so there they stick out as a fringe.
    /// </summary>
    private static Mesh Straw(Growth growth, List<Spot> spots, int thin)
    {
        var dice = new Dice(growth.Seed + 79);
        float larger = MathF.Pow(thin, 0.6f);
        var vertices = new List<Vertex>(spots.Count / thin * 6);
        var indices = new List<uint>(spots.Count / thin * 12);
        foreach (var spot in spots.Take(spots.Count / thin))
        {
            float askew = dice.Around(), lift = dice.Next(), size = 0.6f + 0.8f * dice.Next(), phase = dice.Next();
            if (spot.Out.Y < -0.25f) continue; // nothing lies on the underside
            var down = -Vector3.UnitY + spot.Out * spot.Out.Y;
            if (down.Length() < 0.15f) down = new Vector3(0, 0, spot.At.Z < 0 ? -1 : 1); // over the ridge
            var side = Vector3.Normalize(Vector3.Cross(spot.Out, down));
            var along = Vector3.Normalize(Vector3.Normalize(down) + side * (askew * askew * askew * 0.75f + askew * 0.10f));
            side = Vector3.Normalize(Vector3.Cross(spot.Out, along));
            float l = growth.Length * size, w = growth.Width * larger * (0.7f + 0.6f * dice.Next()) / 2;
            var normal = Vector3.Normalize(spot.Out + new Vector3(dice.Around(), dice.Around(), dice.Around()) * 0.22f);
            uint first = (uint)vertices.Count;
            for (int i = 0; i < 3; i++)
            {
                float t = i / 2f, high = growth.Depth * (0.25f + lift * lift * 1.1f * t * t);
                foreach (int across in (int[])[-1, 1])
                    vertices.Add(new(spot.At + along * ((t - 0.3f) * l) + side * (across * w) + spot.Out * high, normal,
                        PlantBuilder.Pack(spot.Deep * 0.55f, 0, phase, spot.Tint, t, across * 0.5f + 0.5f, 0.004f * t, 0.6f * t * lift)));
            }
            indices.AddRange([first, first + 2, first + 1, first + 1, first + 2, first + 3, first + 2, first + 4, first + 3, first + 3, first + 4, first + 5]);
        }
        return new([.. vertices], [.. indices]);
    }

    private static Mesh Leaves(Growth growth, List<Spot> spots, int thin)
    {
        var dice = new Dice(growth.Seed + 77);
        int count = spots.Count / thin;
        float larger = MathF.Pow(thin, 0.45f), swing = MathF.Min(growth.Depth * 0.25f, 0.06f);
        var vertices = new List<Vertex>(count * 4);
        var indices = new List<uint>(count * 6);
        foreach (var spot in spots.Take(count))
        {
            // Leaves hang down along the form with their faces out, each a little its own way.
            var random = new Vector3(dice.Around(), dice.Around(), dice.Around());
            var face = Vector3.Normalize(spot.Out + random * 0.55f + new Vector3(0, 0.25f, 0));
            var down = new Vector3(dice.Around() * 0.8f, -0.7f + dice.Around() * 0.6f, dice.Around() * 0.8f);
            var along = down - face * Vector3.Dot(down, face);
            along = along.Length() > 0.01f ? Vector3.Normalize(along) : Vector3.Normalize(Vector3.Cross(face, Vector3.UnitX));
            var side = Vector3.Cross(face, along);
            float size = larger * (0.65f + 0.7f * dice.Next()), l = growth.Length * size, w = growth.Width * size / 2;
            var normal = Vector3.Normalize(face * 0.6f + spot.Out * 0.7f);
            float dark = spot.Deep * spot.Deep * 0.85f, phase = dice.Next();
            uint first = (uint)vertices.Count;
            ulong Data(float t, float across) => PlantBuilder.Pack(dark, 0, phase, spot.Tint, t, across * 0.5f + 0.5f, swing, t);
            if (thin == 1)
            {
                LeafBlade.Add(vertices, indices, spot.At, along, side, face, normal, l, w, 0, growth.Material.Leaf == LeafShape.Lance, Data);
                continue;
            }
            void Point(float t, float across, float lift) => vertices.Add(new(spot.At + along * (t * l) + side * (across * w) + face * (lift * l), normal, Data(t, across)));
            Point(0, 0, 0); Point(0.42f, -1, 0.10f); Point(0.42f, 1, 0.10f); Point(1, 0, -0.06f);
            indices.AddRange([first, first + 1, first + 2, first + 1, first + 3, first + 2]);
        }
        return new([.. vertices], [.. indices]);
    }

    private static Mesh Blooms(Growth growth, BlossomShape shape, List<Spot> spots, int thin)
    {
        var dice = new Dice(growth.Seed + 78);
        var mesh = new BlossomMesh();
        foreach (var spot in spots.Take(spots.Count / thin))
        {
            var outward = Vector3.Normalize(spot.Out + new Vector3(dice.Around(), dice.Around() + 0.5f, dice.Around()) * 0.4f);
            mesh.Add(spot.At + spot.Out * (growth.Length * 0.25f), outward, growth.Length * MathF.Pow(thin, 0.42f) * (0.7f + 0.6f * dice.Next()), shape, growth.Petals,
                new(spot.Deep * 0.25f, 0, dice.Next(), spot.Tint, MathF.Min(growth.Depth * 0.25f, 0.06f)), dice.Next() * MathF.Tau, simple: thin > 1);
        }
        return mesh.ToMesh();
    }
}
