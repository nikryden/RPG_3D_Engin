using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Render;

/// <summary>Keeps the ground and scenery around the player ready to draw, with less detail further away.</summary>
internal sealed class Landscape(GpuDevice device, WorldMap map, ModelLibrary models) : IDisposable
{
    private const int Radius = 10, SceneryRadius = 6, UploadsPerFrame = 4;
    private static readonly Material Ground = new("ground", MaterialKind.Ground, Vector3.One);

    private sealed class Chunk
    {
        public GpuModel? Model;
        public int Step, LoadingStep;
        public Task<BakedModel>? Loading;
        public List<SceneryItem>? Scenery;
        public bool Outdated;
    }

    private readonly Dictionary<(int X, int Z), Chunk> chunks = [];

    /// <summary>Fog closes in just before the world ends.</summary>
    public static float Fog => Radius * Terrain.ChunkSize * 0.62f;
    public int Loading => chunks.Values.Count(c => c.Loading is not null);

    /// <summary>Rebuilds chunks that were edited. They stay visible as they were until the new ones are ready.</summary>
    public void Refresh(HashSet<(int X, int Z)> changed)
    {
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
                if (away <= SceneryRadius) chunk.Scenery ??= map.SceneryIn(x, z);
                if (chunk.Step == step && !chunk.Outdated || chunk.Loading is not null) continue;
                var (chunkX, chunkZ) = (x, z);
                (chunk.LoadingStep, chunk.Outdated) = (step, false);
                chunk.Loading = Task.Run(() => new BakedModel("ground", Ground, map.Terrain.BuildChunk(chunkX, chunkZ, step)));
            }

        int uploads = wait ? int.MaxValue : UploadsPerFrame;
        foreach (var (key, chunk) in chunks)
        {
            if (Math.Max(Math.Abs(key.X - cx), Math.Abs(key.Z - cz)) > Radius + 1 && chunk.Loading is null)
            {
                chunk.Model?.Dispose();
                chunks.Remove(key);
                continue;
            }
            if (chunk.Loading is null || uploads == 0 || !(wait || chunk.Loading.IsCompleted)) continue;
            // The old version stays visible until the new one is ready.
            var ready = new GpuModel(device, chunk.Loading.GetAwaiter().GetResult());
            chunk.Model?.Dispose();
            (chunk.Model, chunk.Step, chunk.Loading) = (ready, chunk.LoadingStep, null);
            uploads--;
        }
    }

    public void AddTo(Scene scene, Vector3 center)
    {
        float reach = SceneryRadius * Terrain.ChunkSize;
        foreach (var chunk in chunks.Values)
        {
            if (chunk.Model is null) continue;
            scene.Add(chunk.Model, Matrix4x4.Identity);
            if (chunk.Scenery is null) continue;
            foreach (var item in chunk.Scenery)
                if (Vector3.DistanceSquared(item.Transform.Translation, center) < reach * reach)
                    scene.Add(models[item.Model], item.Transform);
        }
    }

    public void Dispose()
    {
        foreach (var chunk in chunks.Values)
        {
            chunk.Loading?.Wait();
            chunk.Model?.Dispose();
        }
    }
}
