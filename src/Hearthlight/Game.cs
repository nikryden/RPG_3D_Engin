using System.Numerics;
using Axiom.Core;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

/// <summary>The world together with everything needed to show it.</summary>
internal sealed class Game : IDisposable
{
    private readonly Folk folk;
    private readonly Herd herd;
    private float zoom = 4.6f;

    public ModelLibrary Models { get; }
    public WorldMap Map { get; }
    public GameWorld World { get; }
    public Landscape Landscape { get; }
    /// <summary>The weather now. It moves gradually towards the weather of the map.</summary>
    public Weather Weather { get; set; }
    /// <summary>For pictures: the name of a villager to look at instead of the player.</summary>
    public string? Watched { get; init; }
    public Scene Scene { get; } = new() { Sky = true };
    private readonly Flags flags;
    public OrbitCamera Camera { get; } = new() { MinimumRange = 4500, FieldOfView = 52 * MathF.PI / 180, Yaw = -0.98f, Pitch = 0.16f, Distance = 4.6f };
    /// <summary>The distance the player chose. The camera comes closer when a hill is in the way.</summary>
    public float Zoom { get => zoom; set => zoom = Math.Clamp(value, 1.6f, 14); }

    public Game(GpuDevice device, WorldMap map)
    {
        Map = map;
        Weather = Weather.Of(map.Weather);
        Models = new(device);
        folk = new(device, map, Models, Lantern);
        herd = new(Models, device);
        World = new(map, Models.Baked, Folk.CardsFor(map));
        flags = new(device);
        Scene.Air = at => World.Hearths.AirAt(at, Scene.Time);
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
        if (World.Village.People.FirstOrDefault(p => p.Key == Watched) is { } watched) Camera.Target = watched.PositionAt(between) + new Vector3(0, 0.8f, 0);
        if (Watched is not null && Herd.Find(World, Watched) is { } seen) Camera.Target = seen;
        Camera.Distance += (Zoom - Camera.Distance) * (1 - MathF.Exp(-seconds * 6));
        FindNear();
        Scene.Rooms.Clear();
        Scene.Rooms.AddRange(rooms);
        KeepCameraInRoom();
        KeepCameraAboveGround();
        Scene.WaterTime = World.Time + between * Physics.Step;
        sails = (sails + seconds * (0.22f + 0.75f * World.Wind)) % MathF.Tau;

        Begin(player, World.Hour, seconds, wait);
        foreach (var (id, thing) in near)
            if (!thing.Loose && !IsHidden(thing)) Draw(thing, Doors.IsDoor(thing.Model) ? World.Doors.Angle(id) : 0, World.Chests.Angle(id), id);
        flags.Work();
        foreach (var body in World.Physics.Loose)
            if (body != World.Carrying || body.Model.Grip is null) Scene.Add(Lantern(body), body.Pose(between));
        foreach (var (model, place) in World.Village.Woodcutters.SelectMany(w => w.Wood()))
            if (Models.Has(model)) Scene.Add(Models[model], place);
        PressGrass(playing: true);
        foreach (var r in World.Wake.Ripples) Scene.Ripples.Add((new(r.Position, r.Strength), r.Age + between * Physics.Step));
        foreach (var c in World.Silt.Clouds) Scene.Silt.Add((new(c.Position, c.Strength), c.Age + between * Physics.Step));
        var bodies = World.Village.People.Select(p => ((object)p, p.PositionAt(between))).Prepend((World.Player, player));
        Scene.Pushes.AddRange(World.Trail.Pushes(bodies, World.Time + between * Physics.Step));
        folk.AddTo(Scene, World, between, seconds);
        herd.AddTo(Scene, World, Camera.Position, between, seconds);
    }

    private readonly List<(int Id, Thing Thing)> near = [];
    private readonly Dictionary<Thing, Matrix4x4> places = new(ReferenceEqualityComparer.Instance);

    /// <summary>Kept while playing, as the height of the ground takes long to work out. In the editor the ground can change, so every picture asks again.</summary>
    private Matrix4x4 PlaceOf(Thing thing)
    {
        if (!places.TryGetValue(thing, out var place)) places[thing] = place = Map.PlaceOf(thing);
        return place;
    }

