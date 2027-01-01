using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.Meshing;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>Water lilies, frogs at the shore and butterflies around flowers. Like the fish, all of it follows from the place alone.</summary>
public sealed class Shorelife(IReadOnlyDictionary<string, BakedModel> models)
{
    private const float Cell = 12, Near = 40, Far = 54;

    private sealed record Patch(List<Lily> Lilies, List<Frog> Frogs, List<Butterfly> Butterflies);

    private readonly Dictionary<(int X, int Z), Patch> cells = [];
    private int wait;
    /// <summary>Everything that blooms, by the cell where it stands.</summary>
    private ILookup<(int X, int Z), Thing>? blooming;

    public IReadOnlyList<Lily> Lilies { get; private set; } = [];
    public IReadOnlyList<Frog> Frogs { get; private set; } = [];
    public IReadOnlyList<Butterfly> Butterflies { get; private set; } = [];

    internal void Clear()
    {
        cells.Clear();
        (Lilies, Frogs, Butterflies, wait, blooming) = ([], [], [], 0, null);
    }

    internal void Advance(GameWorld world, List<SoundEvent> sounds)
    {
        if (--wait <= 0) (wait, _) = (30, Settle(world));
        foreach (var frog in Frogs) frog.Advance(world, sounds);
        foreach (var butterfly in Butterflies) butterfly.Advance(world);
    }

    private bool Settle(GameWorld world)
    {
        var at = world.Player.Position;
        bool changed = false;
        foreach (var key in cells.Keys.Where(k => Away(k, at) > Far).ToList()) changed |= cells.Remove(key);
        int reach = (int)(Near / Cell) + 1, cx = (int)MathF.Floor(at.X / Cell), cz = (int)MathF.Floor(at.Z / Cell);
        for (int z = cz - reach; z <= cz + reach; z++)
            for (int x = cx - reach; x <= cx + reach; x++)
                if (!cells.ContainsKey((x, z)) && Away((x, z), at) <= Near) (cells[(x, z)], changed) = (Grow(world, x, z), true);
        if (!changed) return false;
        var order = cells.OrderBy(c => c.Key).Select(c => c.Value).ToList();
        (Lilies, Frogs, Butterflies) = ([.. order.SelectMany(p => p.Lilies)], [.. order.SelectMany(p => p.Frogs)], [.. order.SelectMany(p => p.Butterflies)]);
        return true;
    }

    private static float Away((int X, int Z) cell, Vector3 from) => new Vector2((cell.X + 0.5f) * Cell - from.X, (cell.Z + 0.5f) * Cell - from.Z).Length();

    private Patch Grow(GameWorld world, int x, int z)
    {
        var terrain = world.Terrain;
        var random = Chance.At(13, x, z);
        var lilies = Core.World.Lilies.In(terrain, x * Cell, z * Cell, Cell);
        var frogs = new List<Frog>();
        // At the shore: barely above calm water that gets deeper close by.
        float shore = 0;
        for (int i = 0; i < 60; i++)
        {
            float px = (x + random.NextSingle()) * Cell, pz = (z + random.NextSingle()) * Cell, own = random.NextSingle();
            if (terrain.WaterAt(px, pz) is not { } water || water.Flow.LengthSquared() > 0.15f * 0.15f) continue;
            float height = terrain.Height(px, pz), depth = water.Level - height;
            if (depth is < -0.16f or > 0.015f || terrain.Normal(px, pz).Y < 0.86f) continue;
            shore++;
            if (frogs.Count >= 3 || random.NextSingle() < 0.45f || frogs.Any(f => Vector2.Distance(new(f.Position.X, f.Position.Z), new(px, pz)) < 1.2f)) continue;
            var normal = terrain.Normal(px, pz);
            frogs.Add(new(new(px, height, pz), MathF.Atan2(normal.X, normal.Z) + (own - 0.5f) * 1.6f, own, null, Chance.At(17 + i, x, z)));
        }
        foreach (var pad in lilies.Where(l => !l.Flower && l.Scale > 1.05f))
            if (frogs.Count < 4 && random.NextSingle() < 0.14f)
                frogs.Add(new(pad.Position, random.NextSingle() * MathF.Tau, random.NextSingle() * 0.7f, pad, Chance.At(19 + frogs.Count, x, z)));

        return new(lilies, frogs, Hatch(world, x, z, random, lilies, shore > 0));
    }

    /// <summary>Where flowers bloom, and a few over open grass and at the water.</summary>
    private List<Butterfly> Hatch(GameWorld world, int x, int z, Random random, List<Lily> lilies, bool shore)
    {
        var flowers = new List<Vector3>();
        blooming ??= world.Map.Things.Values.Where(t => models.TryGetValue(t.Model, out var model) && Blooms(t.Model, model)).ToLookup(t => ((int)MathF.Floor(t.X / Cell), (int)MathF.Floor(t.Z / Cell)));
        foreach (var thing in blooming[(x, z)])
        {
            var model = models[thing.Model];
            var place = world.Map.PositionOf(thing);
            // On the outer flowers of the plant.
            for (int i = 0; i < 2; i++)
            {
                var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
                float wide = MathF.Min(model.Bounds.Size.X, model.Bounds.Size.Z) * 0.22f * random.NextSingle();
                flowers.Add(place + new Vector3(sin * wide, model.Bounds.Max.Y * (0.90f - 0.10f * random.NextSingle()), cos * wide) * thing.Scale);
            }
        }
        flowers.AddRange(lilies.Where(l => l.Flower).Take(3).Select(l => l.Position + new Vector3(0, 0.035f * l.Scale, 0)));
        int count = flowers.Count > 3 ? 2 + random.Next(3) : flowers.Count > 0 ? 1 + random.Next(2) : random.NextSingle() < (shore ? 0.7f : 0.22f) ? 1 + random.Next(2) : 0;
        var born = new List<Butterfly>();
        for (int i = 0; i < count; i++)
        {
            float own = random.NextSingle();
            Vector3 at;
            if (flowers.Count > 0) at = flowers[random.Next(flowers.Count)];
            else
            {
                float px = (x + random.NextSingle()) * Cell, pz = (z + random.NextSingle()) * Cell;
                at = new(px, MathF.Max(world.Terrain.Height(px, pz), world.Terrain.WaterAt(px, pz)?.Level ?? -1000) + 0.8f, pz);
            }
            born.Add(new((Coat)((int)Coat.Brimstone + random.Next(4)), at, own, flowers, Chance.At(23 + i, x, z)));
        }
        return born;
    }

    private static bool Blooms(string name, BakedModel model) => name.StartsWith("garden/") && model.Levels[0].Any(p => p.Material.Kind == Core.Sdf.MaterialKind.Petal);
}
