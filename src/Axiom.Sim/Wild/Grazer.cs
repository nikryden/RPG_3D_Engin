using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>
/// A cow, a sheep or a pig with its young in a pasture. It grazes a few steps at a time, most in the morning and the evening, and lies down to
/// chew around noon and at night, as real ones do.
/// </summary>
public sealed class Grazer : Creature
{
    private const float Turning = 0.55f;
    private readonly Random random;
    private readonly Pasture pasture;
    private float stride, strideBefore, rest;
    private Vector3? goal;
    private float pace = 1;

    /// <summary>The sheep that a lamb follows, or the sow of a piglet.</summary>
    public Grazer? Mother { get; internal set; }
    public bool Woolly => Coat is Coat.Sheep or Coat.Lamb;
    public bool Pig => Coat is >= Coat.PinkPig and <= Coat.SaddlePiglet;
    public string Model => Coat switch { Coat.Sheep => "beasts/sheep", Coat.Lamb => "beasts/lamb", Coat.PinkPig or Coat.SaddlePig => "beasts/pig", Coat.PinkPiglet or Coat.SaddlePiglet => "beasts/piglet", _ => "beasts/cow" };
    public Coat Coat { get; }
    /// <summary>How large it is compared to how its model was made. A calf is a small cow, and a lamb has a model of its own.</summary>
    public float Size { get; }
    /// <summary>The height of its hips.</summary>
    public float Height => Tall * Size;
    /// <summary>The height of the hips as they were made.</summary>
    public float Tall => Coat switch { Coat.Sheep => 0.672f, Coat.Lamb => 0.432f, Coat.PinkPig or Coat.SaddlePig => 0.68f, Coat.PinkPiglet or Coat.SaddlePiglet => 0.245f, _ => 1.2f };
    private float Long => Height / 1.2f;
    public BeastAct Act { get; private set; } = BeastAct.Stand;
    public float ActTime { get; private set; }
    public float Speed { get; private set; }
    public bool Flies { get; private set; }
    public Vector3? LookAt { get; private set; }
    public float StrideAt(float between) => float.Lerp(strideBefore, stride, between);

    internal Grazer(Pasture pasture, Vector3 at, float facing, float own, float size, Coat coat, Random random) : base(at, facing, own)
    {
        (this.pasture, this.random, Size, Coat) = (pasture, random, size, coat);
        rest = 2 + 6 * own;
        Begin(own < 0.6f ? BeastAct.Graze : BeastAct.Lie);
        ActTime = own * 20;
    }

    internal void Advance(GameWorld world, IReadOnlyList<Grazer> others, List<SoundEvent> sounds)
    {
        const float dt = Physics.Step;
        Remember();
        strideBefore = stride;
        ActTime += dt;
        rest -= dt;
        Flies = world.Climate.Temperature > 12;
        var gap = world.Player.Position - Position;
        LookAt = gap.Length() < 7 && Act != BeastAct.Graze ? world.Player.Position + new Vector3(0, 1.5f, 0) : null;
        // The young wake up when their mother has gone.
        if (goal is null && rest > 2 && Mother is { } near && Vector3.Distance(near.Position, Position) > 5) rest = 2 * Own;
        if (goal is { } at) Walk(at, dt);
        else
        {
            Speed = MathF.Max(Speed - 0.8f * dt, 0);
            Step(Speed * dt);
            if (rest < 0) Choose(world);
        }
        foreach (var other in others)
            if (other != this) Part(other.Position, 0.95f * (Height + other.Height) / 2 + 0.25f * Long, 0.5f, dt);
        MeetPlayer(world, sounds, dt);
        if (random.NextSingle() < dt / (Pig ? 25 : 140) && world.Hour is > 5 and < 21) Call(sounds, 0.5f);
        Position = Position with { Y = world.Terrain.Height(Position.X, Position.Z) };
    }

    private Vector3 Mouth => Position + new Vector3(0, Height, 0) + Way(Facing) * 1.4f * Long;
    private void Call(List<SoundEvent> sounds, float strength) => sounds.Add(new(Pig ? SoundKind.Grunt : Woolly ? SoundKind.Bleat : SoundKind.Moo, Mouth, strength, Coat is Coat.Lamb ? 0.6f : Mother is null ? Size : 0.35f));

