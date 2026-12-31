using System.Numerics;

namespace Axiom.Core.Sdf;

/// <summary>Two balls of different size and the skin stretched over them: legs, necks, tails and snouts.</summary>
public sealed class Limb(Vector3 from, float first, Vector3 to, float second) : SdfNode
{
    private readonly Vector3 way = to - from;
    private readonly float length2 = Vector3.DistanceSquared(from, to), wider = first - second;

    public override Bounds Bounds => new(Vector3.Min(from - new Vector3(first), to - new Vector3(second)), Vector3.Max(from + new Vector3(first), to + new Vector3(second)));

    public override float Distance(Vector3 p)
    {
        // One ball inside the other.
        if (length2 <= wider * wider) return first > second ? Vector3.Distance(p, from) - first : Vector3.Distance(p, to) - second;
        float a2 = length2 - wider * wider, il2 = 1 / length2;
        var pa = p - from;
        float y = Vector3.Dot(pa, way), z = y - length2;
        float x2 = (pa * length2 - way * y).LengthSquared(), y2 = y * y * length2, z2 = z * z * length2;
        float k = MathF.Sign(wider) * wider * wider * x2;
        if (MathF.Sign(z) * a2 * z2 > k) return MathF.Sqrt(x2 + z2) * il2 - second;
        if (MathF.Sign(y) * a2 * y2 < k) return MathF.Sqrt(x2 + y2) * il2 - first;
        return (MathF.Sqrt(x2 * a2 * il2) + y * wider) * il2 - first;
    }
}
