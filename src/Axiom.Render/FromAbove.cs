using System.Numerics;
using Axiom.Core;

namespace Axiom.Render;

/// <summary>
/// A picture of the world from straight above, to know where rain and snow fall and how high the ground is there. It is
/// the fourth layer of the sun maps. Roofs hardly move, so it is only drawn again now and then.
/// </summary>
internal sealed class FromAbove
{
    /// <summary>Meters. Range must match AboveRange in common.hlsl.</summary>
    private const float Half = 20, Range = 120, Grid = 4;
    private const int Often = 20;
    public const int Layer = 3;
    private int age;

    /// <summary>Middle x and z, half the size, and the height of the upper end. A size of 0 means that there is no picture.</summary>
    public Vector4 Place { get; private set; }

    /// <summary>Says whether it has to be drawn for this frame.</summary>
    public bool Update(Scene scene, OrbitCamera camera, bool now)
    {
        var weather = scene.Weather;
        if (!scene.Sky || weather is { Wet: <= 0, Snow: <= 0, Rain: <= 0, Snowfall: <= 0 })
        {
            Place = default;
            return false;
        }
        // Mostly what the camera looks at.
        var middle = Vector3.Lerp(camera.Position, camera.Target, 0.7f) / Grid;
        var place = new Vector4(MathF.Round(middle.X) * Grid, MathF.Round(middle.Z) * Grid, Half, MathF.Round(middle.Y / 2) * 2 * Grid + 60);
        if (!now && place == Place && ++age < Often) return false;
        (Place, age) = (place, 0);
        return true;
    }

    /// <summary>X is to the right and Z is down.</summary>
    public Matrix4x4 View
    {
        get
        {
            var top = new Vector3(Place.X, Place.W, Place.Y);
            return Matrix4x4.CreateLookAt(top, top - Vector3.UnitY, -Vector3.UnitZ) * Matrix4x4.CreateOrthographic(2 * Half, 2 * Half, 0, Range);
        }
    }
}
