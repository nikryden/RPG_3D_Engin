using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Axiom.Tests;

public class ClimbTests(ITestOutputHelper say)
{
    private static readonly Dictionary<string, Lazy<BakedModel>> Models = ((string[])["fence", "crate", "rock", "bench", "table", "home/counter", "home/chest"])
        .ToDictionary(n => n, n => new Lazy<BakedModel>(() => BakedModel.Load(Path.Combine(Repo.Root, "content", "models", n + ".sdf"), levels: false)));

    /// <summary>A world with one thing 3 m ahead of the player, who looks along +Z.</summary>
    private static GameWorld With(string model, bool loose = false, float scale = 1)
    {
        var map = new WorldMap();
        map.Things[1] = new(model, 0, 3, loose ? 0.02f - Models[model].Value.Bounds.Min.Y : 0, 0, scale, loose);
        return new(map, new Dictionary<string, BakedModel> { [model] = Models[model].Value });
    }

    /// <summary>Walks ahead and presses jump as soon as something can be climbed. Returns what was climbed.</summary>
    private static ClimbKind? Go(GameWorld world, float speed, float seconds, Action? each = null)
    {
        ClimbKind? done = null;
        for (int i = 0; i < seconds * 60; i++)
        {
            world.Advance(new(new(0, 0, speed), Jump: done is null && world.Player.Ahead is not null));
            done ??= world.Player.Climbing?.Kind;
            each?.Invoke();
        }
        return done;
    }

    [Theory, InlineData(1.9f), InlineData(5.6f)]
    public void AFenceStopsWalkersButNotClimbers(float speed)
    {
        using var world = With("fence");
        for (int i = 0; i < 180; i++) world.Advance(new(new(0, 0, speed)));
        Assert.InRange(world.Player.Position.Z, 2, 3);
        world.Restart(new(0, 0));
        Assert.Equal(ClimbKind.Over, Go(world, speed, 3));
        Assert.True(world.Player.Position.Z > 3.4f, $"still at {world.Player.Position.Z:0.0}");
        Assert.InRange(world.Player.Position.Y - world.Terrain.Height(world.Player.Position.X, world.Player.Position.Z), -0.1f, 0.2f);
    }

    [Theory, InlineData("rock", false, 1.7f), InlineData("home/counter", false, 1f), InlineData("home/chest", false, 1.4f), InlineData("crate", true, 1.6f)]
    public void WalkersClimbOntoThings(string model, bool loose, float scale)
    {
        using var world = With(model, loose, scale);
        float highest = 0;
        Assert.Equal(ClimbKind.Up, Go(world, 1.9f, 5, () => highest = MathF.Max(highest, world.Player.Climbing is null && world.Player.OnGround ? world.Player.Position.Y - world.Terrain.Height(world.Player.Position.X, world.Player.Position.Z) : 0)));
        Assert.InRange(highest, Models[model].Value.Bounds.Max.Y * scale * 0.55f, 3);
    }

    [Fact]
    public void ClimbingNeverJumpsOrGoesThroughThings()
    {
        foreach (string model in (string[])["fence", "rock", "table"])
            foreach (float speed in (float[])[1.9f, 5.6f])
            {
                using var world = With(model);
                var before = world.Player.Position;
                Go(world, speed, 4, () =>
                {
                    Assert.True(Vector3.Distance(before, world.Player.Position) < 0.16f, $"{model}: a jump of {Vector3.Distance(before, world.Player.Position):0.00} m");
                    before = world.Player.Position;
                });
            }
    }

    [Fact]
    public void NothingToClimbMeansAnOrdinaryJump()
    {
        using var world = With("fence");
        for (int i = 0; i < 30; i++) world.Advance(default);
        float top = 0, floor = world.Player.Position.Y;
        for (int i = 0; i < 60; i++)
        {
            world.Advance(new(default, Jump: i == 0));
            Assert.Null(world.Player.Climbing);
            top = MathF.Max(top, world.Player.Position.Y - floor);
        }
        Assert.InRange(top, 0.7f, 1.2f);
    }

    [Fact]
    public void SteepRockIsClimbedToTheTop()
    {
        // The first place where a wall of at least 5 m stands in the way.
        var terrain = new Terrain();
        var (from, way) = Wall(terrain);
        using var world = new GameWorld(new WorldMap { Start = from }, new Dictionary<string, BakedModel>());
        float start = world.Player.Position.Y, highest = start;
        for (int i = 0; i < 60 * 3; i++) world.Advance(new(new(way.X * 1.9f, 0, way.Y * 1.9f)));
        float walked = world.Player.Position.Y;
        bool wall = false;
        for (int i = 0; i < 60 * 25; i++)
        {
            world.Advance(new(new(way.X * 1.9f, 0, way.Y * 1.9f), Jump: world.Player.Climbing is null && world.Player.Ahead is not null));
            wall |= world.Player.Climbing?.Kind == ClimbKind.Wall;
            var p = world.Player.Position;
            highest = MathF.Max(highest, p.Y);
            Assert.True(p.Y > terrain.Height(p.X, p.Z) - 0.5f, "inside the rock");
        }
        Assert.True(wall);
        Assert.True(highest > walked + 3.5f, $"from {walked:0.0} only up to {highest:0.0}");
    }

