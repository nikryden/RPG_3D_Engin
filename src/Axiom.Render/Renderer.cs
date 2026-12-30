using System.Numerics;
using System.Runtime.InteropServices;
using Axiom.Core;
using Axiom.Core.Imaging;
using Axiom.Core.Meshing;
using SDL;
using Vortice.Dxc;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Draws models into an off-screen picture, which is then shown in a window or saved.</summary>
public sealed unsafe class Renderer : IDisposable
{
    private const SDL_GPUTextureFormat ColorFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
    private const SDL_GPUTextureFormat DepthFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT;
    private const SDL_GPUSampleCount Samples = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_4;

    /// <summary>Must match the Surface block in surface.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SurfaceUniforms
    {
        public Vector4 CameraPosition, SunDirection, SunColor, SkyColor, GroundColor;
        public Vector4 LampPosition, LampColor, BaseColor, Look;
    }

    private readonly GpuDevice device;
    private readonly SDL_GPUGraphicsPipeline* pipeline;
    private SDL_GPUTexture* multisampled, depth;
    internal SDL_GPUTexture* Picture { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    // Dusk: low blue sky light and a faint warm sun.
    public Vector3 SunDirection { get; set; } = Vector3.Normalize(new(-0.6f, 0.45f, 0.5f));
    public Vector3 SunColor { get; set; } = new(0.55f, 0.42f, 0.36f);
    public Vector3 SkyColor { get; set; } = new(0.09f, 0.13f, 0.22f);
    public Vector3 GroundColor { get; set; } = new(0.035f, 0.03f, 0.03f);
    public Vector3 Background { get; set; } = new(0.075f, 0.09f, 0.13f);

    public Renderer(GpuDevice device)
    {
        this.device = device;
        pipeline = CreatePipeline();
    }

    public void Resize(int width, int height)
    {
        if (width == Width && height == Height) return;
        ReleaseTargets();
        (Width, Height) = (width, height);
        multisampled = CreateTarget(ColorFormat, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET, Samples);
        depth = CreateTarget(DepthFormat, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET, Samples);
        Picture = CreateTarget(ColorFormat,
            SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1);
    }

    /// <summary>Renders one picture and copies it back from the graphics card.</summary>
    public Image Capture(GpuModel model, OrbitCamera camera, int width, int height)
    {
        Resize(width, height);
        var commands = SDL_AcquireGPUCommandBuffer(device.Handle);
        GpuDevice.Check(commands != null);
        Draw(commands, model, camera);

        int size = width * height * 4;
        var transfer = device.CreateTransfer(size, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTextureRegion { texture = Picture, w = (uint)width, h = (uint)height, d = 1 };
        var to = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer };
        SDL_DownloadFromGPUTexture(pass, &from, &to);
        SDL_EndGPUCopyPass(pass);

        var fence = SDL_SubmitGPUCommandBufferAndAcquireFence(commands);
        GpuDevice.Check(fence != null);
        GpuDevice.Check(SDL_WaitForGPUFences(device.Handle, true, &fence, 1));
        SDL_ReleaseGPUFence(device.Handle, fence);

        var pixels = new byte[size];
        var mapped = (void*)SDL_MapGPUTransferBuffer(device.Handle, transfer, false);
        GpuDevice.Check(mapped != null);
        new ReadOnlySpan<byte>(mapped, size).CopyTo(pixels);
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
        return new(width, height, pixels);
    }

    internal void Draw(SDL_GPUCommandBuffer* commands, GpuModel model, OrbitCamera camera)
    {
        var color = new SDL_GPUColorTargetInfo
        {
            texture = multisampled,
            resolve_texture = Picture,
            clear_color = new() { r = Background.X, g = Background.Y, b = Background.Z, a = 1 },
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_RESOLVE,
            cycle = true,
            cycle_resolve_texture = true,
        };
        var depthTarget = new SDL_GPUDepthStencilTargetInfo
        {
            texture = depth,
            clear_depth = 1,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            cycle = true,
        };
        var pass = SDL_BeginGPURenderPass(commands, &color, 1, &depthTarget);
        SDL_BindGPUGraphicsPipeline(pass, pipeline);

        var viewProjection = camera.ViewProjection((float)Width / Height);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&viewProjection), (uint)sizeof(Matrix4x4));

