using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>A sort of fish. Length is of the model in meters.</summary>
public sealed record FishKind(string Model, Coat Coat, float Length, float Cruise, float Least, float Low);

/// <summary>
/// One fish. It swims as small fish do: a few beats of the tail, then it glides. At the start of each burst it looks where
/// the others are, where the shore is and what frightens it, and picks its next direction.
/// </summary>
public sealed class Fish(FishKind kind, Vector3 position, float facing, float own, float size, Shoal shoal, Random random) : Creature(position, facing, own)
{
    private const float FearNear = 1.7f, Drag = 1.5f;

    private float wanted = facing, burst, rest = 0.2f + own, pushed, below = 0.25f + own * 0.35f, fear, rising = 20 + own * 60, turning;
    private float phase = own, beat, paddle = 1, bend, phaseBefore, beatBefore, bendBefore, paddlePhase = own;

    public FishKind Kind => kind;
    public float Size => size;
    public float Length => kind.Length * size;
    public float Speed { get; private set; }
    /// <summary>Up is positive, in radians.</summary>
    public float Pitch { get; private set; }
    public bool Frightened => fear > 0;
    /// <summary>In cold water fish are slow, and stay close to the bed. 0 to 1.</summary>
    private float cold;
    internal Shoal Shoal => shoal;

    public FishMotion MotionAt(float between) => new(float.Lerp(phaseBefore, phase, between), float.Lerp(beatBefore, beat, between), float.Lerp(bendBefore, bend, between), paddle, paddlePhase + between * Physics.Step * 2);

    /// <summary>How much room a fish has at a place, from the lowest it can swim to the highest, or null where it cannot be.</summary>
    internal static (float Low, float High)? Room(Terrain terrain, float x, float z, FishKind kind, float size)
    {
        if (terrain.WaterAt(x, z) is not { } water || water.Flow.LengthSquared() > 0.3f * 0.3f) return null;
        float ground = terrain.Height(x, z), low = ground + 0.03f + kind.Low * size, high = water.Level - 0.025f - kind.Low * size;
        return water.Level - ground < kind.Least * (0.5f + 0.5f * size) || high < low ? null : (low, high);
    }

    /// <summary>Lives for one step. Returns true when it touches the surface.</summary>
    internal bool Advance(GameWorld world, IReadOnlyList<Fish> all)
    {
        const float dt = Physics.Step;
        Remember();
        (phaseBefore, beatBefore, bendBefore) = (phase, beat, bend);
        fear = MathF.Max(fear - dt, 0);
        cold = Terrain.Smooth(11, 2, world.Climate.Mildness);
        var threat = Threat(world);
        // A fright: the body bends into a C and shoots away within a tenth of a second.
        if (threat is { } from && fear < 0.6f)
        {
            wanted = Clear(world, Towards(Position - from) + (random.NextSingle() - 0.5f) * 1.2f, 1.2f);
            (fear, burst, rest) = (1.5f + random.NextSingle(), 0.45f, 0);
            pushed = Length * 14 * (1 - 0.6f * cold);
        }
        else if (burst <= 0 && (rest -= dt) <= 0) Decide(world, all);

        // Pushing is stronger than the water that holds it back; gliding, only the water is left.
        float target = burst > 0 ? pushed : 0;
        Speed += (target - Speed) * (1 - MathF.Exp(-dt * (burst > 0 ? 9 : Drag)));
        burst -= dt;
        float turn = Turn(Facing, wanted), quick = fear > 0 ? 16 : burst > 0 ? 5.5f : 1.6f;
        turning = Math.Clamp(turn * quick, fear > 0 ? -14 : -4.5f, fear > 0 ? 14 : 4.5f);
        Facing += turning * dt;
        bend += (Math.Clamp(turning * 0.28f, -1.6f, 1.6f) - bend) * (1 - MathF.Exp(-dt * 14));

        bool touched = Move(world, dt);
        float beating = burst > 0 ? MathF.Min(0.55f + Speed / Length * 0.12f, 1.5f) : 0.06f;
        beat += (beating - beat) * (1 - MathF.Exp(-dt * (beating > beat ? 14 : 5)));
        phase += FishSwim.BeatsAt(MathF.Max(Speed, burst > 0 ? pushed * 0.8f : 0), Length) * dt * (0.25f + 0.75f * MathF.Min(beat * 2, 1));
        paddle += ((Speed < Length * 0.9f ? 1 : 0) - paddle) * (1 - MathF.Exp(-dt * 6));
        paddlePhase += dt * 2;
        return touched;
    }