    private static (Vector2 From, Vector2 Way) Wall(Terrain terrain)
    {
        for (float z = -500; z < 500; z += 4)
            for (float x = -500; x < 500; x += 4)
            {
                var n = terrain.Normal(x, z);
                if (n.Y > 0.55f || terrain.WaterAt(x, z) is not null) continue;
                var way = -Vector2.Normalize(new(n.X, n.Z));
                float rise = terrain.Height(x + way.X * 2, z + way.Y * 2) - terrain.Height(x - way.X * 2, z - way.Y * 2);
                var foot = new Vector2(x, z);
                for (int i = 0; i < 40 && terrain.Normal(foot.X, foot.Y).Y < 0.8f; i++) foot -= way * 0.5f;
                if (rise > 5 && terrain.Normal(foot.X, foot.Y).Y > 0.8f && terrain.WaterAt(foot.X, foot.Y) is null) return (foot - way, way);
            }
        throw new InvalidOperationException("there is no wall");
    }

    [Fact]
    public void MoodsChangeTheWalk()
    {
        var body = Body.Load(Path.Combine(Repo.Root, "content", "people", "traveller.body"), _ => new(1, 1, [255, 255, 255, 255]));
        float Head(Mood mood)
        {
            var mover = new Mover(body.Skeleton, 3);
            float sum = 0;
            for (int i = 0; i < 60; i++)
            {
                var pose = mover.Update(new Motion(default, 0) { Speed = 1.5f, Stride = i / 60f, Manner = Manner.Of(mood) }, 1 / 60f);
                pose.Place();
                sum += pose.At(Joint.Head).Translation.Y / 60;
            }
            return sum;
        }
        Assert.True(Head(Mood.Sad) < Head(Mood.Calm) - 0.01f, $"sad {Head(Mood.Sad):0.000}, calm {Head(Mood.Calm):0.000}");
        Assert.True(Head(Mood.Calm) < Head(Mood.Proud) + 0.01f, $"proud {Head(Mood.Proud):0.000}, calm {Head(Mood.Calm):0.000}");
        using var world = new GameWorld(new WorldMap(), new Dictionary<string, BakedModel>());
        float Far(Mood mood)
        {
            world.Player.Mood = mood;
            world.Restart(new(0, 0));
            for (int i = 0; i < 240; i++) world.Advance(new(new(0, 0, 1.9f)));
            return world.Player.Position.Z;
        }
        float calm = Far(Mood.Calm);
        Assert.True(Far(Mood.Sad) < calm * 0.9f && Far(Mood.Angry) > calm * 1.05f);
    }

    [Fact]
    public void TheSwordStaysClearOfTheArms()
    {
        var body = Body.Load(Path.Combine(Repo.Root, "content", "people", "traveller.body"), _ => new(1, 1, [255, 255, 255, 255]));
        // Everything made of the sword hangs on the joint of the cape.
        var points = body.Model.Levels[1].SelectMany(l => l.Mesh.Vertices).Where(v => (v.Data & 255) == (ulong)Joint.Cape && (v.Data >> 24 & 0xFFFF) == 0).Select(v => v.Position).ToList();
        Assert.True(points.Count > 100);
        foreach (float speed in (float[])[1.4f, 1.9f, 5.6f])
        {
            var mover = new Mover(body.Skeleton, 3, sword: true);
            string where = "";
            float stride = 0, least = 1, low = 9, high = -9;
            for (int i = 0; i < 400; i++)
            {
                stride += speed / 60 / Gait.StrideLength(speed);
                var pose = mover.Update(new Motion(default, 0) { Speed = speed, Stride = stride }, 1 / 60f);
                pose.Place();
                if (i < 60) continue;
                var cape = pose.At(Joint.Cape);
                var rest = body.Skeleton[Joint.Cape];
                float tip = Vector3.Transform(points.MinBy(p => p.Y) - rest, cape).X;
                (low, high) = (MathF.Min(low, tip), MathF.Max(high, tip));
                foreach (int side in (int[])[1, -1])
                {
                    Vector3 shoulder = pose.At(Skeleton.Side(Joint.LeftArm, side)).Translation, elbow = pose.At(Skeleton.Side(Joint.LeftElbow, side)).Translation, hand = pose.At(Skeleton.Side(Joint.LeftHand, side)).Translation;
                    foreach (var p in points.Where((_, k) => k % 7 == 0))
                    {
                        var at = Vector3.Transform(p - rest, cape);
                        float upper = Away(at, Vector3.Lerp(shoulder, elbow, 0.45f), elbow), lower = Away(at, elbow, hand);
                        if (MathF.Min(upper, lower) < least) (least, where) = (MathF.Min(upper, lower), $"side {side}, {(upper < lower ? "upper" : "lower")} arm, stride {stride % 1:0.00}, at {at}");
                    }
                }
            }
            Assert.True(least > 0.055f, $"at {speed} m/s only {least:0.000} m from the middle of the arm, {where}");
            say.WriteLine($"{speed}: {least:0.000} {where}, tip {low:0.000} to {high:0.000}");
            Assert.True(high - low > 0.01f, "the sword does not swing");
        }

        static float Away(Vector3 p, Vector3 a, Vector3 b) => Vector3.Distance(p, a + (b - a) * Math.Clamp(Vector3.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1));
    }
}
