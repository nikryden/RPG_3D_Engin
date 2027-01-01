using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>The work of somebody who forges: when the iron has become cold, it goes back into the coals, and then to the anvil again.</summary>
public sealed class Smith
{
    private const string Coals = "forge-";

    private readonly Vector3 fire;
    private readonly float facing;

    public Villager Person { get; }
    /// <summary>True while the iron is carried between the coals and the anvil.</summary>
    public bool Carries => Person.Walking && (Person.Errand is not null || back);
    /// <summary>How the iron in the tongs looks.</summary>
    public string Iron => Person.Errand is null ? "iron-hot" : "iron-dull";
    private bool back;

    private Smith(Villager person, Vector3 fire, float facing) => (Person, this.fire, this.facing) = (person, fire, facing);

    /// <summary>For everybody whose day has forging in it, if there are coals at a place called forge-NAME.</summary>
    internal static List<Smith> Of(WorldMap map, IEnumerable<Villager> people) =>
        [.. people.Where(p => p.Card.Day.Any(d => d.Act == Act.Forge) && map.Places.ContainsKey(Coals + p.Key))
            .Select(p => (Person: p, Place: map.Places[Coals + p.Key])).Select(x => new Smith(x.Person, map.PositionOf(x.Place), x.Place.Turn * MathF.PI / 180))];

    internal void Advance(float hour, Paths paths)
    {
        if (Person.Listening) return;
        bool duty = Person.Card.DutyAt(hour)?.Act == Act.Forge;
        if (Person.Errand is not null)
        {
            if (Person.Act == Act.Heat && Person.ActTime >= Crafts.Heating || !duty && !Person.Walking)
            {
                Person.Release();
                back = duty;
            }
        }
        else if (Person.Act == Act.Forge && !Person.Walking)
        {
            back = false;
            // The last blow is finished first.
            if (duty && Person.ActTime >= Crafts.Cold) Person.Send(new(fire, facing, Act.Heat), paths);
        }
        else if (!duty) back = false;
    }
}
