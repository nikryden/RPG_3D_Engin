using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Axiom.Core.Imaging;

/// <summary>Reads the common kinds of PNG: 8 bits per channel, gray or color, with or without see-through parts, not interlaced.</summary>
public static class PngReader
{
    public static Image Load(string path) => Read(File.ReadAllBytes(path));

    public static Image Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 8 || file[0] != 0x89 || file[1] != 'P') throw new InvalidDataException("not a PNG");
        int width = 0, height = 0, channels = 0;
        using var packed = new MemoryStream();
        for (int at = 8; at + 12 <= file.Length;)
        {
            int size = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            var body = file.Slice(at + 8, size);
            switch (Encoding.ASCII.GetString(file.Slice(at + 4, 4)))
            {
                case "IHDR":
                    (width, height) = (BinaryPrimitives.ReadInt32BigEndian(body), BinaryPrimitives.ReadInt32BigEndian(body[4..]));
                    channels = body[9] switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 0 };
                    if (body[8] != 8 || channels == 0 || body[12] != 0) throw new InvalidDataException("this kind of PNG is not supported");
                    break;
                case "IDAT": packed.Write(body); break;
            }
            at += size + 12;
        }
        packed.Position = 0;
        using var stream = new ZLibStream(packed, CompressionMode.Decompress);
        int stride = width * channels;
        byte[] line = new byte[stride], above = new byte[stride], rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int filter = stream.ReadByte();
            stream.ReadExactly(line);
            Restore(filter, line, above, channels);
            for (int x = 0; x < width; x++)
            {
                int from = x * channels, to = (y * width + x) * 4;
                bool gray = channels < 3;
                rgba[to] = line[from];
                rgba[to + 1] = line[gray ? from : from + 1];
                rgba[to + 2] = line[gray ? from : from + 2];
                rgba[to + 3] = channels is 2 or 4 ? line[from + channels - 1] : (byte)255;
            }
            (line, above) = (above, line);
        }
        return new(width, height, rgba);
    }

    /// <summary>PNG stores differences to the pixels on the left and above.</summary>
    private static void Restore(int filter, byte[] line, byte[] above, int step)
    {
        for (int i = 0; i < line.Length; i++)
        {
            int left = i >= step ? line[i - step] : 0, up = above[i], corner = i >= step ? above[i - step] : 0;
            line[i] += (byte)(filter switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Nearest(left, up, corner), _ => throw new InvalidDataException("the PNG is damaged") });
        }
        static int Nearest(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }
}
