using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>What the player wants during one step.</summary>
public readonly record struct Wishes(Vector3 Move, bool Jump = false, bool Use = false, bool Throw = false, Vector3 Aim = default, string? Ask = null);

public enum SoundKind { Step, Land, Knock, Throw, PickUp, Wade, Splash, Creak, Croak, Bark, Meow, Moo, Bleat, Grunt, Clang, Whet, Bell, Giggle }

/// <summary>Something that can be heard. Strength runs from 0 to 1.</summary>
public readonly record struct SoundEvent(SoundKind Kind, Vector3 Position, float Strength, float Mass = 0);

/// <summary>The living state of the game: ground, things and people. Runs without graphics or sound.</summary>
public sealed class GameWorld : IDisposable
{
    private const float Reach = 1.9f, MaxCarryMass = 45, ThrowImpulse = 95;

    private readonly Dictionary<(int, int), Task<GroundShape>> ground = [];
    private readonly HashSet<(int, int)> added = [];
    private readonly IReadOnlyDictionary<string, BakedModel> models;
    internal IReadOnlyDictionary<string, BakedModel> Models => models;
    private readonly List<SoundEvent> sounds = [];
    private LooseBody? thrown;
    /// <summary>What the player threw last, for a few seconds.</summary>
    internal (LooseBody Body, float Time)? Missile { get; private set; }
    private int thrownSteps;

    public Physics Physics { get; } = new();
    public WorldMap Map { get; }
    public Terrain Terrain => Map.Terrain;
    public Walker Player { get; }
    /// <summary>The people who live here.</summary>
    public Village Village { get; }
    /// <summary>The animals.</summary>
    public Wild.Wildlife Wildlife { get; }
    public Doors Doors { get; } = new();
    public Chests Chests { get; } = new();
    public LooseBody? Carrying { get; private set; }
    /// <summary>What "use" would pick up now.</summary>
    public LooseBody? InReach { get; private set; }
    /// <summary>Hours, 0 to 24.</summary>
    public float Hour { get; set; }
    public float HoursPerSecond { get; set; } = 1 / 60f;
    /// <summary>Seconds since the start. Waves follow it.</summary>
    public float Time { get; private set; }
    /// <summary>Strength of the wind, which makes the waves. Under ice there are none.</summary>
    public float Wind { get => gale ?? Weather.Wind * (1 - Terrain.Smooth(0.004f, 0.035f, Climate.Ice)); set => gale = value; }
    private float? gale;
    /// <summary>Sounds made in the last step.</summary>
    public IReadOnlyList<SoundEvent> Sounds => sounds;

    /// <summary>Models and people are looked up by name. Names that are missing are skipped.</summary>
    public GameWorld(WorldMap map, IReadOnlyDictionary<string, BakedModel> models, IReadOnlyDictionary<string, PersonCard>? people = null)
    {
        (Map, this.models, Village) = (map, models, new(this, people ?? new Dictionary<string, PersonCard>()));
        (Wildlife, Hearths, Wells) = (new(this, models), new(this), new(this));
        Watch = new(this);
        ice = new(Physics, map.Terrain);
        Player = new(Physics, OnGround(map.Start.X, map.Start.Y), Terrain);
        Player.Feeler.Ice = IceAt;
        Hour = map.Hour;
        Restart();
    }