    /// <summary>What she does next follows from the hour, and from what she did until now.</summary>
    private void Choose(GameWorld world)
    {
        bool snow = world.Weather.Snow > 0.35f;
        float hungry = snow ? 0.10f : world.Hour switch { < 4.5f or > 21.5f => 0.05f, > 5 and < 9.5f or > 15.5f and < 20 => 0.88f, _ => 0.50f };
        float dice = random.NextSingle();
        if (Mother is { } mother)
        {
            // The young stay close to their mother. Full of milk they run and jump in the morning and the evening.
            bool plays = world.Hour is > 6 and < 11 or > 16 and < 20.5f;
            if (Vector3.Distance(mother.Position, Position) > 4.5f || dice < 0.25f)
            {
                float side = random.NextSingle() * MathF.Tau;
                goal = pasture.Keep(mother.Position + Way(side) * (Height + mother.Height) * 0.9f);
                (pace, rest) = (Vector3.Distance(goal.Value, Position) > 4 ? 2.1f : 1, 1 + 3 * random.NextSingle());
                Begin(BeastAct.Stand);
                return;
            }
            if (plays && dice < 0.55f)
            {
                goal = Near(3 + 4 * random.NextSingle(), 2.6f);
                (pace, rest) = (2.6f, 0.4f + random.NextSingle());
                Begin(BeastAct.Stand);
                return;
            }
            dice = random.NextSingle();
        }
        pace = 1;
        if (dice < hungry)
        {
            // While grazing she goes on by a step or two, with the nose in the grass.
            goal = Near((1.0f + 1.6f * random.NextSingle()) * MathF.Sqrt(Long), 0.9f);
            Begin(BeastAct.Graze);
            rest = 7 + 14 * random.NextSingle();
        }
        else if (dice < hungry + 0.14f)
        {
            goal = Near(5 + 9 * random.NextSingle(), 3);
            Begin(BeastAct.Stand);
            rest = 4 + 8 * random.NextSingle();
        }
        else
        {
            // A pig lies down in the mud when it is warm, since it cannot sweat, and sleeps flat on its side.
            if (Pig && Mother is null && world.Climate.Temperature > 17 && world.Hour is > 9 and < 19 && Vector3.Distance(pasture.Wallow, Position) > 2)
            {
                goal = pasture.Keep(pasture.Wallow + Way(random.NextSingle() * MathF.Tau) * 1.2f);
                (pace, rest) = (1.2f, 0.5f);
                Begin(BeastAct.Stand);
                return;
            }
            if (Act is not (BeastAct.Lie or BeastAct.Flop) && random.NextSingle() < 0.6f) Begin(Pig && random.NextSingle() < 0.65f ? BeastAct.Flop : BeastAct.Lie);
            rest = Act is BeastAct.Lie or BeastAct.Flop ? 50 + 90 * random.NextSingle() : 8 + 14 * random.NextSingle();
            if (Act == BeastAct.Graze) Begin(BeastAct.Stand);
        }
    }

    /// <summary>A place in the pasture some way ahead, or the best one of a few.</summary>
    private Vector3 Near(float far, float wide)
    {
        var best = pasture.Keep(Position);
        for (int i = 0; i < 5; i++)
        {
            float way = Facing + (random.NextSingle() - 0.5f) * wide * (1 + i * 0.5f);
            var at = Position + Way(way) * far;
            best = pasture.Keep(at);
            if (Vector3.Distance(best, at) < 0.1f) break;
        }
        return best;
    }

    private void Begin(BeastAct act)
    {
        if (Act != act) (Act, ActTime) = (act, 0);
    }

    private void Walk(Vector3 at, float dt)
    {
        // Getting up takes a moment.
        if (ActTime < 1.4f * Long && Act == BeastAct.Stand) return;
        var gap = (at - Position) with { Y = 0 };
        float off = Turn(Facing, Towards(gap));
        // She turns on her feet, in a curve, and never on the spot.
        if (gap.Length() < 0.35f * Long || gap.Length() < 1.3f * Long * pace && MathF.Abs(off) > 1.3f) { goal = null; return; }
        float wanted = (Act == BeastAct.Graze ? 0.34f : 0.85f * pace) * MathF.Sqrt(Long) * Math.Clamp(1.25f - MathF.Abs(off) * 0.6f, 0.35f, 1);
        Speed += Math.Clamp(wanted - Speed, -0.9f * pace / Long * dt, 0.6f * pace / Long * dt);
        Facing += Math.Clamp(off * 1.5f, -Turning * pace / Long, Turning * pace / Long) * MathF.Min(Speed / 0.3f, 1) * dt;
        Step(Speed * dt);
    }

    private void Step(float far)
    {
        if (far <= 0) return;
        Position = pasture.Keep(Position + Way(Facing) * far);
        stride += far / (BeastGait.StrideLength(Speed / Size, Tall) * Size);
    }

    /// <summary>Two bodies that are too close make room, by small steps.</summary>
    private void Part(Vector3 who, float room, float share, float dt)
    {
        var away = (Position - who) with { Y = 0 };
        float far = away.Length();
        if (far >= room || far < 1e-3f) return;
        Position = pasture.Keep(Position + away / far * MathF.Min((room - far) * share, 1.0f * dt));
    }

