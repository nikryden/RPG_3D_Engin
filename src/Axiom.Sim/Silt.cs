using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>Mud that was stirred up from the bed. The position is at the surface above it, the age is in seconds.</summary>
public readonly record struct MudCloud(Vector3 Position, float Strength, float Age);

/// <summary>Clouds of mud around the feet of whoever wades. They grow, drift with the current and slowly settle again.</summary>
public sealed class Silt
{
    /// <summary>The most clouds at a time, and how long one lasts in seconds.</summary>
    public const int Most = 24;
    public const float Life = 14;

    private readonly List<MudCloud> clouds = [];

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<MudCloud> Clouds => clouds;

    internal void Clear() => clouds.Clear();

    /// <summary>A foot comes down on the bed. In deep water little of the mud gets up to where it can be seen.</summary>
    internal void Puff(Vector2 at, Terrain terrain, float strength)
    {
        if (terrain.WaterAt(at.X, at.Y) is not { } water) return;
        float depth = water.Level - terrain.Height(at.X, at.Y);
        if (depth < 0.03f) return;
        clouds.Add(new(new(at.X, water.Level, at.Y), Math.Clamp(strength, 0, 1) * Math.Clamp(1.4f - depth * 0.6f, 0.25f, 1), 0));
        if (clouds.Count > Most) clouds.RemoveAt(0);
    }

    internal void Advance(Terrain terrain)
    {
        for (int i = clouds.Count - 1; i >= 0; i--)
        {
            var c = clouds[i] with { Age = clouds[i].Age + Physics.Step };
            var flow = terrain.WaterAt(c.Position.X, c.Position.Z) is { } water && MathF.Abs(water.Level - c.Position.Y) < 0.5f ? water.Flow : default;
            if (c.Age > Life) clouds.RemoveAt(i);
            else clouds[i] = c with { Position = c.Position + new Vector3(flow.X, 0, flow.Y) * 0.7f * Physics.Step }; // slower near the bed
        }
    }
}
