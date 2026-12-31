using System.Numerics;
using Axiom.Core.World;
using Xunit;

public class ClimateTests
{
    private static Climate Settled(Season season, float part, WeatherKind weather = WeatherKind.Changing, float hour = 12)
    {
        var climate = new Climate();
        climate.Settle(new() { Year = Year.At(season, part), Weather = weather, Hour = hour });
        return climate;
    }

    [Fact]
    public void Seasons_fade_into_each_other()
    {
        var before = Year.Weights(0.999f);
        for (int i = 0; i < 1000; i++)
        {
            var now = Year.Weights(i / 1000f);
            Assert.Equal(1, Vector4.Dot(now, Vector4.One), 3);
            Assert.True((now - before).Length() < 0.03f, $"jumps at {i}");
            before = now;
        }
        for (int s = 0; s < 4; s++) Assert.Equal(1, Year.Weights((s + 0.5f) / 4)[s], 3);
        foreach (var what in (Func<float, float>[])[Year.Warmth, Year.Leaves, Year.Fresh, Year.Bloom, Year.Crops, Year.Pads, Year.Falling, Year.Litter, Year.Winter, Year.Dormant])
            for (int i = 0; i < 1000; i++) Assert.True(MathF.Abs(what(i / 1000f) - what((i + 1) % 1000 / 1000f)) < 0.09f, $"jumps at {i}");
        Assert.True(Year.Leaves(0.35f) > 0.99f && Year.Leaves(0.9f) == 0);
    }

    [Fact]
    public void A_year_has_warm_and_cold_days_and_its_own_weather()
    {
        var climate = Settled(Season.Spring, 0);
        var (warmest, coldest, snow, ice) = (-99f, 99f, 0f, 0f);
        float hour = 12, summerSnow = 0, summerIce = 0, before = climate.Temperature;
        for (int i = 0; i < 16 * 24 * 10; i++)
        {
            hour = (hour + 0.1f) % 24;
            climate.Advance(0.1f, hour);
            Assert.True(MathF.Abs(climate.Temperature - before) < 1.5f, $"{before} to {climate.Temperature} degrees within six minutes");
            before = climate.Temperature;
            (warmest, coldest, snow, ice) = (MathF.Max(warmest, before), MathF.Min(coldest, before), MathF.Max(snow, climate.SnowDepth), MathF.Max(ice, climate.Ice));
            if (climate.Season == Season.Summer) (summerSnow, summerIce) = (MathF.Max(summerSnow, climate.SnowDepth), MathF.Max(summerIce, climate.Ice));
            Assert.False(climate.Weather.Snowfall > 0.2f && before > 3, "snow falls on a warm day");
        }
        Assert.InRange(warmest, 24, 36);
        Assert.InRange(coldest, -20, -7);
        Assert.InRange(snow, 0.08f, 0.45f);
        Assert.InRange(ice, 0.075f, 0.3f);
        Assert.Equal((0, 0), (summerSnow, summerIce));
    }

    [Fact]
    public void The_afternoon_is_warmer_than_the_night()
    {
        foreach (var season in Enum.GetValues<Season>())
            Assert.True(Settled(season, 0.5f, WeatherKind.Sunny, 15).Temperature > Settled(season, 0.5f, WeatherKind.Sunny, 3).Temperature + 4);
        Assert.True(Settled(Season.Winter, 0.5f, WeatherKind.Sunny).Temperature < 0);
    }

    [Fact]
    public void Snow_gathers_below_freezing_and_melts_above_it_to_wet_ground()
    {
        var climate = Settled(Season.Winter, 0.5f, WeatherKind.Rain);
        Assert.True(climate.Temperature < 0 && climate.Weather is { Rain: 0, Snowfall: > 0.4f, Snow: > 0.6f });
        float deep = climate.SnowDepth;
        for (int i = 0; i < 40; i++) climate.Advance(0.1f, 12 + i * 0.1f);
        Assert.True(climate.SnowDepth > deep + 0.01f);

        climate = Settled(Season.Summer, 0.5f, WeatherKind.Sunny);
        climate.Set(Weather.Of(WeatherKind.Snow));
        float before = climate.SnowDepth, wettest = 0;
        for (int i = 0; i < 60; i++)
        {
            climate.Advance(0.1f, 12 + i * 0.1f);
            Assert.True(climate.SnowDepth <= before);
            (before, wettest) = (climate.SnowDepth, MathF.Max(wettest, climate.Weather.Wet));
        }
        Assert.Equal(0, before);
        Assert.True(wettest > 0.6f);
        for (int i = 0; i < 80; i++) climate.Advance(0.1f, 9 + i * 0.1f);
        Assert.True(climate.Weather.Wet < 0.05f, "it dries again");
    }

    [Fact]
    public void Lakes_freeze_from_the_shore_inwards_and_streams_do_not()
    {
        var climate = Settled(Season.Autumn, 0.9f, WeatherKind.Sunny, 22);
        float shallowSince = -1, deepSince = -1;
        for (int i = 0; i < 24 * 40; i++)
        {
            climate.Advance(0.1f, (22 + i * 0.1f) % 24);
            Assert.Equal(0, Ice.Thickness(climate, 0.4f, 0.5f));
            if (shallowSince < 0 && Ice.Thickness(climate, 0.1f, 0) > Ice.Holds) shallowSince = i;
            if (deepSince < 0 && Ice.Thickness(climate, 2.5f, 0) > Ice.Holds) deepSince = i;
        }
        Assert.True(shallowSince > 0 && deepSince > shallowSince + 60, $"{shallowSince} {deepSince}");
        // In spring the middle opens before the ice near the shore is gone.
        climate = Settled(Season.Spring, 0.1f);
        while (Ice.Thickness(climate, 2.5f, 0) > 0) climate.Advance(0.1f, 14);
        Assert.True(Ice.Thickness(climate, 0.6f, 0) > 0);
        for (int i = 0; i < 24 * 30; i++) climate.Advance(0.1f, 14);
        Assert.Equal(0, climate.FrostHours);
    }

    [Fact]
    public void Season_and_weather_are_kept_in_world_files()
    {
        string file = Path.GetTempFileName();
        try
        {
            WorldFile.Save(new() { Year = Year.At(Season.Autumn, 0.25f), SeasonDays = 7, Weather = WeatherKind.Changing }, file);
            var back = WorldFile.Load(file);
            Assert.Equal((WeatherKind.Changing, 7, Season.Autumn), (back.Weather, back.SeasonDays, Year.SeasonAt(back.Year)));
            Assert.Equal(0.25f, Year.PartAt(back.Year), 3);
        }
        finally { File.Delete(file); }
    }
}
