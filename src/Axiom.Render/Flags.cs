using System.Numerics;
using Axiom.Core;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;

namespace Axiom.Render;

/// <summary>Cloth that moves: flags, washing and the hems of awnings. Each one nearby is worked out for itself (<see cref="Cloth"/>).</summary>
public sealed class Flags(GpuDevice device) : IDisposable
{
    private const float Furthest = 170, Smooth = 45;
    private readonly Dictionary<(int Id, int Number, Vector3 At), (Cloth Cloth, GpuModel Model, float Seen)> all = [];
    private readonly List<(int, int, Vector3)> gone = [];
    private readonly List<(Cloth Cloth, GpuModel Model, float Seconds, Func<Vector3, Vector3> Air)> due = [];

    /// <summary>Adds the cloths of one thing. Id tells things apart. Call <see cref="Work"/> after the last one.</summary>
    public void AddTo(Scene scene, int id, IReadOnlyList<Sheet> sheets, Matrix4x4 world, Vector3 eye)
    {
        float far = Vector3.Distance(world.Translation, eye);
        if (sheets.Count == 0 || far > Furthest) return;
        Matrix4x4.Invert(world, out var back);
        Vector3 Air(Vector3 p) => Vector3.TransformNormal(scene.Air(Vector3.Transform(p, world)), back);
        for (int i = 0; i < sheets.Count; i++)
        {
            var key = (id, i, world.Translation);
            if (!all.TryGetValue(key, out var flag))
            {
                var cloth = new Cloth(sheets[i]);
                var (color, size) = (sheets[i].Color, MathF.Max(sheets[i].Length, sheets[i].Height));
                flag = (cloth, new(device, new BakedModel("flag", new Material("flag", MaterialKind.Flag, color, 0.9f, sheets[i].Pattern), cloth.ToMesh(), new Bounds(sheets[i].At - new Vector3(size), sheets[i].At + new Vector3(size)))), scene.Time);
                // When it is first seen it has been flying for a while.
                due.Add((cloth, flag.Model, 2.5f, Air));
            }
            // Far away it is enough to move now and then.
            else if (scene.Time - flag.Seen is var passed && passed > (far < Smooth ? 0 : far < 2 * Smooth ? 0.05f : 0.09f))
            {
                due.Add((flag.Cloth, flag.Model, MathF.Min(passed, 0.1f), Air));
                flag.Seen = scene.Time;
            }
            else if (passed < 0) flag.Seen = scene.Time;
            all[key] = flag;
            scene.Add(flag.Model, world);
        }
        if (all.Count > 60) Forget(scene.Time);
    }

    /// <summary>All cloths go on to the time of the scene, on all cores of the processor: none needs to know of the others.</summary>
    public void Work()
    {
        Parallel.ForEach(due, flag =>
        {
            for (float left = flag.Seconds; left > 0; left -= 0.1f) flag.Cloth.Advance(MathF.Min(left, 0.1f), flag.Air);
            flag.Model.Reshape(flag.Cloth.ToMesh().Vertices);
        });
        due.Clear();
    }

    private void Forget(float time)
    {
        gone.Clear();
        foreach (var (key, flag) in all) if (time - flag.Seen > 5) gone.Add(key);
        foreach (var key in gone) { all[key].Model.Dispose(); all.Remove(key); }
    }

    public void Dispose()
    {
        foreach (var flag in all.Values) flag.Model.Dispose();
        all.Clear();
    }
}
