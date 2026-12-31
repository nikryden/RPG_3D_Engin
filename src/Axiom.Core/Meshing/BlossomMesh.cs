using System.Numerics;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>Collects the triangles of blossoms and fruit. Data is as on leaves, see <see cref="PlantBuilder"/>.</summary>
internal sealed class BlossomMesh
{
    private readonly List<Vertex> vertices = [];
    private readonly List<uint> indices = [];

    public Mesh ToMesh() => new([.. vertices], [.. indices]);

    /// <summary>What a blossom takes from its place on the plant.</summary>
    public readonly record struct Look(float Shade, float Sway, float Phase, float Tint, float Swing);

    /// <summary>Out is where the blossom looks to. A simple one is a single patch of color for far away.</summary>
    public void Add(Vector3 at, Vector3 outward, float size, BlossomShape shape, int petals, in Look look, float turn, bool simple)
    {
        var side = Vector3.Normalize(Vector3.Cross(outward, MathF.Abs(outward.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var over = Vector3.Cross(outward, side);
        float r = size / 2;
        if (shape == BlossomShape.Ear)
        {
            Ear(at, outward, side, over, size, look, turn, simple);
            return;
        }
        if (simple)
        {
            Petals(at, outward, side, over, 4, 0, r * 0.95f, 0.9f, 0.25f, look, turn);
            return;
        }
        switch (shape)
        {
            case BlossomShape.Star: Petals(at, outward, side, over, petals, 0, r, 2.6f / petals, 0.35f, look, turn); break;
            case BlossomShape.Rose:
                Petals(at, outward, side, over, 5, 0, r, 1.15f, 0.40f, look, turn);
                Petals(at, outward, side, over, 5, 0, r * 0.76f, 1.15f, 0.95f, look with { Shade = look.Shade * 0.5f + 0.18f }, turn + 0.6f);
                Petals(at, outward, side, over, 4, 0, r * 0.62f, 1.2f, 2.1f, look with { Shade = look.Shade * 0.5f + 0.34f }, turn + 0.2f);
                break;
            case BlossomShape.Bell: Bell(at, outward, side, over, r, look, turn); break;
            default: Ball(at, r, look); break;
        }
    }

    /// <summary>A ring of petals. Rise is how far they stand up for each meter outward.</summary>
    private void Petals(Vector3 at, Vector3 outward, Vector3 side, Vector3 over, int count, float inner, float length, float wide, float rise, in Look look, float turn)
    {
        float flat = length / MathF.Sqrt(1 + rise * rise);
        for (int i = 0; i < count; i++)
        {
            float a = turn + MathF.Tau * i / count;
            var way = side * MathF.Cos(a) + over * MathF.Sin(a);
            var across = Vector3.Cross(outward, way);
            var normal = Vector3.Normalize(outward - way * rise * 0.6f);
            uint first = (uint)vertices.Count;
            Point(at + way * inner, normal, look, 0, 0.5f);
            Point(at + way * (flat * 0.62f) + outward * (rise * flat * 0.50f) - across * (flat * wide * 0.5f), normal, look, 0.6f, 0);
            Point(at + way * (flat * 0.62f) + outward * (rise * flat * 0.50f) + across * (flat * wide * 0.5f), normal, look, 0.6f, 1);
            var tip = at + way * flat + outward * (rise * flat);
            if (wide < 1)
            {
                Point(tip, normal, look, 1, 0.5f);
                indices.AddRange([first, first + 1, first + 2, first + 2, first + 1, first + 3]);
                continue;
            }
            // Broad petals are round, and their edge rolls out a little.
            var edge = Vector3.Normalize(normal + way * 0.8f);
            Point(tip - across * (flat * wide * 0.30f), edge, look, 1, 0.2f);
            Point(tip - outward * (flat * 0.10f) + way * (flat * 0.10f), edge, look, 1, 0.5f);
            Point(tip + across * (flat * wide * 0.30f), edge, look, 1, 0.8f);
            indices.AddRange([first, first + 1, first + 2, first + 1, first + 3, first + 2, first + 2, first + 3, first + 5, first + 3, first + 4, first + 5]);
        }
    }

    private void Bell(Vector3 at, Vector3 outward, Vector3 side, Vector3 over, float r, in Look look, float turn)
    {
        const int sides = 6;
        uint first = (uint)vertices.Count;
        ReadOnlySpan<(float Along, float Wide)> rings = [(0, 0.30f), (0.55f, 0.62f), (1.9f, 0.72f), (2.3f, 1.05f)];
        foreach (var (along, wide) in rings)
            for (int s = 0; s < sides; s++)
            {
                float a = turn + MathF.Tau * s / sides;
                var way = side * MathF.Cos(a) + over * MathF.Sin(a);
                Point(at + outward * (along * r) + way * (wide * r), way, look, along / 2.3f, 0.5f);
            }
        for (uint i = 0; i < rings.Length - 1; i++)
            for (uint s = 0; s < sides; s++)
            {
                uint a = first + i * sides + s, b = first + i * sides + (s + 1) % sides;
                indices.AddRange([a, b, a + sides, b, b + sides, a + sides]);
            }
    }

    /// <summary>An ear of barley: a slim body with long hairs that point up and out. A simple one is two crossed leaves.</summary>
    private void Ear(Vector3 at, Vector3 outward, Vector3 side, Vector3 over, float size, in Look look, float turn, bool simple)
    {
        int hairs = simple ? 0 : 9, sides = simple ? 2 : 4;
        for (int i = 0; i < sides; i++)
        {
            // Four long blades that meet in an edge look round enough for something as thick as a finger.
            float a = turn + MathF.PI * i / sides;
            var way = side * MathF.Cos(a) + over * MathF.Sin(a);
            Blade(at, outward, way, size * (simple ? 1.5f : 1), size * (simple ? 0.20f : 0.17f), look);
        }
        for (int i = 0; i < hairs; i++)
        {
            float a = turn + i * 2.39996f, t = 0.1f + 0.75f * i / hairs;
            var way = side * MathF.Cos(a) + over * MathF.Sin(a);
            var up = Vector3.Normalize(outward + way * 0.24f);
            Blade(at + outward * (t * size), up, Vector3.Cross(up, way), size * 1.15f, size * 0.022f, look with { Tint = look.Tint * 0.6f });
        }
    }

    private void Blade(Vector3 at, Vector3 along, Vector3 way, float length, float wide, in Look look)
    {
        var normal = Vector3.Normalize(Vector3.Cross(along, way) + new Vector3(0, 0.6f, 0));
        uint first = (uint)vertices.Count;
        Point(at, normal, look, 0.5f, 0.5f);
        Point(at + along * (length * 0.35f) - way * (wide / 2), normal, look, 0.8f, 0);
        Point(at + along * (length * 0.35f) + way * (wide / 2), normal, look, 0.8f, 1);
        Point(at + along * length, normal, look, 1, 0.5f);
        indices.AddRange([first, first + 1, first + 2, first + 2, first + 1, first + 3]);
    }

    private void Ball(Vector3 at, float r, in Look look)
    {
        const int sides = 7, rings = 5;
        uint first = (uint)vertices.Count;
        for (int i = 0; i < rings; i++)
            for (int s = 0; s < sides; s++)
            {
                float a = MathF.Tau * s / sides, b = MathF.PI * i / (rings - 1);
                var way = new Vector3(MathF.Cos(a) * MathF.Sin(b), MathF.Cos(b), MathF.Sin(a) * MathF.Sin(b));
                Point(at + way * r, way, look, 0.8f, 0.5f);
            }
        for (uint i = 0; i < rings - 1; i++)
            for (uint s = 0; s < sides; s++)
            {
                uint a = first + i * sides + s, b = first + i * sides + (s + 1) % sides;
                indices.AddRange([a, b, a + sides, b, b + sides, a + sides]);
            }
    }

    private void Point(Vector3 at, Vector3 normal, in Look look, float along, float across) =>
        vertices.Add(new(at, normal, PlantBuilder.Pack(look.Shade, look.Sway, look.Phase, look.Tint, along, across, look.Swing, along * 0.4f)));
}
