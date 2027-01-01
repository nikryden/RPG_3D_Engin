using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>What a guard does not let pass. The word is also the topic of the card: 'say caught chest: ...'.</summary>
public enum Deed { None, Night, Throw, House, Chest, Hit }

/// <summary>
/// Everybody who keeps the peace, what they can know, and what they remember about the player. Guards know nothing by
/// themselves: they see with rays in front of their eyes and hear sounds, which grow weaker on the way and behind walls.
/// </summary>
public sealed class Watch(GameWorld world)
{
    /// <summary>A deed is known to whoever sees the player within so many seconds.</summary>
    private const float Fresh = 6;
    private readonly List<Guard> guards = [];
    private readonly List<Room> homes = [];

    public IReadOnlyList<Guard> Guards => guards;
    /// <summary>How often the player was warned. One warning is forgiven every 12 hours.</summary>
    public float Warnings { get; internal set; }
    /// <summary>What the player did last, where and when. Whoever sees the player there and then knows it.</summary>
    public (Deed Deed, Vector3 Place, float Time) Last { get; private set; }

    internal void Restart()
    {
        guards.Clear();
        homes.Clear();
        (Warnings, Last) = (0, default);
        foreach (var person in world.Village.People)
            if (Guard.RouteOf(world.Map, person.Key) is { Count: > 0 } route) guards.Add(new(person, route));
        // Homes are houses in which somebody has a bed.
        var beds = world.Map.Places.Where(p => p.Key.StartsWith("bed-")).Select(p => world.Map.PositionOf(p.Value)).ToList();
        homes.AddRange(Room.In(world.Map, name => name.EndsWith("-roof") && world.Models.TryGetValue(name, out var m) ? m.Room : null).Where(r => beds.Any(b => r.Holds(b))));
    }

    internal void Advance()
    {
        if (guards.Count == 0) return;
        Warnings = MathF.Max(Warnings - world.HoursPerSecond * Physics.Step / 12, 0);
        // Only those who are near think. That is one or two at a time.
        var awake = guards.Where(g => Vector3.DistanceSquared(g.Person.Position, world.Player.Position) < 70 * 70).ToList();
        if (awake.Count > 0) Notice();
        foreach (var guard in guards)
            if (awake.Contains(guard) && world.Village.Quarters?.AroundPerson(guard.Person.Key, new(world.Player.Position.X, world.Player.Position.Z)) is { } ways) guard.Advance(world, ways);
            else if (world.Village.Quarters?.AroundPerson(guard.Person.Key, new(world.Player.Position.X, world.Player.Position.Z)) is { } far) guard.Stroll(world, far);
            else guard.Rest();
    }

    /// <summary>Finds out whether the player does something wrong in this step.</summary>
    private void Notice()
    {
        var at = world.Player.Position;
        var now = Deed.None;
        foreach (var sound in world.Sounds)
            if (sound.Kind == SoundKind.Throw) now = Deed.Throw;
        // Something that was thrown flies into somebody.
        if (world.Missile is { } missile && world.Time - missile.Time < 2.5f && missile.Body.Velocity.Length() > 2)
            foreach (var person in world.Village.People)
                if (Vector3.Distance(missile.Body.Center, person.Position + new Vector3(0, 0.9f * person.Size, 0)) < 0.65f + missile.Body.Radius) now = Deed.Hit;
        var open = world.Chests.InReach;
        bool home = homes.Any(r => r.Holds(at));
        if (home && world.Chests.Since is < 0.1f && open is { Open: true }) now = Deed.Chest;
        else if (home && IsNight && now == Deed.None) now = Deed.House;
        else if (IsNight && now == Deed.None && world.Player.Velocity.Length() > 4) now = Deed.Night;
        // What is worse is remembered, while it is fresh.
        if (now != Deed.None && (now >= Last.Deed || world.Time - Last.Time > Fresh)) Last = (now, at, world.Time);
    }

    public bool IsNight => world.Hour is >= 22.5f or < 4.5f;

    /// <summary>What a guard who sees the player right now would blame him for.</summary>
    internal Deed Blame => world.Time - Last.Time < Fresh && Vector3.Distance(Last.Place, world.Player.Position) < 12 ? Last.Deed : Deed.None;
    /// <summary>It is dealt with.</summary>
    internal void Settle() => Last = default;

    /// <summary>How well the player can be seen, from the light of the day, lamps and what is in the way in the air. 1 in the sun.</summary>
    public float Light
    {
        get
        {
            float day = world.Lamps.IsDark ? 0.34f : 1;
            var at = world.Player.Position;
            if (day < 1 && (world.Carrying?.Model.Light is not null || world.Lamps.Street.Any(l => world.Lamps.Burns(l.Id) && Vector3.DistanceSquared(l.Place, at) < 7 * 7))) day = 0.75f;
            if (world.Player.Crouch > 0.5f) day *= 0.6f;
            return day * (1 - 0.35f * MathF.Min(world.Weather.Rain + world.Weather.Snow, 1));
        }
    }

    /// <summary>How far some sounds carry in the open, in meters at full strength.</summary>
    public static float Carries(SoundKind kind) => kind switch
    {
        SoundKind.Knock => 30, SoundKind.Splash => 24, SoundKind.Creak => 11, SoundKind.Land => 9, SoundKind.Step => 7, SoundKind.Wade => 9, SoundKind.Throw => 8, SoundKind.Bark => 34, _ => 0,
    };
}
