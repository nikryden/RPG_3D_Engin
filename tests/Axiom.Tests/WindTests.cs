using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>The wind, and what follows it: cloth, fires in houses and the light of them. And wells.</summary>
public class WindTests
{
    [Fact]
    public void GustsTravelAndTheWindSwingsAroundItsDirection()
    {
        var all = Enumerable.Range(0, 4000).Select(i => Airflow.At(new(i % 63 * 11, 3, i / 63 * 13), i * 0.37f, 1)).ToList();
        float mean = all.Average(v => v.Length());
        Assert.InRange(mean, 3.5f, 7.5f);
        Assert.True(all.Max(v => v.Length()) > 1.7f * mean, "no gusts");
        Assert.True(all.Min(v => v.Length()) < 0.6f * mean, "never a lull");
        var way = Vector3.Normalize(all.Aggregate((a, b) => a + b));
        Assert.True(Vector2.Dot(new(way.X, way.Z), Weather.WindDirection) > 0.97f);
        Assert.Contains(all, v => Vector2.Dot(Vector2.Normalize(new(v.X, v.Z)), Weather.WindDirection) < 0.9f);
        // What is here now is further downwind a moment later.
        var on = Weather.WindDirection * Airflow.Travel * 2;
        Assert.Equal(Airflow.Gust(new(40, -70), 5, 1), Airflow.Gust(new Vector2(40, -70) + on, 7, 1), 2);
        Assert.Equal(Vector3.Zero, Airflow.At(new(3, 4, 5), 6, 0));
        // And nothing jumps.
        for (float t = 0; t < 20; t += 1 / 60f) Assert.True((Airflow.At(new(5, 2, 9), t, 1) - Airflow.At(new(5, 2, 9), t + 1 / 60f, 1)).Length() < 0.9f);
    }

    [Fact]
    public void HotterLightIsLessRed()
    {
        Vector3 coal = Blackbody.Of(1500), flame = Blackbody.Of(2500), day = Blackbody.Of(6500);
        Assert.True(coal.X / coal.Y > flame.X / flame.Y && flame.X / flame.Y > 1.3f && coal.Z < flame.Z);
        Assert.InRange(day.X, 0.95f, 1.05f);
        Assert.InRange(day.Z, 0.95f, 1.05f);
    }

    [Fact]
    public void TheLightOfAFireMovesAndChangesItsColor()
    {
        var fire = new Blaze();
        var kelvin = new List<float>();
        var shifts = new List<Vector3>();
        for (int i = 0; i < 400; i++)
        {
            fire.Advance();
            if (i < 100) continue;
            kelvin.Add(fire.Kelvin);
            shifts.Add(fire.Shift);
        }
        string seen = $"{kelvin.Min():0} to {kelvin.Max():0} K, mean {kelvin.Average():0}, shift up to {shifts.Max(s => s.Length()):0.000}";
        Assert.True(kelvin.Min() >= 1500 && kelvin.Max() <= 2500, seen);
        Assert.True(kelvin.Max() - kelvin.Min() > 30, seen);
        Assert.True(shifts.Max(s => s.Length()) is > 0.02f and < 0.6f, seen);
        Assert.True(kelvin.Average() is > 1800 and < 2200, seen);
    }

    private static Cloth Flag(float wind, float seconds, out float tightest, out float moved)
    {
        var sheet = new Sheet(new(0, 5, 0), 2.2f, 1.2f, 1, Vector3.One, 1);
        var flag = new Cloth(sheet);
        (tightest, moved) = (0, 0);
        for (float t = 0; t < seconds; t += 1 / 60f)
        {
            var end = flag.Points[flag.Across - 1];
            float now = t;
            flag.Advance(1 / 60f, p => new Vector3(wind, 0, 0) * (0.9f + 0.1f * MathF.Sin(now * 2)));
            if (t < seconds / 2) continue;
            moved += (flag.Points[flag.Across - 1] - end).Length();
            for (int i = 0; i + 1 < flag.Across; i++) tightest = MathF.Max(tightest, Vector3.Distance(flag.Points[i], flag.Points[i + 1]) / (sheet.Length / (flag.Across - 1)));
        }
        return flag;
    }

