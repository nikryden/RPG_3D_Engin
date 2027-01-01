using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>What heat and cold do to dogs and cats: shade and water in summer, a warm place by the fire in winter.</summary>
public sealed partial class Pet
{
    private bool drinks;

    /// <summary>True while it lies or sits next to a fire.</summary>
    public bool Warming { get; private set; }
    /// <summary>True while it drinks from a lake or a stream.</summary>
    public bool Drinking => drinks && Doing == Doing.Rest && Act == BeastAct.Sniff;

    private static bool IsHot(GameWorld world) => world.Climate.Temperature > 23 && world.Hour is > 9 and < 19;
    private static bool IsCold(GameWorld world) => world.Climate.Temperature < 3 || world.Weather.Snow > 0.35f;

    /// <summary>Returns true when heat or cold decided what it does next.</summary>
    private bool Suffer(GameWorld world)
    {
        (drinks, Warming) = (false, false);
        float dice = random.NextSingle();
        if (IsCold(world))
        {
            // At night all of them want to be inside. By day dogs still go for a short round, and cats hardly.
            bool night = IsNight(world.Hour);
            if (!night && dice > (Cat ? 0.85f : 0.62f)) return false;
            if (ByTheFire(world, night) is not { } warm) { GoHome(); return true; }
            if (Vector3.Distance(warm.At, Position) > 0.8f) Go(warm.At, Cat ? 1.1f : 1.9f, 0, BeastAct.Curl, warm.Turn);
            else { turnTo = warm.Turn; Stay(BeastAct.Curl); }
            // Without a way there it has already chosen something else.
            Warming = Doing == Doing.Go || Act == BeastAct.Curl;
            return true;
        }
        if (!IsHot(world)) return false;
        if (dice < 0.30f && AtTheWater(world) is { } edge)
        {
            Go(edge.At, Cat ? 0.7f : 1.3f, 0, BeastAct.Sniff, edge.Turn);
            drinks = Doing == Doing.Go;
            return true;
        }
        if (dice > 0.85f || Spot(world, sunny: false) is not { } shade) return false;
        Go(shade, Cat ? 0.6f : 1.0f, 0, Cat ? dice < 0.6f ? BeastAct.Curl : BeastAct.Sit : BeastAct.Lie);
        return true;
    }

    /// <summary>Laps at the water: small rings at the tongue.</summary>
    private void Lap(GameWorld world, List<SoundEvent> sounds, float dt)
    {
        if (!Drinking || ActTime < 0.8f) return;
        var tongue = Position + Way(Facing) * Height * 0.95f;
        if (world.Terrain.WaterAt(tongue.X, tongue.Z) is not { } water || water.Level < world.Terrain.Height(tongue.X, tongue.Z)) return;
        const float Every = 0.32f;
        if (ActTime % Every >= dt) return;
        world.Wake.Stir(this, tongue with { Y = water.Level }, 0.16f, 0.3f, world.Time);
        if (ActTime % (Every * 2) < dt) sounds.Add(new(SoundKind.Wade, tongue, 0.05f));
    }

    /// <summary>A free place around a fire, in a house if it has to be. Each animal prefers another side.</summary>
    private (Vector3 At, float Turn)? ByTheFire(GameWorld world, bool inside)
    {
        (Vector3 At, float Turn)? best = null;
        float nearest = 26;
        foreach (var thing in world.Map.Things.Values)
        {
            if (thing.Loose || !world.Models.TryGetValue(thing.Model, out var model) || model.Fires.Count == 0) continue;
            var fire = world.Map.PositionOf(thing);
            float far = Vector3.Distance(fire, home);
            if (far >= nearest) continue;
            for (int i = 0; i < 16; i++)
            {
                float turn = Own * MathF.Tau + i * MathF.Tau / 16, away = 1.0f + 0.25f * (i % 3);
                var at = fire + Way(turn) * away;
                at.Y = paths!.GroundAt(at with { Y = fire.Y + 0.1f });
                if (!paths.IsFree(at) || Outside(world, at) == inside || MathF.Abs(at.Y - fire.Y) > 0.7f) continue;
                // Nothing stands between it and the flames.
                if (world.Player.Feeler.Ray(at + new Vector3(0, 0.35f, 0), -Way(turn), away - 0.55f) is not null) continue;
                (best, nearest) = ((at, turn + MathF.PI + 0.8f), far);
                break;
            }
        }
        return best;
    }

    /// <summary>Where it drank last time, and whether it knows that there is no water around its home.</summary>
    private (Vector3 At, float Turn)? shore;
    private bool dry;

    /// <summary>The nearest dry place with open water right in front of it. Looking for it takes long, so the animal remembers.</summary>
    private (Vector3 At, float Turn)? AtTheWater(GameWorld world)
    {
        if (dry || shore is not null) return shore;
        dry = true;
        for (int z = -30; z <= 30 && dry; z += 3)
            for (int x = -30; x <= 30 && dry; x += 3) dry = world.Terrain.WaterAt(home.X + x, home.Z + z) is null;
        return dry ? null : shore = FindWater(world);
    }

    private (Vector3 At, float Turn)? FindWater(GameWorld world)
    {
        for (float far = 3; far < 30; far += 0.9f)
        {
            int steps = (int)(far * 4);
            for (int i = 0; i < steps; i++)
            {
                float turn = (i + Own) * MathF.Tau / steps;
                var at = home + Way(turn) * far;
                if (Depth(at) is < -0.10f or > 0.01f) continue;
                at.Y = world.Terrain.Height(at.X, at.Z);
                if (!paths!.IsFree(at) || !Outside(world, at) || world.Terrain.Normal(at.X, at.Z).Y < 0.9f) continue;
                for (int k = 0; k < 8; k++)
                {
                    float towards = k * MathF.Tau / 8;
                    if (Depth(at + Way(towards) * Height * 0.95f) > 0.03f && Depth(at + Way(towards) * 1.2f) > 0.08f) return (at, towards);
                }
            }
        }
        return null;

        float Depth(Vector3 p) => world.Terrain.WaterAt(p.X, p.Z) is { } water && Ice.Thickness(world.Climate, 0.1f, water.Flow.Length()) <= 0 ? water.Level - world.Terrain.Height(p.X, p.Z) : -1;
    }

    /// <summary>Somewhere around home that lies in the sun, or in the shade.</summary>
    private Vector3? Spot(GameWorld world, bool sunny)
    {
        var sun = Daylight.At(world.Hour, Year.Winter(world.Climate.Time)).SunDirection;
        for (int i = 0; i < 14; i++)
        {
            var at = home + Way(random.NextSingle() * MathF.Tau) * (2 + 11 * random.NextSingle());
            at.Y = world.Terrain.Height(at.X, at.Z);
            if (!paths!.IsFree(at) || !Outside(world, at) || world.Terrain.WaterAt(at.X, at.Z) is { } water && water.Level > at.Y - 0.1f) continue;
            if (world.Player.Feeler.Ray(at + new Vector3(0, 0.3f, 0), sun, 25) is null == sunny) return at;
        }
        return null;
    }
}
