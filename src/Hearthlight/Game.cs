using System.Numerics;
using Axiom.Core;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

/// <summary>The world together with everything needed to show it.</summary>
internal sealed class Game : IDisposable
{
    private readonly GpuDevice device;
    private readonly Dictionary<string, BakedModel> baked;
    private readonly Dictionary<string, GpuModel> models;
    private readonly Traveller traveller;
    private readonly Landscape landscape;

    public GameWorld World { get; }
    public Scene Scene { get; } = new() { Sky = true, Fog = Landscape.Fog };
    public OrbitCamera Camera { get; } = new() { MinimumRange = 1100, FieldOfView = 52 * MathF.PI / 180, Yaw = 1.25f, Pitch = 0.16f, Distance = 4.6f };
    /// <summary>The distance the player chose. The camera comes closer when a hill is in the way.</summary>
    public float Zoom { get => field; set => field = Math.Clamp(value, 1.6f, 14); } = 4.6f;

    public Game(GpuDevice device, Vector2 start)
    {
        this.device = device;
        string[] names = ["lantern", "slab", "crate", "pine", "birch", "rock", "traveller/body", "traveller/leg", "traveller/arm"];
        baked = names.AsParallel().ToDictionary(n => n, n => BakedModel.Load(Content.Find($"models/{n}.sdf")));
        models = names.ToDictionary(n => n, n => new GpuModel(device, baked[n]));
        traveller = new(models["traveller/body"], models["traveller/leg"], models["traveller/arm"]);

        (SceneryKind Kind, string Name)[] scenery = [(SceneryKind.Pine, "pine"), (SceneryKind.Birch, "birch"), (SceneryKind.Rock, "rock")];
        World = new(new Terrain(), scenery.ToDictionary(s => s.Kind, s => baked[s.Name]), start);
        landscape = new(device, World.Terrain, scenery.ToDictionary(s => s.Kind, s => models[s.Name]));

        World.Place(baked["slab"], -2.6f, 0.9f);
        World.Place(baked["lantern"], -2.6f, 0.9f, above: 0.14f, turn: 0.4f);
        World.Place(baked["crate"], -3.9f, -1.2f, turn: 0.2f);
        World.Place(baked["crate"], -4.6f, -1.0f, turn: -0.1f);
        World.Place(baked["crate"], -4.2f, -1.1f, above: 0.56f, turn: 0.5f);
        World.Place(baked["crate"], -1.4f, -2.1f, turn: 0.9f);
        landscape.Update(World.Player.Position, wait: true);
    }

    /// <summary>Turns a wish such as "forward" into a direction in the world, seen from the camera.</summary>
    public Vector3 FromCamera(float right, float forward)
    {
        var ahead = new Vector3(-MathF.Sin(Camera.Yaw), 0, -MathF.Cos(Camera.Yaw));
        var move = ahead * forward + new Vector3(-ahead.Z, 0, ahead.X) * right;
        return move.LengthSquared() > 1 ? Vector3.Normalize(move) : move;
    }

    /// <summary>Where a throw goes: along the view, a little upwards.</summary>
    public Vector3 Aim => Vector3.Normalize(Camera.Target - Camera.Position + new Vector3(0, 0.45f * Camera.Distance, 0));

    /// <summary>Collects everything to draw, at a moment between two simulation steps (0 to 1).</summary>
    public void Compose(float between, float seconds, bool wait = false)
    {
        var player = World.Player.PositionAt(between);
        Camera.Target = player + new Vector3(0, 1.45f, 0);
        Camera.Distance += (Zoom - Camera.Distance) * (1 - MathF.Exp(-seconds * 6));
        for (int i = 0; i < 24 && Camera.Position.Y < World.Terrain.Height(Camera.Position.X, Camera.Position.Z) + 0.3f; i++)
            Camera.Distance *= 0.9f;

        landscape.Update(player, wait);
        Scene.Clear();
        Scene.Light = Daylight.At(World.Hour);
        Scene.Time += seconds;
        landscape.AddTo(Scene, player);
        foreach (var body in World.Physics.Loose) Scene.Add(models[Name(body.Model)], body.Pose(between));
        traveller.AddTo(Scene, World.Player, World.Carrying is not null, between, seconds);
    }

    private string Name(BakedModel model)
    {
        foreach (var (name, candidate) in baked)
            if (candidate == model) return name;
        throw new InvalidOperationException($"'{model.Name}' has no graphics");
    }

    public void Dispose()
    {
        landscape.Dispose();
        foreach (var model in models.Values) model.Dispose();
        World.Dispose();
    }
}
