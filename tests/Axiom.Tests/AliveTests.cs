using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

/// <summary>Ground that keeps footprints, and plants that make way.</summary>
public class AliveTests
{
    private static float Volume(Traces traces, float half = 0.6f)
    {
        float sum = 0;
        for (float z = -half; z < half; z += 1f / Traces.PerMeter)
            for (float x = -half; x < half; x += 1f / Traces.PerMeter) sum += traces.At(x + 0.004f, z + 0.004f);
        return sum;
    }

    private static Traces Stepped(Soil soil, int wait = 0)
    {
        var traces = new Traces();
        traces.Advance(default);
        traces.Step(default, 0, 1, soil, 0);
        for (int i = 0; i < wait; i++) traces.Advance(default);
        return traces;
    }

    [Fact]
    public void A_foot_sinks_in_and_heaps_the_soil_around_it()
    {
        var traces = Stepped(Soil.Sand);
        Assert.InRange(traces.At(0, 0.05f), -0.06f, -0.03f);
        Assert.InRange(traces.At(0.07f, 0.05f), 0.002f, 0.04f);
        Assert.Equal(0, traces.At(0.5f, 0.5f));
        // Harder ground takes less, and rock nothing at all.
        Assert.True(Stepped(Soil.Earth).At(0, 0.05f) > -0.02f);
        Assert.Empty(Stepped(Soil.Earth with { Give = 0 }).Changed);
    }

    [Fact]
    public void Dry_sand_slides_back_until_it_rests_and_mud_keeps_its_edges()
    {
        Traces sand = Stepped(Soil.Sand), settled = Stepped(Soil.Sand, 50), mud = Stepped(Soil.Mud, 50);
        Assert.Equal(Volume(sand), Volume(settled), Math.Abs(Volume(sand)) * 0.1f + 0.05f);
        Assert.True(Steepest(settled) < 0.85f, $"sand stands at {Steepest(settled)}");
        Assert.True(Steepest(mud) > 1.1f);

        static float Steepest(Traces t)
        {
            const float e = 1f / Traces.PerMeter;
            float most = 0;
            for (float z = -0.25f; z < 0.25f; z += e)
                for (float x = -0.25f; x < 0.25f; x += e) most = MathF.Max(most, MathF.Abs(t.At(x + e + 0.004f, z + 0.004f) - t.At(x + 0.004f, z + 0.004f)) / e);
            return most;
        }
    }

    [Fact]
    public void Prints_fade_and_are_forgotten_far_away()
    {
        var traces = Stepped(Soil.Sand with { Fading = 0.05f }, 60 * 60);
        Assert.InRange(traces.At(0, 0.05f), -0.02f, 0);
        traces = Stepped(Soil.Snow);
        traces.Advance(new(200, 0, 0));
        traces.Advance(default);
        Assert.Equal(0, traces.At(0, 0.05f));
    }

    [Theory]
    [InlineData(WeatherKind.Sunny, 1.9f)]
    [InlineData(WeatherKind.Sunny, 5.6f)]
    [InlineData(WeatherKind.Snow, 1.9f)]
    public void Walking_leaves_a_print_at_every_step(WeatherKind weather, float speed)
    {
        var editor = new WorldEditor(new WorldMap());
        if (weather != WeatherKind.Snow)
            for (int i = 0; i < 60; i++)
                for (int z = 0; z < 24; z += 4) editor.Stroke(Brush.Paint, new(0, z), 5, 2, 1 / 60f, paint: Paint.Sand);
        using var world = new GameWorld(editor.Map, new Dictionary<string, BakedModel>()) { Weather = Weather.Of(weather) };
        world.Restart(new(0, 0));
        int steps = 0, prints = 0;
        for (int i = 0; i < 180; i++)
        {
            world.Advance(new(new Vector3(0, 0, speed)));
            if (!world.Player.Footfall || i < 30) continue;
            steps++;
            // Somewhere below the landing foot the ground is pressed down.
            var (at, ahead) = (world.Player.Position, Gait.Landing(speed).Ahead);
            float low = 0;
            for (float x = -0.2f; x < 0.2f; x += 0.02f) low = MathF.Min(low, world.Traces.At(at.X + x, at.Z + ahead));
            if (low < -0.02f) prints++;
        }
        Assert.True(steps > 4);
        Assert.True(prints >= steps - 1, $"{prints} prints for {steps} steps");
    }

    [Fact]
    public void Plants_swing_back_after_somebody_passed()
    {
        Assert.Equal(1, Trail.Lean(0), 0.001f);
        Assert.True(Trail.Lean(0.6f) < 0);
        Assert.Equal(0, Trail.Lean(Trail.Life), 0.001f);
        var trail = new Trail();
        for (int i = 0; i < 60; i++) trail.Follow(trail, new(i * 0.03f, 0, 0), 0.27f, 1.8f, i / 60f);
        var pushes = trail.Pushes([(trail, new(1.8f, 0, 0))], 1);
        Assert.InRange(pushes.Count, 4, 6);
        Assert.Equal(1, pushes[0].Lean);
        Assert.Single(trail.Pushes([(trail, new(1.8f, 0, 0))], 6));
    }

    [Fact]
    public void Models_can_burn_and_choose_their_leaves()
    {
        Assert.Single(ModelParser.Parse(File.ReadAllText(Repo.Model("campfire"))).Fires);
        var oak = ModelParser.Parse(File.ReadAllText(Repo.Model("oak"))).Plant!;
        Assert.Equal(LeafShape.Oak, oak.Leaf.Leaf);
        Assert.Throws<ModelException>(() => ModelParser.Parse("model a\nmaterial l kind=foliage leaf=square"));
    }

    [Fact]
    public void Grass_is_short_near_paths()
    {
        var editor = new WorldEditor(new WorldMap());
        for (int i = 0; i < 60; i++) editor.Stroke(Brush.Paint, new(0, 0), 3, 2, 1 / 60f, paint: Paint.Earth);
        var grid = GroundGrid.Around(editor.Map.Terrain, 0, 0);
        uint Free(int x, int z) => grid.Data[((z - grid.Z) * GroundGrid.Side + x - grid.X) * GroundGrid.Numbers + 2];
        Assert.Equal(0u, Free(0, 0));
        Assert.InRange(Free(0, 7), 20u, 200u);
        Assert.Equal(255u, Free(0, 30));
    }

    [Fact]
    public void Walkers_hurry_with_quicker_steps_and_runners_with_longer_ones()
    {
        float Quick(float v) => v / Gait.StrideLength(v);
        Assert.InRange(Quick(1.4f), 0.9f, 1.05f);
        Assert.InRange(Quick(5.6f) / Quick(3.5f), 1, 1.15f);
        Assert.True(Gait.Standing(1.9f) > 0.5f && Gait.Standing(5.6f) < 0.35f);
    }
}
