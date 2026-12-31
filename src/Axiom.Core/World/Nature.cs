using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// The season and the cold as everything that is drawn needs them. Plants: how many leaves trees have, how far those have
/// turned, how fresh leaves and grass are, and how parched. Cold: the temperature, the thickness of ice in meters, how much
/// it melts, and white frost. Strewn: fallen leaves on the ground, open flowers, how dead the grass is, and leaves in the air.
/// Ripe: blossoms of fruit trees, and their fruit. The rest is free. All but the first two of Cold run from 0 to 1.
/// </summary>
public readonly record struct Nature(Vector4 Plants, Vector4 Cold, Vector4 Strewn, Vector4 Ripe)
{
    /// <summary>A mild day in summer, for looking at single models.</summary>
    public static Nature Summer { get; } = new(new(1, 0, 0, 0), new(18, 0, 0, 0), new(0, 1, 0, 0), new(0, 1, 0, 0));

    public static Nature Of(Climate climate)
    {
        float t = climate.Time;
        return new(new(Year.Leaves(t), Year.Turned(t), Year.Fresh(t), climate.Parched),
            new(climate.Temperature, climate.Ice, climate.Thaw, climate.Rime),
            new(Year.Litter(t), Year.Bloom(t), Year.Dormant(t), Year.Falling(t)), new(Year.Blossom(t), Year.Fruit(t), 0, 0));
    }
}