    /// <summary>Whoever wades or swims close by, or null.</summary>
    private Vector3? Threat(GameWorld world)
    {
        var player = world.Player;
        float near = FearNear + 0.35f * MathF.Min((player.Velocity with { Y = 0 }).Length(), 3);
        if (player.Depth > 0.05f && new Vector2(player.Position.X - Position.X, player.Position.Z - Position.Z).Length() < near) return player.Position;
        foreach (var body in world.Physics.Loose)
            if (body.InWater && body.Velocity.Length() > 1.2f && Vector3.DistanceSquared(body.Center, Position) < 1.5f * 1.5f) return body.Center;
        return null;
    }

    /// <summary>The next burst: where to, how hard, how long, and the pause after it.</summary>
    private void Decide(GameWorld world, IReadOnlyList<Fish> all)
    {
        var way = Vector3.Zero;
        // Too close: away. A little further: the same way. Far: closer again. All counted in body lengths.
        foreach (var other in all)
        {
            if (other == this || other.Shoal != shoal) continue;
            var to = (other.Position - Position) with { Y = (other.Position.Y - Position.Y) * 0.5f };
            float far = to.Length() / Length;
            if (far is < 0.01f or > 16) continue;
            to /= far * Length;
            way += far < 1.1f ? to * -1.6f * (1.1f - far) : far < 3.5f ? Way(other.Facing) * 0.42f : to * 0.30f;
            if (other.Frightened && !Frightened) (fear, way) = (0.7f, way + Way(other.Facing) * 3); // fright spreads
        }
        var home = (shoal.Goal - Position) with { Y = 0 };
        way += Way(Facing) * 0.8f + home / MathF.Max(home.Length(), 1) * 0.9f;
        wanted = Clear(world, Towards(way) + (random.NextSingle() - 0.5f) * 0.9f, fear > 0 ? 1.1f : 0.6f);

        float mood = fear > 0 ? 2.6f : random.NextSingle() is var r && r < 0.12f ? 2.1f : 0.55f + 0.75f * r;
        pushed = kind.Cruise * Length * mood * (1 + MathF.Min(home.Length() / 14, 0.6f)) * (1 - (fear > 0 ? 0.5f : 0.72f) * cold);
        burst = 0.22f + 0.30f * random.NextSingle();
        rest = fear > 0 ? 0.05f : random.NextSingle() is var p && p < 0.16f ? 1.4f + 2.4f * random.NextSingle() : 0.25f + 0.8f * p;
        if (fear <= 0) rest *= 1 + 3 * cold;
        if (random.NextSingle() < 0.10f) below = 0.10f + 0.65f * random.NextSingle() * random.NextSingle();
    }

    /// <summary>Turns a direction away from the shore, shallow water and everything solid.</summary>
    private float Clear(GameWorld world, float towards, float reach)
    {
        ReadOnlySpan<float> turns = [0, 0.4f, -0.4f, 0.8f, -0.8f, 1.3f, -1.3f, 2, -2, MathF.PI];
        float best = towards, most = -1;
        float hand = random.NextSingle() < 0.5f ? 1 : -1;
        foreach (float t in turns)
        {
            var way = Way(towards + t * hand);
            float free = 0;
            for (int i = 1; i <= 4; i++, free++)
                if (Room(world.Terrain, Position.X + way.X * reach * i * 0.4f, Position.Z + way.Z * reach * i * 0.4f, kind, size) is null) break;
            if (free > 0 && world.Player.Feeler.Ray(Position, way, reach * 1.6f + Length / 2) is { } wall) free = MathF.Min(free, MathF.Max(wall - Length / 2, 0) / (reach * 0.4f));
            if (free >= 4) return towards + t * hand;
            if (free > most) (most, best) = (free, towards + t * hand);
        }
        return best;
    }