    [Fact]
    public void FlagsHangInStillAirAndFlyInTheWind()
    {
        var still = Flag(0, 8, out float tight, out _);
        var end = still.Points[still.Across * still.Down - 1];
        Assert.True(end.Y < 5 - 2.2f, $"it does not hang, its corner is at {end}");
        Assert.InRange(tight, 0.9f, 1.15f);
        var flies = Flag(9, 8, out tight, out float beats);
        end = flies.Points[flies.Across * (flies.Down / 2) + flies.Across - 1];
        Assert.True(end.X > 1.5f, $"it does not fly, its end is at {end}");
        Assert.InRange(tight, 0.9f, 1.2f);
        Assert.True(beats > 1, $"it is stiff: its corner moved {beats} m");
        // The pole holds it.
        Assert.Equal(new Vector3(0, 5, 0), new Vector3(flies.Points[0].X, flies.Points[0].Y, 0));
        Assert.All(flies.ToMesh().Vertices, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
    }

    private static readonly string[] Kinds = ["cottage", "cottage-roof", "oak-door", "smithy", "smithy-roof", "smith/forge", "well", "campfire", "home/hearthfire"];
    private static readonly Dictionary<string, BakedModel> Models = Kinds.ToDictionary(k => k, Repo.Baked);

    private static GameWorld World(params Thing[] things)
    {
        var map = new WorldMap();
        int id = 1;
        foreach (var thing in things) map.Things[id++] = thing;
        var world = new GameWorld(map, Models);
        world.Restart(new Vector2(0, 30));
        return world;
    }

    private static Thing At(string model, float x, float z, float turn = 0) => new(model, x, z, 0, turn);

    [Fact]
    public void ChimneysSmokeWhenPeopleCookAndKeepWarm()
    {
        using var world = World(At("cottage", 0, 0), At("cottage-roof", 0, 0), At("cottage", 40, 0), At("cottage-roof", 40, 0), At("smithy", 80, 0), At("smithy-roof", 80, 0), At("smith/forge", 80, -1));
        float Heat(float hour, float x = 0) { world.Hour = hour; return world.Hearths.Heat(new(x, world.Terrain.Height(x, 0), 0)); }
        Assert.True(Heat(19) > 0.7f && Heat(6.6f) > 0.6f);
        Assert.True(Heat(1) < 0.35f, $"at night it burns with {Heat(1)}");
        Assert.True(Heat(15) < Heat(12) && Heat(15) > Heat(1));
        // The chimney and the fire below it belong together, and neighbors have habits of their own.
        world.Hour = 8;
        float ground = world.Terrain.Height(0, 0);
        Assert.Equal(world.Hearths.Heat(new(0, ground, 0)), world.Hearths.Heat(new(1, ground + 0.5f, 1)));
        Assert.NotEqual(Heat(8), Heat(8, 40));
        Assert.True(Heat(15, 80) > 0.9f, "the forge is cold in working hours");
        Assert.Equal(1, world.Hearths.Heat(new(20, 0, 20)));
        for (float h = 0; h < 24; h += 0.05f) Assert.True(MathF.Abs(Heat(h) - Heat(h + 0.05f)) < 0.08f, $"the fire jumps at {h}");
    }

    [Fact]
    public void AnOpenDoorLetsTheWindIn()
    {
        using var world = World(At("cottage", 0, 0), At("cottage-roof", 0, 0), At("oak-door", 0.95f, 3.44f));
        world.Wind = 1;
        world.Weather = world.Weather with { Wind = 1 };
        float ground = world.Terrain.Height(0, 0);
        var inside = new Vector3(0, ground + 0.5f, 0);
        Assert.Equal(Vector3.Zero, world.Hearths.AirAt(inside, 3));
        Assert.True(world.Hearths.AirAt(new(0, ground + 2, 20), 3).Length() > 1);
        for (int i = 0; i < 90; i++) world.Doors.Advance([new(1.4f, world.Terrain.Height(1.4f, 3.4f), 3.4f)]);
        var air = world.Hearths.AirAt(inside, 3);
        Assert.True(air.Length() is > 0.08f and < 6, $"air {air}");
        Assert.True(air.Z < 0, "it blows out of the room");
    }

    [Fact]
    public void AStoneFallsIntoTheWell()
    {
        using var world = World(At("well", 0, 0));
        world.Restart(new Vector2(3, 0));
        float ground = world.Terrain.Height(0, 0);
        var body = world.Physics.AddLoose(Repo.Lantern, new(0, ground + 1.2f, 0.25f), Quaternion.Identity, 0.7f, "lantern");
        bool splash = false;
        for (int i = 0; i < 400; i++)
        {
            world.Advance(new(default));
            splash |= world.Sounds.Any(s => s.Kind == SoundKind.Splash);
        }
        Assert.True(splash, $"no splash, it is at {body.Position}");
        Assert.InRange(body.Center.Y - ground, -8.2f, -6.9f);
    }
}
