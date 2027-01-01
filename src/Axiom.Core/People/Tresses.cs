using System.Numerics;

namespace Axiom.Core.People;

/// <summary>
/// Long hair swings: a weight on a damped spring that is fixed to the back of the head. When the head starts, turns or
/// stops, the weight comes later, and wind and gravity pull at it. The vertex shader bends the hair by where it is.
/// </summary>
public sealed class Tresses
{
    private const float Stiff = 62, Damping = 6.2f, Most = 0.19f;
    private Vector3 rest, at, speed;
    private bool begun;

    /// <summary>How far the tips are from where they would hang, seen from the body.</summary>
    public Vector3 Away { get; private set; }

    /// <summary>Head is the place of the back of the head in the world, and air how the air moves there, in m/s. Hanging says how far the head is from upright: the tips stay below it.</summary>
    public void Advance(Vector3 head, Vector3 hanging, Vector3 air, float facing, float seconds)
    {
        // Somebody who appears somewhere else does not pull the hair along.
        if (!begun || Vector3.DistanceSquared(head, rest) > 1) (begun, at, speed, rest) = (true, head, default, head);
        if (seconds > 0)
        {
            int steps = Math.Clamp((int)MathF.Ceiling(seconds * 240), 1, 24);
            float dt = MathF.Min(seconds, 0.1f) / steps;
            var from = rest;
            for (int i = 1; i <= steps; i++)
            {
                var root = Vector3.Lerp(from, head, (float)i / steps);
                // Air drags by the square of its speed along the hair. Walking makes wind of its own, and most of that is in the lee of the head.
                var flow = air - speed * 0.35f;
                speed += ((root - at) * Stiff - (speed - (head - from) / MathF.Max(seconds, 1e-4f)) * Damping + flow * flow.Length() * 0.21f) * dt;
                at += speed * dt;
                var off = at - root;
                if (off.Length() > Most) (at, speed) = (root + off * (Most / off.Length()), speed * 0.9f);
            }
            rest = head;
        }
        var away = Vector3.Transform(at - head, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -facing)) + hanging;
        Away = away.Length() > Most * 1.3f ? away * (Most * 1.3f / away.Length()) : away;
    }
}
