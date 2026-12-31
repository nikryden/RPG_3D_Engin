using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>
/// A frog. It sits at the shore or on a lily pad, breathes, calls in the evening, hops a little now and then, and flees
/// into the water when somebody comes close. After a while it swims back. When it gets cold it goes into the water, digs
/// itself into the mud, and sleeps there until spring.
/// </summary>
public sealed class Frog(Vector3 at, float facing, float own, Lily? pad, Random random) : Creature(at, facing, own)
{
    private const float Fear = 2.3f, Gravity = 9.81f;

    private readonly Vector3 home = at;
    private Vector3 from = at, to = at, push;
    private float act, flight = 0.3f, wait = 3 + own * 12, calm, calling, heading = facing, speed, dive;
    private float digs;
    private bool started, tired;
    private int calls;
    private Vector3? ridden; // where the pad was a moment ago

    public FrogAct Act { get; private set; }
    /// <summary>Seconds since the act began.</summary>
    public float ActTimeAt(float between) => act + between * Physics.Step;
    /// <summary>True while it sleeps in the mud. Nobody sees it.</summary>
    public bool Buried { get; private set; }
    /// <summary>How long the hop is in the air.</summary>
    public float Flight => flight;
    /// <summary>0.8 to 1.2 of the usual size.</summary>
    public float Size => 0.8f + 0.4f * Own;
    /// <summary>The throat goes in and out while it breathes, with pauses.</summary>
    public float Breath { get; private set; }
    /// <summary>How full the throat is while it calls, 0 to 1.</summary>
    public float Sac { get; private set; }
    public bool InWater => Act is FrogAct.Swim or FrogAct.Float;

    internal void Advance(GameWorld world, List<SoundEvent> sounds)
    {
        const float dt = Physics.Step;
        Remember();
        act += dt;
        calm += dt;
        Breath = MathF.Sin(act * MathF.Tau * 2.2f) * Math.Clamp(MathF.Sin(world.Time * 0.6f + Own * 9) * 3 + 1, 0, 1);
        var away = (Position - world.Player.Position) with { Y = 0 };
        bool scared = away.Length() < Fear * (0.6f + MathF.Min((world.Player.Velocity with { Y = 0 }).Length() / 3, 0.8f)) && MathF.Abs(world.Player.Position.Y - Position.Y) < 2.5f;
        if (Winter(world, sounds, dt)) return;
        if (scared) calm = 0;
        switch (Act)
        {
            case FrogAct.Sit: Sit(world, sounds, scared, away, dt); break;
            case FrogAct.Hop: Fly(world, sounds, dt); break;
            default: Swim(world, sounds, scared, away, dt); break;
        }
    }

    /// <summary>Goes to sleep below 5 degrees and wakes up above 8, day and night taken together. Returns true while the cold decides.</summary>
    private bool Winter(GameWorld world, List<SoundEvent> sounds, float dt)
    {
        float mild = world.Climate.Mildness, pads = pad is null ? 1 : Year.Pads(world.Climate.Time);
        tired = tired || !started && world.Climate.Time < 0.4f ? mild < 8 || pads < 0.95f : mild < 5 || pads < 0.6f;
        // What the player never saw going to sleep already sleeps.
        if (!started) (Buried, started) = (tired, true);
        if (tired && Buried) return true;
        if (!tired)
        {
            digs = 0;
            if (!Buried) return false;
            Buried = false;
            // Up from the mud near home, and then back to its place.
            for (int i = 0; i < 24; i++)
            {
                var at = home + Way(Own * 9 + i * 2.4f) * (0.4f + 0.06f * i);
                if (DepthAt(world, at) < 0.10f) continue;
                Position = at with { Y = world.Terrain.Height(at.X, at.Z) + 0.02f };
                (Act, act, calm, speed, dive, ridden) = (FrogAct.Swim, 0, 15, 0, 0, null);
                return false;
            }
            (Position, Act, act) = (home, FrogAct.Sit, 0);
            return false;
        }
        digs += dt;
        if (Act == FrogAct.Hop) { Fly(world, sounds, dt); return true; }
        float bed = world.Terrain.Height(Position.X, Position.Z);
        if (Act == FrogAct.Sit)
        {
            Sac = 0;
            // One hop into the water, if there is some without ice. Otherwise it digs where it sits.
            if (digs < 6 + 9 * Own) return true;
            if (digs < 30)
                for (int i = 0; i < 16; i++)
                {
                    var at = Position + Way(Own * 9 + i * 2.4f) * (0.5f + 0.03f * i);
                    if (DepthAt(world, at) > 0.10f && Ice.Carries(world.Climate, world.Terrain, at.X, at.Z) is null) { Hop(world, at); return true; }
                }
            Position -= new Vector3(0, dt * 0.02f, 0);
            Buried = bed - Position.Y > 0.05f || OnPad(world) is not null || digs > 45;
            return true;
        }
        // Down to the bed, with slow kicks, and into the mud.
        (Act, speed) = (Position.Y > bed + 0.03f ? FrogAct.Swim : FrogAct.Float, 0);
        Position -= new Vector3(0, dt * (Position.Y > bed + 0.03f ? 0.09f : 0.015f), 0);
        Buried = Position.Y < bed - 0.05f;
        return true;
    }

