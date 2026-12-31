using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.Sdf;

/// <summary>
/// The lid of a chest, a model of its own that is made in the place where it lies when shut. It turns around an axis
/// along X through the hinge, and its front edge goes up.
/// </summary>
public sealed record Lid(string Model, Vector3 Hinge)
{
    /// <summary>How the lid lies on the chest when it is open by an angle in radians.</summary>
    public Matrix4x4 At(float angle) => Matrix4x4.CreateTranslation(-Hinge) * Matrix4x4.CreateRotationX(-angle) * Matrix4x4.CreateTranslation(Hinge);

    /// <summary>Nobody falls into a chest, open or not: things rest on a board a little above the rim.</summary>
    internal Mesh Board(Bounds chest)
    {
        var middle = (chest.Min + chest.Max) / 2;
        return new Rise(new(middle.X, Hinge.Y + 0.07f, chest.Min.Z), new(middle.X, Hinge.Y + 0.07f, chest.Max.Z), chest.Size.X, false).Slope();
    }
}
