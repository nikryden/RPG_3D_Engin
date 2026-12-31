using System.Numerics;

namespace Axiom.Sim.Wild;

/// <summary>Anything small that lives and moves. Own is a number of its own from 0 to 1.</summary>
public abstract class Creature(Vector3 position, float facing, float own)
{
    private Vector3 before = position;
    private float facingBefore = facing;

    public Vector3 Position { get; protected set; } = position;
    public float Facing { get; protected set; } = facing;
    public float Own { get; } = own;
    public Vector3 PositionAt(float between) => Vector3.Lerp(before, Position, between);
    public float FacingAt(float between) => facingBefore + Turn(facingBefore, Facing) * between;

    protected void Remember() => (before, facingBefore) = (Position, Facing);
    protected static Vector3 Way(float facing) => new(MathF.Sin(facing), 0, MathF.Cos(facing));
    protected static float Towards(Vector3 way) => MathF.Atan2(way.X, way.Z);

    /// <summary>The shortest turn between two directions.</summary>
    public static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);
}
