using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// The space in a house, below its roof. At is the middle of the floor and Turn an angle in radians. Size holds the
/// length along X, the width along Z, the height where the roof starts to close in, and that of the ridge.
/// </summary>
public readonly record struct Room(Vector3 At, float Turn, Vector4 Size)
{
    /// <summary>A place in the world as seen from the house.</summary>
    public Vector3 Within(Vector3 p) => Vector3.Transform(p - At, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Turn));

    /// <summary>True if a place is in the house, or not further than the margin outside. Must match RoomAt in common.hlsl.</summary>
    public bool Holds(Vector3 p, float margin = 0)
    {
        // Most places are nowhere near.
        if (MathF.Abs(p.X - At.X) + MathF.Abs(p.Z - At.Z) > (Size.X + Size.Y) * 0.75f + 2 * margin) return false;
        var q = Within(p);
        float width = Size.Y / 2 * MathF.Min(1, (Size.W - q.Y) / (Size.W - Size.Z));
        return MathF.Abs(q.X) < Size.X / 2 + margin && MathF.Abs(q.Z) < width + margin && q.Y > -0.6f && q.Y < Size.W + margin;
    }

    /// <summary>All rooms of a world. They belong to the roofs, whose models say how big they are.</summary>
    public static List<Room> In(WorldMap map, Func<string, Vector4?> sizeOf) => In(map, map.Things.Values, sizeOf);

    /// <summary>The rooms of some of the things in a world.</summary>
    public static List<Room> In(WorldMap map, IEnumerable<Thing> things, Func<string, Vector4?> sizeOf) =>
        [.. things.Where(t => !t.Loose).Select(t => (Thing: t, Size: sizeOf(t.Model))).Where(x => x.Size is not null)
            .Select(x => new Room(map.PositionOf(x.Thing), x.Thing.Turn * MathF.PI / 180, x.Size!.Value * x.Thing.Scale))];
}
