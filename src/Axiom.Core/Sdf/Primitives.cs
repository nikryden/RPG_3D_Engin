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