    /// <summary>
    /// Puts everything back as it is on the map, and reads the ground again. The player stays
    /// at the same spot, or moves to the given one.
    /// </summary>
    public void Restart(Vector2? player = null)
    {
        // Ground still being prepared may be from before an edit.
        Task.WaitAll(ground.Values);
        ground.Clear();
        added.Clear();
        Physics.Clear();
        ice.Clear();
        Climate.Settle(Map);
        sounds.Clear();
        Wake.Clear();
        Silt.Clear();
        Traces.Clear();
        Trail.Clear();
        Carrying = InReach = thrown = null;
        Missile = null;

        var at = player ?? new(Player.Position.X, Player.Position.Z);
        Player.MoveTo(OnGround(at.X, at.Y));
        NeedGround(Player.Position, wait: true);
        foreach (var thing in Map.Things.Values)
        {
            if (!thing.Loose || !models.TryGetValue(thing.Model, out var model)) continue;
            var position = Map.PositionOf(thing);
            NeedGround(position, wait: true, around: 0);
            Physics.AddLoose(model, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, thing.Turn * MathF.PI / 180), thing.Scale, thing.Model);
        }
        Player.Ladders = [.. Map.Things.Values.Where(t => !t.Loose && models.ContainsKey(t.Model)).SelectMany(t => models[t.Model].Rises.Where(r => r.Ladder)
            .Select(r => new Ladder(Vector3.Transform(r.Foot, Map.PlaceOf(t)), Vector3.Transform(r.Top, Map.PlaceOf(t)))))];
        Player.Stairs = [.. Map.Things.Values.Where(t => !t.Loose && models.ContainsKey(t.Model)).SelectMany(t => models[t.Model].Rises.Where(r => !r.Ladder)
            .Select(r => new Stairs(Vector3.Transform(r.Foot, Map.PlaceOf(t)), Vector3.Transform(r.Top, Map.PlaceOf(t)), r.Width * t.Scale)))];
        Lamps.Restart(this);
        Village.Restart(models);
        Watch.Restart();
        Wildlife.Restart();
        Doors.Restart(Map, models);
        Hearths.Restart();
        Wells.Restart();
        Chests.Restart(Map, models);
    }

    private Vector3 OnGround(float x, float z) => new(x, Terrain.Height(x, z) + 0.05f, z);

    public LooseBody Place(BakedModel model, float x, float z, float above = 0, float turn = 0)
    {
        var position = new Vector3(x, Terrain.Height(x, z) - model.Bounds.Min.Y + 0.02f + above, z);
        NeedGround(position, wait: true);
        return Physics.AddLoose(model, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
    }

    /// <summary>The waves that things leave behind in water.</summary>
    public Silt Silt { get; } = new();
    public Wake Wake { get; } = new();
    /// <summary>Footprints in soft ground.</summary>
    public Traces Traces { get; } = new();
    /// <summary>Where people pushed plants aside.</summary>
    public Trail Trail { get; } = new();
    /// <summary>The season, how warm it is, and the snow and ice that come from it.</summary>
    public Climate Climate { get; } = new();
    /// <summary>Which lamps burn.</summary>
    public Lamps Lamps { get; } = new();
    public Wells Wells { get; }
    /// <summary>The guards.</summary>
    public Watch Watch { get; }
    /// <summary>The fires in the houses, and the wind.</summary>
    public Hearths Hearths { get; }
    /// <summary>What falls and lies on the ground.</summary>
    public Weather Weather { get => Climate.Weather; set => Climate.Set(value); }
    private readonly IceSheet ice;

    /// <summary>Moves the world forward by 1/60 second.</summary>
    public void Advance(Wishes wishes)
    {
        sounds.Clear();
        Time += Physics.Step;
        Hour = (Hour + HoursPerSecond * Physics.Step) % 24;
        Climate.Advance(HoursPerSecond * Physics.Step, Hour);
        Freeze();
        NeedGround(Player.Position, wait: false);
        foreach (var body in Physics.Loose)
            if (body.Awake) NeedGround(body.Position, wait: true, around: 0);

        Player.Advance(wishes.Move, wishes.Jump, Floating.Open(this, Player.Position.X, Player.Position.Z), Carrying is null);
        InReach = Carrying is null ? FindInReach(wishes.Aim) : null;
        Lamps.Advance(Hour, Climate.Time);
        Village.Advance(wishes);
        Doors.Advance(Village.People.Select(p => p.Position).Prepend(Player.Position).Concat(Wildlife.Pets.Where(p => !p.Balancing && p.Speed > 0.05f).Select(p => p.Position)));
        Chests.Clear();
        if (Carrying is null && InReach is null && Player.OnGround) Chests.Look(Player.Position, Ahead(wishes.Aim)); else Chests.Forget();
        if (Village.Near is not null || Village.Talk is not null) { InReach = null; Chests.Forget(); }
        if (wishes.Use && !Village.UseWasTaken)
        {
            if (Chests.Use() is { } chest) Player.Face(MathF.Atan2(chest.X - Player.Position.X, chest.Z - Player.Position.Z));
            else if (Carrying is null) PickUp();
            else Release();
        }
        Chests.Advance(wishes.Move == default);
        if (Carrying is not null) Carry(wishes);
        foreach (var body in Physics.Loose)
            if (body != Carrying && (body.InWater || IceAt(body.Center.X, body.Center.Z) is not { } top || body.Center.Y < top) && Floating.Push(body, Terrain, Player.Position, Time, Wind) is > 0.8f and var hit)
                sounds.Add(new(SoundKind.Splash, body.Center, Math.Clamp(hit / 7, 0.15f, 1), body.Mass));
        Wells.Advance(sounds);
        Wildlife.Advance();
        StirWater();
        LeaveTraces();
        Physics.Advance();
        if (thrown is not null && --thrownSteps == 0) { thrown.Carried = false; thrown = null; }
        Listen();
        Watch.Advance();
    }

    /// <summary>The height of solid ice around the player, or null.</summary>
    internal float? IceAt(float x, float z) => ice.LevelAt(x, z);

    /// <summary>Ice comes and goes. Whoever is in the water when it closes ends up on top.</summary>
    private void Freeze()
    {
        if (ice.Advance(Climate, Player.Position))
            foreach (var body in Physics.Loose) body.Wake();
        float? level = IceAt(Player.Position.X, Player.Position.Z);
        if (level is { } top && Player.Position.Y < top - 0.03f && Player.Climbing is null) Player.MoveTo(Player.Position with { Y = top + 0.02f });
        Player.Grip = level is { } on && MathF.Abs(Player.Position.Y - on) < 0.08f ? 0.22f + 0.5f * Weather.Snow : 1;
    }

    /// <summary>Feet leave prints, and bodies push plants aside.</summary>
    private void LeaveTraces()
    {
        Traces.Advance(Player.Position);
        if (Player.Depth < 0.1f && !Player.Swimming && Player.Climbing is null)
        {
            if (Player.Footfall) Print(Player.Position, Player.Facing, Player.Stride, (Player.Velocity with { Y = 0 }).Length(), Player.Manner);
            if (Player.Landing > 1.5f)
                foreach (float stride in (ReadOnlySpan<float>)[0, 0.5f]) Print(Player.Position, Player.Facing, stride, 0.3f, Player.Manner);
        }
        else if (!Player.Swimming && Player.Climbing is null)
        {
            if (Player.Footfall) Silt.Puff(FootAt(Player.Position, Player.Facing, Player.Stride, (Player.Velocity with { Y = 0 }).Length(), Player.Manner).At, Terrain, 0.55f + 0.1f * Player.Velocity.Length());
            if (Player.Landing > 1.5f) Silt.Puff(new(Player.Position.X, Player.Position.Z), Terrain, 1);
        }
        Trail.Follow(Player, Player.Position, 0.27f, Player.Velocity.Length(), Time);
        foreach (var person in Village.People)
        {
            if (Vector3.DistanceSquared(person.Position, Player.Position) > 24 * 24) continue;
            if (person.Footfall && Terrain.WaterAt(person.Position.X, person.Position.Z) is { } water && water.Level > person.Position.Y + 0.1f)
                Silt.Puff(new(person.Position.X, person.Position.Z), Terrain, 0.6f);
            // The prints of children are too small to matter.
            else if (person.Footfall && person.Size == 1) Print(person.Position, person.Facing, person.Stride, person.Speed, person.Manner);
            Trail.Follow(person, person.Position, 0.27f, person.Speed, Time);
        }
        foreach (var pet in Wildlife.Pets)
            if (Vector3.DistanceSquared(pet.Position, Player.Position) < 24 * 24) Trail.Follow(pet, pet.Position, pet.Height * 0.4f, pet.Speed, Time);
        foreach (var cow in Wildlife.Pastures.SelectMany(p => p.Animals))
            if (Vector3.DistanceSquared(cow.Position, Player.Position) < 24 * 24) Trail.Follow(cow, cow.Position, 0.38f * cow.Height, cow.Speed, Time);
    }

    /// <summary>Where a foot lands, and which one it is.</summary>
    private static (Vector2 At, int Side) FootAt(Vector3 body, float facing, float stride, float speed, Manner manner)
    {
        // The left foot lands at whole strides, the right one halfway.
        int side = (int)MathF.Floor(stride * 2) % 2 == 0 ? 1 : -1;
        var (across, ahead) = Gait.Landing(speed, manner);
        float sin = MathF.Sin(facing), cos = MathF.Cos(facing);
        return (new(body.X + across * side * cos + ahead * sin, body.Z - across * side * sin + ahead * cos), side);
    }

    private void Print(Vector3 body, float facing, float stride, float speed, Manner manner)
    {
        var (at, side) = FootAt(body, facing, stride, speed, manner);
        // Not on a floor or a rock above the ground.
        if (body.Y - Terrain.Height(body.X, body.Z) > 0.07f) return;
        Traces.Step(at, facing, side, Soil.At(Terrain, at.X, at.Y, Weather), Gait.Running(speed));
    }

    /// <summary>How far along a line the first fixed or loose thing is, from 0 to 1, or null when nothing is in the way.</summary>
    public float? FirstHit(Vector3 from, Vector3 way) => Player.Feeler.Ray(from, way / way.Length(), way.Length()) / way.Length();

    /// <summary>The stairs that somebody is on, as they see them, or null.</summary>
    public Flight? FlightAt(Vector3 feet, float facing) => Walker.On(Player.Stairs, feet, facing);

    /// <summary>
    /// How high the place is where a foot would stand: a step, a floor, a rock or the ground. Level is about how high the
    /// feet are now, so that whoever is upstairs does not get the floor below.
    /// </summary>
    public float FootingAt(float x, float z, float level)
    {
        foreach (var stairs in Player.Stairs)
            if (stairs.Height(x, z, level) is { } step) return step;
        const float above = 0.30f, below = 0.55f;
        float land = Terrain.Height(x, z);
        if (Player.Feeler.Ray(new(x, level + above, z), -Vector3.UnitY, above + below) is not { } far) return MathF.Max(land, level - below);
        // The ground that bodies walk on is a little rougher than the real one.
        float hit = level + above - far;
        return MathF.Abs(hit - land) < 0.05f ? land : hit;
    }

    /// <summary>How deep feet stand in the ground at a place.</summary>
    public float SinkAt(Vector3 at) =>
        FootingAt(at.X, at.Z, at.Y) - Terrain.Height(at.X, at.Z) > 0.04f || Terrain.WaterAt(at.X, at.Z) is { } water && water.Level > at.Y + 0.1f ? 0 : Soil.At(Terrain, at.X, at.Z, Weather).Give * 0.6f;

    /// <summary>Everything at the surface that moves through the water leaves a wake.</summary>
    private void StirWater()
    {
        Wake.Advance(Terrain);
        Silt.Advance(Terrain);
        void Stir(object who, Vector3 at, Vector3 velocity, float size, float level)
        {
            var flow = Terrain.WaterAt(at.X, at.Z)?.Flow ?? default;
            Wake.Stir(who, at with { Y = level }, new Vector2(velocity.X - flow.X, velocity.Z - flow.Y).Length(), size, Time);
        }
        if (Player.Depth > 0.05f) Stir(Player, Player.Position, Player.Velocity, 1, Player.Position.Y + Player.Depth);
        foreach (var body in Physics.Loose)
            if (body.InWater && body.Awake && body.Velocity.Length() > 0.08f && Terrain.WaterAt(body.Center.X, body.Center.Z) is { } water && MathF.Abs(water.Level - body.Center.Y) < body.Radius)
                Stir(body, body.Center, body.Velocity, 0.7f, water.Level);
    }

    /// <summary>Where the player looks, level with the ground.</summary>
    private Vector3 Ahead(Vector3 aim) => aim with { Y = 0 } is var level && level.LengthSquared() > 1e-4f ? Vector3.Normalize(level) : Player.Forward;

    /// <summary>Finds the best thing to pick up: close by, and near the middle of the view.</summary>
    private LooseBody? FindInReach(Vector3 aim)
    {
        var chest = Player.Position + new Vector3(0, 0.8f, 0);
        var ahead = Ahead(aim);
        LooseBody? best = null;
        float bestScore = float.MaxValue;
        foreach (var body in Physics.Loose)
        {
            var to = body.Center - chest;
            float distance = MathF.Max(to.Length() - body.Radius * 0.6f, 0);
            if (distance > Reach || body.Mass > MaxCarryMass) continue;
            var flat = to with { Y = 0 };
            float towards = flat.Length() < 0.2f ? 1 : Vector3.Dot(Vector3.Normalize(flat), ahead);
            if (towards < -0.2f) continue; // behind the back
            float score = distance - towards * 1.5f;
            if (score < bestScore) (best, bestScore) = (body, score);
        }
        return best;
    }

    private void PickUp()
    {
        if (InReach is not { } body) return;
        if (body == thrown) thrown = null;
        (Carrying, InReach) = (body, null);
        body.Carried = true;
        sounds.Add(new(SoundKind.PickUp, body.Center, 0.4f, body.Mass));
    }

    private void Release()
    {
        Carrying!.Carried = false;
        Carrying = null;
    }

    private void Carry(Wishes wishes)
    {
        var body = Carrying!;
        if (wishes.Throw)
        {
            var aim = wishes.Aim == default ? Player.Forward + new Vector3(0, 0.35f, 0) : wishes.Aim;
            // The same push moves a lantern fast and a crate slowly.
            float speed = MathF.Min(ThrowImpulse / body.Mass, 12);
            Release();
            body.Carried = true; // still passes the thrower for a moment
            body.Velocity = Player.Velocity * 0.7f + Vector3.Normalize(aim) * speed;
            body.Spin = Vector3.Cross(Vector3.UnitY, aim) * MathF.Min(speed * 0.5f, 4);
            (thrown, thrownSteps) = (body, 15);
            Missile = (body, Time);
            sounds.Add(new(SoundKind.Throw, body.Center, 0.6f, body.Mass));
            return;
        }
        if (wishes.Aim != default && wishes.Move == default) Player.Face(MathF.Atan2(wishes.Aim.X, wishes.Aim.Z));

        // Pull the thing towards the hands with real velocities, so walls and other things can stop it.
        float size = body.Model.Bounds.Size.Z / 2 * body.Scale;
        var ahead = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Player.Facing);
        // What has a handle hangs from one hand. The handle runs along with the way one walks.
        var wanted = body.Model.Grip is null ? ahead : Quaternion.CreateFromAxisAngle(Vector3.UnitY, Player.Facing - MathF.PI / 2);
        var gap = body.Model.Grip is { } grip ? Player.Position + Vector3.Transform(Acts.Handle, ahead) - Vector3.Transform(grip * body.Scale, wanted) - body.Position
            : Player.Position + new Vector3(0, 0.98f, 0) + Player.Forward * (0.40f + size) - body.Center;
        if (gap.Length() > Reach * 1.2f) { Release(); return; }
        var pull = gap * 14;
        if (pull.Length() > 9) pull *= 9 / pull.Length();
        body.Velocity = Player.Velocity + pull;
        var turn = wanted * Quaternion.Conjugate(body.Rotation);
        if (turn.W < 0) turn = -turn;
        body.Spin = new Vector3(turn.X, turn.Y, turn.Z) * 2 * 12;
    }

    private void Listen()
    {
        sounds.AddRange(Village.Sounds);
        sounds.AddRange(Wildlife.Sounds);
        sounds.AddRange(Doors.Sounds);
        sounds.AddRange(Chests.Sounds);
        if (Player.Splash > 1) sounds.Add(new(SoundKind.Splash, Player.Position, Math.Clamp(Player.Splash / 7, 0.2f, 1), 75));
        if (Player.Footfall) sounds.Add(new(Player.Depth > 0.06f ? SoundKind.Wade : SoundKind.Step, Player.Position, Math.Clamp(Player.Velocity.Length() / 6, 0.3f, 1)));
        if (Player.Landing > 1.5f && Player.Depth < 0.3f) sounds.Add(new(SoundKind.Land, Player.Position, Math.Clamp(Player.Landing / 8, 0.3f, 1)));
        foreach (var body in Physics.Loose)
            if (body != Carrying && body.Impact > 0.5f)
                sounds.Add(new(SoundKind.Knock, body.Center, Math.Clamp(body.Impact / 6, 0.05f, 1), body.Mass));
    }

    /// <summary>Makes sure there is solid ground around a place. Neighbors are prepared in the background.</summary>
    private void NeedGround(Vector3 position, bool wait, int around = 1)
    {
        int cx = (int)MathF.Floor(position.X / Terrain.ChunkSize), cz = (int)MathF.Floor(position.Z / Terrain.ChunkSize);
        for (int z = cz - around; z <= cz + around; z++)
            for (int x = cx - around; x <= cx + around; x++)
            {
                if (added.Contains((x, z))) continue;
                if (!ground.TryGetValue((x, z), out var task))
                {
                    ground[(x, z)] = task = PrepareChunk(x, z);
                }
                // Never let anything fall through a chunk that is still being made.
                bool underFeet = x == cx && z == cz;
                if (!task.IsCompleted && !wait && !underFeet) continue;
                Physics.AddGround(task.GetAwaiter().GetResult());
                ground.Remove((x, z));
                added.Add((x, z));
            }
    }

    /// <summary>Joins the ground with everything that stands fixed on it. The map is read here, the slow work runs elsewhere.</summary>
    private Task<GroundShape> PrepareChunk(int x, int z)
    {
        var solids = new List<(Mesh Mesh, Matrix4x4 Place)>();
        foreach (var item in Map.SceneryIn(x, z))
            if (models.TryGetValue(item.Model, out var model) && model.Blocks) solids.Add((model.Solid, item.Transform));
        foreach (var thing in Map.Things.Values)
            if (!thing.Loose && WorldMap.ChunkOf(thing.X, thing.Z) == (x, z) && models.TryGetValue(thing.Model, out var model) && model.Blocks)
                solids.Add((model.Solid, Map.PlaceOf(thing)));
        return Task.Run(() => Physics.PrepareGround(
            Mesh.Join([Terrain.BuildChunk(x, z, 1, skirt: false), .. solids.Select(s => s.Mesh.Transform(s.Place))])));
    }

    public void Dispose()
    {
        Task.WaitAll(ground.Values);
        Player.Dispose();
        Physics.Dispose();
    }
}
