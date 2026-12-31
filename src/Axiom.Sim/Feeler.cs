using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>
/// A place to climb: how far ahead the edge is, how thick and how high, and where the feet end up (Ahead and Rise).
/// Near is how close to the edge the body can come below it. It is further away on round stones.
/// </summary>
internal readonly record struct Hold(bool Thin, float Edge, float Thick, float Height, float Ahead, float Rise, float Near = Climbing.Near);

/// <summary>Feels with rays what stands in front of somebody. All heights are above the feet.</summary>
internal sealed class Feeler(Physics physics, Terrain terrain) : IDisposable
{
    /// <summary>The highest edge that hands can get hold of, and the lowest that is worth it. Below that, people just walk.</summary>
    public const float Highest = 2.15f, Lowest = 0.42f;
    /// <summary>Ground steeper than this is climbed. Walkers begin to slip a little above it.</summary>
    public const float Steepest = 45 * MathF.PI / 180;

    private sealed class Solid : ObjectLayerFilter
    {
        protected override bool ShouldCollide(ObjectLayer layer) => layer == Layers.Ground || layer == Layers.Loose;
    }

    private readonly Solid solid = new();

    /// <summary>How far away the first solid thing is, or null when nothing is in the way.</summary>
    public float? Ray(Vector3 from, Vector3 way, float length)
    {
        var ray = new Ray(from, way * length);
        return physics.System.NarrowPhaseQuery.CastRay(ray, out var hit, null!, solid, null!) ? hit.Fraction * length : null;
    }

    /// <summary>The height of what is under a place, seen from a height above the feet.</summary>
    private float? Under(Vector3 feet, Vector3 at, float from, float down = 6) =>
        Ray(at with { Y = feet.Y + from }, -Vector3.UnitY, down) is { } far ? from - far : null;

    /// <summary>Where ice is solid. Its edge is too thin for rays.</summary>
    public Func<float, float, float?>? Ice { get; set; }

    /// <summary>The edge of the ice in front of somebody in the water.</summary>
    private Hold? FindIce(Vector3 feet, Vector3 forward)
    {
        if (Ice is null || Ice(feet.X, feet.Z) is not null) return null;
        for (float far = 0.25f; far < 0.95f; far += 0.05f)
        {
            if (Ice(feet.X + forward.X * far, feet.Z + forward.Z * far) is not { } level) continue;
            float top = level - feet.Y;
            var stand = feet + forward * (far + 0.32f);
            if (top < Lowest || top > Highest || Ice(stand.X, stand.Z) is null || Ray(stand with { Y = level + 0.1f }, Vector3.UnitY, 1.55f) is not null) return null;
            return new(false, far, 1.2f, top, far + 0.32f, top);
        }
        return null;
    }

    /// <summary>Finds something to climb onto or over. Running people jump over what others step on.</summary>
    public Hold? Find(Vector3 feet, Vector3 forward, float speed)
    {
        if (FindIce(feet, forward) is { } ice) return ice;
        float reach = 0.85f + 0.12f * MathF.Min(speed, 6), wall = float.MaxValue;
        var side = new Vector3(forward.Z, 0, -forward.X);
        foreach (float high in (ReadOnlySpan<float>)[0.40f, 0.60f, 0.85f, 1.15f, 1.5f, 1.85f])
            foreach (float across in (ReadOnlySpan<float>)[0, 0.16f, -0.16f])
                if (Ray(feet + new Vector3(0, high, 0) + side * across, forward, reach) is { } far) wall = MathF.Min(wall, far);
        if (wall == float.MaxValue) return null;

        // Something may be right above the head, such as a roof. Then the edge is looked for below it.
        float above = MathF.Min(Ray(feet + new Vector3(0, 1, 0), Vector3.UnitY, 1.6f) + 0.95f ?? 2.5f, 2.5f), top = float.MinValue;
        foreach (float deep in (ReadOnlySpan<float>)[0.02f, 0.05f, 0.10f, 0.16f])
            foreach (float across in (ReadOnlySpan<float>)[0, 0.16f, -0.16f])
                top = MathF.Max(top, Under(feet, feet + forward * (wall + deep) + side * across, above) ?? float.MinValue);
        if (top < Lowest || top > Highest || top > above - 0.2f) return null;
        // A slope that can be walked on is not an edge.
        if (top - (Under(feet, feet + forward * (wall - 0.12f), top + 0.1f) ?? 0) < 0.36f) return null;

        // How thick it is.
        float thick = 0;
        while (thick < 1.2f && Under(feet, feet + forward * (wall + thick + 0.1f), top + 0.35f) is { } next && next > top - 0.35f) thick += 0.1f;
        thick = MathF.Max(thick, 0.06f);
        if (top < 1.55f && (thick < 0.36f || thick < 1.15f && speed > 3))
        {
            float ahead = 2 * MathF.Max(wall, 0.45f) + thick;
            var there = feet + forward * ahead;
            bool free = Ray(feet + new Vector3(0, top + 0.3f, 0), forward, ahead + 0.3f) is null && Ray(there + new Vector3(0, top + 0.3f, 0), Vector3.UnitY, 0.7f) is null;
            if (free && Under(feet, there, top + 0.3f) is { } ground && ground > -1.5f && ground < top - 0.3f && Ray(there + new Vector3(0, ground + 0.5f, 0), forward, 0.3f) is null)
                return new(true, wall, thick, top, ahead, ground);
        }

        if (Stand(feet, forward, wall, wall, thick, top) is { } onTop) return onTop;
        // A round stone has no edge. Higher up it gets flat enough to stand on.
        for (float further = 0.2f; further < 0.95f; further += 0.15f)
        {
            if (Under(feet, feet + forward * (wall + further), above) is not { } high || high > Highest || high < top) break;
            if (Stand(feet, forward, wall, wall + further, thick, high) is { } round) return round;
        }
        return null;
    }

    /// <summary>Checks that there is a place for both feet and for the head behind an edge.</summary>
    private Hold? Stand(Vector3 feet, Vector3 forward, float wall, float edge, float thick, float top)
    {
        float inside = edge + (thick < 0.36f ? thick / 2 : 0.28f);
        var stand = feet + forward * inside;
        if (Under(feet, stand, top + 0.45f) is not { } floor || floor < top - 0.35f) return null;
        if (Under(feet, stand + forward * 0.2f, floor + 1) is { } on && on > floor + 0.17f) return null;
        if (Ray(stand + new Vector3(0, floor + 0.1f, 0), Vector3.UnitY, 1.55f) is not null) return null;
        return new(false, edge, thick, top, inside, floor, Climbing.Near + 0.7f * (edge - wall));
    }

    /// <summary>A wall of rock to climb along: steep ground, with or without boulders on it.</summary>
    public bool FindWall(Vector3 feet, Vector3 forward)
    {
        // The rock itself must be too steep to walk on, not just the ground somewhere behind it.
        if (Ray(feet + new Vector3(0, 0.45f, 0), forward, 1.0f) is not { } far) return false;
        if (Ray(feet + new Vector3(0, 1.45f, 0), forward, 2.4f) is { } high && MathF.Atan2(1, MathF.Max(high - far, 0)) < Steepest) return false;
        for (float ahead = 0.1f; ahead < 1; ahead += 0.3f)
            if (Steep(feet + forward * (far + ahead))) return true;
        return false;
    }

    private bool Steep(Vector3 at) => terrain.Normal(at.X, at.Z).Y < MathF.Cos(Steepest);

    public void Dispose() => solid.Dispose();
}
