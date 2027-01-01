using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>A person on two legs. Position is between the feet.</summary>
public sealed class Walker : IDisposable
{
    public const float Height = 1.7f;
    private const float Radius = 0.28f, JumpSpeed = 5.2f, Acceleration = 9, Push = 9, Brake = 14;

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
    private readonly Feeler feeler;
    internal Feeler Feeler => feeler;
    private readonly Climber climber;
    private Manner manner = Manner.Calm;
    private int gather, asked;
    private Vector3 before;
    private float facingBefore, strideBefore;

    public Vector3 Position => body.Position;
    public Vector3 Velocity => body.LinearVelocity;
    /// <summary>How fast the body really moved over the ground in the last step. It is 0 in front of a wall.</summary>
    public float Speed { get; private set; }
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

    /// <summary>How this person feels, which shows in the walk.</summary>
    public Mood Mood { get; set; }
    /// <summary>The mood as it shows now. It changes slowly, and whoever is out of breath looks tired.</summary>
    public Manner Manner { get; private set; } = Manner.Calm;
    /// <summary>0 is rested and 1 out of breath.</summary>
    public float Effort { get; private set; }
    /// <summary>1 while the knees bend for a jump.</summary>
    public float Crouch => gather > 0 ? 1 : 0;
    /// <summary>What the body climbs right now.</summary>
    public Climb? Climbing => climber.Now;
    /// <summary>What could be climbed from here, or null.</summary>
    public ClimbKind? Ahead { get; private set; }

    internal Walker(Physics physics, Vector3 position, Terrain terrain)
    {
        this.physics = physics;
        feeler = new(physics, terrain);
        climber = new(feeler);
        var shape = new CapsuleShape(Height / 2 - Radius, Radius);
        body = new(new CharacterVirtualSettings
        {
            Shape = shape,
            ShapeOffset = new(0, Height / 2, 0),
            Mass = 75,
            MaxStrength = 260,
            MaxSlopeAngle = 48 * MathF.PI / 180,
            SupportingVolume = new(Vector3.UnitY, -0.2f),
        }, position, Quaternion.Identity, 0, physics.System);
        GC.KeepAlive(shape);
        before = position;
    }

    public Vector3 PositionAt(float between) => Vector3.Lerp(before, Position, between);
    public float FacingAt(float between) => facingBefore + Turn(facingBefore, Facing) * between;
    public float StrideAt(float between) => float.Lerp(strideBefore, Stride, between);

    /// <summary>1 on the ground, and less on ice: there one needs longer to start and to stop.</summary>
    internal float Grip { get; set; } = 1;

    /// <summary>Moves one step. Wish is the wanted velocity over the ground in m/s.</summary>
    internal void Advance(Vector3 wish, bool jump, WaterSpot? water = null, bool handsFree = true)
    {
        Feel(wish);
        float depthBefore = Depth;
        Depth = MathF.Max((water?.Level ?? float.MinValue) - Position.Y, 0);
        Swimming = Depth > (Swimming ? SwimDepth - 0.17f : SwimDepth);
        // Wading is slow, and swimming is slower.
        var current = water is { } w ? new Vector3(w.Flow.X, 0, w.Flow.Y) * Terrain.Smooth(0.1f, 0.7f, Depth) : Vector3.Zero;
        wish *= Manner.Pace * (Swimming ? 0.5f : 1 - 0.5f * Terrain.Smooth(0.2f, 1.2f, Depth));

        (before, facingBefore, strideBefore) = (Position, Facing, Stride);
        if (Climb(wish, ref jump, handsFree)) return;
        // Stairs are taken step by step.
        var stairs = OnGround ? On(Stairs, Position, wish.LengthSquared() > 0.01f ? MathF.Atan2(wish.X, wish.Z) : Facing) : null;
        if (OnGround && wish.Length() is > 0.01f and var pace)
        {
            // Pushed against a slope, a body keeps only the part of its speed that goes along it.
            if (stairs is { Along: > 0 } way) wish *= Stepping.Speed(pace) / pace * (way.Toward > 0 ? 1 + way.Rise * way.Rise / (way.Run * way.Run) : 1);
            wish = Stairs.Select(one => one.Lead(Position, wish)).FirstOrDefault(led => led is not null) ?? wish;
        }
        // Knees bend before a jump, longer from a stand than from a run. A little too early counts too.
        asked = jump && !Swimming ? 8 : asked - 1;
        if (OnGround && gather == 0 && asked > 0) (gather, asked) = (Pace() > 2.6f ? 4 : 8, 0);
        if (!Swimming) jump = gather > 0 && --gather == 0;
        bool grounded = OnGround;
        var velocity = body.LinearVelocity;
        var flat = velocity with { Y = 0 };
        // Full control on the ground, a little in the air. Nobody runs at full speed after one step.
        float reach = Acceleration * Grip * Physics.Step * (Swimming ? 0.2f : grounded ? 1 : 0.15f);
        var change = (wish + current - flat) * MathF.Min(reach, 1);
        float most = (wish.LengthSquared() > flat.LengthSquared() ? Push : Brake) * Grip * Physics.Step;
        flat += change.Length() > most ? change * (most / change.Length()) : change;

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
            Facing += Math.Clamp(turn * 11, -10, 10) * Physics.Step;
        }

