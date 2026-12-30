using System.Numerics;
using Axiom.Core.Meshing;
using SDL;
using Vortice.Dxc;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>The three ways things are drawn: surfaces, their shadows and the sky.</summary>
internal sealed unsafe class Pipelines : IDisposable
{
    public const SDL_GPUTextureFormat ColorFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
    public const SDL_GPUTextureFormat DepthFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT;
    public const SDL_GPUSampleCount Samples = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_4;

    private readonly GpuDevice device;
    public SDL_GPUGraphicsPipeline* Surface { get; }
    public SDL_GPUGraphicsPipeline* Shadow { get; }
    public SDL_GPUGraphicsPipeline* Sky { get; }
    public SDL_GPUSampler* ShadowSampler { get; }

    public Pipelines(GpuDevice device)
    {
        this.device = device;
        Surface = Create("SurfaceVertex", "SurfaceFragment", ["common.hlsl", "surface.hlsl"], uniforms: 2, textures: 2, Use.Surface);
        Shadow = Create("ShadowVertex", "ShadowFragment", ["shadow.hlsl"], uniforms: 0, textures: 0, Use.Shadow);
        Sky = Create("SkyVertex", "SkyFragment", ["common.hlsl", "sky.hlsl"], uniforms: 1, textures: 0, Use.Sky);

        var clamp = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE;
        var info = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            address_mode_u = clamp,
            address_mode_v = clamp,
            address_mode_w = clamp,
            compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL,
            enable_compare = true,
        };
        ShadowSampler = SDL_CreateGPUSampler(device.Handle, &info);
        GpuDevice.Check(ShadowSampler != null);
    }

    private enum Use { Surface, Shadow, Sky }

    private SDL_GPUGraphicsPipeline* Create(string vertexEntry, string fragmentEntry, string[] files, uint uniforms, uint textures, Use use)
    {
        var vertex = ShaderCompiler.Create(device, DxcShaderStage.Vertex, vertexEntry, ["vertex.hlsl"], 1, 0, use == Use.Sky ? 0u : 1);
        var fragment = ShaderCompiler.Create(device, DxcShaderStage.Pixel, fragmentEntry, files, uniforms, textures, 0);
        var layout = new SDL_GPUVertexBufferDescription
        {
            pitch = (uint)sizeof(Vertex),
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        for (uint i = 0; i < 2; i++)
            attributes[i] = new()
            {
                location = i,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
                offset = i * (uint)sizeof(Vector3),
            };
        attributes[2] = new()
        {
            location = 2,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
            offset = 2 * (uint)sizeof(Vector3),
        };
        var target = new SDL_GPUColorTargetDescription { format = ColorFormat };
        bool shadow = use == Use.Shadow, sky = use == Use.Sky;
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vertex,
            fragment_shader = fragment,
            vertex_input_state = sky ? default : new()
            {
                vertex_buffer_descriptions = &layout,
                num_vertex_buffers = 1,
                vertex_attributes = attributes,
                num_vertex_attributes = shadow ? 2u : 3,
            },
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            rasterizer_state = new()
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = sky ? SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE : SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                enable_depth_bias = shadow,
                depth_bias_slope_factor = shadow ? 1.5f : 0,
                // Things between the sun and its map are flattened onto it instead of cut off.
                enable_depth_clip = !shadow,
            },
            multisample_state = new() { sample_count = shadow ? SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1 : Samples },
            depth_stencil_state = new()
            {
                compare_op = sky ? SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL : SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
                enable_depth_test = true,
                enable_depth_write = !sky,
            },
            target_info = new()
            {
                color_target_descriptions = &target,
                num_color_targets = shadow ? 0u : 1,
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

    public void Dispose()
    {
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Surface);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Shadow);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Sky);
        SDL_ReleaseGPUSampler(device.Handle, ShadowSampler);
    }
}
