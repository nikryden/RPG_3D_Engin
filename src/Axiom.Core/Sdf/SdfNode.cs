using System.Numerics;

namespace Axiom.Core.Sdf;

/// <summary>
/// A shape described by math: negative inside, positive outside, zero on the surface.
/// </summary>
public abstract class SdfNode
{
    /// <summary>Distance (or a safe estimate) from <paramref name="p"/> to the surface.</summary>
    public abstract float Distance(Vector3 p);

    /// <summary>A box that contains the whole surface.</summary>
    public abstract Bounds Bounds { get; }

    /// <summary>How fast Distance can change per meter. 1 for true distances; the mesher skips space with it.</summary>
    public virtual float Slope => 1;

    /// <summary>Which beam, board or stone a place belongs to. Wood grows along the longest side.</summary>
    public virtual Grain GrainAt(Vector3 p)
    {
        var s = Bounds.Size;
        return new(s.X >= s.Y && s.X >= s.Z ? Vector3.UnitX : s.Y >= s.Z ? Vector3.UnitY : Vector3.UnitZ, 0.5f, -1);
    }

    /// <summary>Direction pointing straight out of the surface.</summary>
    public Vector3 Normal(Vector3 p, float step)
    {
        // Four samples at the corners of a tetrahedron.
        Vector3 a = new(1, -1, -1), b = new(-1, -1, 1), c = new(-1, 1, -1), d = new(1, 1, 1);
        var n = a * Distance(p + a * step) + b * Distance(p + b * step)
              + c * Distance(p + c * step) + d * Distance(p + d * step);
        float length = n.Length();
        return length > 1e-12f ? n / length : Vector3.UnitY;
    }
}
