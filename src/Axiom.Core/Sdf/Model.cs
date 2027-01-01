using System.Numerics;

namespace Axiom.Core.Sdf;

public enum MaterialKind { Plain, Metal, Wood, Stone, Glass, Ground, Leaf, Cloth, Bark, Foliage, Rock, Grass, Skin, Hair, Eye, Leather, Straw, Petal, Plaster, Ember, Pane, Planks, Brick, Log, Fur, Scales, Fin, Slick, Wing, Lily, Canopy, Shingle, Bread, Meat, Fruit, Cheese, Wool, Flag, Well }

/// <summary>Beech: oval with small teeth. Oak: round lobes. Lance: long and narrow. Ivy: three points. Needle: not cut out. Straw: a few stalks that lie down a roof. The numbers are used in leaf.hlsl.</summary>
public enum LeafShape { Beech, Oak, Lance, Ivy, Needle, Straw }

/// <summary>A surface described by numbers; the shader turns them into a pattern.</summary>
public sealed record Material(
    string Name,
    MaterialKind Kind,
    Vector3 Color,
    float Roughness = 0.7f,
    float Scale = 1,
    float Glow = 0,
    float Density = 1000)
{
    /// <summary>The outline of leaves, for foliage.</summary>
    public LeafShape Leaf { get; init; }
    /// <summary>The color of the leaves in autumn. Black is the usual one for their shape, and below 0 they stay green all year.</summary>
    public Vector3 Autumn { get; init; }
    /// <summary>For petals: 0 opens with the other flowers, 1 is a blossom in spring and 2 is fruit.</summary>
    public int Ripens { get; init; }
    /// <summary>True for leaves that turn yellow or red, and fall.</summary>
    public bool Sheds => Kind == MaterialKind.Foliage && Leaf is not (LeafShape.Needle or LeafShape.Straw) && Autumn.X >= 0;
}

/// <summary>One shape with one material. Cell is the mesh detail in meters. Things pass through parts that are not solid. Bone carries the whole part, on animals.</summary>
public sealed record ModelPart(string Name, Material Material, float Cell, SdfNode Shape, bool Solid = true, string? Bone = null);

public sealed record PointLight(Vector3 Position, Vector3 Color, float Power);

public sealed record Model(string Name, IReadOnlyList<ModelPart> Parts, PointLight? Light, Plant? Plant = null)
{
    /// <summary>Leaves and blossoms that grow over forms.</summary>
    public IReadOnlyList<Growth> Growths { get; init; } = [];
    /// <summary>For roofs: the size of the room below. See <see cref="World.Room"/>.</summary>
    public Vector4? Room { get; init; }
    /// <summary>Stairs and ladders.</summary>
    public IReadOnlyList<Rise> Rises { get; init; } = [];
    /// <summary>For chests.</summary>
    public Lid? Lid { get; init; }
    /// <summary>The middle of a handle along X, for things that are carried in one hand.</summary>
    public Vector3? Grip { get; init; }
    /// <summary>The bones of an animal.</summary>
    public Beasts.Rig? Rig { get; init; }
    /// <summary>Where smoke rises.</summary>
    public IReadOnlyList<Vector3> Smokes { get; init; } = [];
    /// <summary>For wells: the radius of the shaft, and how far the water is below the ground.</summary>
    public Vector2? Pit { get; init; }
    /// <summary>Cloth that hangs or flies.</summary>
    public IReadOnlyList<World.Sheet> Sheets { get; init; } = [];
    /// <summary>Where flames burn, and how wide the fire is there.</summary>
    public IReadOnlyList<Vector4> Fires { get; init; } = [];
}
