using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Render;

/// <summary>Keeps the ground and scenery around the player ready to draw, with less detail further away.</summary>
internal sealed class Landscape(GpuDevice device, WorldMap map, ModelLibrary models) : IDisposable
{
    private const int Radius = 10, SceneryRadius = 6, UploadsPerFrame = 4;
    private static readonly Material Ground = new("ground", MaterialKind.Ground, Vector3.One), Water = new("water", MaterialKind.Plain, Vector3.One);

    private sealed class Chunk
    {
        public GpuModel? Model, Water;
        public int Step, LoadingStep;
        public List<Waterfall> Falls = [];
        public List<GpuModel> Stones = [];
        public Task<(BakedModel Ground, BakedModel? Water, List<Waterfall> Falls, List<BakedModel> Stones)>? Loading;
        public List<SceneryItem>? Scenery;
        public bool Outdated;
    }

    private readonly Dictionary<(int X, int Z), Chunk> chunks = [];

    /// <summary>Fog closes in just before the world ends.</summary>
    public static float Fog => Radius * Terrain.ChunkSize * 0.62f;
    /// <summary>Where grass grows. Null until it is first ready.</summary>
    public GroundGrid? Grass { get; private set; }
    private Task<GroundGrid>? grassLoading;
    private bool grassOutdated;

    /// <summary>Follows the camera, because grass is drawn around it.</summary>
    public void UpdateGrass(Vector3 eye, bool wait = false)
    {
        if (grassLoading is { } task && (wait || task.IsCompleted)) (Grass, grassLoading) = (task.GetAwaiter().GetResult(), null);
        if (grassLoading is not null || !grassOutdated && Grass is not null && Grass.Away(eye.X, eye.Z) < 12) return;
        grassOutdated = false;
        var trees = Shedding(eye);
        grassLoading = Task.Run(() => GroundGrid.Around(map.Terrain, eye.X, eye.Z, trees));
        if (wait) UpdateGrass(eye, wait);
    }

    /// <summary>The trees around a place that lose their leaves in autumn.</summary>
    private List<(Vector2 At, float Crown, float Height)> Shedding(Vector3 eye)
    {
        var found = new List<(Vector2, float, float)>();
        void Add(string name, Vector3 at, float scale)
        {
            if (!models.Has(name) || models.Baked[name] is not { IsPlant: true, Bounds: var box } model || box.Size.Y * scale < 1.4f || !model.Levels[0].Any(p => p.Material.Sheds)) return;
            found.Add((new(at.X, at.Z), MathF.Max(box.Size.X, box.Size.Z) * 0.5f * scale, box.Max.Y * scale));
        }
        foreach (var chunk in chunks.Values)
            foreach (var item in chunk.Scenery ?? [])
                if (Vector3.DistanceSquared(item.Transform.Translation, eye) < 100 * 100) Add(item.Model, item.Position, item.Scale);
        foreach (var thing in map.Things.Values) if (!thing.Loose) Add(thing.Model, map.PositionOf(thing), thing.Scale);
        return found;
    }

    public int Loading => chunks.Values.Count(c => c.Loading is not null);

    /// <summary>Rebuilds chunks that were edited. They stay visible as they were until the new ones are ready.</summary>
    public void Refresh(HashSet<(int X, int Z)> changed)
    {
        grassOutdated |= changed.Count > 0;
        foreach (var key in changed)
            if (chunks.TryGetValue(key, out var chunk)) (chunk.Outdated, chunk.Scenery) = (true, null);
        changed.Clear();
    }

    /// <summary>The trees and rocks in a chunk that is loaded.</summary>
    public IReadOnlyList<SceneryItem> SceneryNear((int X, int Z) chunk) =>
        chunks.TryGetValue(chunk, out var c) && c.Scenery is { } items ? items : [];

