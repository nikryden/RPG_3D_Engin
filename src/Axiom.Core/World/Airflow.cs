using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// The wind at every place and moment, in meters per second. There is only this one: grass, trees, smoke, flames, cloth,
/// hair and the sound all follow it. Gusts travel over the land with it, it veers as they pass, and eddies lift and drop
/// it a little. Must match AirAt in vertex.hlsl.
/// </summary>
public static class Airflow
{
    /// <summary>Meters per second when <see cref="Weather.Wind"/> is 1, and how fast gusts travel.</summary>
    public const float Speed = 6, Travel = 7;

    /// <summary>How hard it blows, where 1 is the wind of a weather with strength 1.</summary>
    public static float Gust(Vector2 xz, float seconds, float strength)
    {
        var at = xz - Weather.WindDirection * (seconds * Travel);
        return strength * (0.35f + 2 * Noise2(at * 0.055f) * Noise2(at * 0.19f + new Vector2(5)));
    }

    /// <summary>Where it blows to. It swings to both sides of <see cref="Weather.WindDirection"/>.</summary>
    public static Vector2 Way(Vector2 xz, float seconds)
    {
        var at = xz - Weather.WindDirection * (seconds * Travel);
        var (sin, cos) = MathF.SinCos((Noise2(at * 0.021f + new Vector2(40)) - 0.5f) * 1.7f + (Noise2(at * 0.13f + new Vector2(9)) - 0.5f) * 1.0f);
        var w = Weather.WindDirection;
        return new(w.X * cos - w.Y * sin, w.X * sin + w.Y * cos);
    }

    public static Vector3 At(Vector3 p, float seconds, float strength)
    {
        Vector2 xz = new(p.X, p.Z), way = Way(xz, seconds), at = xz - Weather.WindDirection * (seconds * Travel);
        float gust = Gust(xz, seconds, strength), lift = (ValueNoise(new(at.X * 0.25f, p.Y * 0.3f + seconds * 0.4f, at.Y * 0.25f)) - 0.5f) * gust * 0.5f;
        return new Vector3(way.X * gust, lift, way.Y * gust) * Speed;
    }

    private static float Frac(float v) => v - MathF.Floor(v);

    private static float Hash(Vector3 p)
    {
        p = new Vector3(Frac(p.X * 0.3183099f + 0.1f), Frac(p.Y * 0.3183099f + 0.1f), Frac(p.Z * 0.3183099f + 0.1f)) * 17;
        return Frac(p.X * p.Y * p.Z * (p.X + p.Y + p.Z));
    }

    /// <summary>Smooth noise from 0 to 1, as in noise.hlsl.</summary>
    public static float ValueNoise(Vector3 x)
    {
        Vector3 i = new(MathF.Floor(x.X), MathF.Floor(x.Y), MathF.Floor(x.Z)), f = x - i;
        f = f * f * (new Vector3(3) - 2 * f);
        float Edge(float y, float z) => float.Lerp(Hash(i + new Vector3(0, y, z)), Hash(i + new Vector3(1, y, z)), f.X);
        return float.Lerp(float.Lerp(Edge(0, 0), Edge(1, 0), f.Y), float.Lerp(Edge(0, 1), Edge(1, 1), f.Y), f.Z);
    }

    public static float Noise2(Vector2 x)
    {
        Vector2 i = new(MathF.Floor(x.X), MathF.Floor(x.Y)), f = x - i;
        f = f * f * (new Vector2(3) - 2 * f);
        float At(float a, float b) => Hash(new(i.X + a, i.Y + b, 0.37f));
        return float.Lerp(float.Lerp(At(0, 0), At(1, 0), f.X), float.Lerp(At(0, 1), At(1, 1), f.X), f.Y);
    }
}

/// <summary>The color of light from something that glows because it is hot.</summary>
public static class Blackbody
{
    /// <summary>Linear red, green and blue for a temperature in kelvin from 1000 to 6000. All of them are equally bright.</summary>
    public static Vector3 Of(float kelvin)
    {
        // Planck's law at the three wavelengths the eye is most sensitive to, compared with daylight at 6500 K.
        float At(float nanometers) => (MathF.Exp(14387769f / (nanometers * 6500)) - 1) / (MathF.Exp(14387769f / (nanometers * Math.Clamp(kelvin, 1000, 6500))) - 1);
        var color = new Vector3(At(610), At(550), At(465));
        return color / Vector3.Dot(color, new(0.2126f, 0.7152f, 0.0722f));
    }
}
