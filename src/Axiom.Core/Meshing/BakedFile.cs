using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>Finished models are kept on disk, because making them takes seconds and reading them does not.</summary>
public sealed partial class BakedModel
{
    /// <summary>Loads a model, from the folder of finished ones if neither its text nor this program has changed since.</summary>
    public static BakedModel Load(string path, string keptIn, bool levels = true)
    {
        string text = ModelParser.TextOf(path), name = Path.GetFileName(Path.GetDirectoryName(path)) + "-" + Path.GetFileNameWithoutExtension(path); // there is more than one table
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{typeof(BakedModel).Module.ModuleVersionId}\n{path}\n{levels}\n{text}")))[..32];
        string kept = Path.Combine(keptIn, $"{name}-{key}.bin");
        try
        {
            if (File.Exists(kept))
                using (var reader = new BinaryReader(new FileStream(kept, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))) return new(reader);
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { } // then it is made again
        var model = Load(path, levels);
        try
        {
            Directory.CreateDirectory(keptIn);
            foreach (string old in Directory.GetFiles(keptIn, name + "-*.bin").Where(f => Path.GetFileName(f).Length == name.Length + 37)) File.Delete(old);
            string fresh = $"{kept}.{Environment.ProcessId}";
            using (var writer = new BinaryWriter(new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))) model.Write(writer);
            File.Move(fresh, kept, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return model;
    }

    private const int Mark = 0x4d58413c;

    private void Write(BinaryWriter w)
    {
        w.Write(Mark); w.Write(Name); w.Write(IsPlant); w.Write(Blocks); w.Write(Mass); w.Write(Density);
        Put(w, (Bounds[])[Bounds]); Put(w, Reach ?? []); w.Write(Reach is null);
        w.Write(Room is null); Put(w, (Vector4[])[Room ?? default]); Put(w, Rises.ToArray());
        w.Write(Lid?.Model ?? ""); Put(w, (Vector3[])[Lid?.Hinge ?? default]);
        w.Write(Grip is null); Put(w, (Vector3[])[Grip ?? default]); w.Write(Pit is null); Put(w, (Vector2[])[Pit ?? default]);
        w.Write((int)(Rig?.Coat ?? 0)); w.Write(Rig?.Count ?? 0);
        foreach (var b in Rig?.Bones ?? []) { w.Write(b.Name); w.Write(b.Parent); w.Write(b.Fur); Put(w, (Vector3[])[b.From, b.To]); }
        w.Write(Light is null); Put(w, Light is { } l ? (Vector3[])[l.Position, l.Color, new(l.Power)] : [Vector3.Zero]);
        Put(w, Smokes.ToArray()); Put(w, Fires.ToArray()); Put(w, Sheets.ToArray());
        var meshes = new List<Mesh> { Solid };
        int Number(Mesh mesh)
        {
            int at = meshes.FindIndex(m => ReferenceEquals(m, mesh));
            if (at < 0) { at = meshes.Count; meshes.Add(mesh); }
            return at;
        }
        w.Write(Levels.Count);
        foreach (var level in Levels)
        {
            w.Write(level.Count);
            foreach (var (m, mesh, _) in level)
            {
                w.Write(Number(mesh)); w.Write(m.Name); w.Write((int)m.Kind); w.Write((int)m.Leaf);
                Put(w, (Vector3[])[m.Color, new Vector3(m.Roughness, m.Scale, m.Glow), new Vector3(m.Density, m.Ripens, 0), m.Autumn]);
            }
        }
        w.Write(meshes.Count);
        foreach (var mesh in meshes) { Put(w, mesh.Vertices); Put(w, mesh.Indices); }
    }

    private BakedModel(BinaryReader r)
    {
        if (r.ReadInt32() != Mark) throw new InvalidDataException("not a finished model");
        (Name, IsPlant, Blocks, Mass, Density) = (r.ReadString(), r.ReadBoolean(), r.ReadBoolean(), r.ReadSingle(), r.ReadSingle());
        Bounds = Take<Bounds>(r)[0];
        var reach = Take<float>(r);
        Reach = r.ReadBoolean() ? null : reach;
        bool none = r.ReadBoolean();
        Room = Take<Vector4>(r)[0] is var room && none ? null : room;
        Rises = Take<Rise>(r);
        Lid = (r.ReadString(), Take<Vector3>(r)[0]) is ({ Length: > 0 } lid, var hinge) ? new(lid, hinge) : null;
        none = r.ReadBoolean();
        Grip = Take<Vector3>(r)[0] is var grip && none ? null : grip;
        none = r.ReadBoolean();
        Pit = Take<Vector2>(r)[0] is var pit && none ? null : pit;
        var coat = (Beasts.Coat)r.ReadInt32();
        var bones = new List<Beasts.Bone>();
        for (int i = r.ReadInt32(); i > 0; i--)
        {
            var (bone, parent, fur, ends) = (r.ReadString(), r.ReadInt32(), r.ReadSingle(), Take<Vector3>(r));
            bones.Add(new(bone, parent, ends[0], ends[1], fur));
        }
        Rig = bones.Count > 0 ? new(bones, coat) : null;
        none = r.ReadBoolean();
        Light = Take<Vector3>(r) is var l && none ? null : new(l[0], l[1], l[2].X);
        (Smokes, Fires, Sheets) = (Take<Vector3>(r), Take<Vector4>(r), Take<World.Sheet>(r));
        var levels = new List<List<(int Mesh, Material Material)>>();
        for (int i = r.ReadInt32(); i > 0; i--)
        {
            var level = new List<(int, Material)>();
            for (int k = r.ReadInt32(); k > 0; k--)
            {
                int mesh = r.ReadInt32();
                var (name, kind, leaf, v) = (r.ReadString(), (MaterialKind)r.ReadInt32(), (LeafShape)r.ReadInt32(), Take<Vector3>(r));
                level.Add((mesh, new(name, kind, v[0], v[1].X, v[1].Y, v[1].Z, v[2].X) { Leaf = leaf, Autumn = v[3], Ripens = (int)v[2].Y }));
            }
            levels.Add(level);
        }
        var meshes = new Mesh[r.ReadInt32()];
        for (int i = 0; i < meshes.Length; i++) meshes[i] = new(Take<Vertex>(r), Take<uint>(r));
        Solid = meshes[0];
        Levels = [.. levels.Select(level => (IReadOnlyList<BakedPart>)[.. level.Select(p => new BakedPart(p.Material, meshes[p.Mesh]))])];
    }

    private static void Put<T>(BinaryWriter w, T[] values) where T : unmanaged
    {
        w.Write(values.Length);
        w.Write(MemoryMarshal.AsBytes(values.AsSpan()));
    }

    private static T[] Take<T>(BinaryReader r) where T : unmanaged
    {
        var values = new T[r.ReadInt32()];
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
        return values;
    }
}
