using System.Numerics;

namespace Axiom.Core;

/// <summary>Axis-aligned box.</summary>
public readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    public Vector3 Size => Max - Min;
    public Vector3 Center => (Min + Max) * 0.5f;
    public bool IsEmpty => Size.X <= 0 || Size.Y <= 0 || Size.Z <= 0;

    public static Bounds Around(Vector3 halfSize) => new(-halfSize, halfSize);
    public Bounds Grow(float by) => new(Min - new Vector3(by), Max + new Vector3(by));
    public Bounds Union(Bounds o) => new(Vector3.Min(Min, o.Min), Vector3.Max(Max, o.Max));
    public Bounds Intersect(Bounds o) => new(Vector3.Max(Min, o.Min), Vector3.Min(Max, o.Max));

    public Bounds Transform(Matrix4x4 m)
    {
        var center = Vector3.Transform(Center, m);
        var h = Size * 0.5f;
        var half = Vector3.Abs(Vector3.TransformNormal(new(h.X, 0, 0), m))
                 + Vector3.Abs(Vector3.TransformNormal(new(0, h.Y, 0), m))
                 + Vector3.Abs(Vector3.TransformNormal(new(0, 0, h.Z), m));
        return new(center - half, center + half);
    }
}
