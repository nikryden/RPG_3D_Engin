using System.Numerics;

namespace Axiom.Core.Sdf;

/// <summary>A flat piece with an outline of straight lines, lying in the plane of X and Y: fins, wings, leaves.</summary>
public sealed class Plate(float thickness, Vector2[] outline) : SdfNode
{
    private readonly float half = thickness / 2;

    public override float Distance(Vector3 p)
    {
        var q = new Vector2(p.X, p.Y);
        float nearest = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
        {
            Vector2 a = outline[i], b = outline[j], edge = b - a, way = q - a;
            nearest = MathF.Min(nearest, (way - edge * Math.Clamp(Vector2.Dot(way, edge) / MathF.Max(edge.LengthSquared(), 1e-12f), 0, 1)).LengthSquared());
            if (a.Y > q.Y != b.Y > q.Y && q.X < (b.X - a.X) * (q.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        float flat = MathF.Sqrt(nearest) * (inside ? -1 : 1), deep = MathF.Abs(p.Z) - half;
        return MathF.Min(MathF.Max(flat, deep), 0) + new Vector2(MathF.Max(flat, 0), MathF.Max(deep, 0)).Length();
    }

    public override Bounds Bounds => new(new(outline.Min(p => p.X), outline.Min(p => p.Y), -half), new(outline.Max(p => p.X), outline.Max(p => p.Y), half));
}
