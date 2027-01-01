using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>
/// Shafts that go down below the ground (models with a 'pit' line). The ground itself has no holes, so what is thrown in
/// is taken through it here, falls down the shaft for real, and lands in the water.
/// </summary>
public sealed class Wells(GameWorld world)
{
    /// <summary>The middle of each at the height of the ground. W is its radius.</summary>
    private readonly List<(Vector4 Mouth, float Water)> all = [];
    private readonly HashSet<LooseBody> sunk = [];

    internal void Restart()
    {
        all.Clear();
        sunk.Clear();
        foreach (var thing in world.Map.Things.Values)
            if (!thing.Loose && world.Models.TryGetValue(thing.Model, out var model) && model.Pit is { } pit && world.Map.PositionOf(thing) is var at)
                all.Add((new(at, pit.X * thing.Scale), at.Y - pit.Y * thing.Scale));
    }

    /// <summary>Tells what fell in. Returns the splashes of this step.</summary>
    internal void Advance(List<SoundEvent> sounds)
    {
        foreach (var body in world.Physics.Loose)
        {
            if (body == world.Carrying || !body.Awake) continue;
            var c = body.Center;
            foreach (var (mouth, water) in all)
            {
                if (new Vector2(c.X - mouth.X, c.Z - mouth.Z).Length() > mouth.W) continue;
                float low = body.Radius;
                if (c.Y > mouth.Y - 0.3f && c.Y < mouth.Y + low + 0.15f)
                {
                    // Too big things stay on the rim, as in life.
                    if (low > mouth.W * 0.95f) continue;
                    var speed = body.Velocity;
                    body.MoveTo(body.Position - new Vector3(c.X - mouth.X, c.Y - mouth.Y + low + 0.25f, c.Z - mouth.Z));
                    body.Velocity = new(speed.X * 0.2f, MathF.Min(speed.Y, -2), speed.Z * 0.2f);
                }
                else if (c.Y < water)
                {
                    // Heavy and wet, it sinks slowly to the bottom.
                    if (sunk.Add(body)) sounds.Add(new(SoundKind.Splash, new(mouth.X, water, mouth.Z), Math.Clamp(-body.Velocity.Y / 9, 0.3f, 1), body.Mass));
                    body.Velocity *= 0.90f;
                }
            }
        }
    }
}
