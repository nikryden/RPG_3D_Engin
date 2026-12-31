using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Draws grass around the camera. The blades themselves are made in grass.hlsl; here is decided how many and where.</summary>
internal sealed unsafe class GrassLayer : IDisposable
{
    private const float TileSize = 8, Reach = 58, FlowerReach = 48;
    private const int BladesPerTile = 24_000, FlowersPerTile = 640, FlowerCorners = 72, LeavesPerTile = 2600, LeafCorners = 12;
    /// <summary>Parts per blade: near, further, far.</summary>
    private static readonly int[] Detail = [4, 2, 1];
    private static readonly Material Look = new("grass", MaterialKind.Grass, Vector3.One);

    [InlineArray(16)] private struct Spots { private Vector4 first; }

    /// <summary>Must match the Tile block in grass.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TileUniforms
    {
        public Vector4 Field, Place;
        public Spots Pressed;
    }

    private readonly GpuDevice device;
    private readonly SDL_GPUBuffer* grid, indices;
    private readonly SDL_GPUTransferBuffer* transfer;
    private readonly uint[] firstIndex = new uint[Detail.Length], indexCount = new uint[Detail.Length];
    private readonly Pipelines pipelines;
    private readonly List<Vector4> flowers = [], leaves = [];
    private GroundGrid? loaded;

