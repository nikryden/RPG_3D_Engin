using System.Numerics;

namespace Axiom.Core.Sdf;

public enum MaterialKind { Plain, Metal, Wood, Stone, Glass, Ground, Leaf, Cloth, Bark, Foliage, Rock, Grass, Skin, Hair, Eye, Leather, Straw, Petal, Plaster }

/// <summary>A surface described by numbers; the shader turns them into a pattern.</summary>
public sealed record Material(
    string Name,
    MaterialKind Kind,
    Vector3 Color,
    float Roughness = 0.7f,
    float Scale = 1,
    float Glow = 0,
    float Density = 1000);

/// <summary>One shape with one material. Cell is the mesh detail in meters. Things pass through parts that are not solid.</summary>
public sealed record ModelPart(string Name, Material Material, float Cell, SdfNode Shape, bool Solid = true);

public sealed record PointLight(Vector3 Position, Vector3 Color, float Power);

public sealed record Model(string Name, IReadOnlyList<ModelPart> Parts, PointLight? Light, Plant? Plant = null)
{
    /// <summary>Leaves and blossoms that grow over forms.</summary>
    public IReadOnlyList<Growth> Growths { get; init; } = [];
    /// <summary>Where smoke rises.</summary>
    public IReadOnlyList<Vector3> Smokes { get; init; } = [];
}
