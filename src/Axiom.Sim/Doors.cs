using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// Doors open when somebody comes near, and fall shut behind them. A door is a thing whose model ends with "-door":
/// it hangs on its hinges at the origin, reaches along +X, and opens towards -Z, into the house.
/// </summary>
public sealed class Doors
{
    private const float Near = 1.55f, Wide = 1.1f, Most = 1.75f;
    private readonly List<(int Id, Vector3 Middle)> all = [];
    private readonly Dictionary<int, (float Angle, float Speed)> open = [];
    private readonly List<SoundEvent> sounds = [];

    public IReadOnlyList<SoundEvent> Sounds => sounds;

    public static bool IsDoor(string model) => model.EndsWith("-door");

    /// <summary>In radians, 0 when shut.</summary>
    public float Angle(int id) => open.TryGetValue(id, out var door) ? door.Angle : 0;

    public void Restart(WorldMap map)
    {
        all.Clear();
        open.Clear();
        foreach (var (id, thing) in map.Things)
            if (!thing.Loose && IsDoor(thing.Model))
                all.Add((id, map.PositionOf(thing) + Vector3.Transform(new Vector3(Wide / 2 * thing.Scale, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, thing.Turn * MathF.PI / 180))));
    }

    /// <summary>Moves all doors by one step.</summary>
    public void Advance(IEnumerable<Vector3> people)
    {
        sounds.Clear();
        var who = people.ToList();
        foreach (var (id, middle) in all)
        {
            bool wanted = who.Any(p => new Vector2(p.X - middle.X, p.Z - middle.Z).Length() < Near && MathF.Abs(p.Y - middle.Y) < 1.5f);
            var (angle, speed) = open.GetValueOrDefault(id);
            if (!wanted && angle == 0) continue;
            // Pushed open quickly, it slows down before the wall; it falls shut more slowly.
            speed += ((wanted ? Most - angle : -0.35f - angle) * (wanted ? 34 : 9) - speed * (wanted ? 9 : 5)) * Physics.Step;
            float next = angle + speed * Physics.Step;
            if (next <= 0)
            {
                sounds.Add(new(SoundKind.Knock, middle + Vector3.UnitY, 0.30f, 12));
                (next, speed) = (0, 0);
            }
            open[id] = (next, speed);
        }
    }
}