    public void Update(Vector3 center, bool wait = false)
    {
        int cx = (int)MathF.Floor(center.X / Terrain.ChunkSize), cz = (int)MathF.Floor(center.Z / Terrain.ChunkSize);
        for (int z = cz - Radius; z <= cz + Radius; z++)
            for (int x = cx - Radius; x <= cx + Radius; x++)
            {
                int away = Math.Max(Math.Abs(x - cx), Math.Abs(z - cz));
                if (!chunks.TryGetValue((x, z), out var chunk)) chunks[(x, z)] = chunk = new();
                int step = away <= 1 ? 1 : away <= 3 ? 2 : away <= 6 ? 4 : 8;
                // Coarse ground would close a river bed and cut the ledges off waterfalls.
                if (map.Terrain.Edits.HasWater(x, z)) step = 1;
                if (away <= SceneryRadius) chunk.Scenery ??= map.SceneryIn(x, z);
                if (chunk.Step == step && !chunk.Outdated || chunk.Loading is not null) continue;
                var (chunkX, chunkZ) = (x, z);
                (chunk.LoadingStep, chunk.Outdated) = (step, false);
                chunk.Loading = Task.Run(() => (new BakedModel("ground", Ground, map.Terrain.BuildChunk(chunkX, chunkZ, step)),
                    Waters.Build(map.Terrain, chunkX, chunkZ, map.Mud) is { } water ? new BakedModel("water", Water, water) : null,
                    map.Terrain.Edits.HasWater(chunkX, chunkZ) ? FallsIn(chunkX, chunkZ) : [], StoneField.Build(map.Terrain, chunkX, chunkZ)));
            }

        int uploads = wait ? int.MaxValue : UploadsPerFrame;
        foreach (var (key, chunk) in chunks)
        {
            if (Math.Max(Math.Abs(key.X - cx), Math.Abs(key.Z - cz)) > Radius + 1 && chunk.Loading is null)
            {
                chunk.Model?.Dispose();
                chunk.Water?.Dispose();
                foreach (var old in chunk.Stones) old.Dispose();
                chunks.Remove(key);
                continue;
            }
            if (chunk.Loading is null || uploads == 0 || !(wait || chunk.Loading.IsCompleted)) continue;
            // The old version stays visible until the new one is ready.
            (var ground, var water, chunk.Falls, var stones) = chunk.Loading.GetAwaiter().GetResult();
            var ready = new GpuModel(device, ground);
            chunk.Model?.Dispose();
            chunk.Water?.Dispose();
            foreach (var old in chunk.Stones) old.Dispose();
            chunk.Stones = [.. stones.Select(s => new GpuModel(device, s))];
            chunk.Water = water is null ? null : new(device, water);
            (chunk.Model, chunk.Step, chunk.Loading) = (ready, chunk.LoadingStep, null);
            uploads--;
        }
    }

    private List<Waterfall> FallsIn(int x, int z) => Waterfalls.Between(map.Terrain, x * Terrain.ChunkSize, z * Terrain.ChunkSize,
        (x + 1) * Terrain.ChunkSize - 1, (z + 1) * Terrain.ChunkSize - 1);

    private readonly List<(Vector4 Place, Vector2 Flow)> streams = [];
    private (int, int) streamsAround = (int.MinValue, 0);

    /// <summary>Places on flowing water near somebody, for the vapor in the cold.</summary>
    private void FindStreams(Vector3 center)
    {
        const int Cell = 3, Sight = 36;
        var here = ((int)MathF.Floor(center.X / 4), (int)MathF.Floor(center.Z / 4));
        if (here == streamsAround) return;
        streamsAround = here;
        streams.Clear();
        int x0 = (int)MathF.Floor(center.X / Cell), z0 = (int)MathF.Floor(center.Z / Cell);
        for (int z = z0 - Sight / Cell; z <= z0 + Sight / Cell; z++)
            for (int x = x0 - Sight / Cell; x <= x0 + Sight / Cell; x++)
                if (map.Terrain.WaterAt(x * Cell, z * Cell) is { } water && water.Level - map.Terrain.Height(x * Cell, z * Cell) > 0.08f && water.Flow.Length() > 0.08f)
                    streams.Add((new(x * Cell, water.Level, z * Cell, Terrain.Smooth(Sight, Sight * 0.55f, Vector2.Distance(new(x * Cell, z * Cell), new(center.X, center.Z)))), water.Flow));
    }

    public void AddTo(Scene scene, Vector3 center)
    {
        float cold = Terrain.Smooth(2, -5, scene.Nature.Cold.X);
        if (cold > 0)
        {
            FindStreams(center);
            foreach (var (place, flow) in streams) if (place.W > 0.01f) scene.Vapors.Add((place with { W = place.W * cold }, flow));
        }
        float reach = SceneryRadius * Terrain.ChunkSize;
        foreach (var chunk in chunks.Values)
        {
            if (chunk.Model is null) continue;
            scene.Add(chunk.Model, Matrix4x4.Identity);
            if (chunk.Water is not null) scene.Water.Add(chunk.Water);
            scene.Falls.AddRange(chunk.Falls);
            foreach (var stones in chunk.Stones) scene.Add(stones, Matrix4x4.Identity);
            if (chunk.Scenery is null) continue;
            foreach (var item in chunk.Scenery)
                if (Vector3.DistanceSquared(item.Transform.Translation, center) < reach * reach)
                    scene.Add(models[item.Model], item.Transform, item.Water);
        }
    }

    public void Dispose()
    {
        grassLoading?.Wait();
        foreach (var chunk in chunks.Values)
        {
            chunk.Loading?.Wait();
            chunk.Model?.Dispose();
            chunk.Water?.Dispose();
            foreach (var old in chunk.Stones) old.Dispose();
        }
    }
}
