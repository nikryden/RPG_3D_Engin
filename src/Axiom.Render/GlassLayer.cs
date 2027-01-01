using System.Numerics;
using Axiom.Core.World;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>
/// Draws windows after everything solid and the water, each pane of a wall by itself, the furthest first. Flames are
/// sorted in between, so a fire is seen through a window, and a window behind a fire. How glass looks is in glass.hlsl.
/// </summary>
internal sealed unsafe class GlassLayer(Pipelines pipelines, WaterLayer water)
{
    private IReadOnlyList<Room> rooms = [];
    private Func<Vector3, Vector3> air = _ => default;
    private readonly List<(float Distance, GpuModel? Model, GpuModel.Pane Pane, uint Place, Vector4 Fire)> all = [];

    /// <summary>Finds the windows and fires in view. Returns false when there are none.</summary>
    public bool Prepare(Scene scene, DrawList list, int view, Vector3 eye)
    {
        all.Clear();
        (rooms, air) = (scene.Rooms, scene.Air);
        foreach (var (model, level, first, count) in list.Batches(view))
            foreach (var pane in model.Panes[level])
                for (uint i = first; i < first + count; i++)
                    all.Add((Vector3.DistanceSquared(Vector3.Transform(pane.Middle, list.PlaceAt(i)), eye), model, pane, i, default));
        foreach (var fire in scene.Fires) all.Add((Vector3.DistanceSquared(fire.AsVector3(), eye), null, default, 0, fire));
        all.Sort((a, b) => b.Distance.CompareTo(a.Distance));
        return all.Count > 0;
    }

    public void Draw(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, ViewUniforms seen, SDL_GPUBuffer* places, SDL_GPUTextureSamplerBinding* maps, SDL_GPUTexture* behind, SDL_GPUTexture* nearness)
    {
        var fires = new List<Vector4>();
        bool bound = false;
        var view = seen;
        foreach (var (_, model, pane, place, fire) in all)
        {
            if (model is null) { fires.Add(fire); continue; }
            Burn();
            if (!bound)
            {
                SDL_BindGPUGraphicsPipeline(pass, pipelines.Glass);
                SDL_BindGPUVertexStorageBuffers(pass, 0, &places, 1);
                SDL_BindGPUFragmentSamplers(pass, 0, maps, 3);
                bound = true;
            }
            (view.FirstInstance, view.Give) = (place, 0);
            SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
            var surface = SurfaceUniforms.Of(pane.Material);
            SDL_PushGPUFragmentUniformData(commands, 1, (nint)(&surface), (uint)sizeof(SurfaceUniforms));
            var vertices = new SDL_GPUBufferBinding { buffer = model.Vertices };
            var indices = new SDL_GPUBufferBinding { buffer = model.Indices };
            SDL_BindGPUVertexBuffers(pass, 0, &vertices, 1);
            SDL_BindGPUIndexBuffer(pass, &indices, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);
            SDL_DrawGPUIndexedPrimitives(pass, pane.IndexCount, 1, pane.FirstIndex, pane.VertexOffset, 0);
        }
        Burn();

        void Burn()
        {
            if (fires.Count == 0) return;
            water.Bind(pass, behind, nearness);
            water.DrawFlames(commands, pass, fires, rooms, air, seen);
            fires.Clear();
            bound = false;
        }
    }
}
