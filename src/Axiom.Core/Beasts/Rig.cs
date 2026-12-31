using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.Beasts;

/// <summary>
/// One bone of an animal: where it turns, where it ends, and how long the fur on it is compared to the rest.
/// Thick is how thick the flesh around it is: skin belongs to the bone that is nearest compared to that.
/// The first bone is its own parent.
/// </summary>
public readonly record struct Bone(string Name, int Parent, Vector3 From, Vector3 To, float Fur = 1, float Thick = 0.05f);

/// <summary>The bones of an animal, parents first, as written in its .sdf file. Animals are made facing +Z, with their left at +X.</summary>
public sealed class Rig(IReadOnlyList<Bone> bones, Coat coat = default)
{
    private readonly Dictionary<string, int> numbers = Enumerable.Range(0, bones.Count).ToDictionary(i => bones[i].Name);

    public IReadOnlyList<Bone> Bones => bones;
    /// <summary>What this kind looks like, unless somebody wants another one.</summary>
    public Coat Coat => coat;
    public int Count => bones.Count;
    public Bone this[int bone] => bones[bone];
    public int this[string name] => numbers.TryGetValue(name, out int i) ? i : throw new InvalidDataException($"this animal has no bone '{name}'");
    public Vector3 Way(int bone) => bones[bone].To - bones[bone].From;

    /// <summary>
    /// Ties every point of a mesh to the up to three bones that are nearest, so that skin bends smoothly at the joints.
    /// See BeastVertex in vertex.hlsl for the eight bytes. Only is a bone that carries the whole mesh, or -1.
    /// Around the bare places, such as eyes and nose, fur is short.
    /// </summary>
    public Mesh Bind(Mesh mesh, int only = -1, IReadOnlyList<(Vector3 At, float Radius)>? bare = null)
    {
        var vertices = new Vertex[mesh.Vertices.Length];
        Parallel.For(0, vertices.Length, i => vertices[i] = mesh.Vertices[i] with { Data = Ties(mesh.Vertices[i].Position, only, bare ?? []) });
        return mesh with { Vertices = vertices };
    }

    private ulong Ties(Vector3 p, int only, IReadOnlyList<(Vector3 At, float Radius)> bare)
    {
        if (only >= 0) return Pack(only, only, only, 0, 0, bones[only].Fur);
        Span<(int Bone, float Far)> near = [(0, float.MaxValue), (0, float.MaxValue), (0, float.MaxValue)];
        for (int i = 0; i < bones.Count; i++)
        {
            var way = Way(i);
            float t = Math.Clamp(Vector3.Dot(p - bones[i].From, way) / MathF.Max(way.LengthSquared(), 1e-9f), 0, 1);
            var found = (i, MathF.Max(Vector3.Distance(p, bones[i].From + way * t) / bones[i].Thick, 1e-3f));
            for (int k = 0; k < 3; k++)
                if (found.Item2 < near[k].Far) (near[k], found) = (found, near[k]);
        }
        Span<float> share = [1, 0, 0];
        float sum = 1;
        for (int k = 1; k < 3; k++)
            if (near[k].Far < float.MaxValue) sum += share[k] = MathF.Pow(near[0].Far / near[k].Far, 5) is > 0.03f and var s ? s : 0;
        float fur = 0;
        for (int k = 0; k < 3; k++) fur += (share[k] /= sum) * bones[near[k].Bone].Fur;
        foreach (var (at, radius) in bare) fur *= Math.Clamp((Vector3.Distance(p, at) / radius - 1.15f) / 2.2f, 0, 1);
        return Pack(near[0].Bone, near[1].Bone, near[2].Bone, share[1], share[2], fur);
    }

    private static ulong Pack(int a, int b, int c, float second, float third, float fur)
    {
        static ulong Byte(float v) => (ulong)(Math.Clamp(v, 0, 1) * 255 + 0.5f);
        return (uint)a | (ulong)(uint)b << 8 | (ulong)(uint)c << 16 | Byte(second) << 24 | Byte(third) << 32 | Byte(fur / 2) << 40;
    }
}
