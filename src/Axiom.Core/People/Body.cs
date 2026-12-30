using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Axiom.Core.Imaging;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;

namespace Axiom.Core.People;

/// <summary>Somebody as made in Blender by tools/people: triangles that bend at the joints of a skeleton.</summary>
public sealed record Body(string Name, Skeleton Skeleton, BakedModel Model)
{
    private sealed record Head(string Name, JointEntry[] Joints, PartEntry[] Parts);
    private sealed record JointEntry(string Name, float[] At);
    private sealed record PartEntry(string Name, string Kind, float[] Color, float Rough, string? Picture, LevelEntry[] Levels);
    private sealed record LevelEntry(int At, int Vertices, int Indices);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Corner(Vector3 Position, Vector3 Normal, ulong Data, Vector2 Picture);

    private static readonly JsonSerializerOptions Lenient = new() { PropertyNameCaseInsensitive = true };
    /// <summary>Meters from which the coarser levels are used.</summary>
    private static readonly float[] Reach = [7, 20];

    /// <summary>Reads a .body file. Pictures are asked for by name, so people can share them.</summary>
    public static Body Load(string path, Func<string, Image> pictures)
    {
        byte[] file = File.ReadAllBytes(path);
        if (file.Length < 12 || Encoding.ASCII.GetString(file, 0, 4) != "BODY" || BitConverter.ToInt32(file, 4) != 2)
            throw new InvalidDataException($"{Path.GetFileName(path)} is not a body, or one of another version");
        using var open = new MemoryStream();
        using (var packed = new ZLibStream(new MemoryStream(file, 8, file.Length - 8), CompressionMode.Decompress)) packed.CopyTo(open);
        byte[] bytes = open.ToArray();
        int size = BitConverter.ToInt32(bytes, 0);
        var head = JsonSerializer.Deserialize<Head>(bytes.AsSpan(4, size), Lenient) ?? throw new InvalidDataException("the body is empty");
        var data = bytes.AsMemory(4 + size);

        // The file has its own order of joints.
        var order = head.Joints.Select(j => Enum.Parse<Joint>(j.Name)).ToArray();
        var skeleton = new Skeleton(head.Joints.Zip(order).ToDictionary(x => x.Second, x => new Vector3(x.First.At[0], x.First.At[1], x.First.At[2])));
        var levels = Enumerable.Range(0, 3).Select(level => (IReadOnlyList<BakedPart>)[.. head.Parts.Select(part =>
        {
            var entry = part.Levels[Math.Min(level, part.Levels.Length - 1)];
            var corners = MemoryMarshal.Cast<byte, Corner>(data.Span.Slice(entry.At, entry.Vertices * Marshal.SizeOf<Corner>()));
            var indices = MemoryMarshal.Cast<byte, uint>(data.Span.Slice(entry.At + entry.Vertices * Marshal.SizeOf<Corner>(), entry.Indices * 4)).ToArray();
            var vertices = new Vertex[corners.Length];
            var places = new Vector2[corners.Length];
            for (int i = 0; i < corners.Length; i++)
                (vertices[i], places[i]) = (new(corners[i].Position, corners[i].Normal, Renumber(corners[i].Data, order)), corners[i].Picture);
            var material = new Material(part.Name, Enum.Parse<MaterialKind>(part.Kind, true), new(part.Color[0], part.Color[1], part.Color[2]), part.Rough);
            return new BakedPart(material, new(vertices, indices), new(places, part.Picture is null ? null : pictures(part.Picture)));
        })]).ToList();
        return new(head.Name, skeleton, new(head.Name, levels, Reach));
    }

    private static ulong Renumber(ulong data, Joint[] order) =>
        data & 0xFFFF_FFFF_FF00_0000 | (ulong)order[data & 255] | (ulong)order[data >> 8 & 255] << 8 | (ulong)order[data >> 16 & 255] << 16;
}
