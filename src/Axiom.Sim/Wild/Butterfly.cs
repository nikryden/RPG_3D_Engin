using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>
/// A butterfly dances from flower to flower: it beats its wings about ten times a second, turns every few beats, glides
/// now and then, and rests on what blooms, opening and closing its wings in the sun.
/// </summary>
public sealed class Butterfly(Coat coat, Vector3 at, float own, IReadOnlyList<Vector3> flowers, Random random) : Creature(at, own * MathF.Tau, own)
{
    private const float Shy = 0.9f;

    private readonly Vector3 home = at;
    private Vector3 velocity, goal = at + new Vector3(0, 0.4f, 0);
    private float phase = own, strength, wings = 1.3f, nose, wingsBefore = 1.3f, noseBefore, steer, glide, stay = own * 14, wander, climb, roll, rollBefore;

    public Coat Coat => coat;
    /// <summary>They live from the first flowers to the last. In winter only their eggs are there.</summary>
    public bool Away { get; private set; }
    public bool Resting { get; private set; } = flowers.Count > 0;
    /// <summary>How high the wings are, in radians.</summary>
    public float WingsAt(float between) => float.Lerp(wingsBefore, wings, between);
    public float NoseAt(float between) => float.Lerp(noseBefore, nose, between);
    public float RollAt(float between) => float.Lerp(rollBefore, roll, between);

    internal void Advance(GameWorld world)
    {
        const float dt = Physics.Step;
        Remember();
        (wingsBefore, noseBefore, rollBefore) = (wings, nose, roll);
        // They live as long as something blooms, and vanish where they rest.
        bool summer = Year.Bloom(world.Climate.Time) > 0.25f && world.Climate.Mildness > 9;
        if (!summer && (Resting || flowers.Count == 0)) Away = true;
        else if (summer) Away = false;
        if (Away) return;
        // They fly in the light, in warm and dry air, and sleep with closed wings.
        bool awake = world.Climate.Temperature > 12 && world.Hour is > 7.5f and < 19.5f && world.Weather.Rain < 0.1f && world.Weather.Snowfall < 0.1f && world.Weather.Wind < 0.75f;
        bool scared = Vector3.Distance(world.Player.Position + new Vector3(0, 0.9f, 0), Position) < Shy;
        if (Resting) Rest(world, awake, scared, dt);
        else Fly(world, awake, scared, dt);
    }

    private void Rest(GameWorld world, bool awake, bool scared, float dt)
    {
        float open = awake ? 0.72f + 0.62f * MathF.Sin(world.Time * (0.7f + 0.5f * Own) + Own * 30) : 1.5f;
        wings += (open - wings) * (1 - MathF.Exp(-dt * 5));
        nose += (0.15f - nose) * (1 - MathF.Exp(-dt * 8));
        roll *= 1 - MathF.Min(dt * 8, 1);
        if (awake) stay -= dt;
        if (stay > 0 && !scared) return;
        Resting = false;
        velocity = new(0, 0.5f, 0);
        stay = scared ? 6 : 5 + 14 * random.NextSingle();
        Choose(world);
    }

    /// <summary>The next flower, or a place in the air close to home.</summary>
    private void Choose(GameWorld world)
    {
        if (flowers.Count > 0) goal = flowers[random.Next(flowers.Count)];
        else
        {
            goal = home + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * 9;
            goal.Y = Below(world, goal) + 0.5f;
        }
    }

    private static float Below(GameWorld world, Vector3 at) => MathF.Max(world.Terrain.Height(at.X, at.Z), world.Terrain.WaterAt(at.X, at.Z)?.Level ?? -1000);

    private void Fly(GameWorld world, bool awake, bool scared, float dt)
    {
        stay -= dt;
        var left = goal - Position;
        bool lands = (stay < 0 || !awake) && flowers.Count > 0;
        float near = left.Length();
        if (lands && near < 0.06f)
        {
            (Resting, Position, velocity, stay) = (true, goal, default, 4 + 16 * random.NextSingle());
            return;
        }
        if (!lands && near < 0.8f) Choose(world);

        // A few beats, then another direction. That is what makes them hard to catch.
        if ((steer -= dt) < 0)
        {
            steer = 0.12f + 0.32f * random.NextSingle();
            wander = (random.NextSingle() - 0.5f) * (lands && near < 0.7f ? 0.8f : 2.9f);
            climb = (random.NextSingle() - 0.45f) * (lands && near < 0.7f ? 0.2f : 1.5f);
            if (glide <= 0 && random.NextSingle() < 0.16f && !scared) glide = 0.25f + 0.35f * random.NextSingle();
        }
        glide -= dt;
        var way = left / MathF.Max(near, 0.01f);
        if (scared) way = Vector3.Normalize(Position - world.Player.Position - new Vector3(0, 0.6f, 0));
        float speed = lands && near < 0.7f ? 0.35f + near : 1.5f, turn = Towards(way) + wander;
        var wanted = Way(turn) * speed * (lands ? 1 : 0.9f);
        // Between knee and head above whatever is below.
        float high = Position.Y - Below(world, Position);
        wanted.Y = lands && near < 1.2f ? way.Y * speed + climb * 0.3f : climb + Math.Clamp((0.9f + 0.6f * Own - high) * 1.2f, -0.8f, 1.2f);
        if (high < 0.25f && !lands) wanted.Y = 0.9f;
        if (glide > 0) wanted = wanted with { Y = -0.28f };
        velocity += (wanted - velocity) * (1 - MathF.Exp(-dt * 6));
        // The wind takes them along a little.
        var drift = Weather.WindDirection * (world.Weather.Wind * (lands ? 0 : 0.35f));
        var step = (velocity + new Vector3(drift.X, 0, drift.Y)) * dt;
        if (step.Length() > 1e-5f && world.Player.Feeler.Ray(Position, Vector3.Normalize(step), 0.25f) is not null && near > 0.4f)
        {
            (velocity, step) = (new Vector3(-velocity.X, 0.6f, -velocity.Z), default);
            if (random.NextSingle() < 0.3f) Choose(world);
        }

        strength += ((glide > 0 ? 0 : 1) - strength) * (1 - MathF.Exp(-dt * 16));
        phase += Flutter.Beats * (0.9f + 0.2f * Own) * dt;
        // Each beat throws the body up and lets it sink again.
        var (before, _) = Flutter.Body(phase - Flutter.Beats * dt, strength);
        var (up, tilt) = Flutter.Body(phase, strength);
        Position += step + new Vector3(0, up - before, 0);
        wings = float.Lerp(0.55f, Flutter.Beat(phase), strength);
        nose = 0.25f + tilt;
        float spin = Turn(Facing, MathF.Atan2(velocity.X, velocity.Z));
        if ((velocity with { Y = 0 }).Length() > 0.1f) Facing += spin * (1 - MathF.Exp(-dt * 7));
        roll += (Math.Clamp(spin, -0.7f, 0.7f) - roll) * (1 - MathF.Exp(-dt * 8));
    }
}
