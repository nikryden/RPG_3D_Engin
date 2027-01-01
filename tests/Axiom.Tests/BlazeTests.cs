using Axiom.Core.World;
using Xunit;

namespace Axiom.Tests;

/// <summary>The gas above burning logs.</summary>
public class BlazeTests
{
    private static Blaze After(int steps)
    {
        var fire = new Blaze();
        for (int i = 0; i < steps; i++) fire.Advance();
        return fire;
    }

    private static float[] Layers(Blaze fire)
    {
        int floor = Blaze.Wide * Blaze.Wide;
        var heat = fire.Heat.ToArray();
        return [.. Enumerable.Range(0, Blaze.High).Select(j => heat.Skip(j * floor).Take(floor).Max())];
    }

    [Fact]
    public void FlamesRiseAndCoolDown()
    {
        var layers = Layers(After(200));
        Assert.True(layers[1] > 0.9f);
        Assert.True(layers[Blaze.High / 4] > 0.3f, "the flames are too low");
        Assert.True(layers[^3] < 0.25f, "the flames reach the end of their box");
        Assert.True(layers[2] > layers[Blaze.High / 3] && layers[Blaze.High / 3] > layers[^3]);
    }

    [Fact]
    public void FlamesAreNeverStillAndNeverGoOut()
    {
        var fire = After(120);
        float low = 9, high = 0, change = 0;
        var last = fire.Heat.ToArray();
        for (int i = 0; i < 180; i++)
        {
            fire.Advance();
            (low, high) = (MathF.Min(low, fire.Glow), MathF.Max(high, fire.Glow));
            foreach (float h in fire.Heat) if (!float.IsFinite(h) || h is < 0 or > 1.2f) Assert.Fail($"heat {h}");
        }
        for (int i = 0; i < last.Length; i++) change += MathF.Abs(last[i] - fire.Heat[i]);
        Assert.InRange(low, 0.4f, 0.97f);
        Assert.InRange(high, 1.03f, 1.7f);
        Assert.True(change > 100, $"change {change}");
    }

    [Fact]
    public void TheSameFireBurnsTheSameWay() => Assert.Equal(After(60).Heat.ToArray(), After(60).Heat.ToArray());
}
