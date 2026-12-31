using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>What an animal of the farm is up to.</summary>
public enum Doing { Rest, Go, Follow, Gather, Leap, Land, Perched }

/// <summary>
/// A dog or a cat of the farm. This part moves it; what it wants is in <see cref="PetMind"/>. It walks the same ways as
/// people do, leaps in a real arc, and makes room for others.
/// </summary>
public sealed partial class Pet : Creature
{
    private const float Gravity = 9.81f, Crouching = 0.38f;

    private List<Corner> way = [];
    private int next;
    private float stride, strideBefore, pace, doing, flight = 0.4f, raised;
    private Vector3 from, to, push;
    private Paths? paths;
    private bool leavesPerch, hot;

    public string Name { get; }
    public Coat Coat { get; }
    public bool Cat => Coat is not (Coat.BrownDog or Coat.BlackDog);
    public string Model => Cat ? "beasts/cat" : "beasts/dog";
    /// <summary>The height of its hips.</summary>
    public float Height => Cat ? 0.235f : 0.46f;
    public Doing Doing { get; private set; } = Doing.Rest;
    public BeastAct Act { get; private set; } = BeastAct.Stand;
    public float ActTime { get; private set; }
    public float Speed { get; private set; }
    public float Prowl { get; private set; }
    public float Wag { get; private set; }
    public bool Sniffing { get; private set; }
    public bool Panting => !Cat && (warm > 0.5f || hot && Act is not (BeastAct.Sniff or BeastAct.Curl));
    public Vector3? LookAt { get; private set; }
    /// <summary>How far a leap is, 0 to 1, or null on the ground.</summary>
    public float? Air => Doing == Doing.Leap ? Math.Clamp(doing / flight, 0, 1) : null;
    public float StrideAt(float between) => float.Lerp(strideBefore, stride, between);
    /// <summary>True on something narrow, where only the thing itself is below the paws.</summary>
    public bool Balancing => Doing is Doing.Perched or Doing.Leap or Doing.Land || Doing == Doing.Gather && leavesPerch;

    internal Pet(string name, Animal animal, Vector3 at, float own, Random random) : base(at, animal.Turn * MathF.PI / 180, own)
    {
        (Name, Coat, home, homeTurn, this.random) = (name, animal.Coat, at, animal.Turn * MathF.PI / 180, random);
        rest = 1 + 3 * own;
    }

    /// <summary>Lives for one step.</summary>
    internal void Advance(GameWorld world, Paths ways, IReadOnlyList<Pet> others, List<SoundEvent> sounds)
    {
        const float dt = Physics.Step;
        Remember();
        (paths, strideBefore) = (ways, stride);
        ActTime += dt;
        doing += dt;
        Think(world, others, sounds, dt);
        switch (Doing)
        {
            case Doing.Go or Doing.Follow: Walk(world, others, dt); break;
            case Doing.Gather:
                Slow(dt);
                Facing += Turn(Facing, Towards(to - Position)) * (1 - MathF.Exp(-dt * 9));
                if (doing > Crouching) Throw();
                break;
            case Doing.Leap:
                float t = MathF.Min(doing, flight);
                Position = from + push * t - new Vector3(0, Gravity * t * t / 2, 0);
                if (doing < flight) break;
                (Position, Speed) = (to, 0);
                Change(Doing.Land, BeastAct.Land);
                sounds.Add(new(SoundKind.Step, Position, Cat ? 0.10f : 0.25f));
                break;
            case Doing.Land:
                if (doing < 0.16f) break;
                if (leavesPerch) { Change(Doing.Rest, BeastAct.Stand); (leavesPerch, rest) = (false, 0.3f); }
                else Settle();
                break;
            case Doing.Rest: Slow(dt); break;
        }
        if (Doing is Doing.Rest or Doing.Go or Doing.Follow)
        {
            Yield(world, others, dt);
            float ground = ways.GroundAt(Position);
            raised += Math.Clamp(ground - raised, -1.6f * dt, 1.6f * dt);
            if (MathF.Abs(ground - raised) > 0.6f) raised = ground;
            Position = Position with { Y = raised };
        }
    }

