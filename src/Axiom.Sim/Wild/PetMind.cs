using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>
/// What a dog or a cat wants. Dogs walk their round along the paths, sniff, visit people, come along with the player for a
/// while and lie down at home. Cats slink about, look for a wall or a barrel to sit on, wash themselves and sleep in the sun.
/// </summary>
public sealed partial class Pet
{
    private readonly Vector3 home;
    private readonly float homeTurn;
    private readonly Random random;
    private readonly List<BeastAct> later = [];
    private float rest, warm, greeted = -100, voice = 5, follows, search;
    private (Vector3 Below, Vector3 Top, float Turn)? perch;
    private BeastAct after = BeastAct.Stand;
    private float? turnTo;

    private static bool IsNight(float hour) => hour is > 21.5f or < 5.5f;

    private void Think(GameWorld world, IReadOnlyList<Pet> others, List<SoundEvent> sounds, float dt)
    {
        var player = world.Player;
        float far = Vector3.Distance(player.Position, Position), hurry = (player.Velocity with { Y = 0 }).Length();
        bool night = IsNight(world.Hour), wet = world.Weather.Rain > 0.15f || world.Weather.Snowfall > 0.3f;
        warm = Math.Clamp(warm + (Speed > 1.6f ? dt / 5 : -dt / 9), 0, 1);
        voice -= dt;
        Notice(world, others, far, dt);
        if (Doing is Doing.Gather or Doing.Leap or Doing.Land) return;

        // Somebody running is no fun for a cat.
        if (Cat && far < 1.5f && hurry > 2.5f && Doing != Doing.Go && MathF.Abs(player.Position.Y - Position.Y) < 0.9f)
        {
            var away = Position + Vector3.Normalize((Position - player.Position) with { Y = 0 } + new Vector3(0.01f, 0, 0)) * 5;
            if (Doing == Doing.Perched) return;
            Go(away, 3.4f, 0, BeastAct.Sit);
            return;
        }
        // A dog greets who comes, and may come along.
        if (!Cat && !night && far < 7 && world.Time - greeted > 70 && Doing is Doing.Rest && Act != BeastAct.Curl)
        {
            greeted = world.Time;
            Say(sounds, SoundKind.Bark, 0.55f);
            if (wet) return;
            (follows, turnTo, search) = (18 + 25 * random.NextSingle(), null, 0);
            Change(Doing.Follow, BeastAct.Stand);
            return;
        }
        if (Doing == Doing.Follow) { Accompany(world, far, dt); return; }
        if (Doing == Doing.Go) return;
        if (turnTo is { } turn) Facing += Turn(Facing, turn) * (1 - MathF.Exp(-dt * 3));
        if (Cat && far < 2.2f && voice < 0 && !night) { Say(sounds, SoundKind.Meow, 0.35f); voice = 25 + 40 * random.NextSingle(); }
        if ((rest -= dt) > 0) return;

        if (later.Count > 0)
        {
            Begin(later[0]);
            later.RemoveAt(0);
            rest = Length(Act);
            return;
        }
        if (Doing == Doing.Perched)
        {
            // Down again, the way it came up.
            if (night && !wet) { Begin(BeastAct.Curl); rest = 60; return; }
            leavesPerch = true;
            Gather(perch!.Value.Below);
            return;
        }
        if (night || wet) GoHome();
        else if (Cat) DecideAsCat(world);
        else DecideAsDog(world);
    }

    private void Say(List<SoundEvent> sounds, SoundKind kind, float loud) => sounds.Add(new(kind, Position + new Vector3(0, Height, 0), loud, 0.85f + 0.35f * Own));

    /// <summary>Looks at people nearby. Dogs wag for them, cats lift their tail.</summary>
    private void Notice(GameWorld world, IReadOnlyList<Pet> others, float far, float dt)
    {
        bool sees = far < 4.5f && Act is not (BeastAct.Curl or BeastAct.Groom);
        LookAt = sees && !Sniffing ? world.Player.Position + new Vector3(0, 1.5f, 0) : null;
        if (LookAt is null && Doing == Doing.Rest && Act is BeastAct.Sit or BeastAct.Stand)
        {
            if (world.Village.People.Where(p => Vector3.DistanceSquared(p.Position, Position) < 9).MinBy(p => Vector3.DistanceSquared(p.Position, Position)) is { } person) LookAt = person.Position + new Vector3(0, 1.4f, 0);
            else if (others.FirstOrDefault(o => o != this && Vector3.DistanceSquared(o.Position, Position) < 9) is { } other) LookAt = other.Position + new Vector3(0, other.Height, 0);
        }
        float joy = Act == BeastAct.Curl ? 0 : far < 3 ? 1 : LookAt is not null ? 0.45f : 0;
        if (Cat) joy = far < 2 && Doing != Doing.Perched ? 1 : 0;
        Wag += (joy - Wag) * (1 - MathF.Exp(-dt * 2));
    }

