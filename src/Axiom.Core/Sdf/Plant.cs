namespace Axiom.Core.Sdf;

public enum CrownShape { Even, Cone, Dome }

/// <summary>
/// One generation of branches. They grow between From and To (0 to 1) along their parent. Angle is measured from
/// the parent's direction. Bend is how many degrees a branch turns towards the sky, or towards the ground when negative.
/// </summary>
public sealed record Branching(int Count, float Length)
{
    public float From { get; init; } = 0.1f;
    public float To { get; init; } = 1;
    public float Angle { get; init; } = 50;
    public float Bend { get; init; }
    public float Wander { get; init; } = 8;
    public float Thickness { get; init; } = 0.014f;
    public CrownShape Shape { get; init; }
    /// <summary>Grows left and right only, like the twigs of a spruce.</summary>
    public bool Flat { get; init; }
}

/// <summary>What grows on the last branches: needles, or leaves with a blade. Sizes in meters.</summary>
public sealed record Leaves(int Count, float Length, float Width, bool Needles);

/// <summary>A plant as a recipe: a trunk, generations of branches, and leaves. The seed makes each one different.</summary>
public sealed record Plant(Material Bark, Material Leaf, int Seed)
{
    public float Height { get; init; } = 5;
    public float Radius { get; init; } = 0.1f;
    public float Wander { get; init; } = 4;
    /// <summary>Several trunks from one foot make a shrub.</summary>
    public int Trunks { get; init; } = 1;
    /// <summary>How far apart several trunks stand, in meters, and how much they lean outward.</summary>
    public float Spread { get; init; }
    public float Lean { get; init; } = 1;
    /// <summary>When more than 0, the trunks stand in a row of this length along X, as crops do, and Spread is half its width.</summary>
    public float Row { get; init; }
    public IReadOnlyList<Blossoms> Blossoms { get; init; } = [];
    public IReadOnlyList<Branching> Branchings { get; init; } = [];
    public Leaves Leaves { get; init; } = new(20, 0.06f, 0.04f, false);
}
