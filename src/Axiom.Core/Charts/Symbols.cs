using System.Numerics;

namespace Axiom.Core.Charts;

/// <summary>Small drawings that stand for things: trees, hills, houses. Unit is a thousandth of the height of the sheet.</summary>
internal sealed partial class Symbols(Pen pen, float unit, Vector3 ink)
{
    private static readonly Vector3 Green = new(0.44f, 0.50f, 0.29f), Dark = new(0.29f, 0.39f, 0.27f), Roof = new(0.66f, 0.36f, 0.24f), Shade = new(0.52f, 0.42f, 0.29f);

    /// <summary>The paper where something will be drawn, a bit lighter than around it.</summary>
    private Vector3 Clear(Vector2 at) => Vector3.Lerp(pen.At(at), new(0.93f, 0.88f, 0.75f), 0.55f);

    /// <summary>A crown like a cloud on a short trunk.</summary>
    public void Leafy(Vector2 foot, float size, Random dice)
    {
        float s = size * unit, wide = 0.42f * s;
        var middle = foot - new Vector2(0, 0.62f * s);
        int lobes = 6 + dice.Next(2);
        float turn = dice.NextSingle() * 6;
        var crown = new List<Vector2>();
        for (int i = 0; i < lobes; i++)
            for (int k = 0; k < 6; k++)
            {
                float a = turn + (i + k / 6f) * MathF.Tau / lobes, bulge = 0.80f + 0.26f * MathF.Sin(MathF.PI * k / 6f);
                crown.Add(middle + new Vector2(MathF.Cos(a) * wide, MathF.Sin(a) * wide * 0.86f) * bulge);
            }
        crown.Add(crown[0]);
        var shape = crown.ToArray();
        pen.Line(foot - new Vector2(0, 0.3f * s), foot, 1.9f * unit, 1.5f * unit, ink, 0.9f);
        pen.Fill(shape, Vector3.Lerp(Clear(middle), Green, 0.34f + 0.14f * dice.NextSingle()));
        // The side away from the light is darker.
        pen.Fill([.. shape.Select(p => middle + new Vector2(0.17f * s, 0.13f * s) + (p - middle) * 0.58f)], Dark, 0.30f);
        Around(shape, 1.25f);
        for (int k = 0; k < 2; k++)
        {
            var at = middle + new Vector2((dice.NextSingle() - 0.4f) * wide, (dice.NextSingle() - 0.3f) * wide);
            pen.Stroke(Pen.Smooth([at, at + new Vector2(0.06f, 0.05f) * s, at + new Vector2(0.13f, -0.01f) * s], 3), 1.0f * unit, ink, 0.75f);
        }
    }

