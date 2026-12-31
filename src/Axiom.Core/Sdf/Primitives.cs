using System.Numerics;

namespace Axiom.Core.Sdf;

// All primitives are centered on the origin, with their axis along Y.

public sealed class Sphere(float radius) : SdfNode
{
    public override Bounds Bounds => Bounds.Around(new(radius));
    public override float Distance(Vector3 p) => p.Length() - radius;
}

public sealed class Box(Vector3 size) : SdfNode
{
    private readonly Vector3 half = size * 0.5f;
    public override Bounds Bounds => Bounds.Around(half);
    public override float Distance(Vector3 p)
    {
        var q = Vector3.Abs(p) - half;
        return Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0);
    }
}

public sealed class Cylinder(float radius, float height) : SdfNode
{
    public override Bounds Bounds => Bounds.Around(new(radius, height / 2, radius));
    public override float Distance(Vector3 p) =>
        Shape2D.Extrude(new Vector2(p.X, p.Z).Length() - radius, p.Y, height);
}

/// <summary>A pill. Height is the full length, round ends included.</summary>
public sealed class Capsule(float radius, float height) : SdfNode
{
    private readonly float straight = MathF.Max(height / 2 - radius, 0);
    public override Bounds Bounds => Bounds.Around(new(radius, straight + radius, radius));
    public override float Distance(Vector3 p) =>
        (p with { Y = p.Y - Math.Clamp(p.Y, -straight, straight) }).Length() - radius;
}

public sealed class Torus(float ringRadius, float tubeRadius) : SdfNode
{
    public override Bounds Bounds =>
        Bounds.Around(new(ringRadius + tubeRadius, tubeRadius, ringRadius + tubeRadius));
    public override float Distance(Vector3 p) =>
        new Vector2(new Vector2(p.X, p.Z).Length() - ringRadius, p.Y).Length() - tubeRadius;
}

public sealed class Cone(float bottomRadius, float topRadius, float height) : SdfNode
{
    private readonly float half = height / 2;
    private readonly float widest = MathF.Max(bottomRadius, topRadius);
    public override Bounds Bounds => Bounds.Around(new(widest, half, widest));
    public override float Distance(Vector3 p)
    {
        var q = new Vector2(new Vector2(p.X, p.Z).Length(), p.Y);
        var slant = new Vector2(topRadius - bottomRadius, height);
        var cap = new Vector2(
            q.X - MathF.Min(q.X, q.Y < 0 ? bottomRadius : topRadius), MathF.Abs(q.Y) - half);
        var tip = new Vector2(topRadius, half);
        float t = Math.Clamp(Vector2.Dot(tip - q, slant) / slant.LengthSquared(), 0, 1);
        var side = q - tip + slant * t;
        float sign = side.X < 0 && cap.Y < 0 ? -1 : 1;
        return sign * MathF.Sqrt(MathF.Min(cap.LengthSquared(), side.LengthSquared()));
    }
}

/// <summary>A regular polygon with height. Radius is measured to the flat sides.</summary>
public sealed class Prism(int sides, float radius, float height) : SdfNode
{
    private readonly float corner = radius / MathF.Cos(MathF.PI / sides);
    public override Bounds Bounds => Bounds.Around(new(corner, height / 2, corner));
    public override float Distance(Vector3 p)
    {
        float sector = MathF.Tau / sides;
        float angle = MathF.Atan2(p.Z, p.X);
        angle -= sector * MathF.Round(angle / sector);
        return Shape2D.Extrude(new Vector2(p.X, p.Z).Length() * MathF.Cos(angle) - radius, p.Y, height);
    }
}

internal static class Shape2D
{
    /// <summary>Gives a flat outline (distance d) a height along Y.</summary>
    public static float Extrude(float d, float y, float height)
    {
        var q = new Vector2(d, MathF.Abs(y) - height / 2);
        return MathF.Min(MathF.Max(q.X, q.Y), 0) + Vector2.Max(q, Vector2.Zero).Length();
    }
}

/// <summary>A ball stretched to a size, like a stone from a river.</summary>
public sealed class Pebble(Vector3 size) : SdfNode
{
    private readonly Vector3 half = size / 2;
    private readonly float smallest = MathF.Min(size.X, MathF.Min(size.Y, size.Z)) / 2;
    public override Bounds Bounds => Bounds.Around(half);
    public override float Distance(Vector3 p) => ((p / half).Length() - 1) * smallest;
}

/// <summary>A block of stone with flat faces in all directions, broken off at random. Another seed gives another block.</summary>
public sealed class Rubble : SdfNode
{
    private readonly (Vector3 Way, float Far)[] faces;
    private readonly Vector3 half;
    private readonly float smallest;

    public Rubble(Vector3 size, int seed)
    {
        half = size / 2;
        smallest = MathF.Min(half.X, MathF.Min(half.Y, half.Z));
        float Dice(int k) => 0.5f + 0.5f * MathF.Sin(seed * 127.1f + k * 311.7f + 3 * MathF.Sin(seed * 5.3f + k * 9.7f));
        const int count = 15;
        faces = new (Vector3, float)[count];
        for (int i = 0; i < count; i++)
        {
            // Spread evenly over a ball, then shaken.
            float y = 1 - 2 * (i + 0.5f) / count, around = i * 2.39996f + Dice(i) * 1.1f, r = MathF.Sqrt(1 - y * y);
            var way = Vector3.Normalize(new(r * MathF.Cos(around), y + (Dice(i + 40) - 0.5f) * 0.5f, r * MathF.Sin(around)));
            faces[i] = (way, 0.70f + 0.28f * Dice(i + 80));
        }
    }

    public override Bounds Bounds => Bounds.Around(half);
    public override float Distance(Vector3 p)
    {
        // Faces are cut from a unit ball that is stretched to the wanted size.
        var q = p / half;
        float d = float.MinValue;
        foreach (var (way, far) in faces) d = MathF.Max(d, Vector3.Dot(q, way) - far);
        var box = Vector3.Abs(p) - half;
        return MathF.Max(d * smallest, MathF.Max(box.X, MathF.Max(box.Y, box.Z)));
    }
}

/// <summary>
/// A thatched roof with its ridge along X and its lower edges at the origin. Flare above 1 makes the sides swing outward
/// like a bell. The top is round, and so are the thick edges.
/// </summary>
public sealed class Thatch(float length, float height, float width, float thickness, float flare) : SdfNode
{
    private readonly float half = width / 2, soft = 0.10f;
    public override Bounds Bounds => new(new(-length / 2, -thickness, -half), new(length / 2, height + thickness * 0.2f, half));

    private float Top(float z) => height * MathF.Pow(MathF.Max(1 - (MathF.Sqrt(z * z / (half * half) + soft * soft) - soft), 0), flare);

    public override float Distance(Vector3 p)
    {
        float z = MathF.Min(MathF.Abs(p.Z), half), top = Top(z), slope = (Top(MathF.Max(z - 0.02f, 0)) - Top(z + 0.02f)) / 0.04f;
        float steep = MathF.Sqrt(1 + slope * slope), above = (p.Y - top) / steep;
        // A slab below the curve, cut at the ends and the eaves, with everything rounded.
        float round = MathF.Min(thickness * 0.42f, 0.25f);
        var q = new Vector3(MathF.Abs(p.X) - length / 2 + round, MathF.Abs(above + thickness / 2) - thickness / 2 + round, MathF.Abs(p.Z) - half + round);
        return Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0) - round;
    }
    public override float Slope => 1.6f;
}
