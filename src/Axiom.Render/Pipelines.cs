using System.Numerics;
using Axiom.Core.Meshing;
using SDL;
using Vortice.Dxc;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>All the ways things are drawn: solid surfaces, plants, their shadows, grass, water, falling drops and the sky.</summary>
internal sealed unsafe class Pipelines : IDisposable
{
    public const SDL_GPUTextureFormat ColorFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
    /// <summary>For light, before it becomes a picture. See Finish in common.hlsl.</summary>
    public const SDL_GPUTextureFormat LightFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT;
    public const SDL_GPUTextureFormat DepthFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT;
    /// <summary>Holds 1 / distance next to the picture, for the water that is drawn later.</summary>
    public const SDL_GPUTextureFormat NearnessFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R32_FLOAT;
    public const SDL_GPUSampleCount Samples = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_4;

    private static readonly string[] SurfaceFiles = ["noise.hlsl", "common.hlsl", "season.hlsl", "light.hlsl", "rock.hlsl", "ground.hlsl", "leaf.hlsl", "building.hlsl", "logs.hlsl", "lily.hlsl", "food.hlsl", "cloth.hlsl", "surface.hlsl"];

    private readonly GpuDevice device;
    /// <summary>For each: solid surfaces, then plants, which sway and are seen from both sides.</summary>
    public SDL_GPUGraphicsPipeline* Surface { get; }
    public SDL_GPUGraphicsPipeline* Plant { get; }
    /// <summary>Leaves nearby, with their outline cut out.</summary>
    public SDL_GPUGraphicsPipeline* Leaf { get; }
    public SDL_GPUGraphicsPipeline* Shadow { get; }
    public SDL_GPUGraphicsPipeline* PlantShadow { get; }
    /// <summary>People, who bend at their joints.</summary>
    public SDL_GPUGraphicsPipeline* Person { get; }
    public SDL_GPUGraphicsPipeline* PersonShadow { get; }
    public SDL_GPUGraphicsPipeline* Beast { get; }
    public SDL_GPUGraphicsPipeline* BeastShadow { get; }
    public SDL_GPUGraphicsPipeline* Grass { get; }
    public SDL_GPUGraphicsPipeline* Flowers { get; }
    /// <summary>Fallen leaves.</summary>
    public SDL_GPUGraphicsPipeline* Litter { get; }
    public SDL_GPUGraphicsPipeline* Water { get; }
    /// <summary>Windows, which let the view through.</summary>
    public SDL_GPUGraphicsPipeline* Glass { get; }
    public SDL_GPUGraphicsPipeline* Drops { get; }
    /// <summary>What drops do where they land.</summary>
    public SDL_GPUGraphicsPipeline* Splashes { get; }
    public SDL_GPUGraphicsPipeline* Mist { get; }
    public SDL_GPUGraphicsPipeline* Flames { get; }
    public SDL_GPUGraphicsPipeline* Sky { get; }
    public SDL_GPUSampler* ShadowSampler { get; }
    public SDL_GPUSampler* SmoothSampler { get; }
    public SDL_GPUSampler* ExactSampler { get; }
    public SDL_GPUSampler* PictureSampler { get; }

