using System.Numerics;

namespace Axiom.Core.Charts;

/// <summary>Drawings of large buildings. Each stands on its foot, and a size of 1 is its height.</summary>
internal sealed partial class Symbols
{
    /// <summary>Colors a shape and draws its outline.</summary>
    private void Shape(Vector2[] shape, Vector3 color, float cover = 0.9f, float wide = 1.3f)
    {
        pen.Fill(shape, color, cover);
        Around([.. shape, shape[0]], wide);
    }

    private Vector3 Masonry(Vector2 at, float shade) => Vector3.Lerp(Vector3.Lerp(Clear(at), new(0.90f, 0.85f, 0.74f), 0.6f), Shade, shade);

    /// <summary>A round tower: walls, and either a pointed roof or battlements.</summary>
    private void Turret(Func<float, float, Vector2> p, float x, float foot, float top, float half, bool pointed)
    {
        Shape([p(x - half, foot), p(x - half, top), p(x + half, top), p(x + half, foot)], Masonry(p(x, foot), 0));
        pen.Fill([p(x + half * 0.2f, foot), p(x + half * 0.2f, top), p(x + half, top), p(x + half, foot)], Shade, 0.38f);
        if (pointed) Shape([p(x - half * 1.35f, top), p(x, top + half * 3.1f), p(x + half * 1.35f, top)], Roof, 0.75f);
        else Shape([.. Teeth(p, x - half * 1.25f, x + half * 1.25f, top, half * 0.55f, 3)], Masonry(p(x, top), 0.15f));
        pen.Line(p(x, float.Lerp(foot, top, 0.55f)), p(x, float.Lerp(foot, top, 0.72f)), 1.7f * unit, 1.7f * unit, ink, 0.85f);
    }

    /// <summary>Battlements from one side to the other.</summary>
    private static IEnumerable<Vector2> Teeth(Func<float, float, Vector2> p, float left, float right, float top, float high, int count)
    {
        yield return p(left, top);
        float step = (right - left) / (count * 2 - 1);
        for (int i = 0; i < count; i++)
        {
            float x = left + 2 * i * step;
            yield return p(x, top + high);
            yield return p(x + step, top + high);
            if (i == count - 1) break;
            yield return p(x + step, top + high * 0.45f);
            yield return p(x + 2 * step, top + high * 0.45f);
        }
        yield return p(right, top);
    }

    public void Castle(Vector2 foot, float size)
    {
        float s = size * unit;
        Vector2 P(float x, float y) => foot + new Vector2(x, -y) * s;
        Turret(P, -0.24f, 0.2f, 0.62f, 0.075f, true);
        Turret(P, 0.24f, 0.2f, 0.62f, 0.075f, true);
        // The hall behind the wall.
        Shape([P(-0.17f, 0.2f), P(-0.17f, 0.52f), P(0.17f, 0.52f), P(0.17f, 0.2f)], Masonry(foot, 0.1f));
        Shape([P(-0.21f, 0.51f), P(-0.13f, 0.72f), P(0.13f, 0.72f), P(0.21f, 0.51f)], Roof, 0.75f);
        Shape([P(0.42f, 0), P(-0.42f, 0), .. Teeth(P, -0.42f, 0.42f, 0.26f, 0.08f, 8)], Masonry(foot, 0));
        pen.Fill([P(-0.07f, 0), P(-0.07f, 0.12f), P(0, 0.18f), P(0.07f, 0.12f), P(0.07f, 0)], ink, 0.9f);
        Turret(P, -0.42f, -0.03f, 0.48f, 0.095f, true);
        Turret(P, 0.42f, -0.03f, 0.48f, 0.095f, true);
        pen.Line(P(0, 0.72f), P(0, 1), 1.2f * unit, 1.0f * unit, ink);
        Shape([P(0, 1), P(0.17f, 0.95f), P(0, 0.88f)], new(0.62f, 0.17f, 0.10f), 0.9f, 0.9f);
    }