        var moved = (Position - before) with { Y = 0 };
        float speed = moved.Length() / Physics.Step;
        Speed = speed;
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
        Stride += moved.Length() / (stairs is { } flight ? Stepping.StrideLength(flight.Run, speed) : Gait.StrideLength(speed, Manner));
        if (stairs is { } below) Stride += Math.Clamp(Stepping.Off(Stride, below, speed), -0.02f, 0.02f);
        Footfall = MathF.Floor(Stride * 2) > MathF.Floor(half);
    }

    internal IReadOnlyList<Ladder> Ladders { set => climber.Ladders = value; }
    internal IReadOnlyList<Stairs> Stairs { get; set; } = [];
    /// <summary>The stairs that somebody stands on, or null.</summary>
    internal static Flight? On(IReadOnlyList<Stairs> stairs, Vector3 feet, float facing)
    {
        foreach (var one in stairs)
            if (one.Seen(feet, facing) is { } seen) return seen;
        return null;
    }

    /// <summary>Something heavy pushes the body away a little.</summary>
    internal void Shove(Vector3 by) => body.Position += by;

    internal void MoveTo(Vector3 position)
    {
        body.Position = before = position;
        (Depth, Swimming) = (0, false);
        body.LinearVelocity = Vector3.Zero;
        climber.Stop();
        (gather, asked, Effort) = (0, 0, 0);
    }

    /// <summary>Running and climbing cost breath, and moods change in about a second.</summary>
    private void Feel(Vector3 wish)
    {
        float speed = (Velocity with { Y = 0 }).Length();
        float work = climber.Now is not null ? 0.09f : speed > 4 && !Swimming ? 0.05f : Swimming ? 0.02f : speed > 0.5f ? -0.05f : -0.10f;
        Effort = Math.Clamp(Effort + work * Physics.Step, 0, 1);
        manner = Manner.Mix(manner, Manner.Of(Mood), manner == Manner.Of(Mood) ? 1 : 0.05f);
        Manner = Manner.Mix(manner, Manner.Of(Mood.Tired), 0.45f * Terrain.Smooth(0.45f, 1, Effort) * (1 - Gait.Running(speed)));
    }

    /// <summary>Climbs one step. Returns false when there is nothing to climb.</summary>
    private bool Climb(Vector3 wish, ref bool jump, bool handsFree)
    {
        float speed = Pace();
        if (climber.Now is null)
        {
            var ahead = wish.LengthSquared() > 0.01f ? Vector3.Normalize(wish) : Forward;
            bool ready = handsFree && gather == 0 && (OnGround || Swimming || jump);
            if (ready && OnGround && climber.TakeLadder(Position, wish)) jump = false;
            else
            {
                Ahead = ready ? climber.Look(Position, ahead, speed) : null;
                if (!jump || !ready || Ahead is null || !climber.TryStart(Position, ahead, speed)) return false;
                jump = false;
            }
        }
        (Ahead, Footfall, Landing, Splash, Swimming) = (null, false, 0, 0, false);
        float facing = Facing;
        // Whoever jumps over something at a run keeps running.
        Speed = climber.Now is { Kind: ClimbKind.Over } ? Climber.Kept * climber.Pace : climber.Now is { Kind: ClimbKind.Ladder, Time: > 0 } ? Ladder.Speed : 0;
        if (climber.Now?.Kind == ClimbKind.Ladder) Stride += Speed * Physics.Step / Gait.StrideLength(Ladder.Speed, Manner);
        body.Position = climber.Advance(Position, wish, jump, ref facing);
        Facing = facing;
        Footfall = climber.Grip;
        body.LinearVelocity = climber.Now is null ? climber.After : Vector3.Zero;
        return true;
    }

    private float Pace() => (body.LinearVelocity with { Y = 0 }).Length();

    internal void Face(float direction)
    {
        Facing += Math.Clamp(Turn(Facing, direction), -8 * Physics.Step, 8 * Physics.Step);
    }

    /// <summary>The shortest way to turn from one angle to another.</summary>
    internal static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    public void Dispose()
    {
        feeler.Dispose();
        body.Dispose();
    }
}
