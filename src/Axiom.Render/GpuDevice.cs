using Axiom.Core.Imaging;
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

    private readonly Dictionary<Image, nint> pictures = new(ReferenceEqualityComparer.Instance);
    private static readonly Image White = new(1, 1, [255, 255, 255, 255]);

    /// <summary>The texture of a picture, made once and with smaller copies for a distance. Nothing gives plain white.</summary>
    internal SDL_GPUTexture* PictureOf(Image? image)
    {
        image ??= White;
        if (pictures.TryGetValue(image, out nint known)) return (SDL_GPUTexture*)known;
        var texture = CreatePicture(image.Rgba, image.Width, image.Height, colors: true);
        pictures[image] = (nint)texture;
        return texture;
    }

    /// <summary>Copies RGBA pixels into a new texture. Pictures of colors are made linear when read, and get smaller copies.</summary>
    internal SDL_GPUTexture* CreatePicture(ReadOnlySpan<byte> rgba, int width, int height, bool colors = false)
    {
        uint levels = colors ? (uint)System.Numerics.BitOperations.Log2((uint)Math.Max(width, height)) + 1 : 1;
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = colors ? SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM_SRGB : SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER | (levels > 1 ? SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET : 0),
            width = (uint)width,
            height = (uint)height,
            layer_count_or_depth = 1,
            num_levels = levels,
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
        if (levels > 1) SDL_GenerateMipmapsForGPUTexture(commands, texture);
        Check(SDL_SubmitGPUCommandBuffer(commands));
        SDL_ReleaseGPUTransferBuffer(Handle, transfer);
        return texture;
    }

    public void Dispose()
    {
        SDL_WaitForGPUIdle(Handle);
        foreach (nint texture in pictures.Values) SDL_ReleaseGPUTexture(Handle, (SDL_GPUTexture*)texture);
        SDL_DestroyGPUDevice(Handle);
        SDL_Quit();
    }
}
