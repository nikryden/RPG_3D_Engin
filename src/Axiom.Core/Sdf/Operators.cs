using System.Numerics;

namespace Axiom.Core.Sdf;

public sealed class Union(IReadOnlyList<SdfNode> parts) : SdfNode
{
    public override Bounds Bounds { get; } = parts.Select(c => c.Bounds).Aggregate((a, b) => a.Union(b));
    public override float Slope { get; } = parts.Max(c => c.Slope);
    public override float Distance(Vector3 p)
    {
        float d = float.MaxValue;
        foreach (var part in parts) d = MathF.Min(d, part.Distance(p));
        return d;
    }
}

/// <summary>Union where the parts melt together over the distance <paramref name="blend"/>.</summary>
public sealed class SmoothUnion(float blend, IReadOnlyList<SdfNode> parts) : SdfNode
{
    public override Bounds Bounds { get; } =
        parts.Select(c => c.Bounds).Aggregate((a, b) => a.Union(b)).Grow(blend * parts.Count / 4);
    public override float Slope { get; } = parts.Max(c => c.Slope);
    public override float Distance(Vector3 p)
    {
        float d = parts[0].Distance(p);
        for (int i = 1; i < parts.Count; i++)
        {
            float e = parts[i].Distance(p);
            float h = MathF.Max(blend - MathF.Abs(d - e), 0) / blend;
            d = MathF.Min(d, e) - h * h * blend * 0.25f;
        }
        return d;
    }
}

/// <summary>The first part with all the others cut out of it.</summary>
public sealed class Subtract(IReadOnlyList<SdfNode> parts) : SdfNode
{
    public override Bounds Bounds => parts[0].Bounds;
    public override float Slope { get; } = parts.Max(c => c.Slope);
    public override float Distance(Vector3 p)
    {
        float d = parts[0].Distance(p);
        for (int i = 1; i < parts.Count; i++) d = MathF.Max(d, -parts[i].Distance(p));
        return d;
    }
}

public sealed class Intersect(IReadOnlyList<SdfNode> parts) : SdfNode
{
    public override Bounds Bounds { get; } = parts.Select(c => c.Bounds).Aggregate((a, b) => a.Intersect(b));
    public override float Slope { get; } = parts.Max(c => c.Slope);
    public override float Distance(Vector3 p)
    {
        float d = float.MinValue;
        foreach (var part in parts) d = MathF.Max(d, part.Distance(p));
        return d;
    }
}

/// <summary>Copies of a part placed evenly around the Y axis.</summary>
public sealed class Ring(int count, SdfNode part) : SdfNode
{
    private readonly (float Cos, float Sin)[] turns = [.. Enumerable.Range(0, count)
        .Select(i => (MathF.Cos(MathF.Tau * i / count), MathF.Sin(MathF.Tau * i / count)))];

    public override Bounds Bounds { get; } = Enumerable.Range(0, count)
        .Select(i => part.Bounds.Transform(Matrix4x4.CreateRotationY(MathF.Tau * i / count)))
        .Aggregate((a, b) => a.Union(b));
    public override float Slope => part.Slope;
    public override float Distance(Vector3 p)
    {
        float d = float.MaxValue;
        foreach (var (cos, sin) in turns)
            d = MathF.Min(d, part.Distance(new(p.X * cos - p.Z * sin, p.Y, p.X * sin + p.Z * cos)));
        return d;
    }
}

/// <summary>Hollows a part, leaving a wall of the given thickness centered on the old surface.</summary>
public sealed class Shell(float thickness, SdfNode part) : SdfNode
{
    public override Bounds Bounds => part.Bounds.Grow(thickness / 2);
    public override float Slope => part.Slope;
    public override float Distance(Vector3 p) => MathF.Abs(part.Distance(p)) - thickness / 2;
}

/// <summary>Grows a part by a radius, which also rounds its corners.</summary>
public sealed class Round(float radius, SdfNode part) : SdfNode
{
    public override Bounds Bounds => part.Bounds.Grow(radius);
    public override float Slope => part.Slope;
    public override float Distance(Vector3 p) => part.Distance(p) - radius;
}

/// <summary>Roughens a surface. Amount is in meters, frequency in bumps per meter.</summary>
public sealed class Rough(float amount, float frequency, SdfNode part) : SdfNode
{
    public override Bounds Bounds => part.Bounds.Grow(amount);
    public override float Slope => part.Slope + amount * frequency * 3;
    public override float Distance(Vector3 p) =>
        part.Distance(p) + amount * Noise.Gradient(p * frequency);
}

/// <summary>Moves, turns and evenly scales a part.</summary>
public sealed class Placed(Vector3 position, Quaternion rotation, float scale, SdfNode part) : SdfNode
{
    private readonly Quaternion inverse = Quaternion.Conjugate(rotation);
    public override Bounds Bounds => part.Bounds.Transform(
        Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position));
    public override float Slope => part.Slope;
    public override float Distance(Vector3 p) =>
        part.Distance(Vector3.Transform(p - position, inverse) / scale) * scale;
}
