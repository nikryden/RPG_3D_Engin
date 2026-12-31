using System.Numerics;

namespace Axiom.Core.Sdf;

/// <summary>A piece of a trunk, upright: not quite round, with a few knots, and a little thicker at one end. The bark is drawn by the shader.</summary>
public sealed class Log(float radius, float height, int seed) : SdfNode
{
    private readonly float first = Grain.Dice(seed, 1) * MathF.Tau, second = Grain.Dice(seed, 2) * MathF.Tau, lean = (Grain.Dice(seed, 3) - 0.5f) * 0.10f;
    public override Bounds Bounds => Bounds.Around(new(radius * 1.2f, height / 2, radius * 1.2f));
    public override float Slope => 1.15f;

    /// <summary>How far the bark is from the heart, at a height and in a direction.</summary>
    private float Wide(Vector3 p)
    {
        float a = MathF.Atan2(p.Z, p.X), wide = 1 + 0.045f * MathF.Sin(2 * a + first) + 0.03f * MathF.Sin(3 * a + second) + 0.012f * MathF.Sin(7 * a + first * 3) + lean * p.Y / height;
        // Where branches were cut off.
        for (int i = 0; i < 2; i++)
        {
            float off = MathF.IEEERemainder(a - Grain.Dice(seed, 5, i) * MathF.Tau, MathF.Tau) * radius, up = p.Y - (Grain.Dice(seed, 6, i) - 0.5f) * height * 0.7f;
            wide += 0.09f * MathF.Exp(-(off * off + up * up) / (radius * radius * 0.06f));
        }
        return wide * radius;
    }

    public override float Distance(Vector3 p) => Shape2D.Extrude(new Vector2(p.X, p.Z).Length() - Wide(p), p.Y, height);

    public override Grain GrainAt(Vector3 p) => new(Vector3.UnitY, Grain.Dice(seed, 9), 0) { Heart = new Vector2(p.X, p.Z) / Wide(p) };
}