    /// <summary>600 kg do not give way: who walks into a cow stops, and she goes on a little later. Sheep step aside and run.</summary>
    private void MeetPlayer(GameWorld world, List<SoundEvent> sounds, float dt)
    {
        var who = world.Player.Position;
        if (MathF.Abs(who.Y - Position.Y) > 1) return;
        // Her body is a line from the rump to the breast, with flesh around it.
        var way = Way(Facing);
        float along = Math.Clamp(Vector3.Dot(who - Position, way), -0.75f * Long, 0.75f * Long);
        var out_ = (who - Position - way * along) with { Y = 0 };
        float room = 0.34f * Long + 0.30f, far = out_.Length();
        if (Woolly && far < room + 1.4f && world.Player.Velocity.Length() > 0.5f && (goal is null || pace < 2))
        {
            goal = Near(4 + 3 * random.NextSingle(), 2);
            (pace, rest) = (2.2f, 2);
            Begin(BeastAct.Stand);
            if (random.NextSingle() < 0.3f) Call(sounds, 0.5f);
        }
        if (far >= room) return;
        out_ = far > 1e-3f ? out_ / far : new(way.Z, 0, -way.X);
        world.Player.Shove(out_ * MathF.Min(room - far, 3 * dt));
        if (goal is not null || rest < 1.2f) return;
        if (random.NextSingle() < 0.4f) Call(sounds, 0.6f);
        rest = 1.2f;
    }
}

/// <summary>The fenced ground of one herd. They live while somebody is near enough to see them.</summary>
public sealed class Pasture
{
    private const float Sight = 170;
    private readonly Livestock herd;
    private readonly float sin, cos;

    public IReadOnlyList<Grazer> Animals { get; }

    internal Pasture(Livestock herd, int number, Terrain terrain)
    {
        this.herd = herd;
        (sin, cos) = MathF.SinCos(herd.Turn * MathF.PI / 180);
        var random = Chance.At(53, number, herd.Count);
        // They begin in a grid, each in its own corner of it.
        int wide = (int)MathF.Ceiling(MathF.Sqrt(herd.Count)), deep = (herd.Count + wide - 1) / wide;
        Animals = [.. Enumerable.Range(0, herd.Count).Select(i =>
        {
            float x = ((i % wide + 0.3f + 0.4f * random.NextSingle()) / wide - 0.5f) * herd.Width, z = ((i / wide + 0.3f + 0.4f * random.NextSingle()) / deep - 0.5f) * herd.Depth;
            var at = Keep(Out(x, z));
            // Every fourth cow is a calf. Lambs and piglets have models of their own.
            bool sheep = IsSmall, young = IsYoung(i);
            float own = random.NextSingle(), size = young && !sheep ? 0.62f + 0.08f * own : 0.95f + 0.09f * own;
            return new Grazer(this, at with { Y = terrain.Height(at.X, at.Z) }, random.NextSingle() * MathF.Tau, own, size, young && sheep ? herd.Coat switch { Coat.Sheep => Coat.Lamb, Coat.PinkPig => Coat.PinkPiglet, _ => Coat.SaddlePiglet } : herd.Coat, Chance.At(54, number, i));
        })];
        for (int i = 1; i < herd.Count; i++)
            if (IsYoung(i)) Animals[i].Mother = IsYoung(i - 1) && Animals[i - 1].Mother is { } mother ? mother : Animals[i - 1];
    }

    /// <summary>Where pigs roll in the mud: a corner of their pen.</summary>
    internal Vector3 Wallow => Out(herd.Width * 0.22f, herd.Depth * 0.2f);
    private bool IsSmall => herd.Coat is Coat.Sheep or Coat.PinkPig or Coat.SaddlePig;

    /// <summary>Sheep come as a mother with two lambs, then one with a single lamb. A sow has six piglets.</summary>
    private bool IsYoung(int i) => herd.Coat == Coat.Sheep ? i % 5 is 1 or 2 or 4 : IsSmall ? i % 8 is > 0 and < 7 : i % 4 == 3;

    private Vector3 Out(float x, float z) => new(herd.X + x * cos + z * sin, 0, herd.Z - x * sin + z * cos);

    /// <summary>The nearest place to this one where a whole animal has room between the fences.</summary>
    internal Vector3 Keep(Vector3 at)
    {
        float edge = IsSmall ? 1 : 1.7f;
        float dx = at.X - herd.X, dz = at.Z - herd.Z, w = MathF.Max(herd.Width / 2 - edge, 0), d = MathF.Max(herd.Depth / 2 - edge, 0);
        return Out(Math.Clamp(dx * cos - dz * sin, -w, w), Math.Clamp(dx * sin + dz * cos, -d, d)) with { Y = at.Y };
    }

    internal void Advance(GameWorld world, List<SoundEvent> sounds)
    {
        var gap = new Vector2(world.Player.Position.X - herd.X, world.Player.Position.Z - herd.Z);
        if (gap.LengthSquared() > Sight * Sight) return;
        foreach (var animal in Animals) animal.Advance(world, Animals, sounds);
    }
}
