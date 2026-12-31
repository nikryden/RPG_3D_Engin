using Axiom.Core.World;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Keeps the relief of footprints on the graphics card. The ground shader reads it, see Print in ground.hlsl.</summary>
internal sealed unsafe class TraceLayer : IDisposable
{
    /// <summary>The height in meters that is stored as 1.</summary>
    public const float Highest = 0.25f;
    private const int MostBlocks = 128, BlockBytes = Traces.Block * Traces.Block * sizeof(short);

    private readonly GpuDevice device;
    private readonly SDL_GPUTexture* texture;
    private readonly SDL_GPUTransferBuffer* transfer;
    private Traces? shown;

    public TraceLayer(GpuDevice device)
    {
        this.device = device;
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16_SNORM,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET,
            width = Traces.Side,
            height = Traces.Side,
            layer_count_or_depth = 1,
            num_levels = 1,
        };
        texture = SDL_CreateGPUTexture(device.Handle, &info);
        GpuDevice.Check(texture != null);
        transfer = device.CreateTransfer(MostBlocks * BlockBytes, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
    }

    public SDL_GPUTextureSamplerBinding Binding(SDL_GPUSampler* sampler) => new() { texture = texture, sampler = sampler };

    /// <summary>Sends the blocks that changed. Must be called outside a render pass.</summary>
    public void Prepare(SDL_GPUCommandBuffer* commands, Traces? traces)
    {
        if (traces != shown)
        {
            // Start flat.
            var target = new SDL_GPUColorTargetInfo { texture = texture, load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR, store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE };
            SDL_EndGPURenderPass(SDL_BeginGPURenderPass(commands, &target, 1, null));
            shown = traces;
        }
        if (traces is null || traces.Changed.Count == 0) return;
        var blocks = traces.Changed.Take(MostBlocks).ToArray();
        var mapped = (short*)SDL_MapGPUTransferBuffer(device.Handle, transfer, true);
        GpuDevice.Check(mapped != null);
        for (int b = 0; b < blocks.Length; b++)
            for (int row = 0; row < Traces.Block; row++)
            {
                var from = traces.Row(blocks[b], row);
                var to = new Span<short>(mapped + (b * Traces.Block + row) * Traces.Block, Traces.Block);
                for (int i = 0; i < from.Length; i++) to[i] = (short)(Math.Clamp(from[i] / Highest, -1, 1) * short.MaxValue);
            }
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        var pass = SDL_BeginGPUCopyPass(commands);
        for (int b = 0; b < blocks.Length; b++)
        {
            var from = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer, offset = (uint)(b * BlockBytes), pixels_per_row = Traces.Block, rows_per_layer = Traces.Block };
            var to = new SDL_GPUTextureRegion
            {
                texture = texture, d = 1, w = Traces.Block, h = Traces.Block,
                x = (uint)(blocks[b] % Traces.Blocks * Traces.Block), y = (uint)(blocks[b] / Traces.Blocks * Traces.Block),
            };
            SDL_UploadToGPUTexture(pass, &from, &to, false);
        }
        SDL_EndGPUCopyPass(pass);
        traces.Seen(blocks);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUTexture(device.Handle, texture);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
    }
}