    public Pipelines(GpuDevice device)
    {
        this.device = device;
        Surface = Create("SurfaceVertex", "SurfaceFragment", SurfaceFiles, uniforms: 2, textures: 3, Use.Surface);
        Plant = Create("PlantVertex", "SurfaceFragment", SurfaceFiles, uniforms: 2, textures: 3, Use.Surface, bothSides: true);
        Leaf = Create("PlantVertex", "LeafFragment", SurfaceFiles, uniforms: 2, textures: 3, Use.Surface, bothSides: true, cut: true);
        Shadow = Create("ShadowVertex", "ShadowFragment", ["shadow.hlsl"], uniforms: 0, textures: 0, Use.Shadow);
        PlantShadow = Create("PlantShadowVertex", "ShadowFragment", ["shadow.hlsl"], uniforms: 0, textures: 0, Use.Shadow, bothSides: true);
        Person = Create("PersonVertex", "PersonFragment", [.. SurfaceFiles, "person.hlsl"], uniforms: 2, textures: 4, Use.Surface, bothSides: true, people: true);
        PersonShadow = Create("PersonShadowVertex", "ShadowFragment", ["shadow.hlsl"], uniforms: 0, textures: 0, Use.Shadow, bothSides: true, people: true);
        Beast = Create("BeastVertex", "BeastFragment", [.. SurfaceFiles, "beast.hlsl"], uniforms: 2, textures: 3, Use.Surface, bothSides: true, cut: true);
        BeastShadow = Create("BeastShadowVertex", "ShadowFragment", ["shadow.hlsl"], uniforms: 0, textures: 0, Use.Shadow, bothSides: true);
        Grass = Create("GrassVertex", "SurfaceFragment", SurfaceFiles, uniforms: 2, textures: 3, Use.Grass, bothSides: true);
        Flowers = Create("FlowerVertex", "SurfaceFragment", SurfaceFiles, uniforms: 2, textures: 3, Use.Grass, bothSides: true);
        Litter = Create("LitterVertex", "SurfaceFragment", SurfaceFiles, uniforms: 2, textures: 3, Use.Grass, bothSides: true);
        Water = Create("WaterVertex", "WaterFragment", ["noise.hlsl", "common.hlsl", "season.hlsl", "light.hlsl", "ground.hlsl", "waves.hlsl", "ice.hlsl", "behind.hlsl", "water.hlsl"], uniforms: 2, textures: 4, Use.Water);
        Glass = Create("SurfaceVertex", "PaneFragment", [.. SurfaceFiles, "glass.hlsl"], uniforms: 2, textures: 3, Use.Glass);
        Drops = Create("DropVertex", "DropFragment", ["noise.hlsl", "common.hlsl", "light.hlsl", "drops.hlsl"], uniforms: 1, textures: 2, Use.Drops, bothSides: true);
        Splashes = Create("SplashVertex", "SplashFragment", ["noise.hlsl", "common.hlsl", "light.hlsl", "drops.hlsl"], uniforms: 1, textures: 2, Use.Drops, bothSides: true);
        Flames = Create("FlameVertex", "FlameFragment", ["noise.hlsl", "common.hlsl", "mist.hlsl", "flames.hlsl"], uniforms: 1, textures: 5, Use.Mist, bothSides: true);
        Mist = Create("MistVertex", "MistFragment", ["noise.hlsl", "common.hlsl", "mist.hlsl"], uniforms: 1, textures: 4, Use.Mist, bothSides: true);
        Sky = Create("SkyVertex", "SkyFragment", ["noise.hlsl", "common.hlsl", "sky.hlsl"], uniforms: 1, textures: 0, Use.Sky, bothSides: true);

        ShadowSampler = CreateSampler(SDL_GPUFilter.SDL_GPU_FILTER_LINEAR, compare: true);
        SmoothSampler = CreateSampler(SDL_GPUFilter.SDL_GPU_FILTER_LINEAR);
        ExactSampler = CreateSampler(SDL_GPUFilter.SDL_GPU_FILTER_NEAREST);
        PictureSampler = CreateSampler(SDL_GPUFilter.SDL_GPU_FILTER_LINEAR, picture: true);
    }

    private SDL_GPUSampler* CreateSampler(SDL_GPUFilter filter, bool compare = false, bool picture = false)
    {
        var clamp = picture ? SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT : SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE;
        var info = new SDL_GPUSamplerCreateInfo
        {
            min_filter = filter,
            mag_filter = filter,
            address_mode_u = clamp,
            address_mode_v = clamp,
            address_mode_w = clamp,
            compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL,
            enable_compare = compare,
            mipmap_mode = picture ? SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_LINEAR : SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
            max_lod = picture ? 16 : 0,
            enable_anisotropy = picture,
            max_anisotropy = 8,
        };
        var sampler = SDL_CreateGPUSampler(device.Handle, &info);
        GpuDevice.Check(sampler != null);
        return sampler;
    }

    private enum Use { Surface, Shadow, Grass, Water, Drops, Mist, Sky, Glass }