    private void Sit(GameWorld world, List<SoundEvent> sounds, bool scared, Vector3 away, float dt)
    {
        Rest(world, sounds, dt);
        if (OnPad(world) is { } top)
        {
            // The pad drifts, and takes it along.
            var now = pad!.Value.At(world.Time, world.Wind).Place;
            Position = (Position + (now - (ridden ?? now))) with { Y = top };
            ridden = now;
        }
        else ridden = null;
        if (scared && act > 0.12f)
        {
            // Into the water, but not towards whoever comes.
            float best = float.MinValue;
            var choice = Position;
            for (int i = 0; i < 16; i++)
            {
                float turn = i * MathF.Tau / 16, far = 0.75f + 0.35f * (i % 3);
                var at = Position + Way(turn) * far;
                float score = Vector3.Dot(Way(turn), away / MathF.Max(away.Length(), 0.01f)) + MathF.Min(DepthAt(world, at) * 4, 1.6f) + random.NextSingle() * 0.3f;
                if (score > best) (best, choice) = (score, at);
            }
            Hop(world, choice);
        }
        else if ((wait -= dt) < 0)
        {
            wait = 6 + 22 * random.NextSingle();
            if (pad is not null) { heading = Facing + (random.NextSingle() - 0.5f) * 2; return; }
            // A small hop along the shore, never far from home.
            for (int i = 0; i < 6; i++)
            {
                float turn = Facing + (random.NextSingle() - 0.5f) * 3;
                var at = Position + Way(turn) * (0.20f + 0.45f * random.NextSingle());
                if ((at - home).Length() > 2.5f || DepthAt(world, at) is < -0.3f or > 0.02f) continue;
                Hop(world, at);
                break;
            }
        }
        Facing += Turn(Facing, heading) * MathF.Min(dt * 3, 1);
    }

    /// <summary>Calls come in rows of three to six, mostly when it gets dark.</summary>
    private void Rest(GameWorld world, List<SoundEvent> sounds, float dt)
    {
        bool evening = world.Hour is > 18.5f or < 5;
        if (calls == 0)
        {
            Sac = 0;
            if (calm > 6 && random.NextSingle() < dt * (evening ? 0.09f : 0.012f)) (calls, calling) = (3 + random.Next(4), 0);
            return;
        }
        float before = calling;
        calling += dt;
        const float every = 0.62f, loud = 0.05f;
        if (before % every < loud && calling % every >= loud) sounds.Add(new(SoundKind.Croak, Position, 0.35f + 0.25f * Own, 0.8f + 0.4f * Own));
        Sac = MathF.Pow(MathF.Max(MathF.Sin(MathF.PI * MathF.Min(calling % every / 0.42f, 1)), 0), 0.6f);
        if (calling > every * calls) (calls, Sac) = (0, 0);
    }

    private void Hop(GameWorld world, Vector3 at)
    {
        (Act, act, from, calls, Sac, ridden) = (FrogAct.Hop, 0, Position, 0, 0, null);
        to = at with { Y = Landing(world, at) };
        heading = Towards(to - from);
        // Thrown at 42 degrees: from how far it goes follows how fast it must be, and how long it flies.
        float far = MathF.Max(((to - from) with { Y = 0 }).Length(), 0.05f), up = to.Y - from.Y;
        float tan = 0.9f;
        flight = MathF.Sqrt(MathF.Max(2 * (far * tan - up) / Gravity, 0.01f));
        push = ((to - from) with { Y = 0 }) / flight + new Vector3(0, up / flight + Gravity * flight / 2, 0);
    }

