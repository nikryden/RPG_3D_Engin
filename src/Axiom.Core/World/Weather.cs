using System.Numerics;

namespace Axiom.Core.World;

/// <summary>Changing is weather that comes and goes by itself, as the season is. See <see cref="Climate"/>.</summary>
public enum WeatherKind { Sunny, Cloudy, Rain, Storm, Snow, Changing }

/// <summary>
/// The weather at one moment, each value from 0 to 1 except wind, which can reach 1.5. Wet and Snow describe
/// the ground: they build up while it rains or snows and stay for a while afterwards.
/// </summary>
public sealed record Weather(float Clouds, float Wind, float Rain = 0, float Snowfall = 0, float Wet = 0, float Snow = 0)
{
    /// <summary>Where the wind blows to, as X and Z.</summary>
    public static Vector2 WindDirection { get; } = new(0.8f, 0.6f);

    /// <summary>The weather after it has lasted for a while.</summary>
    public static Weather Of(WeatherKind kind) => kind switch
    {
        WeatherKind.Cloudy => new(0.85f, 0.45f),
        WeatherKind.Rain => new(0.95f, 0.5f, Rain: 0.6f, Wet: 1),
        WeatherKind.Storm => new(1, 1.4f, Rain: 1, Wet: 1),
        WeatherKind.Snow => new(0.9f, 0.3f, Snowfall: 0.8f, Snow: 1),
        _ => new(0.12f, 0.3f),
    };

    /// <summary>Changes gradually: clouds come in seconds, the ground soaks, dries, and thaws more slowly.</summary>
    public Weather Towards(Weather target, float seconds)
    {
        float Move(float now, float to, float rise, float fall) =>
            to > now ? MathF.Min(now + seconds / rise, to) : MathF.Max(now - seconds / fall, to);
        return new(Move(Clouds, target.Clouds, 14, 14), Move(Wind, target.Wind, 10, 10), Move(Rain, target.Rain, 12, 6),
            Move(Snowfall, target.Snowfall, 12, 6), Move(Wet, target.Wet, 25, 90), Move(Snow, target.Snow, 60, 60));
    }

    /// <summary>Clouds take the sun away and turn the sky gray.</summary>
    public Daylight Dim(Daylight light)
    {
        float cover = Terrain.Smooth(0.3f, 1, Clouds), dark = 1 - 0.30f * Rain;
        float gray = Vector3.Dot(light.Horizon, new(0.3f, 0.5f, 0.2f)) * dark;
        return light with
        {
            LightColor = light.LightColor * float.Lerp(1, 0.13f, cover),
            Horizon = Vector3.Lerp(light.Horizon, new Vector3(0.90f, 0.95f, 1.0f) * gray * 0.92f, cover),
            Zenith = Vector3.Lerp(light.Zenith, new Vector3(0.88f, 0.95f, 1.04f) * gray * 0.88f, cover),
            Glow = light.Glow * (1 - 0.92f * cover),
            Ground = light.Ground * float.Lerp(1, 1.5f * dark, cover) + new Vector3(0.22f) * gray * Snow,
            Stars = light.Stars * (1 - cover),
        };
    }
}
