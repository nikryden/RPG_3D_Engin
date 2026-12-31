using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>A place where something pushed the water aside: it stays behind there, and its ring grows with its age in seconds.</summary>
public readonly record struct Ripple(Vector3 Position, float Strength, float Age);

/// <summary>
/// The waves behind everything that moves through water. A swimmer leaves small rings behind; as they grow they add up
/// to a wake in the shape of a V, just as in real water.
/// </summary>
public sealed class Wake
{
    /// <summary>The most ripples at a time, and how long one lasts in seconds.</summary>
    public const int Most = 48;
    public const float Life = 3.6f;

    private readonly List<Ripple> ripples = [];
    private readonly Dictionary<object, (Vector3 At, float Time)> last = [];

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<Ripple> Ripples => ripples;

    /// <summary>How high the rings lift what floats here, in meters. The same rings are drawn in water.hlsl.</summary>
    public float LiftAt(float x, float z)
    {
        float sum = 0;
        foreach (var r in ripples)
        {
            float away = new Vector2(x - r.Position.X, z - r.Position.Z).Length(), wide = 0.10f + 0.17f * r.Age, off = away - 0.12f - 0.85f * r.Age, left = MathF.Max(1 - r.Age / Life, 0);
            if (away < 4.5f) sum += MathF.Exp(-off * off / (2 * wide * wide)) * r.Strength * left * left * MathF.Sin(off * MathF.Tau / (0.34f + 0.20f * r.Age)) / (0.7f + away * 0.5f);
        }
        return 0.018f * Math.Clamp(sum, -1, 1);
    }

    internal void Clear()
    {
        ripples.Clear();
        last.Clear();
    }

    /// <summary>Tells that something is at the surface here. Speed is compared to the water around it.</summary>
    internal void Stir(object who, Vector3 at, float speed, float size, float time)
    {
        if (last.TryGetValue(who, out var before) && time - before.Time < (Vector3.Distance(at, before.At) > 0.30f ? 0.05f : 0.75f)) return;
        last[who] = (at, time);
        ripples.Add(new(at, Math.Clamp((0.12f + 0.55f * speed) * size, 0.05f, 1), 0));
        if (ripples.Count > Most) ripples.RemoveAt(0);
    }

    /// <summary>Ripples get older, and drift along with the current.</summary>
    internal void Advance(Terrain terrain)
    {
        for (int i = ripples.Count - 1; i >= 0; i--)
        {
            var r = ripples[i] with { Age = ripples[i].Age + Physics.Step };
            var flow = terrain.WaterAt(r.Position.X, r.Position.Z) is { } water && MathF.Abs(water.Level - r.Position.Y) < 0.5f ? water.Flow : default;
            if (r.Age > Life) ripples.RemoveAt(i);
            else ripples[i] = r with { Position = r.Position + new Vector3(flow.X, 0, flow.Y) * Physics.Step };
        }
    }
}