    private SDL_GPUGraphicsPipeline* Create(string vertexEntry, string fragmentEntry, string[] files, uint uniforms, uint textures, Use use, bool bothSides = false, bool people = false, bool cut = false)
    {
        bool shadow = use == Use.Shadow, stored = use is Use.Surface or Use.Shadow or Use.Water or Use.Glass, clear = use is Use.Sky or Use.Drops or Use.Mist or Use.Glass;
        string[] vertexFiles = use == Use.Grass ? ["noise.hlsl", "vertex.hlsl", "season.hlsl", "grass.hlsl", "flowers.hlsl", "litter.hlsl"] : use == Use.Drops ? ["noise.hlsl", "vertex.hlsl", "rain.hlsl"]
            : use == Use.Water ? ["noise.hlsl", "vertex.hlsl", "waves.hlsl", "water.hlsl"] : use == Use.Mist ? ["noise.hlsl", "vertex.hlsl", "mist.hlsl", "flames.hlsl"] : ["noise.hlsl", "vertex.hlsl"];
        var vertex = ShaderCompiler.Create(device, DxcShaderStage.Vertex, vertexEntry, vertexFiles, use switch { Use.Grass => 3, Use.Surface or Use.Shadow or Use.Water or Use.Mist or Use.Glass => 2u, _ => 1 }, use == Use.Drops ? 1u : 0, clear && use != Use.Glass || use == Use.Water ? 0u : 1);
        var fragment = ShaderCompiler.Create(device, DxcShaderStage.Pixel, fragmentEntry, files, uniforms, textures, 0);
        // People have a second buffer, with places on a picture.
        var layout = stackalloc SDL_GPUVertexBufferDescription[2];
        layout[1] = new() { slot = 1, pitch = (uint)sizeof(Vector2), input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX };
        layout[0] = new()
        {
            pitch = (uint)sizeof(Vertex),
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[5];
        attributes[4] = new() { location = 4, buffer_slot = 1, format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2 };
        for (uint i = 0; i < 2; i++)
            attributes[i] = new()
            {
                location = i,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
                offset = i * (uint)sizeof(Vector3),
            };
        for (uint i = 0; i < 2; i++)
            attributes[2 + i] = new()
            {
                location = 2 + i,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
                offset = 2 * (uint)sizeof(Vector3) + i * 4,
            };
        // Everything solid also writes how near it is. The sky leaves that at 0: endlessly far.
        var targets = stackalloc SDL_GPUColorTargetDescription[2];
        targets[0] = new() { format = LightFormat };
        targets[1] = new() { format = NearnessFormat, blend_state = new() { enable_color_write_mask = use == Use.Sky } };
        if (use is Use.Drops or Use.Mist or Use.Glass)
            targets[0].blend_state = new()
            {
                enable_blend = true,
                src_color_blendfactor = use == Use.Glass ? SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE : SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_ALPHA,
                dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                src_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ZERO,
                dst_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                color_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                alpha_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
            };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vertex,
            fragment_shader = fragment,
            vertex_input_state = !stored ? default : new()
            {
                vertex_buffer_descriptions = layout,
                num_vertex_buffers = people ? 2u : 1,
                vertex_attributes = attributes,
                num_vertex_attributes = people ? 5u : 4,
            },
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            rasterizer_state = new()
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = bothSides ? SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE : SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                enable_depth_bias = shadow,
                depth_bias_slope_factor = shadow ? 1.5f : 0,
                // Things between the sun and its map are flattened onto it instead of cut off.
                enable_depth_clip = !shadow,
            },
            multisample_state = new() { sample_count = shadow ? SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1 : Samples, enable_alpha_to_coverage = (people || cut) && !shadow },
            depth_stencil_state = new()
            {
                compare_op = clear ? SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL : SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
                enable_depth_test = true,
                enable_depth_write = !clear,
            },
            target_info = new()
            {
                color_target_descriptions = targets,
                num_color_targets = use switch { Use.Shadow => 0u, Use.Water or Use.Drops or Use.Mist or Use.Glass => 1, _ => 2 },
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
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Plant);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Leaf);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Shadow);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, PlantShadow);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Person);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, PersonShadow);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Beast);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, BeastShadow);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Grass);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Flowers);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Litter);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Water);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Glass);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Drops);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Splashes);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Flames);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Mist);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, Sky);
        SDL_ReleaseGPUSampler(device.Handle, ShadowSampler);
        SDL_ReleaseGPUSampler(device.Handle, SmoothSampler);
        SDL_ReleaseGPUSampler(device.Handle, ExactSampler);
        SDL_ReleaseGPUSampler(device.Handle, PictureSampler);
    }
}
