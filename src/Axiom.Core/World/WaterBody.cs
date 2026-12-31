using System.Numerics;

namespace Axiom.Core.World;

/// <summary>One lake, or one stream from where it starts to where it ends. Where a stream enters a lake, the next one begins.</summary>
public sealed record WaterBody(bool Flows, IReadOnlyList<(int X, int Z)> Points)
{
    private const int Most = 600_000;

    /// <summary>The water closest to a place, or null when there is none within 3 m.</summary>
    public static WaterBody? At(GroundEdits edits, Vector2 place)
    {
        int cx = (int)MathF.Round(place.X), cz = (int)MathF.Round(place.Y);
        (int X, int Z)? start = null;
        float nearest = float.MaxValue;
        for (int z = cz - 3; z <= cz + 3; z++)
            for (int x = cx - 3; x <= cx + 3; x++)
                if (edits.WaterAt(x, z).Level != 0 && Vector2.DistanceSquared(place, new(x, z)) is var far && far < nearest) (start, nearest) = ((x, z), far);
        if (start is not { } from) return null;

        bool flows = Moves(edits, from.X, from.Z);
        var found = new List<(int X, int Z)> { from };
        var seen = new HashSet<(int, int)> { from };
        for (int i = 0; i < found.Count && found.Count < Most; i++)
            for (int k = 0; k < 9; k++)
            {
                (int X, int Z) next = (found[i].X + k % 3 - 1, found[i].Z + k / 3 - 1);
                if (edits.WaterAt(next.X, next.Z).Level == 0 || !seen.Add(next) || Moves(edits, next.X, next.Z) != flows) continue;
                found.Add(next);
            }
        return new(flows, found);
    }

    /// <summary>At the banks of a stream the water stands still, so the places around count too.</summary>
    private static bool Moves(GroundEdits edits, int x, int z)
    {
        for (int k = 0; k < 25; k++)
            if (WaterSpot.Unpack(edits.WaterAt(x + (k % 5 - 2) * 2, z + (k / 5 - 2) * 2).Flow).LengthSquared() > 0.2f * 0.2f) return true;
        return false;
    }
}