    private readonly List<Room> rooms = [];

    /// <summary>What is close enough to be seen. A world can have thousands of things, and most are in other villages.</summary>
    private void FindNear()
    {
        near.Clear();
        var eye = new Vector2(Camera.Target.X, Camera.Target.Z);
        foreach (var (id, thing) in Map.Things)
        {
            float far = Vector2.DistanceSquared(eye, new(thing.X, thing.Z)), reach = 90;
            if (far > 90 * 90 && Models.Has(thing.Model)) reach = MathF.Max(90, Models.Baked[thing.Model].Bounds.Size.Length() * thing.Scale * 130);
            if (far < reach * reach) near.Add((id, thing));
        }
        rooms.Clear();
        rooms.AddRange(Room.In(Map, near.Select(n => n.Thing).Where(t => Vector2.DistanceSquared(eye, new(t.X, t.Z)) < 260 * 260), RoomIn));
    }

    private (float, int, float, WeatherKind) settled;

    /// <summary>For example "summer, day 2, 14:30, 21 °C".</summary>
    public string Date(float hour) =>
        $"{World.Climate.Season.ToString().ToLowerInvariant()}, day {World.Climate.Day}, {(int)hour:00}:{(int)(hour % 1 * 60):00}, {MathF.Round(World.Climate.Temperature) + 0f:0} °C";

    /// <summary>Collects everything to draw while editing: the world as it is when the game starts.</summary>
    public void ComposeEdit(float seconds, bool wait = false)
    {
        KeepCameraAboveGround();
        // The picture follows the sliders for season, hour and weather at once.
        var chosen = (Map.Year, Map.SeasonDays, Map.Hour, Map.Weather);
        if (chosen != settled) World.Climate.Settle(Map);
        settled = chosen;
        Scene.WaterTime += seconds;
        places.Clear();
        FindNear();
        Begin(Camera.Target, Map.Hour, seconds, wait);
        World.Lamps.Advance(Map.Hour, World.Climate.Time);
        foreach (var (id, thing) in near) Draw(thing, id: id, always: true);
        flags.Work();
        PressGrass(playing: false);
        folk.AddTo(Scene, World, 1, seconds);
    }

    public Vector4? RoomIn(string model) => model.EndsWith("-roof") && Models.Has(model) ? Models.Baked[model].Room : null;

    /// <summary>Furniture is not worth drawing when nobody can see it through the windows.</summary>
    private bool IsHidden(Thing thing)
    {
        if (thing.Model.EndsWith("-roof") || Vector3.DistanceSquared(PlaceOf(thing).Translation, Camera.Position) < 22 * 22) return false;
        var middle = PlaceOf(thing).Translation + new Vector3(0, 0.3f, 0);
        return Scene.Rooms.Any(r => r.Holds(middle, -0.3f) && Vector3.DistanceSquared(middle, r.At with { Y = middle.Y }) > 0.01f);
    }

    /// <summary>In a house the camera stays between the walls and below the ceiling.</summary>
    private void KeepCameraInRoom()
    {
        if (!Scene.Rooms.Any(r => r.Holds(Camera.Target, 0.4f) || r.Holds(Camera.Position))) return;
        const float margin = 0.16f;
        // Below a roof there is most to see from the middle.
        foreach (var room in Scene.Rooms)
            if (room.Holds(Camera.Target, 0.4f) && room.Within(Camera.Target) is var q)
                Camera.Target -= Vector3.Transform(new(0, 0, q.Z - Math.Clamp(q.Z, -0.6f, 0.6f)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, room.Turn))
                    * Terrain.Smooth(room.Size.Z, room.Size.Z + 0.9f, q.Y);
        var way = Vector3.Normalize(Camera.Position - Camera.Target);
        var side = Vector3.Normalize(Vector3.Cross(way, Vector3.UnitY));
        var up = Vector3.Cross(side, way);
        // The picture has a width: its corners must not reach into a wall either.
        Span<float> hits = stackalloc float[5];
        ReadOnlySpan<(float X, float Y)> corners = [(0, 0), (1, 1), (-1, 1), (1, -1), (-1, -1)];
        for (int i = 0; i < 5; i++)
            hits[i] = World.FirstHit(Camera.Target, way * (Camera.Distance + margin) + (side * corners[i].X + up * corners[i].Y) * margin) is { } far
                ? far * (Camera.Distance + margin) - margin : Camera.Distance;
        hits.Sort();
        // A railing is in front of one or two of them only, and one can look past it.
        float free = hits[2];
        for (int i = 1; i >= 0; i--)
            if (free - hits[i] < 0.4f) free = hits[i];
        // A door that fell shut behind the player.
        if (World.Doors.Between(Camera.Target, Camera.Target + way * (Camera.Distance + margin)) is { } shut) free = MathF.Min(free, shut * (Camera.Distance + margin) - margin);
        // Below a roof the eye stays clear of the rafters.
        foreach (var room in Scene.Rooms)
            if (room.Within(Camera.Target).Y > room.Size.Z && room.Holds(Camera.Target, -0.45f))
                for (float far = 0.4f; far < free; far += 0.05f)
                    if (!room.Holds(Camera.Target + way * far, -0.45f)) free = far;
        Camera.Distance = MathF.Max(free, 0.3f);
    }

