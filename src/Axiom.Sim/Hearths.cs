using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// How hot the fires in the houses are, and how the air moves there. People blow up the fire to cook in the morning, at
/// noon and in the evening, keep it going when it is cold, and cover the coals for the night. The chimney of a house
/// smokes as much as its fire burns. A door that stands open lets the wind in, and the fire leans away from it.
/// </summary>
public sealed class Hearths(GameWorld world)
{
    /// <summary>What is left of a fire for the night.</summary>
    public const float Least = 0.12f;
    private readonly List<(Room Room, bool Works, float Own)> houses = [];

    internal void Restart()
    {
        houses.Clear();
        foreach (var room in Room.In(world.Map, name => name.EndsWith("-roof") && world.Models.TryGetValue(name, out var m) ? m.Room : null))
            houses.Add((room, false, Chance.At(23, (int)MathF.Round(room.At.X * 4), (int)MathF.Round(room.At.Z * 4)).NextSingle()));
        foreach (var thing in world.Map.Things.Values)
            if (thing.Model == "smith/forge" && Of(world.Map.PositionOf(thing)) is >= 0 and var at) houses[at] = houses[at] with { Works = true };
    }

    /// <summary>A chimney stands next to its room, and its top is above it.</summary>
    private int Of(Vector3 place) => houses.FindIndex(h => h.Room.Holds(place, 0.6f) || Vector3.DistanceSquared(h.Room.At, place) < 0.5f);

    /// <summary>From <see cref="Least"/> to 1. Place is that of a fire, or of the house with the chimney. Fires outdoors always burn well.</summary>
    public float Heat(Vector3 place)
    {
        int at = Of(place);
        if (at < 0) return 1;
        float hour = (world.Hour + 24 - 0.8f * (houses[at].Own - 0.5f)) % 24;
        static float Around(float hour, float middle, float wide) => MathF.Exp(-MathF.Pow(MathF.Min(MathF.Abs(hour - middle), 24 - MathF.Abs(hour - middle)) / wide, 2));
        float cooks = MathF.Max(0.85f * Around(hour, 6.6f, 1.2f), MathF.Max(0.75f * Around(hour, 11.8f, 1.1f), Around(hour, 19.2f, 2.3f)));
        float day = Terrain.Smooth(5, 6.5f, hour) * (1 - Terrain.Smooth(20.5f, 22.5f, hour));
        if (houses[at].Works) cooks = MathF.Max(cooks, Terrain.Smooth(6.5f, 7.5f, hour) * (1 - Terrain.Smooth(17.5f, 18.5f, hour)));
        float cold = Terrain.Smooth(12, -8, world.Climate.Temperature);
        return Math.Clamp(Least + 0.22f * day + 0.40f * cold + cooks * (0.72f + 0.28f * houses[at].Own), Least, 1);
    }

    /// <summary>How the air moves at a place, in meters per second: the wind outdoors, and in a house what comes in through open doors. Seconds are those of the picture.</summary>
    public Vector3 AirAt(Vector3 place, float seconds)
    {
        int at = houses.FindIndex(h => h.Room.Holds(place));
        if (at < 0) return Airflow.At(place, seconds, world.Weather.Wind);
        var sum = Vector3.Zero;
        foreach (var (middle, half, open) in world.Doors.Open)
        {
            if (!houses[at].Room.Holds(middle, 0.7f)) continue;
            // Into the room, straight through the door.
            var inward = Vector3.Normalize(Vector3.Cross(half, Vector3.UnitY));
            if (Vector3.Dot(houses[at].Room.At - middle, inward) < 0) inward = -inward;
            float blows = Vector3.Dot(Airflow.At(middle - inward * 2, seconds, world.Weather.Wind), inward);
            // The chimney draws: a little air always comes in.
            float comes = open * (MathF.Max(blows, 0) * 0.8f + 0.35f);
            var way = place - middle with { Y = place.Y };
            float far = way.Length();
            sum += (inward * 0.5f + (far > 0.1f ? way / far : inward)) * (0.67f * comes * 2.2f / (1.6f + far));
        }
        return sum;
    }
}
