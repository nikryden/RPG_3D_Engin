using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>A rack beside a house, and how many halves of logs lie in it.</summary>
public sealed class WoodRack(string name, Vector3 front, float turn, Matrix4x4 place, int count)
{
    /// <summary>What fits, and how many lie side by side.</summary>
    public const int Full = 35;
    private const int Row = 7;

    /// <summary>The place in the world where somebody stands to fill it.</summary>
    public string Name => name;
    internal Vector3 Front => front;
    internal float Turn => turn;
    public int Count { get; internal set; } = count;

    /// <summary>Where the halves lie, the split side down.</summary>
    public IEnumerable<Matrix4x4> Halves()
    {
        for (int i = 0; i < Count; i++)
        {
            float own = MathF.Abs(MathF.Sin(i * 12.99f + name.Length * 3.1f) * 437.5f) % 1;
            yield return Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateRotationY((i * 5 % 3 == 0 ? 1 : -1) * MathF.PI / 2 + (own - 0.5f) * 0.10f)
                * Matrix4x4.CreateTranslation(-0.51f + 0.170f * (i % Row), 0.122f + 0.083f * (i / Row), (own - 0.5f) * 0.05f) * place;
        }
    }
}

/// <summary>
/// The work of somebody who chops wood: splits logs on a block, gathers the halves, carries them to the houses in turn,
/// and comes back with new logs from the pile. Nothing is dropped half-way: what is in the arms is delivered first.
/// </summary>
public sealed class Woodcutter
{
    /// <summary>Logs that are fetched at a time, halves that fit in the arms, and how far away a half is still looked for.</summary>
    private const int Logs = 3, Armful = 6;
    private const float Around = 4;
    private const string Pile = "woodpile", Half = "wood/half", Log = "wood/log";

    private enum Step { Chop, Gather, Deliver, Fetch, Return }

    private readonly BakedModel half;
    private readonly List<LooseBody> halves = [];
    private readonly List<WoodRack> racks;
    private readonly Vector3 stand;
    private readonly float facing;
    private readonly Vector3? pile;
    private Step step;
    private int next, waiting, split, hour;
    private bool standing, inHand;
    private float before, tried;
    private LooseBody? wanted;

    public Villager Person { get; }
    public IReadOnlyList<WoodRack> Racks => racks;
    /// <summary>Halves that lie around the block, or did when they were last looked at.</summary>
    public IReadOnlyList<LooseBody> Halves => halves;
    /// <summary>How many pieces are in the arms, and whether they are whole logs.</summary>
    public int Arms { get; private set; }
    public bool Whole => step is Step.Fetch or Step.Return;

    private Woodcutter(Villager person, BakedModel half, Vector3 stand, float facing, Vector3? pile, List<WoodRack> racks, float now)
    {
        (Person, this.half, this.stand, this.facing, this.pile, this.racks) = (person, half, stand, facing, pile, racks);
        (standing, waiting, hour, before) = (true, Logs - 1, (int)now, person.ActTime % Chopping.Round);
        // Whoever is seen for the first time is in the middle of it.
        if (person.Act == Act.Chop && before is > Chopping.Hit and < Chopping.Placed) (standing, inHand) = (false, before > Chopping.Taken);
    }

    /// <summary>For everybody whose day has chopping in it, at a place with a block in front.</summary>
    internal static List<Woodcutter> Of(WorldMap map, IReadOnlyList<Villager> people, IReadOnlyDictionary<string, BakedModel> models, float hour)
    {
        var result = new List<Woodcutter>();
        if (!models.TryGetValue(Half, out var half)) return result;
        var frames = map.Things.Values.Where(t => t.Model == "wood/rack").ToList();
        foreach (var person in people)
        {
            if (person.Card.Day.FirstOrDefault(d => d.Act == Act.Chop) is not { } duty || !map.Places.TryGetValue(duty.Place, out var place)) continue;
            var racks = new List<WoodRack>();
            foreach (var (name, at) in map.Places.Where(p => p.Key.StartsWith("wood-")))
                if (frames.Count > 0 && frames.MinBy(f => Vector2.Distance(new(f.X, f.Z), new(at.X, at.Z)))! is var frame)
                    racks.Add(new(name, map.PositionOf(at), at.Turn * MathF.PI / 180, map.PlaceOf(frame), 15 + name.Sum(c => c) % 8));
            result.Add(new(person, half, map.PositionOf(place), place.Turn * MathF.PI / 180, map.Places.TryGetValue(Pile, out var pile) ? map.PositionOf(pile) : null, racks, hour));
        }
        return result;
    }

