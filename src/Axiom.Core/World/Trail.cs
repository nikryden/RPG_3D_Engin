using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// A place where a body pushed plants aside. Way is where it went. Lean is 1 while it stands there; afterwards the
/// plants swing back like springs, so it goes below 0 and dies out.
/// </summary>
public readonly record struct Push(Vector3 Place, float Radius, Vector2 Way, float Lean, float Speed);

/// <summary>Remembers where everybody went a moment ago, for grass, crops and bushes that make way for them.</summary>
public sealed class Trail
{
    /// <summary>Plants stand up again after so many seconds.</summary>
    public const float Life = 3.2f;
    private const float Apart = 0.40f;

    private readonly List<(Vector3 Place, float Radius, Vector2 Way, float Time)> marks = [];
    private readonly Dictionary<object, (Vector3 At, float Radius, Vector2 Way, float Speed)> walkers = [];

    public void Clear()
    {
        marks.Clear();
        walkers.Clear();
    }

    /// <summary>Tells where somebody is now.</summary>
    public void Follow(object who, Vector3 at, float radius, float speed, float time)
    {
        if (!walkers.TryGetValue(who, out var last) || Vector3.Distance(last.At, at) > 3) last = (at, radius, default, 0);
        var step = new Vector2(at.X - last.At.X, at.Z - last.At.Z);
        if (step.Length() < Apart)
        {
            walkers[who] = last with { Speed = speed };
            return;
        }
        var way = Vector2.Normalize(step);
        marks.Add((last.At, radius, way, time));
        walkers[who] = (at, radius, way, speed);
    }

    /// <summary>All places that still push, the bodies themselves first.</summary>
    public List<Push> Pushes(IEnumerable<(object Who, Vector3 At)> now, float time)
    {
        marks.RemoveAll(m => time - m.Time > Life);
        var all = new List<Push>();
        foreach (var (who, at) in now)
            if (walkers.TryGetValue(who, out var w)) all.Add(new(at, w.Radius, w.Way, 1, w.Speed));
        for (int i = marks.Count - 1; i >= 0; i--)
        {
            var (place, radius, way, since) = marks[i];
            all.Add(new(place, radius, way, Lean(time - since), 0));
        }
        return all;
    }

    /// <summary>A spring that is let go: back in half a second, a little too far, and then at rest.</summary>
    public static float Lean(float age) => MathF.Exp(-age * 1.7f) * MathF.Cos(age * 4.6f) * (1 - Terrain.Smooth(Life - 0.6f, Life, age));
}