    /// <summary>A narrow tree with branches that hang.</summary>
    public void Needles(Vector2 foot, float size, Random dice)
    {
        float s = size * unit * 1.12f, wide = 0.25f * s;
        List<Vector2> left = [], right = [];
        const int steps = 4;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps, y = -s * (1 - 0.86f * t), w = wide * (0.12f + 0.88f * t);
            float j = 1 + 0.16f * (dice.NextSingle() - 0.5f);
            left.Add(new(-w * j, y));
            right.Add(new(w * (2 - j), y));
            if (i == steps) continue;
            left.Add(new(-w * 0.45f, y + 0.02f * s));
            right.Add(new(w * 0.45f, y + 0.02f * s));
        }
        right.Reverse();
        Vector2[] shape = [.. left.Concat(right).Select(p => foot + p)];
        pen.Line(foot - new Vector2(0, 0.2f * s), foot, 1.6f * unit, 1.4f * unit, ink, 0.9f);
        pen.Fill(shape, Vector3.Lerp(Clear(foot - new Vector2(0, s / 2)), Dark, 0.42f));
        pen.Fill([.. right.Select(p => foot + p), foot + new Vector2(0, -0.14f * s), foot + new Vector2(0, -s)], Dark, 0.30f);
        Around([.. shape, shape[0]], 1.15f);
    }

    /// <summary>A hill in the old manner: one long line for the ridge, and hatching on the side away from the light.</summary>
    public void Hill(Vector2 foot, float high, float wide, Random dice)
    {
        float h = high * unit, w = wide * unit;
        var top = new Vector2(foot.X + (dice.NextSingle() - 0.5f) * 0.2f * w, foot.Y - h);
        Vector2 Side(float from, float t, float bend) => Vector2.Lerp(top, new(foot.X + from * w, foot.Y), t) + new Vector2(0, bend * h * MathF.Sin(MathF.PI * t));
        float a = 0.06f + 0.08f * dice.NextSingle(), b = 0.04f + 0.08f * dice.NextSingle();
        var rough = Enumerable.Range(0, 16).Select(_ => (dice.NextSingle() - 0.5f) * 0.05f * h).ToArray();
        Vector2[] left = [.. Enumerable.Range(0, 8).Select(i => Side(-0.5f, i / 7f, a) + new Vector2(0, i is 0 or 7 ? 0 : rough[i]))];
        Vector2[] right = [.. Enumerable.Range(0, 8).Select(i => Side(0.5f, i / 7f, b) + new Vector2(0, i is 0 or 7 ? 0 : rough[8 + i]))];
        // The fold in the middle parts light and shade.
        Vector2[] fold = [top, top + new Vector2(0.05f * w, 0.24f * h), top + new Vector2(0.01f * w, 0.42f * h), top + new Vector2(0.10f * w, 0.68f * h)];
        var paper = Clear(foot - new Vector2(0, h / 2));
        for (int k = 0; k < 5; k++) // fades into the ground
            pen.Fill([.. left.Select(p => Low(p, k)), .. right.Reverse().Select(p => Low(p, k))], paper, 0.45f);
        pen.Fill([.. fold, right[^1] - new Vector2(0.1f * w, 0), .. right.Reverse()], Shade, 0.26f);
        pen.Stroke(left, 1.5f * unit, ink);
        pen.Stroke(right, 2.2f * unit, ink);
        pen.Stroke(Pen.Smooth(fold, 3), 1.2f * unit, ink, 0.8f);
        int lines = Math.Clamp((int)(h / unit / 3.4f), 4, 14);
        for (int i = 1; i <= lines; i++)
        {
            float t = i / (lines + 1f);
            var from = Side(0.5f, t, b);
            var way = new Vector2(-0.30f, 0.95f) * h * (0.12f + 0.20f * MathF.Sin(MathF.PI * MathF.Min(t * 1.3f, 1)) + 0.05f * dice.NextSingle());
            if (from.Y + way.Y > foot.Y) way *= MathF.Max((foot.Y - from.Y) / way.Y, 0.1f);
            pen.Stroke([from, from + way * 0.5f + new Vector2(0.4f * unit, 0), from + way], 1.05f * unit, ink, 0.85f, 0.8f);
        }

        Vector2 Low(Vector2 p, int k) => new(p.X, MathF.Min(p.Y, foot.Y - k * 0.10f * h));
    }

    /// <summary>A house from the front and the side.</summary>
    public void House(Vector2 middle, float size, bool mirrored, bool barn)
    {
        float s = size * unit, m = mirrored ? -1 : 1;
        Vector2 P(float x, float y) => middle + new Vector2(x * m, y) * s;
        var wall = Vector3.Lerp(Clear(middle), new(0.95f, 0.90f, 0.78f), 0.6f);
        Vector2[] front = [P(-0.62f, 0.34f), P(-0.62f, -0.06f), P(-0.40f, -0.44f), P(-0.16f, -0.02f), P(-0.16f, 0.40f)];
        Vector2[] side = [P(-0.16f, 0.40f), P(-0.16f, -0.02f), P(0.62f, -0.10f), P(0.62f, 0.28f)];
        Vector2[] roof = [P(-0.40f, -0.46f), P(0.42f, -0.52f), P(0.70f, -0.08f), P(-0.12f, 0.02f)];
        pen.Fill([.. front.Concat(side).Select(p => p + new Vector2(0.05f, 0.05f) * s)], ink, 0.22f);
        pen.Fill(front, barn ? Roof : wall, barn ? 0.8f : 1);
        pen.Fill(side, Vector3.Lerp(wall, Shade, 0.35f));
        pen.Fill(roof, Vector3.Lerp(wall, barn ? Shade : Roof, 0.72f));
        foreach (var shape in (Vector2[][])[front, side, roof]) Around([.. shape, shape[0]], 1.3f);
        for (int i = 1; i < 6; i++) pen.Stroke([Vector2.Lerp(roof[0], roof[1], i / 6f), Vector2.Lerp(roof[3], roof[2], i / 6f + 0.02f)], 0.8f * unit, ink, 0.55f);
        if (barn)
        {
            pen.Line(P(-0.52f, 0.02f), P(-0.26f, 0.37f), unit, unit, ink, 0.9f);
            pen.Line(P(-0.26f, 0.03f), P(-0.52f, 0.34f), unit, unit, ink, 0.9f);
        }
        else
        {
            pen.Fill([P(-0.46f, 0.36f), P(-0.46f, 0.08f), P(-0.32f, 0.10f), P(-0.32f, 0.385f)], ink, 0.85f);
            foreach (float x in (ReadOnlySpan<float>)[0.10f, 0.38f]) pen.Fill([P(x, 0.06f), P(x + 0.10f, 0.05f), P(x + 0.10f, 0.17f), P(x, 0.18f)], ink, 0.75f);
            // A chimney, and what comes out of it.
            pen.Fill([P(0.26f, -0.44f), P(0.26f, -0.66f), P(0.36f, -0.67f), P(0.36f, -0.44f)], ink, 0.85f);
            pen.Stroke(Pen.Smooth([P(0.31f, -0.70f), P(0.39f, -0.82f), P(0.30f, -0.93f), P(0.40f, -1.08f)], 4), 0.9f * unit, ink, 0.6f);
        }
    }

    /// <summary>The walls of a house seen from above, and its ridge.</summary>
    public void Plan(Vector2[] walls, Vector2[] ridge)
    {
        pen.Fill(walls, Roof, 0.30f);
        for (int i = 0; i < 4; i++) pen.Line(walls[i], walls[(i + 1) % 4], 2.2f * unit, 2.2f * unit, ink, 0.95f);
        pen.Line(ridge[0], ridge[1], unit, unit, ink, 0.5f);
    }

    /// <summary>A tree from far away.</summary>
    public void Dot(Vector2 at, bool dark) => pen.Line(at, at + new Vector2(0, 0.4f * unit), 4.2f * unit, 4.2f * unit, dark ? Dark : Green, 0.62f);

    public void Well(Vector2 at)
    {
        Ring(at, 3.4f, 1.4f);
        Ring(at, 0.8f, 1.6f);
    }

    public void Tuft(Vector2 at, Random dice)
    {
        for (int i = -1; i <= 1; i++)
            pen.Stroke([at + new Vector2(i * 1.7f, 0) * unit, at + new Vector2(i * 3.0f, -4.2f - dice.NextSingle() * 2 + MathF.Abs(i) * 1.6f) * unit], 1.0f * unit, ink, 0.55f, 0.8f);
    }

    public void Ring(Vector2 at, float radius, float wide, float cover = 0.95f)
    {
        const int parts = 20;
        for (int i = 0; i < parts; i++) pen.Line(Spot(i), Spot(i + 1), wide * unit, wide * unit, ink, cover);
        Vector2 Spot(int i) => at + new Vector2(MathF.Cos(i * MathF.Tau / parts), MathF.Sin(i * MathF.Tau / parts)) * radius * unit;
    }

    /// <summary>North, east, south and west.</summary>
    public void Compass(Vector2 middle, float size)
    {
        float s = size * unit;
        for (int i = 0; i < 8; i++)
        {
            // Four long points and four short ones, each with a dark half.
            float a = i * MathF.PI / 4 - MathF.PI / 2, far = i % 2 == 0 ? s : 0.52f * s;
            Vector2 Way(float turn, float length) => middle + new Vector2(MathF.Cos(a + turn), MathF.Sin(a + turn)) * length;
            pen.Fill([middle, Way(-0.4f, 0.24f * s), Way(0, far)], new(0.93f, 0.88f, 0.75f), 0.9f);
            pen.Fill([middle, Way(0.4f, 0.24f * s), Way(0, far)], ink, 0.9f);
            Around([middle, Way(-0.4f, 0.24f * s), Way(0, far), Way(0.4f, 0.24f * s)], 1);
        }
        Ring(middle, size * 0.66f, 0.9f, 0.6f);
        foreach (var (letter, way) in (ReadOnlySpan<(string, Vector2)>)[("N", new(0, -1.12f)), ("E", new(1.26f, 0.16f)), ("S", new(0, 1.46f)), ("W", new(-1.28f, 0.16f))])
            foreach (var stroke in Letters.Lay(letter, middle + way * s, size * 0.30f * unit)) pen.Write(stroke, 1.7f * unit, ink);
    }

    private void Around(ReadOnlySpan<Vector2> shape, float wide)
    {
        for (int i = 1; i < shape.Length; i++) pen.Line(shape[i - 1], shape[i], wide * unit, wide * unit * 0.85f, ink, 0.92f);
    }
}