    private Matrix4x4 Block => Matrix4x4.CreateRotationY(facing) * Matrix4x4.CreateTranslation(stand);

    /// <summary>All wood that does not move: on the block, on the ground beside it, and in the racks.</summary>
    public IEnumerable<(string Model, Matrix4x4 Place)> Wood()
    {
        if (standing) yield return (Log, Matrix4x4.CreateTranslation(Chopping.Block + new Vector3(0, Chopping.Half, 0)) * Block);
        for (int i = 0; i < waiting; i++)
            if (Chopping.Waiting(i) is var (at, turn)) yield return (Log, Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(at) * Block);
        foreach (var rack in racks)
            foreach (var lying in rack.Halves()) yield return (Half, lying);
    }

    /// <summary>Nobody is near. What was carried is put down, and the work begins anew when somebody comes.</summary>
    internal void Pause()
    {
        if (Whole) (waiting, Arms) = (Logs, 0);
        if (inHand) (inHand, waiting) = (false, waiting + 1);
        (step, before, tried) = (Step.Chop, -1, 0);
    }

    internal void Advance(GameWorld world, Paths paths)
    {
        // Every hour somebody puts a piece on the fire.
        if ((int)world.Hour != hour)
        {
            hour = (int)world.Hour;
            foreach (var rack in racks) if (rack.Count > 4) rack.Count--;
        }
        if (Person.Listening) return;
        bool duty = Person.Card.DutyAt(world.Hour)?.Act == Act.Chop;
        halves.RemoveAll(h => h == world.Carrying || Vector3.Distance(h.Center, stand) > Around);
        if (step == Step.Chop) Chop(world, paths, duty);
        else Carry(world, paths, duty);
    }

    private void Chop(GameWorld world, Paths paths, bool duty)
    {
        if (Person.Walking || Person.Act != Act.Chop || Person.Errand is not null)
        {
            // Called away with a log in the hand: it goes back to the others.
            if (inHand) (inHand, waiting) = (false, waiting + 1);
            before = -1;
            return;
        }
        float t = Person.ActTime % Chopping.Round;
        if (before < 0 && !standing)
        {
            if (waiting == 0) { Leave(world, paths, duty); return; }
            Person.Begin(Act.Chop, before = t = Chopping.Free);
        }
        bool Past(float moment) => before < moment && t >= moment;
        if (Past(Chopping.Hit) && standing) Split(world);
        if (Past(Chopping.Free) && !standing && waiting == 0) { Leave(world, paths, duty); return; }
        if (Past(Chopping.Taken) && !standing && waiting > 0) (inHand, waiting) = (true, waiting - 1);
        if (Past(Chopping.Placed) && inHand) (inHand, standing) = (false, true);
        before = t;
    }