    public void Tower(Vector2 foot, float size)
    {
        float s = size * unit;
        Vector2 P(float x, float y) => foot + new Vector2(x, -y) * s;
        Turret(P, 0, 0, 0.72f, 0.17f, false);
        pen.Fill([P(-0.06f, 0), P(-0.06f, 0.14f), P(0, 0.2f), P(0.06f, 0.14f), P(0.06f, 0)], ink, 0.9f);
        pen.Line(P(0, 0.8f), P(0, 1.1f), 1.1f * unit, 0.9f * unit, ink);
        Shape([P(0, 1.1f), P(0.22f, 1.03f), P(0, 0.95f)], new(0.62f, 0.17f, 0.10f), 0.9f, 0.9f);
    }

    public void Church(Vector2 foot, float size)
    {
        float s = size * unit;
        Vector2 P(float x, float y) => foot + new Vector2(x, -y) * s;
        Shape([P(-0.1f, 0), P(-0.1f, 0.27f), P(0.45f, 0.27f), P(0.45f, 0)], Masonry(foot, 0.1f));
        Shape([P(-0.1f, 0.26f), P(-0.06f, 0.47f), P(0.40f, 0.47f), P(0.49f, 0.26f)], Roof, 0.72f);
        for (int i = 0; i < 3; i++) pen.Line(P(0.06f + i * 0.14f, 0.08f), P(0.06f + i * 0.14f, 0.18f), 1.8f * unit, 1.8f * unit, ink, 0.8f);
        Shape([P(-0.32f, -0.02f), P(-0.32f, 0.5f), P(-0.08f, 0.5f), P(-0.08f, -0.02f)], Masonry(foot, 0));
        Shape([P(-0.35f, 0.5f), P(-0.2f, 0.92f), P(-0.05f, 0.5f)], Roof, 0.75f);
        pen.Fill([P(-0.25f, 0), P(-0.25f, 0.13f), P(-0.2f, 0.18f), P(-0.15f, 0.13f), P(-0.15f, 0)], ink, 0.9f);
        pen.Line(P(-0.2f, 0.92f), P(-0.2f, 1.14f), 1.4f * unit, 1.4f * unit, ink);
        pen.Line(P(-0.27f, 1.06f), P(-0.13f, 1.06f), 1.4f * unit, 1.4f * unit, ink);
    }

    /// <summary>A large tree with small houses in it.</summary>
    public void TreeTown(Vector2 foot, float size)
    {
        float s = size * unit;
        Vector2 P(float x, float y) => foot + new Vector2(x, -y) * s;
        Leafy(foot, size, new Random(4));
        Shape([P(-0.13f, 0), P(-0.06f, 0.16f), P(-0.07f, 0.4f), P(0.07f, 0.4f), P(0.06f, 0.16f), P(0.13f, 0)], Shade, 0.9f);
        pen.Line(P(-0.36f, 0.32f), P(0.36f, 0.32f), 2.2f * unit, 2.2f * unit, ink);
        foreach (float x in (ReadOnlySpan<float>)[-0.24f, 0.22f])
        {
            Shape([P(x - 0.09f, 0.33f), P(x - 0.09f, 0.45f), P(x + 0.09f, 0.45f), P(x + 0.09f, 0.33f)], Masonry(foot, 0));
            Shape([P(x - 0.13f, 0.45f), P(x, 0.60f), P(x + 0.13f, 0.45f)], Roof, 0.8f);
        }
    }

    /// <summary>A stone that people put up long ago.</summary>
    public void Stone(Vector2 foot, float size)
    {
        float s = size * unit;
        Vector2 P(float x, float y) => foot + new Vector2(x, -y) * s;
        Vector2[] shape = [P(-0.19f, 0), P(-0.17f, 0.62f), P(-0.03f, 1), P(0.13f, 0.78f), P(0.20f, 0)];
        Shape(shape, Masonry(foot, 0.15f), 0.9f, MathF.Min(1.3f, size * 0.12f));
        pen.Fill([P(0.03f, 0), P(0.02f, 0.92f), P(0.13f, 0.78f), P(0.20f, 0)], Shade, 0.4f);
    }
}