        var vertices = new SDL_GPUBufferBinding { buffer = model.Vertices };
        var indices = new SDL_GPUBufferBinding { buffer = model.Indices };
        SDL_BindGPUVertexBuffers(pass, 0, &vertices, 1);
        SDL_BindGPUIndexBuffer(pass, &indices, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);

        var surface = new SurfaceUniforms
        {
            CameraPosition = new(camera.Position, 1),
            SunDirection = new(SunDirection, 0),
            SunColor = new(SunColor, 0),
            SkyColor = new(SkyColor, 0),
            GroundColor = new(GroundColor, 0),
            LampPosition = new(model.Light?.Position ?? Vector3.Zero, 1),
            LampColor = new(model.Light is { } lamp ? lamp.Color * lamp.Power : Vector3.Zero, 0),
        };
        foreach (var draw in model.Draws)
        {
            var m = draw.Material;
            surface.BaseColor = new(m.Color, 1);
            surface.Look = new((float)m.Kind, m.Roughness, m.Scale, m.Glow);
            SDL_PushGPUFragmentUniformData(commands, 0, (nint)(&surface), (uint)sizeof(SurfaceUniforms));
            SDL_DrawGPUIndexedPrimitives(pass, draw.IndexCount, 1, draw.FirstIndex, draw.VertexOffset, 0);
        }
        SDL_EndGPURenderPass(pass);
    }

    private SDL_GPUTexture* CreateTarget(SDL_GPUTextureFormat format, SDL_GPUTextureUsageFlags usage, SDL_GPUSampleCount samples)
    {
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = (uint)Width,
            height = (uint)Height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = samples,
        };
        var texture = SDL_CreateGPUTexture(device.Handle, &info);
        GpuDevice.Check(texture != null);
        return texture;
    }

    private SDL_GPUShader* CreateShader(DxcShaderStage stage, ReadOnlySpan<byte> entry)
    {
        byte[] code = ShaderCompiler.Compile("surface.hlsl", stage,
            System.Text.Encoding.UTF8.GetString(entry), device.ShaderFormat);
        fixed (byte* codePointer = code, entryPointer = entry)
        {
            var info = new SDL_GPUShaderCreateInfo
            {
                code = codePointer,
                code_size = (nuint)code.Length,
                entrypoint = entryPointer,
                format = device.ShaderFormat,
                stage = stage == DxcShaderStage.Vertex
                    ? SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX : SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT,
                num_uniform_buffers = 1,
            };
            var shader = SDL_CreateGPUShader(device.Handle, &info);
            GpuDevice.Check(shader != null);
            return shader;
        }
    }

    private SDL_GPUGraphicsPipeline* CreatePipeline()
    {
        var vertex = CreateShader(DxcShaderStage.Vertex, "VertexMain"u8);
        var fragment = CreateShader(DxcShaderStage.Pixel, "FragmentMain"u8);
        var layout = new SDL_GPUVertexBufferDescription
        {
            pitch = (uint)sizeof(Vertex),
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[2];
        for (uint i = 0; i < 2; i++)
            attributes[i] = new()
            {
                location = i,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
                offset = i * (uint)sizeof(Vector3),
            };
        var target = new SDL_GPUColorTargetDescription { format = ColorFormat };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vertex,
            fragment_shader = fragment,
            vertex_input_state = new()
            {
                vertex_buffer_descriptions = &layout,
                num_vertex_buffers = 1,
                vertex_attributes = attributes,
                num_vertex_attributes = 2,
            },
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            rasterizer_state = new()
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                enable_depth_clip = true,
            },
            multisample_state = new() { sample_count = Samples },
            depth_stencil_state = new()
            {
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
                enable_depth_test = true,
                enable_depth_write = true,
            },
            target_info = new()
            {
                color_target_descriptions = &target,
                num_color_targets = 1,
                depth_stencil_format = DepthFormat,
                has_depth_stencil_target = true,
            },
        };
        var result = SDL_CreateGPUGraphicsPipeline(device.Handle, &info);
        GpuDevice.Check(result != null);
        SDL_ReleaseGPUShader(device.Handle, vertex);
        SDL_ReleaseGPUShader(device.Handle, fragment);
        return result;
    }

    private void ReleaseTargets()
    {
        if (Picture == null) return;
        SDL_ReleaseGPUTexture(device.Handle, multisampled);
        SDL_ReleaseGPUTexture(device.Handle, depth);
        SDL_ReleaseGPUTexture(device.Handle, Picture);
        Picture = null;
    }

    public void Dispose()
    {
        ReleaseTargets();
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, pipeline);
    }
}
