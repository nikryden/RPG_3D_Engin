using Axiom.Core.Meshing;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>All animals of a world.</summary>
public sealed class Wildlife(GameWorld world, IReadOnlyDictionary<string, BakedModel> models)
{
    private readonly List<SoundEvent> sounds = [];

    public Waterlife Water { get; } = new();
    public Shorelife Shore { get; } = new(models);
    /// <summary>The dogs and cats of the people.</summary>
    public IReadOnlyList<Pet> Pets { get; private set; } = [];
    /// <summary>The herd of the farms.</summary>
    public IReadOnlyList<Pasture> Pastures { get; private set; } = [];
    internal IReadOnlyList<SoundEvent> Sounds => sounds;

    internal void Restart()
    {
        sounds.Clear();
        Water.Clear();
        Shore.Clear();
        var map = world.Map;
        Pastures = [.. map.Herds.Values.Select((c, i) => new Pasture(c, i, map.Terrain))];
        Pets = [.. map.Animals.Select((a, i) => new Pet(a.Key, a.Value, new(a.Value.X, map.Terrain.Height(a.Value.X, a.Value.Z), a.Value.Z), (i * 0.618f + 0.3f) % 1, Chance.At(29, i, a.Key.Length)))];
    }

    internal void Advance()
    {
        sounds.Clear();
        Water.Advance(world, sounds);
        Shore.Advance(world, sounds);
        foreach (var pasture in Pastures) pasture.Advance(world, sounds);
        if (world.Village.Quarters is not { } quarters) return;
        var player = new System.Numerics.Vector2(world.Player.Position.X, world.Player.Position.Z);
        foreach (var pet in Pets)
            if (quarters.Around(pet.Name, player) is { } ways) pet.Advance(world, ways, Pets, sounds);
    }
}
