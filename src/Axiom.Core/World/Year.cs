using System.Numerics;

namespace Axiom.Core.World;

public enum Season { Spring, Summer, Autumn, Winter }

/// <summary>
/// What the time of the year alone decides. It runs from 0, the first day of spring, to 1. Everything here is smooth and
/// goes round in a circle, so nothing ever jumps from one day to the next.
/// </summary>
public static class Year
{
    /// <summary>The coldest moment, in the middle of winter.</summary>
    private const float Coldest = 0.875f;

    public static Season SeasonAt(float time) => (Season)((int)(time * 4) & 3);
    /// <summary>How far the season has come, 0 to 1.</summary>
    public static float PartAt(float time) => time * 4 % 1;
    public static float At(Season season, float part) => ((int)season + Math.Clamp(part, 0, 0.999f)) / 4;

    /// <summary>How much it is spring, summer, autumn and winter. Together they are 1. They fade into each other.</summary>
    public static Vector4 Weights(float time)
    {
        const float fade = 0.06f;
        // How far the change at a border has come, measured from half a year before it.
        float Past(float border) => Terrain.Smooth(-fade, fade, (time - border + 1.5f) % 1 - 0.5f);
        float a = Past(0), b = Past(0.25f), c = Past(0.5f), d = Past(0.75f);
        return time switch
        {
            < 0.125f or >= 0.875f => new(a, 0, 0, 1 - a),
            < 0.375f => new(1 - b, b, 0, 0),
            < 0.625f => new(0, 1 - c, c, 0),
            _ => new(0, 0, 1 - d, d),
        };
    }

    /// <summary>1 in the middle of winter, -1 in the middle of summer.</summary>
    public static float Winter(float time) => MathF.Cos((time - Coldest) * MathF.Tau);

    /// <summary>How warm a usual day is, in degrees Celsius: about -5 in winter and 20 in summer.</summary>
    public static float Warmth(float time) => 7.5f - 12.5f * Winter(time);

    /// <summary>How many leaves the trees have. They sprout in spring and have all fallen before winter.</summary>
    public static float Leaves(float time) => Terrain.Smooth(0.035f, 0.19f, time) * (1 - Terrain.Smooth(0.60f, 0.735f, time));
    /// <summary>How far leaves have turned yellow and red.</summary>
    public static float Turned(float time) => Terrain.Smooth(0.49f, 0.67f, time);
    /// <summary>How yellow and dead the grass is. It sleeps from late autumn until spring.</summary>
    public static float Dormant(float time) => time > 0.4f ? Terrain.Smooth(0.53f, 0.79f, time) : 1 - Terrain.Smooth(0.01f, 0.13f, time);
    /// <summary>How young and bright leaves and grass are.</summary>
    public static float Fresh(float time) => Terrain.Smooth(0.02f, 0.08f, time) * (1 - Terrain.Smooth(0.15f, 0.30f, time));
    /// <summary>How many flowers are open.</summary>
    public static float Bloom(float time) => Terrain.Smooth(0.07f, 0.17f, time) * (1 - Terrain.Smooth(0.48f, 0.60f, time));
    /// <summary>How many of the blossoms are open that come before the fruit, on apple trees for example.</summary>
    public static float Blossom(float time) => Terrain.Smooth(0.055f, 0.10f, time) * (1 - Terrain.Smooth(0.155f, 0.21f, time));
    /// <summary>How much of the fruit hangs on the trees.</summary>
    public static float Fruit(float time) => Terrain.Smooth(0.33f, 0.46f, time) * (1 - Terrain.Smooth(0.56f, 0.66f, time));
    /// <summary>How high the crops on the field are. They are harvested in autumn.</summary>
    public static float Crops(float time) => Terrain.Smooth(0.04f, 0.26f, time) * (1 - Terrain.Smooth(0.60f, 0.66f, time));
    /// <summary>How green the lily pads are on the water. In winter only their roots live.</summary>
    public static float Pads(float time) => Terrain.Smooth(0.08f, 0.20f, time) * (1 - Terrain.Smooth(0.60f, 0.72f, time));
    /// <summary>How many leaves are falling right now.</summary>
    public static float Falling(float time) => Terrain.Smooth(0.55f, 0.63f, time) * (1 - Terrain.Smooth(0.69f, 0.75f, time));

    /// <summary>How many fallen leaves lie around. Over the winter they rot, and new grass covers the rest.</summary>
    public static float Litter(float time) => time > 0.4f
        ? Terrain.Smooth(0.58f, 0.73f, time) * (1 - 0.5f * Terrain.Smooth(0.75f, 1, time))
        : 0.5f * (1 - Terrain.Smooth(0, 0.17f, time));
}