    private bool Move(GameWorld world, float dt)
    {
        var ahead = Position + Way(Facing) * Speed * dt * MathF.Cos(Pitch);
        if (world.Terrain.WaterAt(Position.X, Position.Z) is { } here) ahead += new Vector3(here.Flow.X, 0, here.Flow.Y) * dt * 0.5f;
        if (Room(world.Terrain, ahead.X, ahead.Z, kind, size) is not { } room)
        {
            // Here the water ends: brake, and turn back to where the others are.
            Speed *= 0.8f;
            if (Room(world.Terrain, Position.X, Position.Z, kind, size) is null) ahead = Position + Vector3.Normalize((shoal.Goal - Position) with { Y = 0 } + new Vector3(0.001f, 0, 0)) * 0.3f * dt;
            else ahead = Position;
            if (burst <= 0) (wanted, burst, pushed) = (Clear(world, Facing + 2.4f, 0.5f), 0.25f, Length * 1.5f);
            room = Room(world.Terrain, ahead.X, ahead.Z, kind, size) ?? (Position.Y, Position.Y);
        }
        // Now and then it takes something from the surface, most of all when the light is low.
        bool dim = world.Hour is > 4.5f and < 8 or > 18 and < 22;
        rising = cold > 0.4f ? 20 + 40 * Own : rising - (fear > 0 ? 0 : dt * (dim ? 2.5f : 1) * (1 - cold));
        // In muddy water they stay close to the light.
        float mud = world.Map.MudAt(Position.X, Position.Z);
        float deep = rising < 1.2f ? room.High + 0.02f : fear > 0 ? float.Lerp(room.Low, room.High, 0.3f + 0.4f * mud) : MathF.Max(room.High - below * (1 - 0.8f * mud), MathF.Min(room.Low + 0.04f, room.High));
        deep = MathF.Min(float.Lerp(deep, room.Low + 0.05f + below * 0.25f, cold), room.High - Ice.Thickness(world.Climate, room.High - room.Low + 0.1f, 0));
        bool touched = rising < 0;
        if (touched) rising = 25 + 70 * random.NextSingle();
        float climb = Math.Clamp((deep - Position.Y) * 1.6f, -0.35f, 0.35f) * (0.25f + MathF.Min(Speed / Length, 1.5f));
        ahead.Y = Math.Clamp(Position.Y + climb * dt, MathF.Min(room.Low, room.High), room.High + (rising < 1.2f ? 0.02f : 0));
        Position = ahead;
        Pitch += (Math.Clamp(MathF.Atan2(climb, MathF.Max(Speed, Length)), -0.5f, 0.5f) - Pitch) * (1 - MathF.Exp(-dt * 5));
        return touched;
    }
}

/// <summary>Fish that stay together, and the place they swim to next.</summary>
public sealed class Shoal(FishKind kind, Vector3 goal, Random random)
{
    private readonly Vector3 home = goal;
    private float until;

    public Vector3 Goal { get; private set; } = goal;

    internal void Advance(Terrain terrain)
    {
        if ((until -= Physics.Step) > 0) return;
        until = 7 + 16 * random.NextSingle();
        // Somewhere around home where the water is deep enough.
        for (int i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            float far = 11 * MathF.Sqrt(random.NextSingle());
            var at = home + new Vector3(sin * far, 0, cos * far);
            if (Fish.Room(terrain, at.X, at.Z, kind, 1) is null) continue;
            Goal = at;
            return;
        }
    }
}