    /// <summary>The log is gone, and two halves fly apart.</summary>
    private void Split(GameWorld world)
    {
        standing = false;
        var middle = Chopping.Block + new Vector3(0, Chopping.Half + 0.01f, 0);
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            float own = MathF.Abs(MathF.Sin((split * 2 + side) * 78.23f) * 951.3f) % 1;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing + (side > 0 ? 0 : MathF.PI));
            var body = world.Physics.AddLoose(half, Vector3.Transform(middle + new Vector3(0.012f * side, 0, 0), Block), turn, 1, Half);
            body.Velocity = Vector3.TransformNormal(new((1.0f + 0.5f * own) * side, 0.9f + 0.5f * own, 0.35f * (own - 0.4f)), Block);
            body.Spin = Vector3.TransformNormal(new(0.8f * (own - 0.5f), 1.5f * (own - 0.5f), -(2.4f + own) * side), Block);
            halves.Add(body);
        }
        split++;
    }

    private void Leave(GameWorld world, Paths paths, bool duty)
    {
        (before, tried) = (-1, 0);
        if (racks.Count > 0 && Arms < Armful && halves.Count > 0 && (duty || Arms > 0)) Gather(world, paths);
        else if (Arms > 0) Send(Step.Deliver, racks[next].Front, racks[next].Turn, Act.Put, world, paths);
        else if (!duty) Rest();
        else if (pile is { } at && world.Map.Places[Pile] is var place) Send(Step.Fetch, at, place.Turn * MathF.PI / 180, Act.Pick, world, paths);
        else { waiting = Logs; Rest(); }
    }

    /// <summary>Goes to the closest half and stands in front of it.</summary>
    private void Gather(GameWorld world, Paths paths)
    {
        wanted = halves.MinBy(h => Vector3.Distance(h.Center, Person.Position))!;
        var to = (Person.Position - wanted.Center) with { Y = 0 };
        float from = MathF.Atan2(to.X, to.Z);
        for (int i = 0; i < 8; i++)
        {
            // Left and right in turn, further around each time.
            float angle = from + (i + 1) / 2 * (i % 2 == 0 ? -0.8f : 0.8f);
            var spot = wanted.Center + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * 0.52f;
            spot.Y = world.Terrain.Height(spot.X, spot.Z);
            if (i < 7 && !paths.IsFree(spot)) continue;
            Send(Step.Gather, spot, angle + MathF.PI, Act.Pick, world, paths);
            return;
        }
    }

    private void Send(Step to, Vector3 at, float turn, Act act, GameWorld world, Paths paths)
    {
        (step, before, tried) = (to, -1, 0);
        Person.Send(new(at, turn, act), paths);
    }

    private void Rest()
    {
        step = Step.Chop;
        Person.Release();
    }

    private void Carry(GameWorld world, Paths paths, bool duty)
    {
        tried += Physics.Step;
        if (Person.Walking || Person.Errand is not { } errand || Person.Act != errand.Act)
        {
            // Out of reach, perhaps in the water or below something. There is enough other wood.
            if (step == Step.Gather && tried > 12) { halves.Remove(wanted!); Leave(world, paths, duty); }
            return;
        }
        float t = Person.ActTime;
        if (before < Lifting.Moment && t >= Lifting.Moment) Change(world);
        before = t;
        if (t < Lifting.Seconds) return;
        if (step == Step.Fetch) Send(Step.Return, stand, facing, Act.Put, world, paths);
        else if (step is Step.Deliver or Step.Return && (step == Step.Return || !duty)) Rest();
        else { if (step == Step.Deliver) next = (next + 1) % racks.Count; Leave(world, paths, duty); }
    }

    /// <summary>The moment when wood goes from the ground into the arms, or out of them.</summary>
    private void Change(GameWorld world)
    {
        var at = Person.Position + new Vector3(0, 0.3f, 0);
        switch (step)
        {
            case Step.Gather:
                if (halves.Remove(wanted!)) { world.Physics.Remove(wanted!); Arms++; }
                world.Village.Tell(new(SoundKind.PickUp, at, 0.25f, 3));
                break;
            case Step.Deliver:
                racks[next].Count = Math.Min(racks[next].Count + Arms, WoodRack.Full);
                Arms = 0;
                world.Village.Tell(new(SoundKind.Knock, at, 0.35f, 5));
                break;
            case Step.Fetch: Arms = Logs; world.Village.Tell(new(SoundKind.PickUp, at, 0.35f, 5)); break;
            case Step.Return: (waiting, Arms) = (Arms, 0); world.Village.Tell(new(SoundKind.Knock, at, 0.35f, 7)); break;
        }
    }
}
