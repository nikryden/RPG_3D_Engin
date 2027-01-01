using System.Numerics;

namespace Axiom.Core.Sdf;

/// <summary>Boards side by side: they run along X and are stacked along Y. Each is a little shorter, thicker or more askew than the next.</summary>
public sealed class Boards(float length, float height, float thickness, float wide) : SdfNode
{
    private readonly int count = Math.Max((int)MathF.Round(height / wide), 1);
    private float Step => height / count;
    public override Bounds Bounds => Bounds.Around(new(length / 2, height / 2 + 0.01f, thickness * 0.65f + 0.004f));
    public override float Slope => 1.1f;

    private float Board(int i, Vector3 p)
    {
        float D(int k) => Grain.Dice(i, 7, count, k) - 0.5f;
        float y = p.Y - (i + 0.5f) * Step + height / 2 + p.X * D(1) * 0.010f / length;
        var q = Vector3.Abs(new Vector3(p.X - D(2) * 0.02f, y, p.Z - D(3) * thickness * 0.22f)) - new Vector3(length / 2 - 0.012f - 0.02f * MathF.Abs(D(4)), Step * 0.485f, thickness / 2) + new Vector3(0.006f);
        return Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0) - 0.006f;
    }

    private (float Far, int Board) Nearest(Vector3 p)
    {
        int near = Math.Clamp((int)MathF.Floor((p.Y + height / 2) / Step), 0, count - 1), best = near;
        float d = Board(near, p);
        for (int i = Math.Max(near - 1, 0); i <= Math.Min(near + 1, count - 1); i++)
            if (i != near && Board(i, p) is var e && e < d) (d, best) = (e, i);
        return (d, best);
    }

    public override float Distance(Vector3 p) => Nearest(p).Far;
    public override Grain GrainAt(Vector3 p)
    {
        int i = Nearest(p).Board;
        float edge = Step / 2 - MathF.Abs(p.Y - (i + 0.5f) * Step + height / 2);
        return new(Vector3.UnitX, Grain.Dice(i, 3, count), Math.Clamp(1.35f - edge / 0.024f, 0, 1));
    }
}

/// <summary>A barrel of staves. It is Radius wide in the middle, and Bulge (0 to 1) says how much narrower it gets at the ends.
/// Without staves it is smooth, as a hoop is.</summary>
public sealed class Cask(float radius, float height, float bulge, int staves) : SdfNode
{
    public override Bounds Bounds => Bounds.Around(new(radius, height / 2, radius));
    public override float Slope => 1.2f;

    private float Joint(Vector3 p)
    {
        if (staves == 0) return 1;
        float sector = MathF.Tau / staves, a = MathF.Atan2(p.Z, p.X) / sector;
        return (0.5f - MathF.Abs(Grain.Frac(a) - 0.5f)) * sector * radius;
    }

    public override float Distance(Vector3 p)
    {
        float t = Math.Clamp(p.Y * 2 / height, -1, 1), wide = radius * (1 - bulge * t * t);
        float groove = 0.007f * MathF.Max(1 - Joint(p) / 0.016f, 0);
        return Shape2D.Extrude(new Vector2(p.X, p.Z).Length() - wide + groove, p.Y, height);
    }

    public override Grain GrainAt(Vector3 p) =>
        new(Vector3.UnitY, Grain.Dice((int)MathF.Floor(MathF.Atan2(p.Z, p.X) / MathF.Tau * staves), 5), Math.Clamp(1 - Joint(p) / 0.014f, 0, 1));
}

/// <summary>Copies of a part in a row along X, around the middle.</summary>
public sealed class Row(int count, float step, SdfNode part) : SdfNode
{
    private readonly float first = -(count - 1) * step / 2;
    /// <summary>A part need not be made around the origin.</summary>
    private readonly float middle = part.Bounds.Center.X;
    public override Bounds Bounds => new(part.Bounds.Min + new Vector3(first, 0, 0), part.Bounds.Max - new Vector3(first, 0, 0));
    public override float Slope => part.Slope;

