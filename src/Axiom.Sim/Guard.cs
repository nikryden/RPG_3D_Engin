using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

public enum Duties { Off, Patrol, Notice, Search, Chase, Confront, Escort }

/// <summary>
/// Somebody who walks a round and looks after the peace. Patrol: from one place to the next, and a look around at each.
/// Notice: stands still and turns to what was heard or half seen. Search: goes there and looks around. Chase: runs after
/// the player who did something. Confront: speaks. Escort: keeps an eye on somebody who was warned too often.
/// </summary>
public sealed class Guard
{
    /// <summary>Half the angle that the eyes cover, and how far they see by day, in meters.</summary>
    public const float Cone = 62 * MathF.PI / 180, Sight = 27;
    private const float Looks = 9, Loses = 7, Talks = 1.7f;

    private readonly List<Vector3> route;
    private int next;
    private float asked, unseen;
    private bool steps;
    private Vector3 goal;

    public Villager Person { get; }
    public Duties Now { get; private set; } = Duties.Off;
    /// <summary>Seconds in this state.</summary>
    public float Since { get; private set; }
    /// <summary>0 to 1: how sure the guard is that there is somebody.</summary>
    public float Aware { get; private set; }
    /// <summary>What he is after.</summary>
    public Vector3 Goal => goal;
    /// <summary>The spear is in the hand.</summary>
    public bool Carries => Now != Duties.Off;
    public IReadOnlyList<Vector3> Route => route;

    internal Guard(Villager person, List<Vector3> route) => (Person, this.route) = (person, route);

    /// <summary>The places patrol-NAME-1, patrol-NAME-2 and so on.</summary>
    internal static List<Vector3> RouteOf(WorldMap map, string key)
    {
        var all = new List<Vector3>();
        while (map.Places.TryGetValue($"patrol-{key}-{all.Count + 1}", out var place)) all.Add(map.PositionOf(place));
        return all;
    }

    private bool OnDuty(float hour) => Person.Card.DutyAt(hour)?.Act == Act.Patrol;
    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    private void Become(Duties now)
    {
        if (Now == now) return;
        (Now, Since, asked) = (now, 0, 0);
    }

    /// <summary>Nobody is near who could see it.</summary>
    internal void Rest()
    {
        Aware = 0;
        Become(Duties.Off);
    }

    private void Go(Vector3 to, float turn, float haste, Paths ways) => Person.Send(new(to, turn, Act.Patrol, haste), ways);

    /// <summary>The round, without eyes and ears: the player is too far away to matter.</summary>
    internal void Stroll(GameWorld world, Paths ways)
    {
        Since += Physics.Step;
        if (Now is not (Duties.Off or Duties.Patrol)) Become(Duties.Patrol);
        Patrol(world, ways);
    }

    private void Patrol(GameWorld world, Paths ways)
    {
        if (!OnDuty(world.Hour))
        {
            if (Now == Duties.Off) return;
            if (Person.Errand is not null) Person.Release();
            Become(Duties.Off);
            return;
        }
        if (Person.Listening || Person.OnStairs) return;
        if (Now == Duties.Off)
        {
            next = Enumerable.Range(0, route.Count).MinBy(i => Vector3.DistanceSquared(route[i], Person.Position));
            Become(Duties.Patrol);
        }
        bool there = Person.Errand is not null && !Person.Walking && Person.Act == Act.Patrol;
        if (Person.Errand is not null && (!there || Person.ActTime < Looks)) return;
        if (there) next = (next + 1) % route.Count;
        var (at, after) = (route[next], route[(next + 1) % route.Count]);
        // Looks back to where he came from, or along the way that comes.
        Go(at, MathF.Atan2(after.X - at.X, after.Z - at.Z), 1, ways);
    }

