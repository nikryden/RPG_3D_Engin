using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>What water does to loose things: it lifts, slows and carries them.</summary>
internal static class Floating
{
    /// <summary>How far from the player waves keep things moving. Further away they may fall asleep.</summary>
    private const float Lively = 70;

    /// <summary>The surface at a place, waves included, or null where it is dry.</summary>
    public static WaterSpot? Surface(Terrain terrain, float x, float z, float time, float wind)
    {
        if (terrain.WaterAt(x, z) is not { } water) return null;
        float depth = water.Level - terrain.Height(x, z);
        return depth <= 0 ? null : water with { Level = water.Level + Swell.Height(x, z, depth, time, wind) };
    }

    /// <summary>The same, but null also where ice carries whoever is above it.</summary>
    public static WaterSpot? Open(GameWorld world, float x, float z) =>
        Ice.Carries(world.Climate, world.Terrain, x, z) is null ? Surface(world.Terrain, x, z, world.Time, world.Wind) : null;

    /// <summary>Pushes one thing for one step. Returns the speed at which it hit the water, or 0.</summary>
    public static float Push(LooseBody body, Terrain terrain, Vector3 player, float time, float wind)
    {
        var center = body.Center;
        if (Surface(terrain, center.X, center.Z, time, wind) is not { } water || center.Y - body.Radius > water.Level)
        {
            body.InWater = false;
            return 0;
        }
        if (!body.Awake && (body.Model.Density >= 1000 || Vector3.DistanceSquared(center, player) > Lively * Lively)) return 0;

        // Light things ride on the slope of the waves.
        const float d = 0.4f;
        float Level(float dx, float dz) => Surface(terrain, center.X + dx, center.Z + dz, time, wind)?.Level ?? water.Level;
        var up = Vector3.Normalize(new(Level(-d, 0) - Level(d, 0), 2 * d, Level(0, -d) - Level(0, d)));
        bool inside = body.Push(water, up);
        float hit = inside && !body.InWater ? MathF.Max(-body.Velocity.Y, 0) : 0;
        body.InWater = inside;
        return hit;
    }
}