    /// <summary>A lantern is lit in the dark. Who carries it into a house by day lights it there.</summary>
    internal GpuModel Lantern(LooseBody body) => !World.Lamps.IsLamp(body.Name) || World.Lamps.IsDark || body == World.Carrying && Scene.Rooms.Any(r => r.Holds(World.Player.Position + Vector3.UnitY)) ? Models[body.Name] : Models[body.Name].Dark;

    /// <summary>The sails of a mill turn with the wind.</summary>
    private Matrix4x4 Turned(string model, float door) => model.EndsWith("-sails") ? Matrix4x4.CreateRotationZ(-sails) : Matrix4x4.CreateRotationY(door);
    private float sails;

    /// <summary>Doors are turned around their hinges, and chests are open by an angle.</summary>
    private void Draw(Thing thing, float turned = 0, float open = 0, int id = 0, bool always = false)
    {
        if (!Models.Has(thing.Model)) return;
        if (!always && thing.Model.StartsWith("market/goods-") && !World.Village.Sells(PlaceOf(thing).Translation)) return;
        // Crops grow from spring to summer, and are gone after the harvest.
        float grown = thing.Model.StartsWith("field/") && (Models.Baked[thing.Model].IsPlant || thing.Model.EndsWith("pumpkin")) ? Year.Crops(World.Climate.Time) : 1;
        if (grown < 0.05f) return;
        var baked = Models.Baked[thing.Model];
        var place = PlaceOf(thing);
        Scene.Add(World.Lamps.Burns(id) ? Models[thing.Model] : Models[thing.Model].Dark, Matrix4x4.CreateScale(0.5f + 0.5f * grown, grown, 0.5f + 0.5f * grown) * Turned(thing.Model, turned) * place,
            heat: baked.Smokes.Count > 0 || baked.Fires.Any(f => f.W >= 0.05f) ? World.Hearths.Heat(place.Translation) : 1);
        flags.AddTo(Scene, id, baked.Sheets, place, Camera.Position);
        if (baked.Lid is { } lid && Models.Has(lid.Model)) Scene.Add(Models[lid.Model], lid.At(open) * PlaceOf(thing));
    }

    private void Begin(Vector3 center, float hour, float seconds, bool wait)
    {
        Models.Update();
        Landscape.Update(center, wait);
        Scene.Clear();
        Scene.Rooms.AddRange(rooms);
        Weather = World.Weather;
        var climate = World.Climate;
        Scene.Weather = Weather;
        Scene.Nature = Nature.Of(climate);
        Scene.Mud = Map.Mud;
        Scene.Traces = World.Traces;
        Scene.Light = Weather.Dim(Daylight.At(hour, Year.Winter(climate.Time)));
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
        foreach (var (_, thing) in near)
            if (!playing || !thing.Loose) PressModel(thing.Model, PlaceOf(thing).Translation, thing.Scale);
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
        flags.Dispose();
        folk.Dispose();
        herd.Dispose();
        Landscape.Dispose();
        World.Dispose();
        Models.Dispose();
    }
}