    public GrassLayer(GpuDevice device, Pipelines pipelines)
    {
        (this.device, this.pipelines) = (device, pipelines);
        int size = GroundGrid.Side * GroundGrid.Side * GroundGrid.Numbers * sizeof(uint);
        var info = new SDL_GPUBufferCreateInfo { size = (uint)size, usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ };
        grid = SDL_CreateGPUBuffer(device.Handle, &info);
        GpuDevice.Check(grid != null);
        transfer = device.CreateTransfer(size, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);

        var all = new List<uint>();
        for (int d = 0; d < Detail.Length; d++)
        {
            firstIndex[d] = (uint)all.Count;
            uint parts = (uint)Detail[d];
            for (uint i = 0; i < parts - 1; i++) all.AddRange([i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 2, i * 2 + 1, i * 2 + 3]);
            all.AddRange([parts * 2 - 2, parts * 2 - 1, parts * 2]);
            indexCount[d] = (uint)all.Count - firstIndex[d];
        }
        indices = device.Upload<uint>([.. all], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
    }

    /// <summary>Sends the ground heights when they changed. Must be called outside a render pass.</summary>
    public void Prepare(SDL_GPUCommandBuffer* commands, GroundGrid? ground)
    {
        if (ground is null || ground == loaded) return;
        var mapped = (void*)SDL_MapGPUTransferBuffer(device.Handle, transfer, true);
        GpuDevice.Check(mapped != null);
        ground.Data.CopyTo(new Span<uint>(mapped, ground.Data.Length));
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var to = new SDL_GPUBufferRegion { buffer = grid, size = (uint)ground.Data.Length * sizeof(uint) };
        SDL_UploadToGPUBuffer(pass, &from, &to, true);
        SDL_EndGPUCopyPass(pass);
        loaded = ground;
    }

    /// <summary>Returns the number of triangles.</summary>
    public long Draw(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, Scene scene, ViewUniforms view)
    {
        if (scene.Grass is null || loaded is null) return 0;
        var eye = view.Eye.AsVector3();
        var storage = grid;
        SDL_BindGPUVertexStorageBuffers(pass, 0, &storage, 1);
        var binding = new SDL_GPUBufferBinding { buffer = indices };
        SDL_BindGPUIndexBuffer(pass, &binding, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
        var surface = SurfaceUniforms.Of(Look);
        SDL_PushGPUFragmentUniformData(commands, 1, (nint)(&surface), (uint)sizeof(SurfaceUniforms));

        var tile = new TileUniforms { Field = new(loaded.X, loaded.Z, GroundGrid.Side, BladesPerTile) };
        for (int i = 0; i < Math.Min(scene.Pressed.Count, 16); i++) tile.Pressed[i] = scene.Pressed[i];
        Span<Vector4> planes = stackalloc Vector4[6];
        Views.Planes(view.ViewProjection, false, planes);
        long triangles = 0;
        flowers.Clear();
        leaves.Clear();
        bool littered = scene.Nature.Strewn is { X: > 0.01f } or { W: > 0.01f };
        int x0 = (int)MathF.Floor((eye.X - Reach) / TileSize), x1 = (int)MathF.Floor((eye.X + Reach) / TileSize);
        int z0 = (int)MathF.Floor((eye.Z - Reach) / TileSize), z1 = (int)MathF.Floor((eye.Z + Reach) / TileSize);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float left = x * TileSize, front = z * TileSize;
                int gx = (int)left - loaded.X, gz = (int)front - loaded.Z, last = GroundGrid.Side - (int)TileSize - 1;
                if (gx < 0 || gz < 0 || gx > last || gz > last) continue;
                float Height(int dx, int dz) => BitConverter.UInt32BitsToSingle(loaded.Data[((gz + dz) * GroundGrid.Side + gx + dx) * GroundGrid.Numbers]);
                float a = Height(0, 0), b = Height(8, 0), c = Height(0, 8), d = Height(8, 8), middle = Height(4, 4);
                float low = MathF.Min(MathF.Min(MathF.Min(a, b), MathF.Min(c, d)), middle), high = MathF.Max(MathF.Max(MathF.Max(a, b), MathF.Max(c, d)), middle);
                var center = new Vector3(left + TileSize / 2, (low + high) / 2, front + TileSize / 2);
                float radius = TileSize * 0.75f + (high - low) / 2 + 1.5f; // reeds are tall
                if (littered && Vector3.Distance(eye, center) is var far && far < FlowerReach && Views.Sees(planes, center + new Vector3(0, 4, 0), radius + 4)
                    && loaded.HasTrees(gx, gz, (int)TileSize)) leaves.Add(new(left, front, MathF.Max(far - TileSize * 0.75f, 0), 0)); // some still fall
                if (!Views.Sees(planes, center, radius)) continue;
                var nearest = Vector3.Clamp(eye, new(left, low, front), new(left + TileSize, high + 0.3f, front + TileSize));
                float distance = Vector3.Distance(eye, nearest);
                if (distance > Reach) continue;

                // The same rule as in the shader, which drops single blades by their own distance.
                float keep = 1 / (1 + distance * distance / 81);
                uint count = (uint)(BladesPerTile * keep);
                int detail = distance < 9 ? 0 : distance < 24 ? 1 : 2;
                tile.Place = new(left, front, TileSize, Detail[detail]);
                SDL_PushGPUVertexUniformData(commands, 2, (nint)(&tile), (uint)sizeof(TileUniforms));
                SDL_DrawGPUIndexedPrimitives(pass, indexCount[detail], count, firstIndex[detail], 0, 0);
                triangles += indexCount[detail] / 3 * count;
                // Flowers stand between the blades, and need more triangles each.
                if (distance < FlowerReach) flowers.Add(new(left, front, distance, 0));
            }
        if (scene.Nature.Strewn.Y > 0) triangles += Scatter(commands, pass, tile, flowers, pipelines.Flowers, FlowerCorners, FlowersPerTile, 400);
        return triangles + Scatter(commands, pass, tile, leaves, pipelines.Litter, LeafCorners, LeavesPerTile, 300);
    }

    /// <summary>Draws many small things on some tiles, fewer of them far away.</summary>
    private long Scatter(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, TileUniforms tile, List<Vector4> tiles, SDL_GPUGraphicsPipeline* pipeline,
        uint corners, int perTile, float thinning)
    {
        if (tiles.Count == 0) return 0;
        long triangles = 0;
        var points = grid;
        SDL_BindGPUGraphicsPipeline(pass, pipeline);
        SDL_BindGPUVertexStorageBuffers(pass, 0, &points, 1);
        foreach (var f in tiles)
        {
            tile.Place = new(f.X, f.Y, TileSize, perTile);
            SDL_PushGPUVertexUniformData(commands, 2, (nint)(&tile), (uint)sizeof(TileUniforms));
            uint count = (uint)(perTile / (1 + f.Z * f.Z / thinning));
            SDL_DrawGPUPrimitives(pass, corners, count, 0, 0);
            triangles += corners / 3 * count;
        }
        return triangles;
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(device.Handle, grid);
        SDL_ReleaseGPUBuffer(device.Handle, indices);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
    }
}
