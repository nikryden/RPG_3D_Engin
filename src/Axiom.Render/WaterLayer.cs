using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiom.Core.World;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Draws lakes and rivers over the finished world. How water looks is decided in water.hlsl.</summary>
internal sealed unsafe class WaterLayer(Pipelines pipelines)
{
    [InlineArray(8)] private struct Spots { private Vector4 first; }

    /// <summary>Must match the Water block in water.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct WaterUniforms
    {
        public Matrix4x4 View;
        public Vector4 Breeze, Screen;
        public Spots Stirred;
    }

    private readonly List<GpuModel> visible = [];

    /// <summary>Finds the water in view. Returns false when there is none, which saves a lot of work.</summary>
    public bool Prepare(Scene scene, in Matrix4x4 view)
    {
        visible.Clear();
        Span<Vector4> planes = stackalloc Vector4[6];
        Views.Planes(view, false, planes);
        foreach (var model in scene.Water)
            if (Views.Sees(planes, model.Center, model.Radius + 1)) visible.Add(model);
        return visible.Count > 0;
    }

    /// <summary>Needs the picture and the distances without water. Returns the number of triangles.</summary>
    public long Draw(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, Scene scene, ViewUniforms view, int width, int height,
        SDL_GPUTexture* behind, SDL_GPUTexture* nearness)
    {
        var water = new WaterUniforms
        {
            View = view.ViewProjection,
            Breeze = new(Weather.WindDirection, scene.Weather.Wind, scene.WaterTime),
            Screen = new(1f / width, 1f / height, 0, 0),
        };
        for (int i = 0; i < Math.Min(scene.Stirred.Count, 8); i++) water.Stirred[i] = scene.Stirred[i];

        SDL_BindGPUGraphicsPipeline(pass, pipelines.Water);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
        SDL_PushGPUVertexUniformData(commands, 1, (nint)(&water), (uint)sizeof(WaterUniforms));
        SDL_PushGPUFragmentUniformData(commands, 1, (nint)(&water), (uint)sizeof(WaterUniforms));
        var pictures = stackalloc SDL_GPUTextureSamplerBinding[2];
        pictures[0] = new() { texture = behind, sampler = pipelines.SmoothSampler };
        pictures[1] = new() { texture = nearness, sampler = pipelines.ExactSampler };
        SDL_BindGPUFragmentSamplers(pass, 2, pictures, 2);

        long triangles = 0;
        foreach (var model in visible)
        {
            var vertices = new SDL_GPUBufferBinding { buffer = model.Vertices };
            var indices = new SDL_GPUBufferBinding { buffer = model.Indices };
            SDL_BindGPUVertexBuffers(pass, 0, &vertices, 1);
            SDL_BindGPUIndexBuffer(pass, &indices, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);
            SDL_DrawGPUIndexedPrimitives(pass, model.Levels[0][0].IndexCount, 1, 0, 0, 0);
            triangles += model.TriangleCount;
        }
        return triangles;
    }
}