    private void DecideAsDog(GameWorld world)
    {
        float dice = random.NextSingle();
        if (dice < 0.42f && SomePlace(world) is { } there)
        {
            // Its round: at a trot, or slowly with the nose on the ground.
            bool sniffs = random.NextSingle() < 0.4f;
            Go(there, sniffs ? 0.75f : 1.9f, 0, random.NextSingle() < 0.5f ? BeastAct.Sniff : BeastAct.Stand);
            Sniffing = sniffs;
        }
        else if (dice < 0.62f && world.Village.People.Where(p => !p.Walking && Outside(world, p.Position)).OrderBy(p => Vector3.DistanceSquared(p.Position, Position)).FirstOrDefault() is { } person)
        {
            var side = Way(person.Facing + 0.9f) * 1.15f;
            Go(person.Position + side, 1.2f, 0, BeastAct.Sit, Towards(-side));
        }
        else if (dice < 0.75f) Stay(BeastAct.Sniff, BeastAct.Stand);
        else GoHome();
    }

    private void DecideAsCat(GameWorld world)
    {
        float dice = random.NextSingle();
        if (dice < 0.55f && FindPerch(world) is { } found)
        {
            perch = found;
            Go(found.Below, 0.62f, random.NextSingle() < 0.6f ? 1 : 0, BeastAct.Stand, Towards((found.Top - found.Below) with { Y = 0 }));
        }
        else if (dice < 0.85f && Sunny(world) is { } spot) Go(spot, 0.55f, random.NextSingle() < 0.5f ? 1 : 0, random.NextSingle() < 0.5f ? BeastAct.Curl : BeastAct.Sit);
        else Stay(BeastAct.Sit, BeastAct.Groom, BeastAct.Sit);
    }

    private void GoHome()
    {
        if (((home - Position) with { Y = 0 }).Length() > 0.5f) Go(home, Cat ? 0.7f : 1.5f, 0, BeastAct.Curl, homeTurn);
        else { (Doing, turnTo) = (Doing.Rest, homeTurn); Stay(random.NextSingle() < 0.35f && !Cat ? BeastAct.Lie : BeastAct.Curl); }
    }

    private void Stay(params ReadOnlySpan<BeastAct> acts)
    {
        later.Clear();
        later.AddRange(acts[1..]);
        Begin(acts[0]);
        rest = Length(acts[0]);
    }

    private float Length(BeastAct act) => (0.6f + 0.8f * random.NextSingle()) * act switch { BeastAct.Curl => 45, BeastAct.Lie => 30, BeastAct.Sit => 11, BeastAct.Groom => 14, BeastAct.Sniff => 5, _ => 4 };

    private void Go(Vector3 there, float speed, float prowl, BeastAct then, float? turn = null)
    {
        later.Clear();
        (way, next) = (paths!.Find(Position, there), 0);
        // Where there is no way, or somebody would have to climb, it stays.
        if (way.Any(c => c.Going != Going.Walk) || way.Count == 1 && !paths.IsClear(new(Position.X, Position.Z), new(there.X, there.Z))) { (way, perch) = ([], null); Stay(BeastAct.Sit); return; }
        (pace, Prowl, after, turnTo, Sniffing) = (speed, prowl, then, turn, false);
        Change(Doing.Go, BeastAct.Stand);
    }

    private void Arrive()
    {
        (Sniffing, Prowl) = (false, 0);
        if (Doing == Doing.Follow) return;
        if (perch is { } found && Doing == Doing.Go && ((found.Below - Position) with { Y = 0 }).Length() < 0.3f)
        {
            leavesPerch = false;
            Gather(found.Top);
            return;
        }
        perch = null;
        (Doing, doing) = (Doing.Rest, 0);
        if (after == BeastAct.Sit && Cat) Stay(BeastAct.Sit, BeastAct.Groom, BeastAct.Sit);
        else Stay(after);
    }

    /// <summary>Up on the wall: it turns along it, sits, washes, and maybe sleeps.</summary>
    private void Settle()
    {
        Change(Doing.Perched, BeastAct.Stand);
        turnTo = perch!.Value.Turn;
        Stay(BeastAct.Stand, BeastAct.Sit, BeastAct.Groom, random.NextSingle() < 0.5f ? BeastAct.Curl : BeastAct.Sit);
        rest = 1.2f;
    }

