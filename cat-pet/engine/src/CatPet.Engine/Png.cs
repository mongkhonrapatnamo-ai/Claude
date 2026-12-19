using System.Buffers.Binary;
using System.IO.Compression;

namespace CatPet.Engine;

/// <summary>Minimal PNG writer for premultiplied 0xAARRGGBB pixels (snapshots, debugging, profile thumbnails).</summary>
public static class Png
{
    public static byte[] Encode(ReadOnlySpan<uint> pixels, int width, int height)
    {
        var raw = new byte[height * (width * 4 + 1)];
        for (int y = 0; y < height; y++)
        {
            int o = y * (width * 4 + 1);
            raw[o++] = 0;
            for (int x = 0; x < width; x++)
            {
                uint c = pixels[y * width + x];
                uint a = c >> 24;
                byte r = (byte)((c >> 16) & 255), g = (byte)((c >> 8) & 255), b = (byte)(c & 255);
                if (a is > 0 and < 255)
                {
                    r = (byte)Math.Min(255, r * 255 / a); g = (byte)Math.Min(255, g * 255 / a); b = (byte)Math.Min(255, b * 255 / a);
                }
                raw[o++] = r; raw[o++] = g; raw[o++] = b; raw[o++] = (byte)a;
            }
        }
        byte[] z;
        using (var ms = new MemoryStream())
        {
            using (var zs = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) zs.Write(raw);
            z = ms.ToArray();
        }
        using var outp = new MemoryStream();
        outp.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(outp, "IHDR", ihdr);
        Chunk(outp, "IDAT", z);
        Chunk(outp, "IEND", []);
        return outp.ToArray();
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        data.CopyTo(td, 4);
        s.Write(td);
        BinaryPrimitives.WriteUInt32BigEndian(len, Crc(td));
        s.Write(len);
    }

    static readonly uint[] Table = MakeTable();

    static uint[] MakeTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    static uint Crc(byte[] d)
    {
        uint c = 0xFFFFFFFFu;
        foreach (var b in d) c = Table[(c ^ b) & 255] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
