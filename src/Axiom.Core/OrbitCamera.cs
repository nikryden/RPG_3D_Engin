using System.Numerics;

namespace Axiom.Core;

/// <summary>A camera that circles a target. Angles are in radians.</summary>
public sealed class OrbitCamera
{
    public Vector3 Target { get; set; }
    public float Yaw { get; set; } = 0.6f;
    public float Pitch { get => field; set => field = Math.Clamp(value, -1.5f, 1.5f); } = 0.35f;
    public float Distance { get => field; set => field = Math.Clamp(value, 0.05f, 500); } = 3;
    public float FieldOfView { get; init; } = 40 * MathF.PI / 180;

    public Vector3 Position => Target + Distance * new Vector3(
        MathF.Cos(Pitch) * MathF.Sin(Yaw), MathF.Sin(Pitch), MathF.Cos(Pitch) * MathF.Cos(Yaw));

    public Matrix4x4 ViewProjection(float aspect) =>
        Matrix4x4.CreateLookAt(Position, Target, Vector3.UnitY)
        * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, Distance * 0.02f, MathF.Max(Distance * 50, MinimumRange));

    /// <summary>See at least this far, in meters.</summary>
    public float MinimumRange { get; init; }

    /// <summary>Directions to the right edge, top edge and middle of the picture.</summary>
    public (Vector3 Right, Vector3 Up, Vector3 Forward) Rays(float aspect)
    {
        var forward = Vector3.Normalize(Target - Position);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        float slope = MathF.Tan(FieldOfView / 2);
        return (right * slope * aspect, Vector3.Cross(right, forward) * slope, forward);
    }

    /// <summary>The direction seen at a point of the picture. (0, 0) is the top left corner and (1, 1) the bottom right.</summary>
    public Vector3 RayAt(Vector2 point, float aspect)
    {
        var (right, up, forward) = Rays(aspect);
        return Vector3.Normalize(forward + right * (point.X * 2 - 1) + up * (1 - point.Y * 2));
    }

    /// <summary>Where a place in the world appears in the picture, or null when it is behind the camera.</summary>
    public Vector2? Project(Vector3 place, float aspect)
    {
        var clip = Vector4.Transform(new Vector4(place, 1), ViewProjection(aspect));
        return clip.W > 0.01f ? new(clip.X / clip.W * 0.5f + 0.5f, 0.5f - clip.Y / clip.W * 0.5f) : null;
    }

    /// <summary>Aims at the box and moves just close enough to keep all of it in view from this angle.</summary>
    public void Frame(Bounds bounds, float aspect)
    {
        Target = bounds.Center;
        var back = Vector3.Normalize(Position - Target);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        var up = Vector3.Cross(back, right);
        float slope = MathF.Tan(FieldOfView / 2);
        float needed = 0;
        for (int i = 0; i < 8; i++)
        {
            var corner = bounds.Size * new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f);
            float across = MathF.Abs(Vector3.Dot(corner, right)) / (slope * aspect);
            float along = MathF.Abs(Vector3.Dot(corner, up)) / slope;
            needed = MathF.Max(needed, Vector3.Dot(corner, back) + MathF.Max(across, along));
        }
        Distance = needed * 1.04f;
    }
}