    /// <summary>Walks along with the player, and sits down where they stand still.</summary>
    private void Accompany(GameWorld world, float far, float dt)
    {
        follows -= dt;
        var player = world.Player;
        if (follows < 0 || far > 16 || player.Swimming || !Outside(world, player.Position))
        {
            Change(Doing.Rest, BeastAct.Stand);
            rest = 1;
            return;
        }
        if (far < 1.7f)
        {
            (way, next, turnTo) = ([], 0, null);
            Slow(dt * 1.5f);
            if (Speed < 0.05f) { Facing += Turn(Facing, Towards(player.Position - Position)) * (1 - MathF.Exp(-dt * 3)); if (doing > 2.5f && Act == BeastAct.Stand) Begin(BeastAct.Sit); }
            else doing = 0;
            return;
        }
        if (far < 2.4f && way.Count == 0) return;
        Begin(BeastAct.Stand);
        doing = 0;
        if ((search -= dt) < 0 || next >= way.Count)
        {
            search = 0.4f;
            (way, next) = (paths!.Find(Position, player.Position - Vector3.Normalize((player.Position - Position) with { Y = 0 }) * 1.3f), 0);
            if (way.Any(c => c.Going != Going.Walk)) way = [];
        }
        pace = Math.Clamp((player.Velocity with { Y = 0 }).Length() + (far - 1.8f) * 0.9f, 0.8f, 6.2f);
    }

    /// <summary>One of the places of the people, out of doors and not too far from home.</summary>
    private Vector3? SomePlace(GameWorld world)
    {
        var open = world.Map.Places.Values.Select(world.Map.PositionOf).Where(p => Vector3.Distance(p, home) < 26 && Vector3.Distance(p, Position) > 4 && Outside(world, p)).ToList();
        return open.Count == 0 ? null : open[random.Next(open.Count)] + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * 2.4f;
    }

    /// <summary>Out of doors, or in the barn if it sleeps there. Animals stay out of the rooms of people.</summary>
    private bool Welcome(GameWorld world, Vector3 at) =>
        Outside(world, at) || !Outside(world, home) && ((home - at) with { Y = 0 }).Length() < 9 && MathF.Abs(paths!.GroundAt(at) - paths.GroundAt(home with { Y = home.Y + 0.2f })) < 0.05f;

    /// <summary>Floors of houses are above the ground.</summary>
    private bool Outside(GameWorld world, Vector3 at) => MathF.Abs(paths!.GroundAt(at) - world.Terrain.Height(at.X, at.Z)) < 0.06f && at.Y - world.Terrain.Height(at.X, at.Z) < 0.3f;

    private Vector3? Sunny(GameWorld world)
    {
        var sun = Daylight.At(world.Hour).SunDirection;
        for (int i = 0; i < 12; i++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            float far = 2 + 11 * random.NextSingle();
            var at = home + new Vector3(sin * far, 0, cos * far);
            at.Y = world.Terrain.Height(at.X, at.Z);
            if (!paths!.IsFree(at) || !Outside(world, at) || world.Terrain.WaterAt(at.X, at.Z) is { } water && water.Level > at.Y - 0.1f) continue;
            if (world.Player.Feeler.Ray(at + new Vector3(0, 0.3f, 0), sun, 25) is null) return at;
        }
        return null;
    }

    /// <summary>Something around here to sit on: flat on top, at least as long as a cat, and no higher than it can leap.</summary>
    private (Vector3 Below, Vector3 Top, float Turn)? FindPerch(GameWorld world)
    {
        var near = world.Map.Things.Values.Where(t => !t.Loose && !Doors.IsDoor(t.Model) && !t.Model.EndsWith("-roof") && Vector2.Distance(new(t.X, t.Z), new(home.X, home.Z)) < 17).ToList();
        for (int i = 0; i < 10 && near.Count > 0; i++)
        {
            var thing = near[random.Next(near.Count)];
            float turn = thing.Turn * MathF.PI / 180, side = (random.NextSingle() - 0.5f) * 0.8f;
            for (int k = 0; k < 2; k++, turn += MathF.PI / 2)
            {
                Vector3 along = Way(turn), across = new(along.Z, 0, -along.X), middle = world.Map.PositionOf(thing) + along * side;
                float ground = world.Terrain.Height(middle.X, middle.Z);
                float? Top(Vector3 p) => world.Player.Feeler.Ray(p with { Y = ground + 1.6f }, -Vector3.UnitY, 1.4f) is { } far && far > 0.2f ? ground + 1.6f - far : null;
                if (Top(middle) is not { } top || top - ground is < 0.35f or > 1.25f) continue;
                if (Top(middle + along * 0.12f) is not { } ahead || Top(middle - along * 0.12f) is not { } behind || MathF.Abs(ahead - top) > 0.04f || MathF.Abs(behind - top) > 0.04f) continue;
                foreach (float hand in (ReadOnlySpan<float>)[1, -1])
                {
                    // The first free place beside it, out in the open.
                    for (float away = 0.45f; away < 1.3f; away += 0.12f)
                    {
                        var below = middle + across * hand * away;
                        below.Y = paths!.GroundAt(middle with { Y = ground + 0.2f });
                        if (!paths.IsFree(below) || !Welcome(world, below)) continue;
                        return (below, middle with { Y = top }, turn + (random.NextSingle() < 0.5f ? MathF.PI : 0));
                    }
                }
            }
        }
        return null;
    }
}
