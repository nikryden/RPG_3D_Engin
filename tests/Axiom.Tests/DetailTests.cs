using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

/// <summary>Small things that catch the eye when they are wrong: loose stones, the edge of a fall, and wakes.</summary>
public class DetailTests
{
    private static readonly Lazy<WorldMap> Valley = new(() => WorldFile.Load(Path.Combine(Repo.Root, "content", "worlds", "valley.world")));

    [Theory]
    [InlineData(-1, -1)]
    [InlineData(-1, -2)]
    [InlineData(-1, -3)]
    public void No_loose_stone_hangs_in_the_air(int chunkX, int chunkZ)
    {
        var terrain = Valley.Value.Terrain;
        var stones = StoneField.Scatter(terrain, chunkX, chunkZ);
        Assert.True(stones.Count > 200, $"only {stones.Count} stones");
        Assert.Equal(stones, StoneField.Scatter(terrain, chunkX, chunkZ));
        foreach (var s in stones)
        {
            var side = Vector3.Normalize(Vector3.Cross(s.Up, Vector3.UnitX));
            var other = Vector3.Cross(side, s.Up);
            // Straight below the middle, and halfway out on every side, the underside is in the ground.
            foreach (var way in new[] { Vector3.Zero, side, -side, other, -other })
            {
                var under = s.At + way * s.Size * 0.2f - s.Up * s.Size * 0.24f;
                Assert.True(under.Y < terrain.Height(under.X, under.Z) + 0.02f, $"{s} is {under.Y - terrain.Height(under.X, under.Z):0.00} m above the ground");
            }
        }
    }

    /// <summary>Two ledges close to each other once left a hole in the calm water between them.</summary>
    [Fact]
    public void Calm_water_between_ledges_has_no_holes()
    {
        var terrain = Valley.Value.Terrain;
        const int n = Terrain.ChunkSize;
        int looked = 0;
        for (int chunkZ = -3; chunkZ <= -1; chunkZ++)
        {
            var mesh = Waters.Build(terrain, -1, chunkZ)!;
            var tops = new float[n * n];
            Array.Fill(tops, float.MinValue);
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                var (a, b, c) = (mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]);
                if ((a.Data >> 48 & 255) != 0) continue; // part of a curtain
                var middle = (a.Position + b.Position + c.Position) / 3;
                int x = (int)MathF.Floor(middle.X), z = (int)MathF.Floor(middle.Z);
                var at = new Vector2(x + 0.45f, z + 0.55f);
                float Side(Vector3 p, Vector3 q) => (q.X - p.X) * (at.Y - p.Z) - (q.Z - p.Z) * (at.X - p.X);
                float u = Side(b.Position, c.Position), v = Side(c.Position, a.Position), w = Side(a.Position, b.Position), sum = u + v + w;
                if (sum == 0 || u / sum < -1e-4f || v / sum < -1e-4f || w / sum < -1e-4f) continue;
                ref float top = ref tops[(z - chunkZ * n) * n + x + n];
                top = MathF.Max(top, (u * a.Position.Y + v * b.Position.Y + w * c.Position.Y) / sum);
            }
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    float[] levels = [.. Enumerable.Range(0, 4).Select(i => terrain.Edits.WaterAt(x - n + i % 2, z + chunkZ * n + i / 2).Level)];
                    float ground = terrain.Height(x - n + 0.45f, z + chunkZ * n + 0.55f), calm = levels.Average();
                    if (levels.Contains(0) || levels.Max() - levels.Min() > 0.2f || calm < ground + 0.1f) continue;
                    looked++;
                    float top = tops[z * n + x];
                    // Smoothing moves an edge by a meter at most, so a place may belong to the pool next to it. Not to nothing.
                    if (MathF.Abs(top - calm) < 0.3f) continue;
                    bool ledge = Enumerable.Range(0, 25).Any(i => terrain.Edits.WaterAt(x - n + i % 5 - 2, z + chunkZ * n + i / 5 - 2).Level is not 0 and var l && MathF.Abs(l - top) < 0.2f);
                    Assert.True(ledge, $"at {x - n}, {z + chunkZ * n} the surface is at {top}, not at {calm}");
                }
        }
        Assert.True(looked > 1000);
    }

    /// <summary>Rocks in a fall must leave room for what drifts along, all the way through the valley.</summary>
    [Theory]
    [InlineData(-29, -18)]
    [InlineData(-6, -142)]
    public void People_and_crates_drift_down_to_the_lower_lake(float x, float z)
    {
        using var world = new GameWorld(Valley.Value, new Dictionary<string, BakedModel> { ["crate"] = Repo.Crate, ["lantern"] = Repo.Lantern });
        world.Restart(new Vector2(x, z));
        var crate = world.Place(Repo.Crate, x + 1, z);
        for (int i = 0; i < 60 * 35; i++) world.Advance(default);
        Assert.True(world.Player.Position.Y < -22.5f, $"the player is stuck at {world.Player.Position}");
        Assert.True(crate.Center.Y < -21.8f, $"the crate is stuck at {crate.Center}");
    }

    [Fact]
    public void A_wake_stays_behind_the_swimmer_and_fades()
    {
        using var world = WaterTests.LakeWorld(out float level);
        world.Restart(new Vector2(18, -24));
        for (int i = 0; i < 150; i++) world.Advance(new(new Vector3(0, 0, 2.6f)));
        Assert.True(world.Player.Swimming);
        // Fish and frogs make rings as well, but elsewhere.
        var ripples = world.Wake.Ripples.Where(r => MathF.Abs(r.Position.X - world.Player.Position.X) < 1.5f).ToList();
        Assert.InRange(ripples.Count, 4, Wake.Most);
        Assert.All(ripples, r => Assert.InRange(r.Position.Y - level, -0.3f, 0.3f));
        // The oldest is furthest back, and none is ahead of the swimmer.
        Assert.True(ripples[0].Age > ripples[^1].Age && ripples[0].Position.Z < ripples[^1].Position.Z - 0.8f);
        Assert.All(ripples, r => Assert.True(r.Position.Z <= world.Player.Position.Z + 0.1f));
        // They do not follow along: a moment later the last one is still where it was.
        for (int i = 0; i < 20; i++) world.Advance(new(new Vector3(0, 0, 2.6f)));
        Assert.Contains(world.Wake.Ripples, r => Vector3.Distance(r.Position, ripples[^1].Position) < 0.05f && r.Age > 0.3f);
        world.Restart(new Vector2(18, -60));
        Assert.Empty(world.Wake.Ripples);
    }
}