    private (float Far, int Copy) Nearest(Vector3 p)
    {
        // A part may be wider than a step, so its neighbors count too.
        int reach = 1 + (int)(part.Bounds.Size.X / 2 / step), near = Math.Clamp((int)MathF.Round((p.X - first - middle) / step), 0, count - 1);
        var best = (Far: float.MaxValue, Copy: near);
        for (int i = Math.Max(near - reach, 0); i <= Math.Min(near + reach, count - 1); i++)
            if (part.Distance(p - new Vector3(first + i * step, 0, 0)) is var d && d < best.Far) best = (d, i);
        return best;
    }

    public override float Distance(Vector3 p) => Nearest(p).Far;
    public override Grain GrainAt(Vector3 p)
    {
        int i = Nearest(p).Copy;
        return part.GrainAt(p - new Vector3(first + i * step, 0, 0)).Part(i);
    }
}

/// <summary>Builds a part from round stones with joints between them. Size is that of a stone, and depth how far it stands out, in meters.</summary>
public sealed class Fieldstone(float size, float depth, SdfNode part) : SdfNode
{
    public override Bounds Bounds => part.Bounds.Grow(depth);
    public override float Slope => part.Slope + 5 * depth / size;

    /// <summary>The nearest stone, and how far it is to the joint, in parts of a stone.</summary>
    private (float Own, float Edge) Stone(Vector3 p)
    {
        // Stones lie flat: wider than high.
        var q = new Vector3(p.X, p.Y * 1.35f, p.Z) / size;
        int x = (int)MathF.Floor(q.X), y = (int)MathF.Floor(q.Y), z = (int)MathF.Floor(q.Z);
        float first = 9, second = 9, own = 0;
        for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = x + dx, cy = y + dy, cz = z + dz;
                    var middle = new Vector3(cx + 0.5f + (Grain.Dice(cx, cy, cz, 1) - 0.5f) * 0.75f, cy + 0.5f + (Grain.Dice(cx, cy, cz, 2) - 0.5f) * 0.75f, cz + 0.5f + (Grain.Dice(cx, cy, cz, 3) - 0.5f) * 0.75f);
                    float d = Vector3.Distance(q, middle);
                    if (d < first) (second, first, own) = (first, d, Grain.Dice(cx, cy, cz, 4));
                    else second = MathF.Min(second, d);
                }
        return (own, second - first);
    }

    public override float Distance(Vector3 p)
    {
        float d = part.Distance(p);
        if (d > depth * 1.6f) return d - depth;
        if (d < -depth) return d;
        var (own, edge) = Stone(p);
        float t = Math.Clamp(edge / 0.50f, 0, 1);
        return d - depth * MathF.Sqrt(1 - (1 - t) * (1 - t)) * (0.65f + 0.35f * own);
    }

    public override Grain GrainAt(Vector3 p)
    {
        var (own, edge) = Stone(p);
        return new(Vector3.UnitX, own, Math.Clamp(1 - (edge - 0.02f) / 0.13f, 0, 1));
    }
}

/// <summary>Lifts both ends of a roof. Amount is how far, over a length along X; what is below Low stays, and from High on it moves the whole way.</summary>
public sealed class Swoop(float amount, float length, float low, float high, SdfNode part) : SdfNode
{
    public override Bounds Bounds => new(part.Bounds.Min, part.Bounds.Max + new Vector3(0, amount * 1.2f, 0));
    public override float Slope => part.Slope * (1 + amount / (high - low) + 4.6f * amount / length);
    private Vector3 Back(Vector3 p)
    {
        float t = MathF.Min(MathF.Abs(p.X) * 2 / length, 1.08f), up = Math.Clamp((p.Y - low) / (high - low + amount), 0, 1);
        return p - new Vector3(0, amount * MathF.Pow(t, 2.3f) * up, 0);
    }
    public override float Distance(Vector3 p) => part.Distance(Back(p));
    public override Grain GrainAt(Vector3 p) => part.GrainAt(Back(p));
}
