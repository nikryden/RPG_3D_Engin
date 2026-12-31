using System.Numerics;

namespace Axiom.Core.World;

/// <summary>All light that comes from the sky at one moment. Colors are linear.</summary>
public sealed record Daylight
{
    /// <summary>Points towards the sun, also when it is below the horizon.</summary>
    public Vector3 SunDirection { get; init; }
    /// <summary>Points towards the light that casts shadows: the sun, or the moon at night.</summary>
    public Vector3 LightDirection { get; init; }
    public Vector3 LightColor { get; init; }
    public Vector3 Zenith { get; init; }
    public Vector3 Horizon { get; init; }
    /// <summary>Extra color of the sky around a low sun.</summary>
    public Vector3 Glow { get; init; }
    public Vector3 Ground { get; init; }
    public float Stars { get; init; }

    private static readonly Vector3 Moon = Vector3.Normalize(new(-0.45f, 0.62f, 0.5f));

    /// <summary>Neutral evening light for looking at single models.</summary>
    public static Daylight Studio { get; } = new()
    {
        SunDirection = Vector3.Normalize(new(-0.6f, 0.45f, 0.5f)),
        LightDirection = Vector3.Normalize(new(-0.6f, 0.45f, 0.5f)),
        LightColor = new(2.5f, 2.2f, 1.9f),
        Zenith = new(0.28f, 0.34f, 0.46f),
        Horizon = new(0.28f, 0.34f, 0.46f),
        Ground = new(0.12f, 0.11f, 0.10f),
    };

    /// <summary>
    /// The sun rises at 6 in the east (+X), and sets at 18. Winter is 1 in the middle of winter, when days are short and
    /// the sun stays low, and -1 in the middle of summer.
    /// </summary>
    public static Daylight At(float hour, float winter = 0)
    {
        float half = 6 - 1.8f * winter, noon = hour - 12;
        float angle = MathF.Abs(noon) <= half ? MathF.PI / 2 * (1 + noon / half) : MathF.PI * (1 + ((noon + 24) % 24 - half) / (24 - 2 * half));
        var sun = Vector3.Normalize(new(MathF.Cos(angle), MathF.Sin(angle), 0.35f + 0.30f * winter + 0.60f * MathF.Max(winter, 0) * winter));
        float height = sun.Y;
        float day = Terrain.Smooth(-0.12f, 0.35f, height);
        float dusk = MathF.Exp(-height * height * 28);
        float night = Terrain.Smooth(0.02f, -0.18f, height);

        var sunColor = Vector3.Lerp(new(2.6f, 0.85f, 0.28f), new(3.3f, 3.0f, 2.6f), Terrain.Smooth(0, 0.45f, height))
            * Terrain.Smooth(-0.04f, 0.06f, height);
        var moonColor = new Vector3(0.26f, 0.36f, 0.56f) * Terrain.Smooth(-0.05f, -0.2f, height);
        bool sunUp = height > -0.045f;
        var horizon = Vector3.Lerp(new(0.030f, 0.044f, 0.085f), new(0.50f, 0.64f, 0.80f), day);
        return new()
        {
            SunDirection = sun,
            LightDirection = sunUp ? sun with { Y = MathF.Max(sun.Y, 0.03f) } : Moon,
            LightColor = sunUp ? sunColor : moonColor,
            Zenith = Vector3.Lerp(new(0.010f, 0.017f, 0.042f), new(0.10f, 0.25f, 0.60f), day),
            Horizon = horizon,
            Glow = new Vector3(1.5f, 0.46f, 0.12f) * dusk,
            Ground = horizon * new Vector3(0.22f, 0.24f, 0.16f),
            Stars = night,
        };
    }
}
