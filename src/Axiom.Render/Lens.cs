using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using Vortice.Dxc;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Turns the light of a scene into the picture that is shown: contact shadows, sunbeams, glow and colors.</summary>
internal sealed unsafe class Lens : IDisposable
{
    private const int Sizes = 5;

    /// <summary>Must match the Lens block in haze.hlsl, shrink.hlsl and lens.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct LensUniforms { public Vector4 Right, Up, Forward, Texel; }

    private readonly GpuDevice device;
    private readonly Pipelines pipelines;
    private readonly SDL_GPUGraphicsPipeline* hazePipeline, shrinkPipeline, lastPipeline;
    private readonly SDL_GPUTexture*[] glows = new SDL_GPUTexture*[Sizes];
    private SDL_GPUTexture* haze;
    private int width, height;

    public Lens(GpuDevice device, Pipelines pipelines)
    {
        (this.device, this.pipelines) = (device, pipelines);
        hazePipeline = Create("HazeFragment", ["noise.hlsl", "common.hlsl", "light.hlsl", "haze.hlsl"], 3, Pipelines.LightFormat);
        shrinkPipeline = Create("ShrinkFragment", ["shrink.hlsl"], 1, Pipelines.LightFormat);
        lastPipeline = Create("LensFragment", ["noise.hlsl", "common.hlsl", "lens.hlsl"], 3 + Sizes, Pipelines.ColorFormat);
    }

    private SDL_GPUGraphicsPipeline* Create(string entry, string[] files, uint textures, SDL_GPUTextureFormat format)
    {
        var vertex = ShaderCompiler.Create(device, DxcShaderStage.Vertex, "SkyVertex", ["noise.hlsl", "vertex.hlsl"], 1, 0, 0);
        var fragment = ShaderCompiler.Create(device, DxcShaderStage.Pixel, entry, files, 2, textures, 0);
        var target = new SDL_GPUColorTargetDescription { format = format };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vertex,
            fragment_shader = fragment,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            target_info = new() { color_target_descriptions = &target, num_color_targets = 1 },
        };
        var result = SDL_CreateGPUGraphicsPipeline(device.Handle, &info);
        GpuDevice.Check(result != null);
        SDL_ReleaseGPUShader(device.Handle, vertex);
        SDL_ReleaseGPUShader(device.Handle, fragment);
        return result;
    }

    public void Resize(int newWidth, int newHeight, Func<int, int, nint> create)
    {
        Release();
        (width, height) = (newWidth, newHeight);
        haze = (SDL_GPUTexture*)create(Half(width, 1), Half(height, 1));
        for (int i = 0; i < Sizes; i++) glows[i] = (SDL_GPUTexture*)create(Half(width, i + 1), Half(height, i + 1));
    }

    private static int Half(int size, int times) => Math.Max(size >> times, 1);

    /// <summary>Light and nearness are the finished world. The result goes to the picture.</summary>
    public void Draw(SDL_GPUCommandBuffer* commands, SDL_GPUTexture* light, SDL_GPUTexture* nearness, SDL_GPUTexture* picture,
        SDL_GPUTexture* sunMaps, SDL_GPUTexture* lampMaps, FrameUniforms frame, ViewUniforms view)
    {
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
        SDL_PushGPUFragmentUniformData(commands, 0, (nint)(&frame), (uint)sizeof(FrameUniforms));
        var bindings = stackalloc SDL_GPUTextureSamplerBinding[3 + Sizes];

        bindings[0] = new() { texture = sunMaps, sampler = pipelines.ShadowSampler };
        bindings[1] = new() { texture = lampMaps, sampler = pipelines.ShadowSampler };
        bindings[2] = new() { texture = nearness, sampler = pipelines.ExactSampler };
        Pass(commands, hazePipeline, haze, bindings, 3, view, Half(width, 1), Half(height, 1), width, height);

        for (int i = 0; i < Sizes; i++)
        {
            bindings[0] = new() { texture = i == 0 ? light : glows[i - 1], sampler = pipelines.SmoothSampler };
            Pass(commands, shrinkPipeline, glows[i], bindings, 1, view, Half(width, i + 1), Half(height, i + 1), Half(width, i), Half(height, i));
        }

        bindings[0] = new() { texture = light, sampler = pipelines.ExactSampler };
        bindings[1] = new() { texture = haze, sampler = pipelines.ExactSampler };
        bindings[2] = new() { texture = nearness, sampler = pipelines.ExactSampler };
        for (int i = 0; i < Sizes; i++) bindings[3 + i] = new() { texture = glows[i], sampler = pipelines.SmoothSampler };
        Pass(commands, lastPipeline, picture, bindings, 3 + Sizes, view, width, height, width, height);
    }

    private static void Pass(SDL_GPUCommandBuffer* commands, SDL_GPUGraphicsPipeline* pipeline, SDL_GPUTexture* target,
        SDL_GPUTextureSamplerBinding* textures, uint count, in ViewUniforms view, int toWidth, int toHeight, int fromWidth, int fromHeight)
    {
        var uniforms = new LensUniforms { Right = view.RayRight, Up = view.RayUp, Forward = view.RayForward, Texel = new(1f / toWidth, 1f / toHeight, 1f / fromWidth, 1f / fromHeight) };
        SDL_PushGPUFragmentUniformData(commands, 1, (nint)(&uniforms), (uint)sizeof(LensUniforms));
        var color = new SDL_GPUColorTargetInfo
        {
            texture = target,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            cycle = true,
        };
        var pass = SDL_BeginGPURenderPass(commands, &color, 1, null);
        SDL_BindGPUGraphicsPipeline(pass, pipeline);
        SDL_BindGPUFragmentSamplers(pass, 0, textures, count);
        SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
        SDL_EndGPURenderPass(pass);
    }

    private void Release()
    {
        if (haze == null) return;
        SDL_ReleaseGPUTexture(device.Handle, haze);
        foreach (var glow in glows) SDL_ReleaseGPUTexture(device.Handle, glow);
        haze = null;
    }

    public void Dispose()
    {
        Release();
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, hazePipeline);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, shrinkPipeline);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, lastPipeline);
    }
}
