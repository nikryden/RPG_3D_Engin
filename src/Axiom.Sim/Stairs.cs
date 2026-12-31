using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.Sdf;

namespace Axiom.Sim;

/// <summary>Stairs in the world. Bodies glide over a slope, but feet stand on steps.</summary>
internal readonly record struct Stairs(Vector3 Foot, Vector3 Top, float Width)
{
    private Vector3 Ahead => Vector3.Normalize((Top - Foot) with { Y = 0 });
    private float Length => ((Top - Foot) with { Y = 0 }).Length();
    private int Count => Rise.Steps(Top.Y - Foot.Y);

    /// <summary>The stairs that somebody is on, or is about to step on.</summary>
    public Flight? Seen(Vector3 feet, float facing)
    {
        var from = feet - Foot;
        float along = Vector3.Dot(from, Ahead), aside = MathF.Abs(Vector3.Dot(from, new(Ahead.Z, 0, -Ahead.X))), toward = MathF.Sin(facing) * Ahead.X + MathF.Cos(facing) * Ahead.Z;
        if (aside > Width / 2 + 0.1f || along < -0.25f || along > Length + 0.10f || MathF.Abs(toward) < 0.7f) return null;
        float slope = Math.Clamp(along / Length, 0, 1) * (Top.Y - Foot.Y);
        if (MathF.Abs(from.Y - slope) > 0.35f) return null;
        return new(along, MathF.Sign(toward), Length / Count, (Top.Y - Foot.Y) / Count, Count, -from.Y);
    }

    /// <summary>
    /// Whoever goes up or down close to a railing or a wall is led to the middle, instead of getting caught at the first
    /// post. Returns the way to go instead of the wanted one, or null when these are not the stairs they walk to.
    /// </summary>
    public Vector3? Lead(Vector3 feet, Vector3 wish)
    {
        var from = feet - Foot;
        var side = new Vector3(Ahead.Z, 0, -Ahead.X);
        float along = Vector3.Dot(from, Ahead), aside = Vector3.Dot(from, side), toward = Vector3.Dot(wish, Ahead) / MathF.Max(wish.Length(), 0.01f);
        bool below = along < Length / 2;
        if (MathF.Abs(aside) > Width / 2 + 0.30f || along < -0.55f || along > Length + 0.45f || MathF.Abs(toward) < 0.7f) return null;
        // In front of the lower end only those who go up, and behind the upper end only those who go down.
        if (along < 0 && toward < 0 || along > Length && toward > 0) return null;
        if (MathF.Abs(from.Y - Math.Clamp(along / Length, 0, 1) * (Top.Y - Foot.Y)) > (below ? 0.35f : 0.45f)) return null;
        return Ahead * Vector3.Dot(wish, Ahead) + side * Math.Clamp(-aside * 4, -1, 1);
    }

    /// <summary>How high the step at a place is, or null beside the stairs and on another floor.</summary>
    public float? Height(float x, float z, float level)
    {
        var from = new Vector3(x, level, z) - Foot;
        float along = Vector3.Dot(from, Ahead), aside = MathF.Abs(Vector3.Dot(from, new(Ahead.Z, 0, -Ahead.X)));
        if (aside > Width / 2 + 0.05f || along < 0 || along > Length || MathF.Abs(from.Y - along / Length * (Top.Y - Foot.Y)) > 0.6f) return null;
        return Foot.Y + (Top.Y - Foot.Y) / Count * MathF.Min(MathF.Floor(along / Length * Count) + 1, Count);
    }
}