    internal void Advance(GameWorld world, Paths ways)
    {
        Since += Physics.Step;
        if (!OnDuty(world.Hour) || Now == Duties.Off)
        {
            Aware = 0;
            Patrol(world, ways);
            return;
        }
        // Two rays, one to the chest and one to the head, in every second step.
        if (steps = !steps || Now >= Duties.Chase) last = Sees(world);
        float seen = last;
        Aware = Math.Clamp(Aware + (seen > 0 ? 0.6f + 2.6f * seen : -0.35f) * Physics.Step, 0, 1);
        unseen = seen > 0 ? 0 : unseen + Physics.Step;
        var player = world.Player.Position;
        var blame = world.Watch.Blame;
        if (Now < Duties.Chase && Aware >= 0.6f && seen > 0 && blame != Deed.None)
        {
            what = blame;
            Become(Duties.Chase);
        }
        if (Now is Duties.Patrol or Duties.Search && Hears(world) is { } heard && Vector3.Distance(heard, goal) > 2.5f | Now == Duties.Patrol)
        {
            goal = heard;
            Become(Duties.Notice);
            Go(Person.Position, MathF.Atan2(heard.X - Person.Position.X, heard.Z - Person.Position.Z), 1, ways);
        }
        switch (Now)
        {
            case Duties.Patrol: Patrol(world, ways); break;
            case Duties.Notice:
                // Was there something? He listens for a moment, then he goes.
                if (Since > 1.3f) { Become(Duties.Search); GoNear(goal, 1.25f, ways); }
                break;
            case Duties.Search:
                if (!Person.Walking && Person.ActTime > Looks || Since > 45) Back();
                break;
            case Duties.Chase:
                if (seen > 0) goal = player;
                if (unseen > Loses) { Become(Duties.Search); GoNear(goal, 1.5f, ways); break; }
                float far = Vector3.Distance(Person.Position, player);
                if (far < Talks && seen > 0)
                {
                    string about = world.Watch.Warnings >= 2.5f ? "caught again" : "caught " + what.ToString().ToLowerInvariant();
                    if (world.Village.Accost(Person, about))
                    {
                        world.Watch.Warnings++;
                        world.Watch.Settle();
                        Become(Duties.Confront);
                    }
                    break;
                }
                // The goal moves, so the way is found again now and then.
                if ((asked -= Physics.Step) <= 0) { asked = 0.7f; GoNear(goal, far > 5 ? 2.7f : 1.5f, ways); }
                break;
            case Duties.Confront:
                if (Person.Listening) break;
                // Whoever runs away while he speaks is followed.
                if (Since < 2 && Vector3.Distance(Person.Position, player) > 3.4f) { Become(Duties.Chase); break; }
                if (world.Watch.Warnings >= 2.9f) Become(Duties.Escort); else Back();
                break;
            case Duties.Escort:
                if (Since > 60 || Vector3.Distance(route[0], player) > 110) { Back(); break; }
                if ((asked -= Physics.Step) > 0) break;
                asked = 1;
                if (Vector3.Distance(Person.Position, player) > 6) GoNear(player, 1.35f, ways);
                else Go(Person.Position, MathF.Atan2(player.X - Person.Position.X, player.Z - Person.Position.Z), 1, ways);
                break;
        }

        void Back()
        {
            Aware = 0;
            Become(Duties.Patrol);
            var at = route[next];
            Go(at, Person.Facing, 1, ways);
        }
    }

    private Deed what;
    private float last;

    /// <summary>As close as one can get on foot, a little before the goal.</summary>
    private void GoNear(Vector3 to, float haste, Paths ways)
    {
        var way = Flat(Person.Position) - Flat(to);
        float turn = MathF.Atan2(-way.X, -way.Y);
        for (float r = 1.1f; r < 6; r += 0.7f)
            for (int i = 0; i < 9; i++)
            {
                float a = MathF.Atan2(way.X, way.Y) + (i + 1) / 2 * (i % 2 == 0 ? 0.7f : -0.7f);
                var at = to + new Vector3(MathF.Sin(a) * r, 0, MathF.Cos(a) * r);
                if (!ways.IsFree(at) || !ways.Leads(Person.Position, at)) continue;
                Go(at, turn, haste, ways);
                return;
            }
        Go(Person.Position, turn, haste, ways);
    }

    /// <summary>How clearly the player is seen, 0 for not at all. The eyes follow the head, and the head turns on watch.</summary>
    public float Sees(GameWorld world)
    {
        var eyes = Person.Position + new Vector3(0, 1.60f, 0);
        var to = world.Player.Position + new Vector3(0, 1.0f, 0) - eyes;
        float far = to.Length(), range = Sight * world.Watch.Light;
        if (far > range) return 0;
        float look = Person.Facing + (Person.Act == Act.Patrol && !Person.Walking ? Gatherings.Sweep(Person.ActTime) : 0);
        float off = MathF.Abs(Walker.Turn(look, MathF.Atan2(to.X, to.Z)));
        // Somebody right behind the back is felt.
        if (off > Cone && far > 1.3f) return 0;
        bool free = far < 0.5f || world.FirstHit(eyes, to) is null || world.FirstHit(eyes, to + new Vector3(0, 0.62f, 0)) is null;
        // From the corner of the eye one sees less.
        return free ? (1 - far / range) * (off > Cone * 0.55f ? 0.5f : 1) + 0.02f : 0;
    }

    /// <summary>The place of the first strange sound that reaches the ears.</summary>
    private Vector3? Hears(GameWorld world)
    {
        foreach (var sound in world.Sounds)
        {
            float carries = Watch.Carries(sound.Kind) * sound.Strength;
            if (carries == 0) continue;
            // Steps and doors belong to the day. At night they do not, unless it is a guard who walks.
            if (!world.Watch.IsNight && sound.Kind is SoundKind.Step or SoundKind.Creak or SoundKind.Wade or SoundKind.Bark) continue;
            if (sound.Kind is SoundKind.Step or SoundKind.Wade && (sound.Strength < 0.5f || Vector3.Distance(sound.Position, world.Player.Position) > 1)) continue;
            // What people do at work is no reason to come.
            if (sound.Kind == SoundKind.Knock && world.Village.People.Any(p => Vector3.DistanceSquared(p.Position, sound.Position) < 2.2f * 2.2f && p.Act is Act.Chop or Act.Forge)) continue;
            var to = sound.Position - Person.Position;
            if (to.Length() > carries) continue;
            var ears = Person.Position + new Vector3(0, 1.6f, 0);
            // Behind a wall only half as much is left.
            if (to.Length() > carries / 2 && to.Length() > 1 && world.FirstHit(ears, (sound.Position + new Vector3(0, 0.3f, 0) - ears) * 0.95f) is not null) continue;
            return sound.Position;
        }
        return null;
    }
}
