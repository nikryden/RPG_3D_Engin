using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World.Lands;
using Axiom.Render;

/// <summary>Keeps the land in the distance ready to draw, beyond the ground that <see cref="Landscape"/> knows in detail.</summary>
internal sealed class Horizon(GpuDevice device, LandShape land) : IDisposable
{
    /// <summary>How many blocks can be seen in each direction.</summary>
    private const int Radius = 12;
    public static readonly Material Woods = new("woods", MaterialKind.Canopy, new(0.045f, 0.075f, 0.016f), 0.9f);
    private static readonly Material Ground = new("ground", MaterialKind.Ground, Vector3.One), Water = new("water", MaterialKind.Plain, Vector3.One);

    private sealed class Block
    {
        public Task<(BakedModel Ground, BakedModel? Water, BakedModel? Woods)>? Loading;
        public GpuModel? Ground, Water, Woods;

        public void Dispose()
        {
            Loading?.Wait();
            Ground?.Dispose();
            Water?.Dispose();
            Woods?.Dispose();
        }
    }

    private readonly Dictionary<(int X, int Z), Block> blocks = [];

    public void Update(Vector3 center, bool wait)
    {
        int cx = (int)MathF.Floor(center.X / FarLand.Block), cz = (int)MathF.Floor(center.Z / FarLand.Block);
        for (int z = cz - Radius; z <= cz + Radius; z++)
            for (int x = cx - Radius; x <= cx + Radius; x++)
            {
                if ((x - cx) * (x - cx) + (z - cz) * (z - cz) > Radius * Radius || blocks.ContainsKey((x, z))) continue;
                var (blockX, blockZ) = (x, z);
                blocks[(x, z)] = new()
                {
                    Loading = Task.Run(() =>
                    {
                        var (ground, water, woods) = FarLand.Build(land, blockX, blockZ);
                        return (new BakedModel("ground", Ground, ground), water is null ? null : new BakedModel("water", Water, water), woods is null ? null : new BakedModel("woods", Woods, woods));
                    }),
                };
            }
        int uploads = wait ? int.MaxValue : 6;
        foreach (var (key, block) in blocks)
        {
            if (Math.Max(Math.Abs(key.X - cx), Math.Abs(key.Z - cz)) > Radius + 1)
            {
                block.Dispose();
                blocks.Remove(key);
            }
            else if (block.Loading is { } task && uploads > 0 && (wait || task.IsCompleted))
            {
                var (ground, water, woods) = task.GetAwaiter().GetResult();
                (block.Ground, block.Water, block.Woods, block.Loading) = (new(device, ground), water is null ? null : new(device, water), woods is null ? null : new(device, woods), null);
                uploads--;
            }
        }
    }

    /// <summary>Everything that is not drawn in detail.</summary>
    public void AddTo(Scene scene, Func<(int X, int Z), bool> detailed)
    {
        foreach (var (key, block) in blocks)
        {
            if (block.Ground is null || detailed(key)) continue;
            scene.Add(block.Ground, Matrix4x4.Identity);
            if (block.Water is not null) scene.Water.Add(block.Water);
            if (block.Woods is not null) scene.Add(block.Woods, Matrix4x4.Identity);
        }
    }

    public void Dispose()
    {
        foreach (var block in blocks.Values) block.Dispose();
    }
}
