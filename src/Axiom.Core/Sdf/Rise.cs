using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.Sdf;

/// <summary>
/// A way up in a house: stairs or a ladder. Foot is the middle of its lower end on the floor, and Top the middle of its
/// upper end, as high as the floor above. Both are in the model.
/// </summary>
public readonly record struct Rise(Vector3 Foot, Vector3 Top, float Width, bool Ladder)
{
    /// <summary>How many steps stairs of a height have. The model of the stairs has as many.</summary>
    public static int Steps(float height) => Math.Max((int)MathF.Round(height / 0.234f), 1);

    /// <summary>What bodies walk on: a slope, because single steps would shake everybody who climbs them.</summary>
    internal Mesh Slope()
    {
        const float thick = 0.12f;
        var ahead = Vector3.Normalize((Top - Foot) with { Y = 0 });
        var side = new Vector3(ahead.Z, 0, -ahead.X) * (Width / 2);
        Vector3 down = new(0, thick, 0), a = Foot - side, b = Foot + side, c = Top + side, d = Top - side;
        Vector3[] points = [a, b, c, d, a - down, b - down, c - down, d - down];
        uint[] indices = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7];
        return new([.. points.Select(p => new Vertex(p, Vector3.UnitY))], indices);
    }
}
