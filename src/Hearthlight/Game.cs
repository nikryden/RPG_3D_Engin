using System.Numerics;
using Axiom.Core;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

/// <summary>The world together with everything needed to show it.</summary>
internal sealed class Game : IDisposable
{
    private readonly Traveller traveller;
    private float zoom = 4.6f;

    public ModelLibrary Models { get; }
    public WorldMap Map { get; }
    public GameWorld World { get; }
    public Landscape Landscape { get; }
    public Scene Scene { get; } = new() { Sky = true, Fog = Landscape.Fog };
    public OrbitCamera Camera { get; } = new() { MinimumRange = 1100, FieldOfView = 52 * MathF.PI / 180, Yaw = 1.25f, Pitch = 0.16f, Distance = 4.6f };
    /// <summary>The distance the player chose. The camera comes closer when a hill is in the way.</summary>
    public float Zoom { get => zoom; set => zoom = Math.Clamp(value, 1.6f, 14); }

    public Game(GpuDevice device, WorldMap map)
    {
        Map = map;
        Models = new(device);
        traveller = new(Models);
        World = new(map, Models.Baked);
        Landscape = new(device, map, Models);
        Landscape.Update(World.Player.Position, wait: true);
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

    /// <summary>Collects everything to draw while playing, at a moment between two simulation steps (0 to 1).</summary>
    public void ComposePlay(float between, float seconds, bool wait = false)
    {
        var player = World.Player.PositionAt(between);
        Camera.Target = player + new Vector3(0, 1.45f, 0);
        Camera.Distance += (Zoom - Camera.Distance) * (1 - MathF.Exp(-seconds * 6));
        KeepCameraAboveGround();

        Begin(player, World.Hour, seconds, wait);
        foreach (var thing in Map.Things.Values)
            if (!thing.Loose) Draw(thing);
        foreach (var body in World.Physics.Loose) Scene.Add(Models[body.Name], body.Pose(between));
        traveller.AddTo(Scene, World.Player, World.Carrying is not null, between, seconds);
    }

    /// <summary>Collects everything to draw while editing: the world as it is when the game starts.</summary>
    public void ComposeEdit(float seconds, bool wait = false)
    {
        KeepCameraAboveGround();
        Begin(Camera.Target, Map.Hour, seconds, wait);
        foreach (var thing in Map.Things.Values) Draw(thing);
        traveller.AddTo(Scene, World.Player, false, 1, seconds);
    }

    private void Draw(Thing thing)
    {
        if (Models.Has(thing.Model)) Scene.Add(Models[thing.Model], Map.PlaceOf(thing));
    }

    private void Begin(Vector3 center, float hour, float seconds, bool wait)
    {
        Models.Update();
        Landscape.Update(center, wait);
        Scene.Clear();
        Scene.Light = Daylight.At(hour);
        Scene.Time += seconds;
        Landscape.AddTo(Scene, center);
    }

    private void KeepCameraAboveGround()
    {
        for (int i = 0; i < 24 && Camera.Position.Y < Map.Terrain.Height(Camera.Position.X, Camera.Position.Z) + 0.3f; i++)
            Camera.Distance *= 0.9f;
    }

    public void Dispose()
    {
        Landscape.Dispose();
        World.Dispose();
        Models.Dispose();
    }
}
