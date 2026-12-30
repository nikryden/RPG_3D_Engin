using System.Buffers.Binary;
using System.IO.Compression;

namespace Axiom.Core.Imaging;

/// <summary>An 8-bit RGBA picture that can be saved as PNG.</summary>
public sealed record Image(int Width, int Height, byte[] Rgba)
{
    /// <summary>Joins equally sized pictures into a grid.</summary>
    public static Image Grid(IReadOnlyList<Image> tiles, int columns)
    {
        int w = tiles[0].Width, h = tiles[0].Height, rows = (tiles.Count + columns - 1) / columns;
        var sheet = new Image(w * columns, h * rows, new byte[w * columns * h * rows * 4]);
        for (int i = 0; i < tiles.Count; i++)
            for (int y = 0; y < h; y++)
                tiles[i].Rgba.AsSpan(y * w * 4, w * 4).CopyTo(
                    sheet.Rgba.AsSpan(((i / columns * h + y) * sheet.Width + i % columns * w) * 4));
        return sheet;
    }

    public void SavePng(string path)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder) Directory.CreateDirectory(folder);
        using var file = File.Create(path);
        WritePng(file);
    }

    public void WritePng(Stream output)
    {
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8; // bits per channel
        header[9] = 6; // RGBA
        WriteChunk(output, "IHDR"u8, header);

        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < Height; y++)
            {
                zlib.WriteByte(0); // no row filter
                zlib.Write(Rgba, y * Width * 4, Width * 4);
            }
        WriteChunk(output, "IDAT"u8, packed.ToArray());
        WriteChunk(output, "IEND"u8, []);
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        output.Write(type);
        output.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(uint.MaxValue, type), data));
        output.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320u : crc >> 1;
        }
        return crc;
    }
}
