using System.Numerics;
using Axiom.Core.People;

namespace Axiom.Sim;

/// <summary>A ladder in the world. Foot and Top are the middles of its ends. Up says how far the feet are, from 0 to 1.</summary>
internal readonly record struct Ladder(Vector3 Foot, Vector3 Top)
{
    /// <summary>Meters per second, and how far the body hangs back.</summary>
    public const float Speed = 0.75f;
    private const float Away = Climbing.LadderAway, Step = 0.30f;

    /// <summary>The ladder between where people hold on below, and where they stand above.</summary>
    public static Ladder Between(Vector3 low, Vector3 landing)
    {
        var ahead = Vector3.Normalize((landing - low) with { Y = 0 });
        return new(low + ahead * Away, landing - ahead * Step);
    }

    /// <summary>The way somebody faces who climbs it.</summary>
    public Vector3 Ahead => Vector3.Normalize((Top - Foot) with { Y = 0 });
    public float Facing => MathF.Atan2(Ahead.X, Ahead.Z);
    public float Length => Vector3.Distance(Foot, Top);

    /// <summary>Where the feet of somebody are who hangs on it.</summary>
    public Vector3 At(float up) => Vector3.Lerp(Foot, Top, up) - Ahead * Away;
    /// <summary>Where they step on or off at the top.</summary>
    public Vector3 Landing => Top + Ahead * Step;

    /// <summary>Off goes from 0 to 1 between the ladder and the floor above.</summary>
    public Climb Pose(Vector3 feet, float up, float off = 0) =>
        new(ClimbKind.Ladder, off, feet, Length, up * Length / Climbing.LadderStride, MathF.Atan2(((Top - Foot) with { Y = 0 }).Length(), Top.Y - Foot.Y));
}
