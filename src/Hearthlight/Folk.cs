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
    private sealed record Figure(GpuModel Model, Mover Mover, float Own, float Size = 1)
    {
        private float sink, seat;
        /// <summary>Children sit as high as everybody, and their feet hang in the air.</summary>
        public float Seat(bool sits, float seconds) => seat = float.IsNaN(seat) ? 0 : seat + ((sits ? Acts.SeatHeight * (1 - Size) : 0) - seat) * (1 - MathF.Exp(-seconds * 5));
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

    private readonly Func<LooseBody, GpuModel> lantern;

    public Folk(GpuDevice device, WorldMap map, ModelLibrary models, Func<LooseBody, GpuModel> lantern)
    {
        (this.models, this.lantern) = (models, lantern);
        var cards = CardsFor(map);
        // Several people can share a picture.
        var pictures = new ConcurrentDictionary<string, Lazy<Image>>();
        Image Picture(string name) => pictures.GetOrAdd(name, n => new(() => PngReader.Load(Content.Find("people/" + n)))).Value;
        var bodies = map.People.Append(Player).AsParallel().Select(n => (Name: n, Body: Body.Load(Content.Find($"people/{n}.body"), Picture))).ToList();
        foreach (var (name, body) in bodies) figures[name] = new(new(device, body.Model), new(body.Skeleton, name.Sum(c => c) % 97, sword: name == Player), name.Sum(c => c) % 97 / 97f, cards.TryGetValue(name, out var card) ? card.Size : 1);
    }

    public void AddTo(Scene scene, GameWorld world, float between, float seconds)
    {
        AddPlayer(scene, world, between, seconds);
        foreach (var person in world.Village.People)
            if (Vector3.DistanceSquared(person.Position, world.Player.Position) < 300 * 300) AddVillager(scene, world, person, between, seconds);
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
            Handle = held?.Model.Grip is not null, Carried = held is null || held.Model.Grip is not null ? null : new(held.Pose(between).Translation, held.Model.Bounds.Size.X / 2 * held.Scale),
            LookAt = world.Village.Talk is { } talk ? Eyes(talk.With) : null, Air = scene.Air(at + new Vector3(0, 1.6f, 0)),
        }, seconds);
        hung = held?.Model.Grip is null ? 0 : MathF.Min(hung + seconds / 0.3f, 1);
        if (held?.Model.Grip is { } grip) Hang(scene, held, grip, figures[Player].Mover, Matrix4x4.CreateRotationY(walker.FacingAt(between)) * Matrix4x4.CreateTranslation(at), between);
    }

    private float hung;

    /// <summary>A thing with a handle is drawn in the hand itself. Just picked up, it is still on its way there.</summary>
    private void Hang(Scene scene, LooseBody held, Vector3 grip, Mover mover, Matrix4x4 place, float between)
    {
        var (palm, along) = mover.Hand(-1);
        (palm, along) = (Vector3.Transform(palm, place), Vector3.TransformNormal(along, place));
        // It hangs straight down, whatever the hand does, and turns with it.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-along.Z, along.X));
        var body = held.Pose(between);
        var from = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateScale(1 / held.Scale) * body);
        turn = Quaternion.Slerp(from, turn, hung);
        var at = Vector3.Lerp(body.Translation, palm - Vector3.Transform(grip * held.Scale, turn), hung * hung * (3 - 2 * hung));
        scene.Add(lantern(held), Matrix4x4.CreateScale(held.Scale) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(at));
    }

    private void AddVillager(Scene scene, GameWorld world, Villager person, float between, float seconds)
    {
        var figure = figures[person.Key];
        bool attentive = person.Listening || Vector3.Distance(person.Position, world.Player.Position) < 3.2f && person.Act is not (Act.Chop or Act.Hoe or Act.Forge or Act.Heat or Act.Pray or Act.Whet or Act.Preach or Act.Kindle or Act.Play);
        bool chatting = person.Act is (Act.Talk or Act.Sell or Act.Shop) && !person.Walking;
        var service = world.Village.Services.FirstOrDefault(s => s.IsOn && Vector3.DistanceSquared(s.Priest.Position, person.Position) < 22 * 22);
        var at = person.PositionAt(between) + new Vector3(0, figure.Seat(Crafts.Seated(person.Act) && !person.Walking, seconds), 0);
        bool close = Vector3.DistanceSquared(at, world.Player.Position) < 24 * 24;
        var guard = world.Watch.Guards.FirstOrDefault(g => g.Person == person);
        var motion = new Motion(at, person.FacingAt(between))
        {
            Air = close ? scene.Air(at + new Vector3(0, 1.6f * figure.Size, 0)) : default,
            Stride = person.StrideAt(between), Speed = person.Speed, ActTime = person.ActTime + between * Physics.Step, Climb = person.Climbing, Ground = close ? Footing(world, at) : null, Flight = world.FlightAt(at, person.FacingAt(between)), Manner = person.Manner,
            Act = person.Listening && person.Act != Act.Sleep && !Crafts.Seated(person.Act) ? person.Speaking > 0 ? Act.Talk : Act.Stand : person.Act,
            // In a talk between neighbors, one speaks and the other listens.
            Speaking = person.Speaking > 0 || chatting && Turn(world, person) > 0.1f || service?.Priest == person && service.Speaking,
            // In church everybody looks at the pulpit, also when somebody comes in.
            LookAt = service is not null && service.Priest != person && Crafts.Seated(person.Act) ? Eyes(service.Priest) : attentive ? world.Player.PositionAt(between) + new Vector3(0, 1.6f, 0) : Neighbor(world, person, chatting),
        };
        var cutter = world.Village.Woodcutters.FirstOrDefault(w => w.Person == person);
        var arms = Lifting.Arms(person.Act, motion.ActTime);
        // Hands close around a full armful, and around the first piece where it lies.
        var load = person.Load is { } thing && models.Has(thing) ? models.Baked[thing] : null;
        // A load is held in front with both arms, its bottom at the height of the belt.
        if (world.Village.Lamplighters.Any(l => l.Person == person && l.Carries) && (person.Walking || person.Act != Act.Kindle)) motion = motion with { Handle = true, Upright = true };
        if (guard is { Carries: true } && person.Act != Act.Patrol | person.Walking | person.Listening) motion = motion with { Handle = true, Upright = true };
        if (load is not null) motion = motion with { Carried = new(Vector3.Transform(Held, Place(motion)), load.Bounds.Size.X / 2) };
        if (cutter?.Arms > 0) motion = motion with { Carried = new(Vector3.Transform(arms, Place(motion)), 0.13f) };
        Draw(scene, world, figure, motion, seconds);
        if (load is not null)
        {
            var hands = (figure.Mover.Hand(1).At + figure.Mover.Hand(-1).At) / 2;
            scene.Add(models[person.Load!], Matrix4x4.CreateTranslation(0, hands.Y - 0.14f, MathF.Max(hands.Z, load.Bounds.Size.Z / 2 + 0.13f)) * Place(motion));
        }
        if (cutter?.Arms > 0) DrawArmful(scene, figure.Mover, cutter, Place(motion));
        if (!person.Walking && motion.Act == person.Act)
        {
            if (cutter is not null && person.Act == Act.Chop && Chopping.Log(motion.ActTime) is var (lies, turn) && models.Has("wood/log"))
                scene.Add(models["wood/log"], Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(lies) * Place(motion));
            if (Kneading.DoughAt(person.Act, motion.ActTime) is { } dough && models.Has("dough")) scene.Add(models["dough"], dough, Place(motion));
        }
        if (motion.Act == person.Act && !person.Walking && Acts.Tool(figure.Mover.Skeleton, person.Act, motion.ActTime) is { } shaft)
            DrawTool(scene, person.Act == Act.Hoe ? "tools/hoe" : "tools/axe", shaft, Place(motion));
        if (motion.Act == person.Act && !person.Walking)
            foreach (var (name, place) in Crafts.Tools(figure.Mover.Skeleton, person.Act, motion.ActTime)) DrawTool(scene, "tools/" + name, place, Place(motion));
        if (world.Village.Lamplighters.FirstOrDefault(l => l.Person == person) is { Carries: true } lighter)
        {
            // Between two lamps the pole is carried upright beside the leg.
            var (palm, _) = figure.Mover.Hand(-1);
            var pole = person.Act == Act.Kindle && motion.Act == person.Act && !person.Walking ? Gatherings.Pole(motion.ActTime) : new(palm - new Vector3(0, 0.55f, 0), palm + new Vector3(0, 0.83f, 0), new(0, -0.3f, 1));
            if (person.Act != Act.Kindle || person.Walking || motion.Act != person.Act) DrawTool(scene, "tools/lighter", pole, Place(motion));
            if (lighter.Evening) scene.Fires.Add(new(Vector3.Transform(pole.Head + Vector3.Normalize(pole.Head - pole.Butt) * 0.01f, Place(motion)), 0.014f));
        }
        if (guard is { Carries: true })
        {
            // The spear stands beside the foot on watch, and is carried upright on the way. At night a lantern hangs from the other hand.
            var (palm, _) = figure.Mover.Hand(-1);
            bool stands = motion.Act == Act.Patrol && !person.Walking;
            if (!stands) DrawTool(scene, "tools/spear", new(palm - new Vector3(0, 0.92f, 0.01f), palm + new Vector3(0, 1.03f, 0.02f), new(0, 0, 1)), Place(motion)); // else Crafts.Tools has it
            if (world.Lamps.IsDark && models.Has("lantern"))
            {
                var hand = figure.Mover.Hand(1).At;
                scene.Add(models["lantern"], Matrix4x4.CreateScale(0.85f) * Matrix4x4.CreateTranslation(hand - new Vector3(0, 0.351f * 0.85f, 0)) * Place(motion));
            }
        }
        if (world.Village.Smiths.FirstOrDefault(s => s.Person == person) is { Carries: true } smith)
        {
            // On the way between the coals and the anvil the tongs point ahead.
            var hand = figure.Mover.Hand(1).At;
            var tongs = new Acts.Shaft(hand - new Vector3(0, 0, 0.03f), hand + new Vector3(-0.08f, -0.06f, 0.35f));
            DrawTool(scene, "tools/tongs", tongs, Place(motion));
            DrawTool(scene, "tools/" + smith.Iron, tongs, Place(motion));
        }
    }

    private static readonly Vector3 Held = new(0, 1.02f, 0.36f);

    /// <summary>Above zero while it is the turn of somebody to speak. Of two who talk together, one waits for the other.</summary>
    private static float Turn(GameWorld world, Villager person)
    {
        var other = Partner(world, person);
        bool second = other is not null && string.CompareOrdinal(other.Key, person.Key) < 0;
        // Alone behind a stall, a call now and then is enough.
        return other is null && person.Act == Act.Sell ? MathF.Sin(world.Time * 0.9f) - 0.8f : MathF.Sin(world.Time * 0.9f + (second ? MathF.PI : 0));
    }

    private static Villager? Partner(GameWorld world, Villager person) => world.Village.People
        .Where(p => p != person && Vector3.DistanceSquared(p.Position, person.Position) < 2.5f * 2.5f && !p.Walking).MinBy(p => Vector3.DistanceSquared(p.Position, person.Position));

    /// <summary>What feet stand on around a place.</summary>
    private static Func<float, float, float> Footing(GameWorld world, Vector3 at) => (x, z) => world.FootingAt(x, z, at.Y);

    private static Vector3 Eyes(Villager person) => person.Position + new Vector3(0, Crafts.Seated(person.Act) ? Acts.SeatHeight + 0.75f * person.Size : person.Act == Act.Sleep ? 0.3f : 1.55f * person.Size, 0);

    private static Vector3? Neighbor(GameWorld world, Villager person, bool chatting) =>
        chatting && Partner(world, person) is { } other ? Eyes(other) : null;

    private static Matrix4x4 Place(in Motion m) => Matrix4x4.CreateRotationY(m.Facing) * Matrix4x4.CreateTranslation(m.Position);

    private static void Draw(Scene scene, GameWorld world, Figure figure, in Motion motion, float seconds)
    {
        // Feet stand in soft ground, not on it.
        float sink = figure.Sink(motion.Airborne || motion.Climb is not null ? 0 : world.SinkAt(motion.Position), seconds);
        var place = Matrix4x4.CreateScale(figure.Size) * Place(motion with { Position = motion.Position - new Vector3(0, sink, 0) });
        var pose = figure.Mover.Update(motion.For(figure.Size), seconds);
        scene.Add(figure.Model, place, pose, world.Terrain.WaterAt(motion.Position.X, motion.Position.Z)?.Level);
        // The mouth is below the eyes, and a little in front of them.
        var head = pose.At(Joint.Head);
        var eyes = (pose.At(Joint.LeftEye).Translation + pose.At(Joint.RightEye).Translation) / 2;
        var way = Vector3.TransformNormal(Vector3.TransformNormal(Vector3.UnitZ, head), place);
        scene.Breaths.Add(new(Vector3.Transform(eyes + Vector3.TransformNormal(new(0, -0.075f, 0.045f), head), place), way, motion.Speed,
            motion.Speed > 3 ? 1.7f : 3.3f, figure.Own));
    }

    /// <summary>Logs or halves on both arms, three below, then two, then one. They move along with the hands.</summary>
    private void DrawArmful(Scene scene, Mover mover, Woodcutter cutter, Matrix4x4 place)
    {
        string name = cutter.Whole ? "wood/log" : "wood/half";
        if (!models.Has(name)) return;
        var middle = (mover.Hand(1).At + mover.Hand(-1).At) / 2 + new Vector3(0, 0.075f, 0.01f);
        for (int i = 0; i < cutter.Arms; i++)
        {
            var (row, column) = i < 3 ? (0, i - 1f) : i < 5 ? (1, i - 3.5f) : (2, 0f);
            scene.Add(models[name], (cutter.Whole ? Matrix4x4.CreateRotationY(i * 1.7f) * Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateRotationY(0.05f * (i % 3 - 1)) : Flat(i))
                * Matrix4x4.CreateTranslation(middle + new Vector3(0.02f * (i % 2 * 2 - 1), 0.088f * row, 0.150f * column)) * place);
        }

        // The split side up or down, along X.
        static Matrix4x4 Flat(int i) => Matrix4x4.CreateRotationZ(i % 2 == 0 ? MathF.PI / 2 : -MathF.PI / 2) * Matrix4x4.CreateTranslation(0, i % 2 == 0 ? -0.04f : 0.04f, 0) * Matrix4x4.CreateRotationY(0.07f * (i % 3 - 1));
    }

    /// <summary>Tools are made upright with the butt at the origin.</summary>
    private void DrawTool(Scene scene, string name, Acts.Shaft shaft, Matrix4x4 place)
    {
        if (!models.Has(name)) return;
        scene.Add(models[name], shaft.Place * place);
    }

    public void Dispose()
    {
        foreach (var figure in figures.Values) figure.Model.Dispose();
    }
}
