using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>A person on two legs. Position is between the feet.</summary>
public sealed class Walker : IDisposable
{
    public const float Height = 1.7f;
    private const float Radius = 0.28f, JumpSpeed = 5.2f, Acceleration = 9;

    /// <summary>How deep the feet are while swimming.</summary>
    private const float SwimDepth = 1.2f;

    private readonly Physics physics;
    private readonly CharacterVirtual body;
    private readonly ExtendedUpdateSettings steps = new()
    {
        StickToFloorStepDown = new(0, -0.4f, 0),
        WalkStairsStepUp = new(0, 0.35f, 0),
        WalkStairsMinStepForward = 0.02f,
        WalkStairsStepForwardTest = 0.15f,
        WalkStairsCosAngleForwardContact = MathF.Cos(75 * MathF.PI / 180),
    };
    private readonly ExtendedUpdateSettings strokes = new()
    {
        StickToFloorStepDown = Vector3.Zero,
        WalkStairsStepUp = new(0, 0.35f, 0),
        WalkStairsMinStepForward = 0.02f,
        WalkStairsStepForwardTest = 0.15f,
        WalkStairsCosAngleForwardContact = MathF.Cos(75 * MathF.PI / 180),
    };
    private Vector3 before;
    private float facingBefore, strideBefore;

    public Vector3 Position => body.Position;
    public Vector3 Velocity => body.LinearVelocity;
    /// <summary>Turn around Y in radians. 0 looks along +Z.</summary>
    public float Facing { get; private set; }
    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));
    public bool OnGround => body.GroundState == GroundState.OnGround;
    /// <summary>How deep the feet are under water, in meters. 0 on land.</summary>
    public float Depth { get; private set; }
    public bool Swimming { get; private set; }
    /// <summary>Goes up by 1 for every two steps, for moving the legs.</summary>
    public float Stride { get; private set; }
    /// <summary>True in the step where a foot lands.</summary>
    public bool Footfall { get; private set; }
    /// <summary>Downward speed at the moment of landing, else 0.</summary>
    public float Landing { get; private set; }

    /// <summary>Downward speed at the moment of falling into water, else 0.</summary>
    public float Splash { get; private set; }

    internal Walker(Physics physics, Vector3 position)
    {
        this.physics = physics;
        body = new(new CharacterVirtualSettings
        {
            Shape = new CapsuleShape(Height / 2 - Radius, Radius),
            ShapeOffset = new(0, Height / 2, 0),
            Mass = 75,
            MaxStrength = 260,
            MaxSlopeAngle = 48 * MathF.PI / 180,
            SupportingVolume = new(Vector3.UnitY, -0.2f),
        }, position, Quaternion.Identity, 0, physics.System);
        before = position;
    }

    public Vector3 PositionAt(float between) => Vector3.Lerp(before, Position, between);
    public float FacingAt(float between) => facingBefore + Turn(facingBefore, Facing) * between;
    public float StrideAt(float between) => float.Lerp(strideBefore, Stride, between);

    /// <summary>Moves one step. Wish is the wanted velocity over the ground in m/s.</summary>
    internal void Advance(Vector3 wish, bool jump, WaterSpot? water = null)
    {
        float depthBefore = Depth;
        Depth = MathF.Max((water?.Level ?? float.MinValue) - Position.Y, 0);
        Swimming = Depth > (Swimming ? SwimDepth - 0.17f : SwimDepth);
        // Wading is slow, and swimming is slower.
        var current = water is { } w ? new Vector3(w.Flow.X, 0, w.Flow.Y) * Terrain.Smooth(0.1f, 0.7f, Depth) : Vector3.Zero;
        wish *= Swimming ? 0.5f : 1 - 0.5f * Terrain.Smooth(0.2f, 1.2f, Depth);

        (before, facingBefore, strideBefore) = (Position, Facing, Stride);
        bool grounded = OnGround;
        var velocity = body.LinearVelocity;
        var flat = velocity with { Y = 0 };
        // Full control on the ground, a little in the air.
        float reach = Acceleration * Physics.Step * (Swimming ? 0.2f : grounded ? 1 : 0.15f);
        flat = Vector3.Lerp(flat, wish + current, MathF.Min(reach, 1));

        float up = velocity.Y - Physics.Gravity * Physics.Step;
        if (grounded && velocity.Y - body.GroundVelocity.Y < 0.1f)
            up = body.GroundVelocity.Y + (jump ? JumpSpeed : 0);
        if (Swimming)
            // The water carries the body at the surface, also on the waves. A kick helps to get onto a bank.
            up = jump ? 3 : float.Lerp(velocity.Y, Math.Clamp((Depth - SwimDepth) * 4, -2, 2), MathF.Min(7 * Physics.Step, 1));
        body.LinearVelocity = flat with { Y = up };
        body.ExtendedUpdate(Physics.Step, Swimming ? strokes : steps, Layers.Walker, physics.System, physics.Memory);

        Splash = depthBefore <= 0.05f && Depth > 0.05f && !grounded ? MathF.Max(-velocity.Y, 0) : 0;
        Landing = !grounded && OnGround && !Swimming ? MathF.Max(-velocity.Y, 0) : 0;
        if (wish.LengthSquared() > 0.01f)
        {
            float turn = Turn(Facing, MathF.Atan2(wish.X, wish.Z));
            Facing += Math.Clamp(turn, -10 * Physics.Step, 10 * Physics.Step);
        }

        var moved = (Position - before) with { Y = 0 };
        float speed = moved.Length() / Physics.Step;
        Footfall = false;
        if (Swimming)
        {
            // Arms and legs keep going a little when treading water.
            float stroke = Stride * 2;
            Stride += (0.35f + speed * 0.35f) * Physics.Step;
            Footfall = MathF.Floor(Stride * 2) > MathF.Floor(stroke);
            return;
        }
        if (!OnGround || speed < 0.3f) return;
        // Longer steps at higher speed, as people do.
        float half = Stride * 2;
        Stride += moved.Length() / Gait.StrideLength(speed);
        Footfall = MathF.Floor(Stride * 2) > MathF.Floor(half);
    }

    internal void MoveTo(Vector3 position)
    {
        body.Position = before = position;
        (Depth, Swimming) = (0, false);
        body.LinearVelocity = Vector3.Zero;
    }

    internal void Face(float direction)
    {
        Facing += Math.Clamp(Turn(Facing, direction), -8 * Physics.Step, 8 * Physics.Step);
    }

    /// <summary>The shortest way to turn from one angle to another.</summary>
    internal static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    public void Dispose() => body.Dispose();
}
