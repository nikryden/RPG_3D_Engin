using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Owns the SDL library and the graphics card connection. Works without a window.</summary>
public sealed unsafe class GpuDevice : IDisposable
{
    internal SDL_GPUDevice* Handle { get; }
    internal SDL_GPUShaderFormat ShaderFormat { get; }
    public string Backend => SDL_GetGPUDeviceDriver(Handle) ?? "unknown";

    public GpuDevice(bool debug = false)
    {
        Check(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));
        ShaderFormat = OperatingSystem.IsWindows()
            ? SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_DXIL
            : SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV;
        Handle = SDL_CreateGPUDevice(ShaderFormat, debug, (byte*)null);
        Check(Handle != null);
    }

    internal static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException($"SDL: {SDL_GetError()}");
    }

    internal SDL_GPUTransferBuffer* CreateTransfer(int size, SDL_GPUTransferBufferUsage usage)
    {
        var info = new SDL_GPUTransferBufferCreateInfo { size = (uint)size, usage = usage };
        var buffer = SDL_CreateGPUTransferBuffer(Handle, &info);
        Check(buffer != null);
        return buffer;
    }

    /// <summary>Copies data into a new buffer in graphics memory.</summary>
    internal SDL_GPUBuffer* Upload<T>(ReadOnlySpan<T> data, SDL_GPUBufferUsageFlags usage) where T : unmanaged
    {
        int size = data.Length * sizeof(T);
        var info = new SDL_GPUBufferCreateInfo { size = (uint)size, usage = usage };
        var buffer = SDL_CreateGPUBuffer(Handle, &info);
        Check(buffer != null);

        var transfer = CreateTransfer(size, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
        var mapped = (void*)SDL_MapGPUTransferBuffer(Handle, transfer, false);
        Check(mapped != null);
        data.CopyTo(new Span<T>(mapped, data.Length));
        SDL_UnmapGPUTransferBuffer(Handle, transfer);

        var commands = SDL_AcquireGPUCommandBuffer(Handle);
        Check(commands != null);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var to = new SDL_GPUBufferRegion { buffer = buffer, size = (uint)size };
        SDL_UploadToGPUBuffer(pass, &from, &to, false);
        SDL_EndGPUCopyPass(pass);
        Check(SDL_SubmitGPUCommandBuffer(commands));
        SDL_ReleaseGPUTransferBuffer(Handle, transfer);
        return buffer;
    }

    /// <summary>Copies RGBA pixels into a new texture.</summary>
    internal SDL_GPUTexture* CreatePicture(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = (uint)width,
            height = (uint)height,
            layer_count_or_depth = 1,
            num_levels = 1,
        };
        var texture = SDL_CreateGPUTexture(Handle, &info);
        Check(texture != null);
        var transfer = CreateTransfer(rgba.Length, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
        var mapped = (void*)SDL_MapGPUTransferBuffer(Handle, transfer, false);
        Check(mapped != null);
        rgba.CopyTo(new(mapped, rgba.Length));
        SDL_UnmapGPUTransferBuffer(Handle, transfer);
        var commands = SDL_AcquireGPUCommandBuffer(Handle);
        Check(commands != null);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer };
        var to = new SDL_GPUTextureRegion { texture = texture, w = (uint)width, h = (uint)height, d = 1 };
        SDL_UploadToGPUTexture(pass, &from, &to, false);
        SDL_EndGPUCopyPass(pass);
        Check(SDL_SubmitGPUCommandBuffer(commands));
        SDL_ReleaseGPUTransferBuffer(Handle, transfer);
        return texture;
    }

    public void Dispose()
    {
        SDL_WaitForGPUIdle(Handle);
        SDL_DestroyGPUDevice(Handle);
        SDL_Quit();
    }
}
