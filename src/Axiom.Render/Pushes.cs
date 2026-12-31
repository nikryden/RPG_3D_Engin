using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiom.Render;

/// <summary>Where people push plants aside. Must match the Push block in vertex.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PushUniforms
{
    private const int Most = 32;
    [InlineArray(Most)] private struct Places { private Vector4 first; }

    private Places spots, moves;

    /// <summary>The nearest ones count.</summary>
    public static PushUniforms Of(Scene scene, Vector3 eye)
    {
        var result = new PushUniforms();
        int n = 0;
        foreach (var p in scene.Pushes.OrderBy(p => Vector3.DistanceSquared(p.Place, eye)).Take(Most))
        {
            result.spots[n] = new(p.Place, p.Radius);
            result.moves[n++] = new(p.Way, p.Lean, p.Speed);
        }
        return result;
    }
}