    private void Change(Doing what, BeastAct act)
    {
        (Doing, doing) = (what, 0);
        Begin(act);
    }

    private void Begin(BeastAct act)
    {
        if (Act != act) (Act, ActTime) = (act, 0);
    }

    private void Slow(float dt)
    {
        Speed = MathF.Max(Speed - 4 * dt, 0);
        Step(Speed * dt, Way(Facing));
    }

    /// <summary>Goes along the ways at a pace. Quick animals lean into curves, slow ones turn on the spot.</summary>
    private void Walk(GameWorld world, IReadOnlyList<Pet> others, float dt)
    {
        if (next >= way.Count) { Arrive(); return; }
        var gap = (way[next].At - Position) with { Y = 0 };
        bool last = next == way.Count - 1;
        if (gap.Length() < (last ? 0.10f : 0.30f)) { next++; return; }
        float off = Turn(Facing, Towards(gap)), quick = 2.6f + Speed;
        Facing += Math.Clamp(off * 6, -quick, quick) * dt;
        float wanted = (last ? MathF.Min(pace, 0.30f + gap.Length() * 1.8f) : pace) * Math.Clamp(1.3f - MathF.Abs(off) * 0.8f, 0.12f, 1);
        Speed += Math.Clamp(wanted - Speed, -6 * dt, 3.5f * dt);
        Step(MathF.Min(Speed * dt, gap.Length()), Vector3.Normalize(Vector3.Normalize(gap) * 0.5f + Way(Facing) * 0.501f));
    }

    private void Step(float far, Vector3 towards)
    {
        if (far <= 0) return;
        Position += towards * far;
        stride += far / BeastGait.StrideLength(Speed, Height, Cat ? Prowl : 0);
    }

    /// <summary>Makes room: nobody walks through an animal, and animals not through each other.</summary>
    private void Yield(GameWorld world, IReadOnlyList<Pet> others, float dt)
    {
        void From(Vector3 who, float room, float share)
        {
            var away = (Position - who) with { Y = 0 };
            float far = away.Length();
            if (far >= room || far < 1e-3f || MathF.Abs(who.Y - Position.Y) > 0.9f) return;
            var free = Position + away / far * MathF.Min((room - far) * share, 2.4f * dt);
            if (paths!.IsFree(free)) Position = free;
            // It gets up when somebody nearly steps on it.
            if (Doing == Doing.Rest && Act != BeastAct.Stand && far < room * 0.75f) (Act, ActTime, rest) = (BeastAct.Stand, 0, 0.5f);
        }
        From(world.Player.Position, 0.30f + Height * 0.75f, 1);
        foreach (var person in world.Village.People) From(person.Position, 0.28f + Height * 0.75f, 1);
        foreach (var other in others)
            if (other != this && !other.Balancing) From(other.Position, (Height + other.Height) * 0.75f, 0.5f);
    }

    /// <summary>Gets ready for a leap to a place.</summary>
    private void Gather(Vector3 at)
    {
        (from, to) = (Position, at);
        Change(Doing.Gather, BeastAct.Crouch);
    }

    private void Throw()
    {
        from = Position;
        var flat = (to - from) with { Y = 0 };
        float up = to.Y - from.Y, high = MathF.Max(up, 0) + 0.10f + 0.10f * flat.Length();
        // It flies just higher than where it goes, up and then down.
        flight = MathF.Sqrt(2 * high / Gravity) + MathF.Sqrt(2 * (high - up) / Gravity);
        push = flat / flight + new Vector3(0, MathF.Sqrt(2 * high * Gravity), 0);
        if (flat.Length() > 0.01f) Facing = Towards(flat);
        raised = to.Y;
        Change(Doing.Leap, BeastAct.Leap);
    }
}
