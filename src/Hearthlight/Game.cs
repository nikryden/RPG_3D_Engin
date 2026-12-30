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
    /// <summary>The weather now. It moves gradually towards the weather of the map.</summary>
    public Weather Weather { get; set; }
    public Scene Scene { get; } = new() { Sky = true, Fog = Landscape.Fog };
    public OrbitCamera Camera { get; } = new() { MinimumRange = 1100, FieldOfView = 52 * MathF.PI / 180, Yaw = 1.25f, Pitch = 0.16f, Distance = 4.6f };
    /// <summary>The distance the player chose. The camera comes closer when a hill is in the way.</summary>
    public float Zoom { get => zoom; set => zoom = Math.Clamp(value, 1.6f, 14); }

    public Game(GpuDevice device, WorldMap map)
    {
        Map = map;
        Weather = Weather.Of(map.Weather);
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
        Scene.WaterTime = World.Time + between * Physics.Step;

        Begin(player, World.Hour, seconds, wait);
        foreach (var thing in Map.Things.Values)
            if (!thing.Loose) Draw(thing);
        foreach (var body in World.Physics.Loose) Scene.Add(Models[body.Name], body.Pose(between));
        PressGrass(playing: true);
        StirWater();
        traveller.AddTo(Scene, World.Player, World.Carrying is not null, between, seconds);
    }

    /// <summary>Collects everything to draw while editing: the world as it is when the game starts.</summary>
    public void ComposeEdit(float seconds, bool wait = false)
    {
        KeepCameraAboveGround();
        Scene.WaterTime += seconds;
        Begin(Camera.Target, Map.Hour, seconds, wait);
        foreach (var thing in Map.Things.Values) Draw(thing);
        PressGrass(playing: false);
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
        Weather = Weather.Towards(Weather.Of(Map.Weather), seconds);
        Scene.Weather = Weather;
        World.Wind = Weather.Wind;
        Scene.Light = Weather.Dim(Daylight.At(hour));
        Scene.Fog = Landscape.Fog * (1 - 0.55f * MathF.Max(Weather.Rain, Weather.Snowfall));
        Scene.Time += seconds;
        Landscape.AddTo(Scene, center);
        Landscape.UpdateGrass(Camera.Position, wait);
        Scene.Grass = Landscape.Grass;
    }

    /// <summary>Presses the grass flat below the player and below things nearby.</summary>
    private void PressGrass(bool playing)
    {
        var eye = Camera.Position;
        void Press(Vector3 foot, float radius)
        {
            if (Vector3.DistanceSquared(foot, eye) < 25 * 25) Scene.Pressed.Add(new(foot, radius));
        }
        void PressModel(string model, Vector3 place, float scale)
        {
            if (!Models.Has(model) || Models.Baked[model].IsPlant) return;
            var bounds = Models[model].Bounds;
            Press(place + new Vector3(0, bounds.Min.Y * scale, 0), MathF.Max(bounds.Size.X, bounds.Size.Z) * 0.45f * scale);
        }
        foreach (var thing in Map.Things.Values)
            if (!playing || !thing.Loose) PressModel(thing.Model, Map.PositionOf(thing), thing.Scale);
        if (playing) foreach (var body in World.Physics.Loose) PressModel(body.Name, body.Pose(1).Translation, body.Scale);
        Scene.Pressed.Sort((a, b) => Vector3.DistanceSquared(a.AsVector3(), eye).CompareTo(Vector3.DistanceSquared(b.AsVector3(), eye)));
        Scene.Pressed.Insert(0, new(World.Player.Position, 0.2f));
    }

    /// <summary>Rings around everything that moves in the water.</summary>
    private void StirWater()
    {
        var player = World.Player;
        if (player.Depth > 0.03f)
            Scene.Stirred.Add(new(player.Position + new Vector3(0, player.Depth, 0), Math.Clamp(0.15f + player.Velocity.Length() * 0.3f, 0, 1)));
        foreach (var body in World.Physics.Loose)
        {
            if (!body.InWater || Scene.Stirred.Count == 8) continue;
            var center = body.Center;
            float level = Map.Terrain.WaterAt(center.X, center.Z)?.Level ?? center.Y, speed = body.Velocity.Length();
            if (level - center.Y < body.Radius && speed > 0.05f) Scene.Stirred.Add(new(center.X, level, center.Z, Math.Clamp(speed * 0.35f, 0, 0.8f)));
        }
    }

    /// <summary>Above the water as well.</summary>
    private void KeepCameraAboveGround()
    {
        float Lowest(Vector3 p) => MathF.Max(Map.Terrain.Height(p.X, p.Z), Map.Terrain.WaterAt(p.X, p.Z)?.Level ?? float.MinValue) + 0.3f;
        if (Map.Terrain.WaterAt(Camera.Position.X, Camera.Position.Z) is { } water && water.Level + 0.3f is var lowest && Camera.Position.Y < lowest
            && lowest < Camera.Target.Y + 0.6f) // not onto the ledge of a waterfall
            // Over open water the camera glides along the surface instead of moving in.
            Camera.Pitch = MathF.Asin(Math.Clamp((lowest - Camera.Target.Y) / Camera.Distance, -1, 1));
        bool Below() => Camera.Position.Y < Lowest(Camera.Position) - 0.001f;
        while (Camera.Distance > 2.2f && Below()) Camera.Distance *= 0.9f;
        // With a cliff or a waterfall close behind, it looks down from above.
        while (Camera.Pitch < 1.4f && Below()) Camera.Pitch += 0.04f;
    }

    public void Dispose()
    {
        Landscape.Dispose();
        World.Dispose();
        Models.Dispose();
    }
}
