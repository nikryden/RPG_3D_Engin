using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiom.Core.World;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Draws lakes and rivers over the finished world. How water looks is decided in water.hlsl.</summary>
internal sealed unsafe class WaterLayer(Pipelines pipelines, FireLayer burning)
{
    private const int MostRipples = 48, MostSilt = 24;
    [InlineArray(MostRipples)] private struct Places { private Vector4 first; }
    [InlineArray(MostRipples / 4)] private struct Packed { private Vector4 first; }
    [InlineArray(MostSilt)] private struct Clouds { private Vector4 first; }
    [InlineArray(MostSilt / 4)] private struct CloudAges { private Vector4 first; }

    /// <summary>Must match the Water block in waves.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct WaterUniforms
    {
        public Matrix4x4 View;
        public Vector4 Breeze, Screen;
        public Places Ripples;
        public Packed Ages;
        public Clouds Silt;
        public CloudAges SiltAges;
    }

    /// <summary>Must match the Mist block in mist.hlsl.</summary>
    [InlineArray(64)] private struct MistUniforms { private Vector4 first; }
    private const int MostFalls = 32, MistPerFall = 40, PartsPerVapor = 12, PartsPerBreath = 10, PartsPerFire = 26, PartsPerSmoke = 110;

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
            Breeze = new(Weather.WindDirection, scene.Weather.Wind * (1 - Terrain.Smooth(0.004f, 0.035f, scene.Nature.Cold.Y)), scene.WaterTime),
            Screen = new(1f / width, 1f / height, scene.Mud, 0),
        };
        int count = Math.Min(scene.Ripples.Count, MostRipples);
        for (int i = 0; i < count; i++)
        {
            // Newest first, so the shader can stop at the first empty one.
            var (place, age) = scene.Ripples[^(i + 1)];
            water.Ripples[i] = place;
            water.Ages[i / 4][i % 4] = age;
        }
        for (int i = 0; i < Math.Min(scene.Silt.Count, MostSilt); i++) (water.Silt[i], water.SiltAges[i / 4][i % 4]) = scene.Silt[^(i + 1)];

        SDL_BindGPUGraphicsPipeline(pass, pipelines.Water);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
        SDL_PushGPUVertexUniformData(commands, 1, (nint)(&water), (uint)sizeof(WaterUniforms));
        SDL_PushGPUFragmentUniformData(commands, 1, (nint)(&water), (uint)sizeof(WaterUniforms));
        Bind(pass, behind, nearness);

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

    /// <summary>The picture and the distances without water, for everything that is drawn over them.</summary>
    public void Bind(SDL_GPURenderPass* pass, SDL_GPUTexture* behind, SDL_GPUTexture* nearness)
    {
        var pictures = stackalloc SDL_GPUTextureSamplerBinding[2];
        pictures[0] = new() { texture = behind, sampler = pipelines.SmoothSampler };
        pictures[1] = new() { texture = nearness, sampler = pipelines.ExactSampler };
        SDL_BindGPUFragmentSamplers(pass, 2, pictures, 2);
    }

    /// <summary>Flames and sparks of fires, the furthest first. They share the lists of the mist.</summary>
    public void DrawFlames(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, IEnumerable<Vector4> fireplaces, IReadOnlyList<Room> rooms, Func<Vector3, Vector3> air, ViewUniforms view)
    {
        var near = fireplaces.TakeLast(MostFalls).ToList();
        var fires = new MistUniforms();
        for (int i = 0; i < near.Count; i++) (fires[i], fires[MostFalls + i]) = (near[i], new(FireLayer.TurnOf(near[i]), rooms.Any(r => r.Holds(near[i].AsVector3())) ? 0 : 1, air(near[i].AsVector3()).X, air(near[i].AsVector3()).Z));
        var gas = burning.Binding(pipelines.SmoothSampler);
        SDL_BindGPUGraphicsPipeline(pass, pipelines.Flames);
        SDL_BindGPUFragmentSamplers(pass, 4, &gas, 1);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
        SDL_PushGPUVertexUniformData(commands, 1, (nint)(&fires), (uint)sizeof(MistUniforms));
        SDL_DrawGPUPrimitives(pass, 6, (uint)(near.Count * PartsPerFire), 0, 0);
    }

    /// <summary>The mist where waterfalls land. Comes after the water, and uses the same textures.</summary>
    public void DrawMist(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, Scene scene, ViewUniforms view)
    {
        var cold = scene.Nature.Cold.X;
        if (cold < 5) Haze([.. scene.BreathsOutdoors.Select(b => (new Vector4(b.Mouth, b.Own), new Vector4(b.Way.X, b.Way.Z, 3 + b.Period / 10, b.Speed)))], PartsPerBreath);
        if (cold < 2) Haze([.. scene.Vapors.Select(v => (v.Place, new Vector4(v.Flow, 2, 0)))], PartsPerVapor);
        Haze([.. scene.Falls.Select(f => (new Vector4(f.Foot, f.Height), new Vector4(f.Way, 0, 0)))], MistPerFall);
        // A chimney has a number that only depends on where it stands, so no two smoke alike.
        Haze([.. scene.Smokes.Select(s => (s, new Vector4(MathF.Abs(MathF.Sin(s.X * 12.9898f + s.Z * 78.233f)), 0, 1, 0)))], PartsPerSmoke);

        void Haze(IReadOnlyList<(Vector4 Place, Vector4 Way)> all, int parts) => DrawHaze(commands, pass, all, parts, view);
    }

    private void DrawHaze(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, IReadOnlyList<(Vector4 Place, Vector4 Way)> all, int parts, ViewUniforms view)
    {
        if (all.Count == 0) return;
        var eye = view.Eye.AsVector3();
        // Far ones first, as they lie behind the others.
        var near = all.OrderBy(f => Vector3.DistanceSquared(f.Place.AsVector3(), eye)).Take(MostFalls).Reverse().ToList();
        var mist = new MistUniforms();
        for (int i = 0; i < near.Count; i++)
        {
            mist[i] = near[i].Place;
            mist[MostFalls + i] = near[i].Way;
        }
        SDL_BindGPUGraphicsPipeline(pass, pipelines.Mist);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
        SDL_PushGPUVertexUniformData(commands, 1, (nint)(&mist), (uint)sizeof(MistUniforms));
        SDL_DrawGPUPrimitives(pass, 6, (uint)(near.Count * parts), 0, 0);
    }
}
