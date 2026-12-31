using System.Collections.Concurrent;
using System.Numerics;
using Axiom.Core.Imaging;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

/// <summary>Draws the player and the villagers. Bodies come from content/people, where tools/people puts them.</summary>
internal sealed class Folk : IDisposable
{
    private const string Player = "traveller";
    private sealed record Figure(GpuModel Model, Mover Mover)
    {
        private float sink;
        public float Sink(float wanted, float seconds) => sink += (wanted - sink) * (1 - MathF.Exp(-seconds * 8));
    }

    private readonly ModelLibrary models;
    private readonly Dictionary<string, Figure> figures = [];

    /// <summary>Who the villagers of a map are. A name without a file is a mistake in the map.</summary>
    public static IReadOnlyDictionary<string, PersonCard> CardsFor(WorldMap map) => map.People.ToDictionary(n => n, n =>
    {
        try { return PersonCard.Load(Content.Find($"people/{n}.person")); }
        catch (InvalidDataException e) { throw new InvalidDataException($"{n}.person, {e.Message}"); }
    });

    public Folk(GpuDevice device, WorldMap map, ModelLibrary models)
    {
        this.models = models;
        // Several people can share a picture.
        var pictures = new ConcurrentDictionary<string, Lazy<Image>>();
        Image Picture(string name) => pictures.GetOrAdd(name, n => new(() => PngReader.Load(Content.Find("people/" + n)))).Value;
        var bodies = map.People.Append(Player).AsParallel().Select(n => (Name: n, Body: Body.Load(Content.Find($"people/{n}.body"), Picture))).ToList();
        foreach (var (name, body) in bodies) figures[name] = new(new(device, body.Model), new(body.Skeleton, name.Sum(c => c) % 97, sword: name == Player));
    }

    public void AddTo(Scene scene, GameWorld world, float between, float seconds)
    {
        AddPlayer(scene, world, between, seconds);
        foreach (var person in world.Village.People) AddVillager(scene, world, person, between, seconds);
    }

    private void AddPlayer(Scene scene, GameWorld world, float between, float seconds)
    {
        var walker = world.Player;
        var held = world.Carrying;
        var at = walker.PositionAt(between);
        Draw(scene, world, figures[Player], new(at, walker.FacingAt(between))
        {
            Stride = walker.StrideAt(between), Speed = walker.Speed, Swimming = walker.Swimming, Airborne = !walker.OnGround && walker.Climbing is null, Rise = walker.Velocity.Y,
            Act = world.Chests.Since is null ? Act.Stand : Act.Lift, ActTime = world.Chests.Since ?? world.Time, Ground = Footing(world, at), Flight = world.FlightAt(at, walker.FacingAt(between)), Manner = walker.Manner, Effort = walker.Effort, Crouch = walker.Crouch, Climb = walker.Climbing,
            Carried = held is null ? null : new(held.Pose(between).Translation, held.Model.Bounds.Size.X / 2 * held.Scale),
            LookAt = world.Village.Talk is { } talk ? Eyes(talk.With) : null,
        }, seconds);
    }

    private void AddVillager(Scene scene, GameWorld world, Villager person, float between, float seconds)
    {
        var figure = figures[person.Key];
        bool attentive = person.Listening || Vector3.Distance(person.Position, world.Player.Position) < 3.2f && person.Act is not (Act.Chop or Act.Hoe);
        bool chatting = person.Act == Act.Talk && !person.Walking;
        var at = person.PositionAt(between);
        bool close = Vector3.DistanceSquared(at, world.Player.Position) < 24 * 24;
        var motion = new Motion(at, person.FacingAt(between))
        {
            Stride = person.StrideAt(between), Speed = person.Speed, ActTime = person.ActTime + between * Physics.Step, Climb = person.Climbing, Ground = close ? Footing(world, at) : null, Flight = world.FlightAt(at, person.FacingAt(between)), Manner = person.Manner,
            Act = person.Listening && person.Act is not (Act.Sleep or Act.Sit or Act.Mend) ? person.Speaking > 0 ? Act.Talk : Act.Stand : person.Act,
            // In a talk between neighbors, one speaks and the other listens.
            Speaking = person.Speaking > 0 || chatting && MathF.Sin(world.Time * 0.9f + (person.Key.Length % 2) * MathF.PI) > 0.1f,
            LookAt = attentive ? world.Player.PositionAt(between) + new Vector3(0, 1.6f, 0) : Neighbor(world, person, chatting),
        };
        Draw(scene, world, figure, motion, seconds);
        if (motion.Act == person.Act && !person.Walking && Acts.Tool(figure.Mover.Skeleton, person.Act, motion.ActTime) is { } shaft)
            DrawTool(scene, person.Act == Act.Hoe ? "tools/hoe" : "tools/axe", shaft, Place(motion));
    }

    /// <summary>What feet stand on around a place.</summary>
    private static Func<float, float, float> Footing(GameWorld world, Vector3 at) => (x, z) => world.FootingAt(x, z, at.Y);

    private static Vector3 Eyes(Villager person) => person.Position + new Vector3(0, person.Act is Act.Sit or Act.Mend ? 1.2f : person.Act == Act.Sleep ? 0.3f : 1.55f, 0);

    private static Vector3? Neighbor(GameWorld world, Villager person, bool chatting) =>
        chatting && world.Village.People.Where(p => p != person && Vector3.Distance(p.Position, person.Position) < 2.5f).FirstOrDefault() is { } other ? Eyes(other) : null;

    private static Matrix4x4 Place(in Motion m) => Matrix4x4.CreateRotationY(m.Facing) * Matrix4x4.CreateTranslation(m.Position);

    private static void Draw(Scene scene, GameWorld world, Figure figure, in Motion motion, float seconds) =>
        // Feet stand in soft ground, not on it.
        scene.Add(figure.Model, Place(motion with { Position = motion.Position - new Vector3(0, figure.Sink(motion.Airborne || motion.Climb is not null ? 0 : world.SinkAt(motion.Position), seconds), 0) }),
            figure.Mover.Update(motion, seconds), world.Terrain.WaterAt(motion.Position.X, motion.Position.Z)?.Level);

    /// <summary>Tools are made upright with the butt at the origin.</summary>
    private void DrawTool(Scene scene, string name, Acts.Shaft shaft, Matrix4x4 place)
    {
        if (!models.Has(name)) return;
        var up = Vector3.Normalize(shaft.Head - shaft.Butt);
        // The blade points away from the body and down.
        var side = Vector3.Normalize(Vector3.Cross(up, new(0, -1, 0.35f)));
        var front = Vector3.Cross(side, up);
        scene.Add(models[name], new Matrix4x4(side.X, side.Y, side.Z, 0, up.X, up.Y, up.Z, 0, front.X, front.Y, front.Z, 0, shaft.Butt.X, shaft.Butt.Y, shaft.Butt.Z, 1) * place);
    }

    public void Dispose()
    {
        foreach (var figure in figures.Values) figure.Model.Dispose();
    }
}
