using System.Numerics;

namespace Axiom.Core.World.Lands;

/// <summary>A line through some points, rounded off. Closed ones have an inside.</summary>
internal sealed class Outline
{
    private readonly Vector2[] points;
    private readonly bool closed;

    public Vector2 Low { get; }
    public Vector2 High { get; }
    public IReadOnlyList<Vector2> Points => points;

    public Outline(Vector2[] corners, bool closed, float step = 14)
    {
        this.closed = closed;
        int n = corners.Length, parts = closed ? n : n - 1;
        Vector2 C(int i) => closed ? corners[(i % n + n) % n] : corners[Math.Clamp(i, 0, n - 1)];
        var all = new List<Vector2>();
        for (int i = 0; i < parts; i++)
        {
            Vector2 a = C(i - 1), b = C(i), c = C(i + 1), d = C(i + 2);
            int count = Math.Clamp((int)(Vector2.Distance(b, c) / step), 1, 60);
            for (int k = 0; k < count; k++) all.Add(Round(a, b, c, d, k / (float)count));
        }
        if (!closed) all.Add(corners[^1]);
        points = [.. all];
        (Low, High) = (points.Aggregate(Vector2.Min), points.Aggregate(Vector2.Max));
    }

    /// <summary>A place on the way from b to c that leaves out no corner (Catmull and Rom).</summary>
    private static Vector2 Round(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) =>
        0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);

    public bool Near(Vector2 p, float reach) => p.X > Low.X - reach && p.Y > Low.Y - reach && p.X < High.X + reach && p.Y < High.Y + reach;

    /// <summary>How far a place is from the line. Inside a closed one it is negative.</summary>
    public float Distance(Vector2 p)
    {
        float best = float.MaxValue;
        bool inside = false;
        for (int i = closed ? 0 : 1, j = closed ? points.Length - 1 : 0; i < points.Length; j = i++)
        {
            Vector2 a = points[i], b = points[j], ab = b - a, ap = p - a;
            float t = Math.Clamp(Vector2.Dot(ap, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0, 1);
            best = MathF.Min(best, (ap - ab * t).LengthSquared());
            if (closed && a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside ? -MathF.Sqrt(best) : MathF.Sqrt(best);
    }
}
