using System.Numerics;
using Axiom.Core.Imaging;

namespace Axiom.Core.Charts;

/// <summary>A sheet to draw on with ink and thin color. Places are in pixels from the top left, colors as in files.</summary>
internal sealed class Pen(int width, int height)
{
    public int Width => width;
    public int Height => height;
    /// <summary>Red, green, blue, and how much of the sheet is there.</summary>
    public Vector4[] Sheet { get; } = new Vector4[width * height];

    private Vector4[] bare = [];

    /// <summary>Remembers the paper as it is before anything is drawn in ink.</summary>
    public void Keep() => bare = [.. Sheet];

    /// <summary>The bare paper at a place.</summary>
    public Vector3 At(Vector2 p) => bare[Math.Clamp((int)p.Y, 0, height - 1) * width + Math.Clamp((int)p.X, 0, width - 1)].AsVector3();

    public void Dab(int x, int y, Vector3 color, float cover)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || cover <= 0) return;
        ref var p = ref Sheet[y * width + x];
        p = new(Vector3.Lerp(p.AsVector3(), color, MathF.Min(cover, 1)), p.W);
    }

    /// <summary>A line that is as wide at its ends as asked for.</summary>
    public void Line(Vector2 a, Vector2 b, float from, float to, Vector3 color, float cover = 1)
    {
        float wide = MathF.Max(from, to) / 2 + 1;
        var (low, high) = (Vector2.Min(a, b) - new Vector2(wide), Vector2.Max(a, b) + new Vector2(wide));
        var way = b - a;
        float length = MathF.Max(way.LengthSquared(), 1e-6f);
        for (int y = Math.Max((int)low.Y, 0); y <= Math.Min((int)high.Y, height - 1); y++)
            for (int x = Math.Max((int)low.X, 0); x <= Math.Min((int)high.X, width - 1); x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float along = Math.Clamp(Vector2.Dot(p - a, way) / length, 0, 1);
                float half = float.Lerp(from, to, along) / 2;
                // Thinner than a pixel is not narrower but paler.
                Dab(x, y, color, cover * Math.Clamp(MathF.Max(half, 0.5f) + 0.5f - Vector2.Distance(p, a + way * along), 0, 1) * MathF.Min(half * 2, 1));
            }
    }

    /// <summary>One stroke of a pen: it starts thin, gets its width, and ends thin.</summary>
    public void Stroke(ReadOnlySpan<Vector2> points, float wide, Vector3 color, float cover = 1, float taper = 0.55f)
    {
        for (int i = 1; i < points.Length; i++)
            Line(points[i - 1], points[i], Wide(i - 1f, points.Length), Wide(i, points.Length), color, cover);
        float Wide(float i, int count) => wide * float.Lerp(1 - taper, 1, MathF.Sin(MathF.PI * Math.Clamp(i / (count - 1), 0.08f, 0.8f)));
    }

    /// <summary>Letters are written with a broad pen, which makes thick and thin lines depending on the way it goes.</summary>
    public void Write(ReadOnlySpan<Vector2> points, float wide, Vector3 color, float cover = 1)
    {
        for (int i = 1; i < points.Length; i++)
        {
            var way = Vector2.Normalize(points[i] - points[i - 1] + new Vector2(1e-5f));
            float w = wide * (0.5f + 0.7f * MathF.Abs(way.X * 0.5f + way.Y * 0.866f));
            Line(points[i - 1], points[i], w, w, color, cover);
        }
    }

    public void Fill(ReadOnlySpan<Vector2> shape, Vector3 color, float cover = 1)
    {
        Vector2 low = shape[0], high = shape[0];
        foreach (var p in shape) (low, high) = (Vector2.Min(low, p), Vector2.Max(high, p));
        for (int y = Math.Max((int)low.Y, 0); y <= Math.Min((int)high.Y, height - 1); y++)
            for (int x = Math.Max((int)low.X, 0); x <= Math.Min((int)high.X, width - 1); x++)
            {
                int inside = 0;
                for (int k = 0; k < 4; k++)
                    if (Holds(shape, new(x + 0.25f + 0.5f * (k & 1), y + 0.25f + 0.5f * (k >> 1)))) inside++;
                Dab(x, y, color, cover * inside / 4);
            }
    }

    private static bool Holds(ReadOnlySpan<Vector2> shape, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = shape.Length - 1; i < shape.Length; j = i++)
            if (shape[i].Y > p.Y != shape[j].Y > p.Y && p.X < (shape[j].X - shape[i].X) * (p.Y - shape[i].Y) / (shape[j].Y - shape[i].Y) + shape[i].X) inside = !inside;
        return inside;
    }

    /// <summary>A line through all points, without corners.</summary>
    public static Vector2[] Smooth(IReadOnlyList<Vector2> p, int parts = 5)
    {
        var line = new List<Vector2> { p[0] };
        for (int i = 0; i + 1 < p.Count; i++)
        {
            // A line that ends where it began goes round there too.
            bool closed = p[0] == p[^1];
            var (before, after) = (i > 0 ? p[i - 1] : closed ? p[^2] : p[0], i + 2 < p.Count ? p[i + 2] : closed ? p[1] : p[^1]);
            for (int k = 1; k <= parts; k++)
            {
                float t = k / (float)parts;
                line.Add(0.5f * (2 * p[i] + (p[i + 1] - before) * t + (2 * before - 5 * p[i] + 4 * p[i + 1] - after) * t * t + (3 * p[i] - before - 3 * p[i + 1] + after) * t * t * t));
            }
        }
        return [.. line];
    }

    public Image Picture()
    {
        var bytes = new byte[width * height * 4];
        Parallel.For(0, width * height, i =>
        {
            var c = Vector4.Clamp(Sheet[i], Vector4.Zero, Vector4.One) * 255;
            (bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]) = ((byte)c.X, (byte)c.Y, (byte)c.Z, (byte)c.W);
        });
        return new(width, height, bytes);
    }
}
