using System.Numerics;
using Axiom.Core;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

/// <summary>The world together with everything needed to show it.</summary>
internal sealed class Game : IDisposable
{
    private readonly Folk folk;
    private float zoom = 4.6f;

    public ModelLibrary Models { get; }
    public WorldMap Map { get; }
    public GameWorld World { get; }
    public Landscape Landscape { get; }
    /// <summary>The weather now. It moves gradually towards the weather of the map.</summary>
    public Weather Weather { get; set; }
    public Scene Scene { get; } = new() { Sky = true, Fog = Landscape.Fog };
    public OrbitCamera Camera { get; } = new() { MinimumRange = 1100, FieldOfView = 52 * MathF.PI / 180, Yaw = -0.98f, Pitch = 0.16f, Distance = 4.6f };
    /// <summary>The distance the player chose. The camera comes closer when a hill is in the way.</summary>
    public float Zoom { get => zoom; set => zoom = Math.Clamp(value, 1.6f, 14); }

    public Game(GpuDevice device, WorldMap map)
    {
        Map = map;
        Weather = Weather.Of(map.Weather);
        Models = new(device);
        folk = new(device, map, Models);
        World = new(map, Models.Baked, Folk.CardsFor(map));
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
        KeepCameraInRoom(player);
        KeepCameraAboveGround();
        Scene.WaterTime = World.Time + between * Physics.Step;

        Begin(player, World.Hour, seconds, wait);
        foreach (var (id, thing) in Map.Things)
            if (!thing.Loose && !Covers(thing, player)) Draw(thing, Doors.IsDoor(thing.Model) ? World.Doors.Angle(id) : 0);
        foreach (var body in World.Physics.Loose) Scene.Add(Models[body.Name], body.Pose(between));
        PressGrass(playing: true);
        foreach (var r in World.Wake.Ripples) Scene.Ripples.Add((new(r.Position, r.Strength), r.Age + between * Physics.Step));
        var bodies = World.Village.People.Select(p => ((object)p, p.PositionAt(between))).Prepend((World.Player, player));
        Scene.Pushes.AddRange(World.Trail.Pushes(bodies, World.Time + between * Physics.Step));
        folk.AddTo(Scene, World, between, seconds);
    }

    /// <summary>Collects everything to draw while editing: the world as it is when the game starts.</summary>
    public void ComposeEdit(float seconds, bool wait = false)
    {
        KeepCameraAboveGround();
        Scene.WaterTime += seconds;
        Begin(Camera.Target, Map.Hour, seconds, wait);
        foreach (var thing in Map.Things.Values) Draw(thing);
        PressGrass(playing: false);
        folk.AddTo(Scene, World, 1, seconds);
    }

    /// <summary>A roof over the player is not drawn, so the room can be seen.</summary>
    private bool Covers(Thing thing, Vector3 player)
    {
        if (!thing.Model.EndsWith("-roof") || !Models.Has(thing.Model)) return false;
        var inside = Vector3.Transform(player - Map.PositionOf(thing), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -thing.Turn * MathF.PI / 180));
        var room = RoomOf(thing) / 2;
        return MathF.Abs(inside.X) < room.X && MathF.Abs(inside.Z) < room.Y;
    }

    private Vector2 RoomOf(Thing roof) => Models.Baked[roof.Model].Room ?? new Vector2(5, 4);

    /// <summary>In a house the camera stays between the walls, unless it looks over them from above.</summary>
    private void KeepCameraInRoom(Vector3 player)
    {
        const float walls = 3.2f;
        if (Map.Things.Values.FirstOrDefault(t => Covers(t, player)) is not { } roof) return;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -roof.Turn * MathF.PI / 180);
        Vector3 from = Vector3.Transform(Camera.Target - Map.PositionOf(roof), turn), way = Vector3.Transform(Vector3.Normalize(Camera.Position - Camera.Target), turn);
        var room = RoomOf(roof) / 2 - new Vector2(0.55f);
        float Until(float at, float goes, float wall) => MathF.Abs(goes) < 1e-4f ? 100 : MathF.Max((goes > 0 ? wall - at : wall + at) / MathF.Abs(goes), 0);
        float most = MathF.Min(Until(from.X, way.X, room.X), Until(from.Z, way.Z, room.Y));
        if (from.Y + way.Y * most < walls) Camera.Distance = MathF.Min(Camera.Distance, MathF.Max(most, 0.7f));
    }

    private void Draw(Thing thing, float turned = 0)
    {
        if (Models.Has(thing.Model)) Scene.Add(Models[thing.Model], Matrix4x4.CreateRotationY(turned) * Map.PlaceOf(thing));
    }

    private void Begin(Vector3 center, float hour, float seconds, bool wait)
    {
        Models.Update();
        Landscape.Update(center, wait);
        Scene.Clear();
        Weather = Weather.Towards(Weather.Of(Map.Weather), seconds);
        Scene.Weather = Weather;
        (World.Wind, World.Weather) = (Weather.Wind, Weather);
        Scene.Traces = World.Traces;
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
        folk.Dispose();
        Landscape.Dispose();
        World.Dispose();
        Models.Dispose();
    }
}
