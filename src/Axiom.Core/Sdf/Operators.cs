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

/// <summary>
/// Cuts a surface into layers, as in slate or sandstone: some stick out, soft ones are worn away.
/// Amount and thickness are in meters.
/// </summary>
public sealed class Layered(float amount, float thickness, SdfNode part) : SdfNode
{
    private const float Edge = 0.22f; // share of a layer that slopes to the next one
    public override Bounds Bounds => part.Bounds;
    public override float Slope => part.Slope + amount / thickness * 1.5f / Edge * 1.4f;
    public override float Distance(Vector3 p)
    {
        // The layers bend a little, and they come and go along the surface.
        float at = p.Y / thickness + 0.8f * Noise.Gradient(p * (0.25f / thickness)), layer = MathF.Floor(at), t = MathF.Min((at - layer) / Edge, 1);
        float Depth(float l) => 0.5f + 0.5f * MathF.Sin(l * 12.9898f + 4.1f * MathF.Sin(l * 7.23f));
        return part.Distance(p) + amount * float.Lerp(Depth(layer - 1), Depth(layer), t * t * (3 - 2 * t));
    }
}

/// <summary>Breaks a surface into flat faces with sharp edges between them. Amount and size are in meters.</summary>
public sealed class Chipped(float amount, float size, SdfNode part) : SdfNode
{
    private static readonly Vector3[] Ways =
        [Vector3.Normalize(new(0.9f, 0.35f, 0.3f)), Vector3.Normalize(new(-0.35f, 0.5f, 0.85f)), Vector3.Normalize(new(0.55f, -0.8f, 0.5f)), Vector3.Normalize(new(-0.7f, -0.25f, 0.65f))];
    public override Bounds Bounds => part.Bounds;
    public override float Slope => part.Slope + amount * 6 / size;
    public override float Distance(Vector3 p)
    {
        // Folded planes: straight between the folds. A little noise makes sure that no two faces are the same.
        float bend = Noise.Gradient(p * (0.45f / size)) * 0.9f, deep = 0;
        for (int i = 0; i < Ways.Length; i++)
        {
            float t = Vector3.Dot(p, Ways[i]) / (size * (1.6f + 0.55f * i)) + bend + i * 0.37f;
            deep = MathF.Max(deep, MathF.Abs(t - MathF.Floor(t) - 0.5f) * 2);
        }
        return part.Distance(p) + amount * deep;
    }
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

/// <summary>Lets the middle hang down, as an old roof does. Amount is how far, over a length along X. The ends stay.</summary>
public sealed class Sagging(float amount, float length, SdfNode part) : SdfNode
{
    public override Bounds Bounds => new(part.Bounds.Min - new Vector3(0, amount, 0), part.Bounds.Max);
    public override float Slope => part.Slope * (1 + 4 * amount / length);
    public override float Distance(Vector3 p)
    {
        float t = MathF.Min(MathF.Abs(p.X) * 2 / length, 1), low = 1 - t * t;
        return part.Distance(p + new Vector3(0, amount * low * low * (1 + 2 * t * t) , 0));
    }
}

/// <summary>Makes straight things crooked. Amount is how far places move, and size how long the bends are, both in meters.</summary>
public sealed class Crooked(float amount, float size, SdfNode part) : SdfNode
{
    public override Bounds Bounds => part.Bounds.Grow(amount);
    public override float Slope => part.Slope * (1 + 2.5f * amount / size);
    public override float Distance(Vector3 p)
    {
        var q = p / size;
        return part.Distance(p + amount * new Vector3(Noise.Gradient(q), Noise.Gradient(q + new Vector3(31.4f, 7.7f, 0)), Noise.Gradient(q + new Vector3(0, 53.1f, 19.3f))));
    }
}
