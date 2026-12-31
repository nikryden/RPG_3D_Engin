using System.Numerics;

namespace Axiom.Core.World;

/// <summary>The way a river takes along a line that was drawn by hand.</summary>
internal static class RiverLine
{
    /// <summary>Rounds off the line and puts its points one meter apart.</summary>
    public static Vector2[] Even(IReadOnlyList<Vector2> line, float width)
    {
        var even = new List<Vector2>();
        foreach (var p in line)
        {
            if (even.Count == 0) { even.Add(p); continue; }
            for (var from = even[^1]; Vector2.Distance(from, p) >= 1; from = even[^1]) even.Add(from + Vector2.Normalize(p - from));
        }
        int smooth = (int)Math.Clamp(width, 3, 12);
        Vector2[] path = [.. even];
        for (int i = 0; i < path.Length; i++)
        {
            int around = Math.Min(smooth, Math.Min(i, path.Length - 1 - i));
            var sum = Vector2.Zero;
            for (int k = i - around; k <= i + around; k++) sum += even[k];
            path[i] = sum / (2 * around + 1);
        }
        return path;
    }

    /// <summary>How strongly the river bends to the left (+Z over +X) at each point, about -1 to 1.</summary>
    public static float[] Bends(Vector2[] path, float width)
    {
        var bends = new float[path.Length];
        int reach = (int)MathF.Max(width * 0.8f, 3);
        for (int i = reach; i + reach < path.Length; i++)
        {
            Vector2 before = Vector2.Normalize(path[i] - path[i - reach]), after = Vector2.Normalize(path[i + reach] - path[i]);
            bends[i] = Math.Clamp((before.X * after.Y - before.Y * after.X) * 2.2f, -1, 1);
        }
        return bends;
    }
}
