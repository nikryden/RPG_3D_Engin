using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// Doors open when somebody comes near, and fall shut behind them. A door is a thing whose model ends with "-door":
/// it hangs on its hinges at the origin, reaches along +X or, as the other leaf of a double door, along -X, and opens
/// towards -Z, into the house.
/// </summary>
public sealed class Doors
{
    private const float Near = 1.0f, Usual = 1.1f, Most = 1.75f;
    private readonly List<(int Id, Vector3 Middle, float Near, float Side, Vector3 Half)> all = [];
    private readonly Dictionary<int, (float Angle, float Speed)> open = [];
    private readonly List<SoundEvent> sounds = [];

    public IReadOnlyList<SoundEvent> Sounds => sounds;

    public static bool IsDoor(string model) => model.EndsWith("-door");

    /// <summary>Doors that are not shut: the middle, the way from the hinges to it when shut, and how far they are open, 0 to 1.</summary>
    internal IEnumerable<(Vector3 Middle, Vector3 Half, float Open)> Open =>
        open.Where(d => d.Value.Angle > 0.02f).Select(d => (Door: all.Find(a => a.Id == d.Key), d.Value.Angle)).Where(d => d.Door.Half.LengthSquared() > 1e-4f).Select(d => (d.Door.Middle, d.Door.Half, MathF.Min(d.Angle / Most, 1)));

    /// <summary>In radians, 0 when shut.</summary>
    public float Angle(int id) => open.TryGetValue(id, out var door) ? door.Angle * all.Find(d => d.Id == id).Side : 0;

    public void Restart(WorldMap map, IReadOnlyDictionary<string, BakedModel> models)
    {
        all.Clear();
        open.Clear();
        foreach (var (id, thing) in map.Things)
        {
            if (thing.Loose || !IsDoor(thing.Model)) continue;
            // The edge that is further from the hinges.
            float wide = models.TryGetValue(thing.Model, out var model) ? -model.Bounds.Min.X > model.Bounds.Max.X ? model.Bounds.Min.X : model.Bounds.Max.X : Usual;
            var middle = map.PositionOf(thing) + Vector3.Transform(new Vector3(wide / 2 * thing.Scale, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, thing.Turn * MathF.PI / 180));
            // Whoever comes to one leaf of a wide door opens both.
            all.Add((id, middle, Near + MathF.Max(MathF.Abs(wide) * thing.Scale / 2, 0.55f) + (MathF.Abs(wide) > 1.3f ? 0.7f : 0), MathF.Sign(wide), middle - map.PositionOf(thing)));
        }
    }

    /// <summary>How far the first shut door is on a straight line, 0 to 1. Whoever looks through the line must not be behind it.</summary>
    public float? Between(Vector3 from, Vector3 to)
    {
        float? first = null;
        foreach (var door in all)
        {
            if (MathF.Abs(Angle(door.Id)) > 0.6f || door.Half.LengthSquared() < 1e-4f) continue;
            var across = Vector3.Cross(door.Half, Vector3.UnitY);
            float a = Vector3.Dot(from - door.Middle, across), b = Vector3.Dot(to - door.Middle, across);
            if (a * b >= 0) continue;
            var at = Vector3.Lerp(from, to, a / (a - b)) - door.Middle;
            if (at.Y is > -0.2f and < 2.8f && MathF.Abs(Vector3.Dot(at, door.Half)) < door.Half.LengthSquared() * 1.15f && !(a / (a - b) > first)) first = a / (a - b);
        }
        return first;
    }

    /// <summary>Moves all doors by one step.</summary>
    public void Advance(IEnumerable<Vector3> people)
    {
        sounds.Clear();
        var who = people.ToList();
        foreach (var (id, middle, near, _, _) in all)
        {
            bool wanted = who.Any(p => new Vector2(p.X - middle.X, p.Z - middle.Z).Length() < near && MathF.Abs(p.Y - middle.Y) < 1.5f);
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
