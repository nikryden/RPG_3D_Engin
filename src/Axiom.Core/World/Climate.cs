namespace Axiom.Core.World;

/// <summary>
/// The weather over days and seasons, and what it leaves behind: snow, ice, wet and parched ground. Time counts in hours of
/// the game. Which weather comes follows from the day alone, so the same world always has the same winter.
/// </summary>
public sealed class Climate
{
    /// <summary>From here on ice grows, and from here on snow and ice melt. In degrees Celsius.</summary>
    public const float Freezing = -1, Melting = 0;
    private const float Fronts = 1.3f, MostSnow = 0.45f, MostFrost = 700;

    private float yearDays = 16;
    private double days;

    /// <summary>What falls and blows, and how the ground looks.</summary>
    public Weather Weather { get; private set; } = Weather.Of(WeatherKind.Sunny);
    /// <summary>The weather that somebody chose, or Changing.</summary>
    public WeatherKind Kind { get; set; } = WeatherKind.Changing;

    /// <summary>The time of the year, from 0 on the first day of spring to 1. See <see cref="Year"/>.</summary>
    public float Time => (float)(days / yearDays % 1);
    public Season Season => Year.SeasonAt(Time);
    /// <summary>The day of the season, from 1.</summary>
    public int Day => (int)(Year.PartAt(Time) * yearDays / 4) + 1;
    /// <summary>In degrees Celsius.</summary>
    public float Temperature { get; private set; } = 18;
    /// <summary>The temperature without day and night. Animals follow it.</summary>
    public float Mildness { get; private set; } = 18;
    /// <summary>In meters, on level ground in the open.</summary>
    public float SnowDepth { get; private set; }
    /// <summary>Degrees below freezing times hours, less what has thawed.</summary>
    public float FrostHours { get; private set; }
    /// <summary>How thick the ice on shallow still water is, in meters. See <see cref="World.Ice"/>.</summary>
    public float Ice => 0.03f * MathF.Sqrt(FrostHours / 24);
    /// <summary>1 while ice is melting.</summary>
    public float Thaw { get; private set; }
    /// <summary>White frost on grass and twigs, 0 to 1.</summary>
    public float Rime { get; private set; }
    /// <summary>How dry and brown the grass is after hot days without rain, 0 to 1.</summary>
    public float Parched { get; private set; }

    /// <summary>Puts the climate where it is on a map at the start, as if the seasons before had really happened.</summary>
    public void Settle(WorldMap map)
    {
        const float step = 0.5f, chosen = 24;
        (yearDays, Kind) = (map.SeasonDays * 4, WeatherKind.Changing);
        (SnowDepth, FrostHours, Thaw, Rime, Parched, Weather) = (0, 0, 0, 0, 0, Weather.Of(WeatherKind.Sunny));
        // The year is one round older, so that it never goes below zero.
        float before = MathF.Max(MathF.Floor(yearDays * 24 * 0.8f), chosen);
        days = yearDays * (1 + map.Year) - before / 24;
        for (float left = before; left > 0; left -= step)
        {
            if (left <= chosen) Kind = map.Weather;
            Advance(step, ((map.Hour - left + step) % 24 + 24) % 24);
        }
        Weather = Target(map.Hour) with { Wet = Weather.Wet, Snow = Weather.Snow };
    }

    /// <summary>Changes the ground at once, for scenes and tests.</summary>
    public void Set(Weather weather)
    {
        Weather = weather;
        SnowDepth = -0.055f * MathF.Log(1 - MathF.Min(weather.Snow, 0.996f));
    }

    /// <summary>Lives on for some hours. Hour is the time of the day at the end of them.</summary>
    public void Advance(float hours, float hour)
    {
        days += hours / 24;
        // Clouds take their time: an hour of the game is a minute.
        var air = Weather.Towards(Target(hour), hours * 60);
        (Mildness, Temperature) = Warmth(hour, air);
        float t = Temperature, sun = MathF.Max(1 - air.Clouds, 0) * Terrain.Smooth(7, 11, hour) * Terrain.Smooth(18, 14, hour);

        float fresh = t < Melting ? air.Snowfall * 0.014f * hours : 0, melted = MathF.Min(SnowDepth, MathF.Max(t - Melting, 0) * (0.0026f + 0.0016f * sun + 0.002f * air.Rain) * hours);
        SnowDepth = MathF.Min(SnowDepth + fresh - melted, MostSnow);

        FrostHours = t < Freezing ? MathF.Min(FrostHours + (Freezing - t) * hours, MostFrost) : t > Melting ? MathF.Max(FrostHours - (t - Melting) * 2.5f * hours, 0) : FrostHours;
        Thaw = Math.Clamp(Thaw + (t > Melting && FrostHours > 0 ? hours / 3 : -hours / 2), 0, 1);
        Rime += (Terrain.Smooth(0.5f, -3, t) - Rime) * (1 - MathF.Exp(-hours / 1.5f));

        // Rain and melting snow soak the ground. Warmth and wind dry it.
        float soak = MathF.Max(air.Rain > 0.02f ? 1 : 0, Terrain.Smooth(0.0004f, 0.006f, melted / MathF.Max(hours, 1e-6f)) * 0.95f), wet = Weather.Wet;
        wet = wet < soak ? MathF.Min(wet + hours / 0.42f, soak) : MathF.Max(wet - hours / 1.5f * Math.Clamp(0.12f + t / 18 + 0.3f * air.Wind, 0.05f, 1.7f), 0);
        float heat = Terrain.Smooth(17, 27, t) * (1 - wet);
        Parched = Math.Clamp(Parched + hours * (heat * 0.10f - air.Rain * 0.16f - (t < 12 ? 0.02f : 0.004f)), 0, 1);

        Weather = air with { Wet = wet, Snow = 1 - MathF.Exp(-SnowDepth / 0.055f) };
    }

