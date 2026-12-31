using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>Everybody who lives in a world, the ways between their places, and the talk with the player.</summary>
public sealed class Village(GameWorld world, IReadOnlyDictionary<string, PersonCard> cards)
{
    private const float TalkDistance = 2.3f, TooFar = 3.6f, Margin = 14, Largest = 260;

    private readonly List<Villager> people = [];
    private readonly List<SoundEvent> sounds = [];
    private Task<Paths>? paths;
    private List<Woodcutter> woodcutters = [];

    public IReadOnlyList<Villager> People => people;
    public IReadOnlyList<Woodcutter> Woodcutters => woodcutters;
    /// <summary>Whom "use" would talk to now.</summary>
    public Villager? Near { get; private set; }
    public Conversation? Talk { get; private set; }
    /// <summary>The ways between houses, once they are known. Animals use them too.</summary>
    public Paths? Ways => paths?.GetAwaiter().GetResult();
    internal bool UseWasTaken { get; private set; }
    internal IReadOnlyList<SoundEvent> Sounds => sounds;

    /// <summary>Puts everybody where they should be at this hour.</summary>
    internal void Restart(IReadOnlyDictionary<string, BakedModel> models)
    {
        people.Clear();
        sounds.Clear();
        (Near, Talk, paths) = (null, null, null);
        var map = world.Map;
        foreach (string key in map.People)
            if (cards.TryGetValue(key, out var card)) people.Add(new(key, card, world.Physics.AddPerson(new(map.Start.X, -50, map.Start.Y)), map, world.Hour));
        woodcutters = Woodcutter.Of(map, people, models, world.Hour);
        if (people.Count + map.Animals.Count > 0) paths = PreparePaths(map, models);
    }

    /// <summary>The map is read here, the slow work runs elsewhere.</summary>
    private Task<Paths> PreparePaths(WorldMap map, IReadOnlyDictionary<string, BakedModel> models)
    {
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var p in people.Select(p => new Vector2(p.Position.X, p.Position.Z))
            .Concat(people.SelectMany(p => p.Card.Day).Where(d => map.Places.ContainsKey(d.Place)).Select(d => new Vector2(map.Places[d.Place].X, map.Places[d.Place].Z))))
            (min, max) = (Vector2.Min(min, p), Vector2.Max(max, p));
        foreach (var animal in map.Animals.Values) (min, max) = (Vector2.Min(min, new(animal.X, animal.Z)), Vector2.Max(max, new(animal.X, animal.Z)));
        (min, max) = (min - new Vector2(Margin), Vector2.Min(max + new Vector2(Margin), min + new Vector2(Largest)));

        var solids = new List<(Mesh, Matrix4x4)>();
        // What belongs to other villages is not in the way.
        var around = map.Things.Values.Where(t => !t.Loose && t.X > min.X - 20 && t.Z > min.Y - 20 && t.X < max.X + 20 && t.Z < max.Y + 20).ToList();
        foreach (var thing in around)
            if ( models.TryGetValue(thing.Model, out var model) && model.Blocks) solids.Add((model.Solid, map.PlaceOf(thing)));
        var (from, to) = (WorldMap.ChunkOf(min.X, min.Y), WorldMap.ChunkOf(max.X, max.Y));
        for (int z = from.Z; z <= to.Z; z++)
            for (int x = from.X; x <= to.X; x++)
                foreach (var item in map.SceneryIn(x, z))
                    if (models.TryGetValue(item.Model, out var model) && model.Blocks) solids.Add((model.Solid, item.Transform));
        var rises = around.Where(t => models.ContainsKey(t.Model)).SelectMany(t => models[t.Model].Rises.Select(r => (r, map.PlaceOf(t)))).ToList();
        return Task.Run(() => new Paths(map.Terrain, min, max, solids, rises, world.Climate));
    }

    internal void Advance(Wishes wishes)
    {
        sounds.Clear();
        UseWasTaken = false;
        if (paths is null) return;
        var ways = paths.GetAwaiter().GetResult();
        foreach (var person in people)
        {
            float before = person.ActTime;
            person.Advance(world.Map, ways, world.Hour, world.Player, people, world.Physics.System.BodyInterface);
            Listen(person, before);
        }
        foreach (var cutter in woodcutters) cutter.Advance(world, ways);
        Near = world.Carrying is null && Talk is null ? FindNear(wishes.Aim) : null;
        Speak(wishes);
    }

    internal void Tell(SoundEvent sound) => sounds.Add(sound);

    private void Speak(Wishes wishes)
    {
        if (Talk is not null)
        {
            bool away = Vector3.Distance(Talk.With.Position, world.Player.Position) > TooFar;
            if (wishes.Ask == PersonCard.Goodbye || wishes.Use || away)
            {
                Talk.End();
                Talk = null;
            }
            else if (wishes.Ask is { } topic) Talk.Ask(topic, world.Hour);
            UseWasTaken = wishes.Use;
        }
        else if (wishes.Use && Near is not null)
        {
            Talk = new(Near, world.Hour);
            (Near, UseWasTaken) = (null, true);
        }
        if (Talk is not null && wishes.Move == default)
            world.Player.Face(MathF.Atan2(Talk.With.Position.X - world.Player.Position.X, Talk.With.Position.Z - world.Player.Position.Z));
    }

    private Villager? FindNear(Vector3 aim)
    {
        var ahead = aim with { Y = 0 };
        ahead = ahead.LengthSquared() > 1e-4f ? Vector3.Normalize(ahead) : world.Player.Forward;
        return people.Select(p => (Person: p, To: (p.Position - world.Player.Position) with { Y = 0 }))
            .Where(x => x.To.Length() is > 0.01f and < TalkDistance && MathF.Abs(x.Person.Position.Y - world.Player.Position.Y) < 1.3f && Vector3.Dot(Vector3.Normalize(x.To), ahead) > 0.3f)
            .OrderBy(x => x.To.Length()).Select(x => x.Person).FirstOrDefault();
    }

    /// <summary>Steps, and the axe and the hoe at the moment they hit.</summary>
    private void Listen(Villager person, float before)
    {
        if (person.Footfall) sounds.Add(new(SoundKind.Step, person.Position, 0.22f));
        if (person.Walking || person.Listening) return;
        bool Hits(float every, float moment) => MathF.Floor(person.ActTime / every - moment) > MathF.Floor(before / every - moment);
        if (person.Act == Act.Chop && Hits(Chopping.Round, Chopping.Hit / Chopping.Round)) sounds.Add(new(SoundKind.Knock, person.Position, 0.8f, 7));
        if (person.Act == Act.Hoe && Hits(2.1f, 0.58f)) sounds.Add(new(SoundKind.Step, person.Position, 0.6f));
    }
}
