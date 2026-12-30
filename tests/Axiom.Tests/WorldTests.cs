using System.Numerics;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

public class WorldTests
{
    private static GameWorld NewWorld(Vector2 start = default) => new(new WorldMap { Start = start }, new Dictionary<string, Axiom.Core.Meshing.BakedModel>());

    private static void Run(GameWorld world, float seconds, Wishes wishes = default)
    {
        for (int i = 0; i < seconds * 60; i++) world.Advance(wishes);
    }

    [Fact]
    public void Neighboring_chunks_share_their_border()
    {
        var terrain = new Terrain();
        var left = terrain.BuildChunk(3, 2, 1, skirt: false).Vertices.Where(v => v.Position.X == 256).ToHashSet();
        var right = terrain.BuildChunk(4, 2, 1, skirt: false).Vertices.Where(v => v.Position.X == 256).ToHashSet();
        Assert.Equal(65, left.Count);
        Assert.Equal(left, right);
    }

    [Fact]
    public void Ground_has_no_sudden_steps()
    {
        var terrain = new Terrain();
        for (float x = -600; x < 600; x += 0.1f)
            Assert.True(MathF.Abs(terrain.Height(x + 0.1f, x * 0.3f) - terrain.Height(x, x * 0.3f)) < 0.2f, $"at {x}");
    }

    [Fact]
    public void Ground_faces_up()
    {
        var mesh = new Terrain().BuildChunk(1, 1, 4, skirt: false);
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 P(int k) => mesh.Vertices[mesh.Indices[i + k]].Position;
            Assert.True(Vector3.Cross(P(1) - P(0), P(2) - P(0)).Y > 0);
        }
    }

    [Fact]
    public void Scenery_is_repeatable_and_leaves_the_meadow_open()
    {
        var terrain = new Terrain();
        Assert.Equal(Scenery.ForChunk(terrain, 5, -3), Scenery.ForChunk(terrain, 5, -3));
        Assert.All(Scenery.ForChunk(terrain, 0, 0), s => Assert.True(s.Transform.Translation.Length() > 13));
    }

    [Fact]
    public void The_sun_rises_in_the_east_and_the_moon_takes_over()
    {
        Assert.True(Daylight.At(9).SunDirection is { X: > 0.3f, Y: > 0.3f });
        Assert.True(Daylight.At(15).SunDirection.X < -0.3f);
        for (float h = 0; h < 24; h += 0.1f) Assert.True(Daylight.At(h).LightDirection.Y > 0);
        // No sudden jumps: the light is almost dark when it changes from sun to moon.
        for (float h = 0; h < 24; h += 0.01f)
            Assert.True((Daylight.At(h).LightColor - Daylight.At(h + 0.01f).LightColor).Length() < 0.15f);
    }

    [Fact]
    public void Walking_follows_the_ground_at_the_asked_speed()
    {
        using var world = NewWorld();
        Run(world, 0.5f);
        var start = world.Player.Position;
        int steps = 0;
        for (int i = 0; i < 60 * 40; i++)
        {
            world.Advance(new(new(0, 0, 3)));
            steps += world.Sounds.Count(s => s.Kind == SoundKind.Step);
            var p = world.Player.Position;
            Assert.InRange(p.Y - world.Terrain.Height(p.X, p.Z), -0.15f, 0.35f);
        }
        float distance = world.Player.Position.Z - start.Z;
        Assert.InRange(distance, 105, 121);
        Assert.InRange(steps, 90, 160); // about 0.75 to 1.3 m each
    }

    [Fact]
    public void Jumping_goes_up_and_lands_with_a_sound()
    {
        using var world = NewWorld();
        Run(world, 0.5f);
        float floor = world.Player.Position.Y, top = floor;
        world.Advance(new(default, Jump: true));
        bool landed = false;
        for (int i = 0; i < 90; i++)
        {
            world.Advance(default);
            top = MathF.Max(top, world.Player.Position.Y);
            landed |= world.Sounds.Any(s => s.Kind == SoundKind.Land);
        }
        Assert.InRange(top - floor, 0.7f, 1.3f);
        Assert.InRange(world.Player.Position.Y - floor, -0.05f, 0.05f);
        Assert.True(landed);
    }

    [Fact]
    public void Crates_fall_knock_and_stay_stacked()
    {
        using var world = NewWorld();
        var bottom = world.Place(Repo.Crate, 0, 3);
        Run(world, 1);
        var top = world.Physics.AddLoose(Repo.Crate, bottom.Position + new Vector3(0, 1.2f, 0), Quaternion.Identity);
        bool knocked = false;
        for (int i = 0; i < 180; i++) { world.Advance(default); knocked |= world.Sounds.Any(s => s.Kind == SoundKind.Knock); }
        Assert.True(knocked);
        Assert.InRange(top.Position.Y - bottom.Position.Y, 0.5f, 0.6f);
        Assert.False(top.Awake); // resting things cost nothing
    }

    [Fact]
    public void Things_can_be_picked_up_carried_and_thrown()
    {
        using var world = NewWorld();
        var crate = world.Place(Repo.Crate, 0, 1.1f);
        Run(world, 1);
        world.Advance(new(default, Use: true));
        Assert.Same(crate, world.Carrying);
        Run(world, 2, new(new(0, 0, 2)));
        Assert.InRange(Vector3.Distance(crate.Center, world.Player.Position), 0.8f, 1.7f);
        Assert.True(crate.Position.Y > world.Player.Position.Y + 0.6f);

        world.Advance(new(default, Throw: true, Aim: new(0, 0.4f, 1)));
        Assert.Null(world.Carrying);
        var from = crate.Position;
        Run(world, 4);
        Assert.InRange(crate.Position.Z - from.Z, 1.5f, 12);
        Assert.InRange(crate.Position.Y - world.Terrain.Height(crate.Position.X, crate.Position.Z), 0, 0.6f);
    }

    [Fact]
    public void The_same_throw_sends_light_things_further()
    {
        Assert.InRange(Repo.Crate.Mass, 10, 30);
        Assert.InRange(Repo.Lantern.Mass, 1, 6);
        float Throw(Axiom.Core.Meshing.BakedModel model)
        {
            using var world = NewWorld();
            var body = world.Place(model, 0, 1);
            Run(world, 0.5f);
            world.Advance(new(default, Use: true));
            Run(world, 0.5f);
            world.Advance(new(default, Throw: true));
            Assert.Null(world.Carrying);
            return body.Velocity.Length();
        }
        Assert.True(Throw(Repo.Lantern) > 1.5f * Throw(Repo.Crate));
    }

    [Fact]
    public void The_same_wishes_give_the_same_world()
    {
        Vector3 Play()
        {
            using var world = NewWorld();
            var crate = world.Place(Repo.Crate, 0.2f, 2, above: 1, turn: 0.3f);
            Run(world, 3, new(new(0, 0, 2)));
            return crate.Position;
        }
        Assert.Equal(Play(), Play());
    }
}