    private (float Mean, float Now) Warmth(float hour, Weather air)
    {
        float winter = Year.Winter(Time), summer = MathF.Max(-winter, 0), cold = MathF.Max(winter, 0), clear = 1 - air.Clouds;
        // Cold snaps and warm stretches last for some days. Under a clear sky winters are colder and summers hotter.
        float mean = Year.Warmth(Time) + 5 * (2 * Noise(days / 2.1, 3) - 1) + clear * (2.5f * summer - 2 * cold) - 2.5f * summer * air.Rain;
        // Warmest at three. Clouds keep the days cool and the nights warm.
        float swing = (4.5f + 2 * summer - 1.2f * cold) * (1 - 0.6f * air.Clouds), now = mean + swing * MathF.Cos((hour - 15) / 24 * MathF.Tau);
        return Kind == WeatherKind.Snow ? (MathF.Min(mean, -2), MathF.Min(now, -2)) : (mean, now);
    }

    /// <summary>The weather that is on its way. Below freezing all that falls is snow.</summary>
    private Weather Target(float hour)
    {
        var to = Kind == WeatherKind.Changing ? Changing() : Weather.Of(Kind);
        float falls = to.Rain + to.Snowfall, frozen = Terrain.Smooth(1.6f, 0, Warmth(hour, to).Now);
        return to with { Rain = falls * (1 - frozen), Snowfall = falls * frozen, Wet = 0, Snow = 0 };
    }

    /// <summary>Bad weather comes by every day or two: clouds first, then rain or snow, and sometimes a storm.</summary>
    private Weather Changing()
    {
        var season = Year.Weights(Time);
        float front = 0.5f + 0.5f * MathF.Sin((float)(days / Fronts % 1) * MathF.Tau + 3 * Noise(days / 3.1, 7)) - 0.10f * season.Y;
        float storm = Terrain.Smooth(0.86f, 0.98f, front) * Terrain.Smooth(0.45f, 0.75f, Noise(days / 1.7, 11) + 0.2f * season.Z - 0.1f * season.X);
        float rain = Terrain.Smooth(0.70f, 0.86f, front) * (0.45f + 0.35f * Noise(days * 3, 13)) + 0.3f * storm;
        return new(0.08f + 0.90f * Terrain.Smooth(0.35f, 0.72f, front), 0.22f + 0.3f * front + 0.15f * season.Z + 0.75f * storm, MathF.Min(rain, 1));
    }

    /// <summary>Changes smoothly between numbers from 0 to 1 that follow from the whole days.</summary>
    private static float Noise(double at, int salt)
    {
        double whole = Math.Floor(at);
        return float.Lerp(Scenery.Random((int)whole, salt, 91), Scenery.Random((int)whole + 1, salt, 91), Terrain.Smooth(0, 1, (float)(at - whole)));
    }
}

/// <summary>Ice on still water. It begins at the shore, where the water is shallow, and grows towards the middle. Must match IceAt in ice.hlsl.</summary>
public static class Ice
{
    /// <summary>So thick it has to be to carry somebody.</summary>
    public const float Holds = 0.04f;
    /// <summary>Water that moves faster does not freeze.</summary>
    private const float Still = 0.06f;

    /// <summary>How thick it is over some depth. While it melts, the shore and the deep middle open first.</summary>
    public static float Thickness(Climate climate, float depth, float flow) => flow > Still || climate.FrostHours <= 0 ? 0
        : MathF.Max(climate.Ice - 0.03f * Math.Clamp(depth / 2, 0, 1) - climate.Thaw * 0.03f * MathF.Exp(-depth / 0.12f), 0);

    /// <summary>The level of ice that carries somebody at a place, or null.</summary>
    public static float? Carries(Climate climate, Terrain terrain, float x, float z)
    {
        if (climate.Ice < Holds || terrain.WaterAt(x, z) is not { } water || water.Level - terrain.Height(x, z) is not (> 0 and var depth)) return null;
        return Thickness(climate, depth, water.Flow.Length()) >= Holds ? water.Level : null;
    }
}
