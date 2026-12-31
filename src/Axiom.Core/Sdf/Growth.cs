namespace Axiom.Core.Sdf;

/// <summary>Star: flat petals around a heart. Rose: rings of petals. Bell: hangs open. Ball: a round fruit or bud. Ear: grain with long hairs.</summary>
public enum BlossomShape { Star, Rose, Bell, Ball, Ear }

/// <summary>Along: up the upper part of each stem. Tips: a globe on top of each stem. Twigs: spread over the last branches.</summary>
public enum BlossomPlace { Twigs, Along, Tips }

/// <summary>
/// Blossoms or fruit on a plant. Count is for each stem or twig, Size is one blossom from side to side, and Spread is
/// how far they stand from the stem, both in meters.
/// </summary>
public sealed record Blossoms(Material Petal, BlossomPlace Place, BlossomShape Shape = BlossomShape.Star, int Count = 1,
    float Size = 0.03f, float Spread = 0.01f, float From = 0.5f, int Petals = 5)
{
    /// <summary>The share of stems or twigs that carry any, 0 to 1.</summary>
    public float Share { get; init; } = 1;
}

/// <summary>
/// Leaves, or blossoms when there is a Shape for them, that grow over the surface of a form: ivy on a wall, a hedge,
/// a cushion of flowers. Density is per square meter. Within limits where they grow.
/// </summary>
public sealed record Growth(string Name, Material Material, SdfNode Form, SdfNode? Within)
{
    public float Density { get; init; } = 500;
    public float Length { get; init; } = 0.06f;
    public float Width { get; init; } = 0.045f;
    /// <summary>How thick the layer is, in meters.</summary>
    public float Depth { get; init; } = 0.10f;
    /// <summary>The share of the surface that is covered, 0 to 1. The rest stays free in patches.</summary>
    public float Cover { get; init; } = 1;
    /// <summary>Size of the patches and lumps, in meters.</summary>
    public float Patch { get; init; } = 0.7f;
    public int Seed { get; init; } = 1;
    public BlossomShape? Shape { get; init; }
    public int Petals { get; init; } = 5;
}
