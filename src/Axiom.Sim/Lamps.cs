using System.Numerics;
using Axiom.Core;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// Which lamps and candles burn. By day they are dark. At dusk the people of a house light theirs, each at a moment of
/// its own, and a lamplighter goes around to those that stand in the street. Fires to cook and to work with are no lamps.
/// </summary>
public sealed class Lamps
{
    private const float Candle = 0.05f;
    private readonly Dictionary<int, (Vector3 Place, bool Street, float Own)> all = [];
    /// <summary>Lamps that somebody looks after, and whether they burn.</summary>
    private readonly Dictionary<int, bool> tended = [];
    private readonly HashSet<string> kinds = [];
    private float rise = 6, set = 18, hour;

    /// <summary>A lamp gives light, and has neither embers nor a real fire.</summary>
    public static bool IsLamp(BakedModel model) => model.Light is not null && model.Fires.All(f => f.W < Candle) && !model.Levels[0].Any(p => p.Material.Kind == MaterialKind.Ember);

    /// <summary>Lamps in the street, and where their flame is.</summary>
    internal IEnumerable<(int Id, Vector3 Place)> Street => all.Where(l => l.Value.Street).Select(l => (l.Key, l.Value.Place));
    /// <summary>The hours of sunrise and sunset today.</summary>
    public float Sunrise => rise;
    public float Sunset => set;

    internal void Restart(GameWorld world)
    {
        all.Clear();
        tended.Clear();
        kinds.Clear();
        foreach (var (name, model) in world.Models) if (IsLamp(model)) kinds.Add(name);
        foreach (var (id, thing) in world.Map.Things)
            if (!thing.Loose && kinds.Contains(thing.Model)) all[id] = (Vector3.Transform(world.Models[thing.Model].Light!.Position, world.Map.PlaceOf(thing)), thing.Model == "garden/lamp", Chance.At(3, id, 7).NextSingle());
        Advance(world.Hour, world.Climate.Time);
    }

    /// <summary>Time is the part of the year.</summary>
    public void Advance(float hour, float time)
    {
        float half = 6 - 1.8f * Year.Winter(time);
        (this.hour, rise, set) = (hour, 12 - half, 12 + half);
    }

    /// <summary>True from sunset to sunrise, moved by so many hours towards the day.</summary>
    private bool IsNight(float more) => hour > set - more || hour < rise + more;

    public bool IsLamp(string model) => kinds.Contains(model);
    /// <summary>For a lantern that lies around or is carried.</summary>
    public bool IsDark => IsNight(0.3f);

    /// <summary>Whether a thing burns. What is no lamp always does.</summary>
    public bool Burns(int id) => !all.TryGetValue(id, out var lamp) || (tended.TryGetValue(id, out bool lit) ? lit : ByTheClock(id));

    /// <summary>In houses it gets dark a little earlier than in the street.</summary>
    internal bool ByTheClock(int id) => all.TryGetValue(id, out var lamp) && IsNight((lamp.Street ? 0 : 0.35f) + 0.35f * (lamp.Own - 0.5f));

    internal void Tend(int id, bool lit) => tended[id] = lit;
}
