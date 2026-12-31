using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

public class ShoreTests
{
    private static Terrain Lake(out float level)
    {
        var editor = new WorldEditor(new WorldMap());
        level = WaterShaper.LevelAt(editor.Map.Terrain, new(32, 32));
        editor.Reshape(WaterShaper.Lake(editor.Map.Terrain, new(32, 32), 14, 2, level));
        return editor.Map.Terrain;
    }

    [Fact]
    public void TheDistanceToTheShoreTellsWaterFromLand()
    {
        var shore = new Shoreline(Lake(out float level), 0, 0);
        var terrain = Lake(out _);
        for (float x = 10; x < 54; x += 0.5f)
            for (float z = 10; z < 54; z += 0.5f)
            {
                float depth = terrain.WaterAt(x, z) is { } water ? water.Level - terrain.Height(x, z) : -1, distance = shore.At(x, z, depth);
                if (depth > 0.2f) Assert.True(distance > 0.1f, $"water of {depth:0.00} m is hidden at {x} {z}");
                if (depth < -0.45f) Assert.True(distance < -0.8f, $"waves reach {-depth:0.00} m high at {x} {z}");
            }
    }

    [Fact]
    public void TheShoreHasNoCornersOfTheGrid()
    {
        var terrain = Lake(out _);
        var shore = new Shoreline(terrain, 0, 0);
        // Around the lake: where is the edge in every direction? Its way must bend slowly.
        var edge = new List<Vector2>();
        for (int i = 0; i < 240; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 240);
            for (float r = 5; r < 25; r += 0.01f)
            {
                var at = new Vector2(32 + cos * r, 32 + sin * r);
                if (shore.At(at.X, at.Y, terrain.WaterAt(at.X, at.Y) is { } w ? w.Level - terrain.Height(at.X, at.Y) : -1) > 0) continue;
                edge.Add(at);
                break;
            }
        }
        Assert.Equal(240, edge.Count);
        for (int i = 0; i < 240; i++)
        {
            Vector2 a = edge[(i + 2) % 240] - edge[i], b = edge[(i + 4) % 240] - edge[(i + 2) % 240];
            Assert.True(Vector2.Dot(a, b) / a.Length() / b.Length() > 0.7f, $"a corner at {edge[(i + 2) % 240]}");
        }
    }

    [Fact]
    public void TheWaterLiesOnTheBeachSoWavesCanRunUp()
    {
        var terrain = Lake(out float level);
        int beach = 0;
        foreach (var v in Waters.Build(terrain, 0, 0)!.Vertices)
        {
            float distance = Shoreline.Unpack(v.Data >> 32);
            if (distance is > 0 or < -Shoreline.Reach) continue;
            beach++;
            Assert.True(v.Position.Y >= level - 0.001f);
            // Between the points of the grid the ground is flat, not the formula.
            if (v.Position.X % 1 == 0 && v.Position.Z % 1 == 0) Assert.True(v.Position.Y > terrain.Height(v.Position.X, v.Position.Z) + 0.01f);
        }
        Assert.True(beach > 300);
    }

    [Fact]
    public void WadingStirsUpMudThatSettles()
    {
        using var world = WaterTests.LakeWorld(out _);
        world.Restart(new Vector2(18, -34));
        int most = 0;
        for (int i = 0; i < 60 * 7; i++)
        {
            world.Advance(new(new Vector3(0, 0, 1.6f)));
            most = Math.Max(most, world.Silt.Clouds.Count);
        }
        Assert.InRange(most, 2, Silt.Most);
        Assert.All(world.Silt.Clouds, c => Assert.InRange(c.Strength, 0.1f, 1));
        for (int i = 0; i < 60 * (Silt.Life + 1); i++) world.Advance(default);
        Assert.Empty(world.Silt.Clouds);
    }
}