    private void Fly(GameWorld world, List<SoundEvent> sounds, float dt)
    {
        Facing += Turn(Facing, heading) * (1 - MathF.Exp(-dt * 25));
        float t = act - FrogStance.Push;
        if (t < 0) return;
        if (t < flight)
        {
            Position = from + push * t - new Vector3(0, Gravity * t * t / 2, 0);
            return;
        }
        Position = to;
        if (DepthAt(world, Position) > 0.04f && OnPad(world) is null)
        {
            world.Wake.Stir(this, Position, 0.7f, 1, world.Time);
            sounds.Add(new(SoundKind.Splash, Position, 0.10f, 0.4f));
            (Act, act, speed, dive) = (FrogAct.Swim, 0, 0.7f, calm < 1 ? 0.16f : 0);
        }
        else if (t > flight + FrogStance.Settle) (Act, act, wait) = (FrogAct.Sit, 0, 4 + 14 * random.NextSingle());
    }

    /// <summary>Kick, glide, draw up the legs. Every kick makes it fast, and the water slows it down.</summary>
    private void Swim(GameWorld world, List<SoundEvent> sounds, bool scared, Vector3 away, float dt)
    {
        var goal = calm > 14 ? home : Position + away;
        bool swims = scared || calm < 2.5f || calm > 14;
        if (Act == FrogAct.Float && swims) (Act, act) = (FrogAct.Swim, 0);
        if (Act == FrogAct.Swim && !swims && act % FrogStance.Kick < dt) (Act, act) = (FrogAct.Float, 0);
        if (scared) dive = 0.22f;
        else if (calm > 1.5f) dive = 0;

        float t = act % FrogStance.Kick;
        if (Act == FrogAct.Swim && t < FrogStance.Power) speed += (scared || calm < 1 ? 7 : 4) * dt;
        speed *= 1 - MathF.Min(dt * 1.9f, 1);
        // Away from what frightens it, and from the shore. On its way home it goes straight.
        if (Act == FrogAct.Swim)
        {
            float wanted = Towards(goal - Position);
            if (calm <= 14)
                for (int i = 0; i < 8 && DepthAt(world, Position + Way(wanted) * 0.6f) < 0.12f; i++) wanted += (i % 2 == 0 ? 1 : -1) * 0.5f * (i + 1);
            heading = wanted;
        }
        Facing += Turn(Facing, heading) * (1 - MathF.Exp(-dt * 3));
        var next = Position + Way(Facing) * speed * dt;
        if (calm <= 14 && DepthAt(world, next) < 0.06f) (next, speed) = (Position, 0);
        float level = LevelAt(world, next) ?? next.Y;
        next.Y += (MathF.Max(level - 0.012f - dive, world.Terrain.Height(next.X, next.Z) + 0.02f) - next.Y) * (1 - MathF.Exp(-dt * 5));
        Position = next;
        if (dive == 0 && speed > 0.15f) world.Wake.Stir(this, Position with { Y = level }, speed * 0.5f, 0.5f, world.Time);
        if (calm <= 14) return;
        // Home: out of the water where it is shallow, or up onto the pad.
        var left = (home - Position) with { Y = 0 };
        if (left.Length() < 0.45f || DepthAt(world, Position) < 0.05f) Hop(world, left.Length() < 0.9f ? home : Position + Vector3.Normalize(left) * 0.4f);
    }

    private static float DepthAt(GameWorld world, Vector3 at) =>
        world.Terrain.WaterAt(at.X, at.Z) is { } water ? water.Level - world.Terrain.Height(at.X, at.Z) : -1;

    private static float? LevelAt(GameWorld world, Vector3 at) => Floating.Surface(world.Terrain, at.X, at.Z, world.Time, world.Wind)?.Level;

    /// <summary>The height of the lily pad below it, or null when there is none.</summary>
    private float? OnPad(GameWorld world) =>
        PadAt(world, Position);

    private float? PadAt(GameWorld world, Vector3 at)
    {
        if (pad is not { } p) return null;
        var place = p.At(world.Time, world.Wind).Place;
        return new Vector2(at.X - place.X, at.Z - place.Z).Length() < Lilies.Radius * p.Scale ? place.Y + 0.005f : null;
    }

    private float Landing(GameWorld world, Vector3 at)
    {
        if (PadAt(world, at) is { } top) return top;
        return MathF.Max(world.Terrain.Height(at.X, at.Z), DepthAt(world, at) > 0.04f ? (LevelAt(world, at) ?? -1000) - 0.01f : -1000);
    }
}
