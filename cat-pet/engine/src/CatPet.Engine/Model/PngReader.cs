using System.Buffers.Binary;
using System.IO.Compression;

namespace CatPet.Engine;

/// <summary>A decoded image: premultiplied 0xAARRGGBB pixels, row by row.</summary>
public sealed class Bitmap32
{
    public Bitmap32(int width, int height, uint[]? pixels = null)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Width = width; Height = height;
        Pixels = pixels ?? new uint[width * height];
        if (Pixels.Length != width * height) throw new ArgumentException("pixel count does not match the size", nameof(pixels));
    }

    public int Width { get; }
    public int Height { get; }
    public uint[] Pixels { get; }

    public uint this[int x, int y]
    {
        get => Pixels[y * Width + x];
        set => Pixels[y * Width + x] = value;
    }

    /// <summary>A copy of the rectangle (x, y, w, h); parts outside the image are transparent.</summary>
    public Bitmap32 Crop(int x, int y, int w, int h)
    {
        var b = new Bitmap32(w, h);
        for (int j = 0; j < h; j++)
        {
            int sy = y + j;
            if (sy < 0 || sy >= Height) continue;
            for (int i = 0; i < w; i++)
            {
                int sx = x + i;
                if (sx >= 0 && sx < Width) b.Pixels[j * w + i] = Pixels[sy * Width + sx];
            }
        }
        return b;
    }

    public byte[] ToPng() => Png.Encode(Pixels, Width, Height);
}

/// <summary>
/// Reads PNG files (all standard colour types and bit depths, no interlacing) into premultiplied pixels.
/// Used for model packs and AI images, so it checks sizes before allocating anything.
/// </summary>
public static class PngReader
{
    public sealed class FormatException(string message) : Exception(message);

    /// <summary>Width and height from the header, without decoding. Throws for a file that is not a PNG.</summary>
    public static (int Width, int Height) Size(ReadOnlySpan<byte> data)
    {
        if (data.Length < 33 || !data[..8].SequenceEqual(Sig) || !data.Slice(12, 4).SequenceEqual("IHDR"u8))
            throw new FormatException(Lang.T("This is not a PNG file", "ไม่ใช่ไฟล์ PNG"));
        return (BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
    }

    static ReadOnlySpan<byte> Sig => [137, 80, 78, 71, 13, 10, 26, 10];

    public static Bitmap32 Decode(byte[] data, int maxSide = 4096)
    {
        var (w, h) = Size(data);
        if (w <= 0 || h <= 0 || w > maxSide || h > maxSide)
            throw new FormatException(Lang.T($"The picture is too big ({w}×{h}). It must be at most {maxSide}×{maxSide}", $"ภาพใหญ่เกินไป ({w}×{h}) ต้องไม่เกิน {maxSide}×{maxSide}"));
        int depth = data[24], type = data[25], interlace = data[28];
        if (interlace != 0) throw new FormatException(Lang.T("Interlaced PNG pictures are not supported yet. Save it again with interlacing turned off", "ภาพ PNG แบบ interlaced ยังไม่รองรับ บันทึกใหม่โดยปิด interlace"));
        int ch = type switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        bool okDepth = type switch
        {
            0 => depth is 1 or 2 or 4 or 8 or 16,
            3 => depth is 1 or 2 or 4 or 8,
            _ => depth is 8 or 16,
        };
        if (ch == 0 || !okDepth) throw new FormatException(Lang.T($"This kind of PNG is not supported (color type {type}, bit depth {depth})", $"รูปแบบ PNG ไม่รองรับ (color type {type}, bit depth {depth})"));

        byte[]? plte = null, trns = null;
        using var idat = new MemoryStream();
        int pos = 8;
        while (pos + 8 <= data.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos));
            if (len < 0 || pos + 12L + len > data.Length) throw new FormatException(Lang.T("The PNG file is damaged (a chunk runs past the end of the file)", "ไฟล์ PNG เสีย (chunk ยาวเกินไฟล์)"));
            var kind = data.AsSpan(pos + 4, 4);
            var body = data.AsSpan(pos + 8, len);
            if (kind.SequenceEqual("PLTE"u8)) plte = body.ToArray();
            else if (kind.SequenceEqual("tRNS"u8)) trns = body.ToArray();
            else if (kind.SequenceEqual("IDAT"u8)) idat.Write(body);
            else if (kind.SequenceEqual("IEND"u8)) break;
            pos += 12 + len;
        }
        if (type == 3 && plte is null) throw new FormatException(Lang.T("The PNG file is damaged (no palette)", "ไฟล์ PNG เสีย (ไม่มี palette)"));

        int bpp = Math.Max(1, ch * depth / 8);                 // bytes per pixel for filtering
        long stride = ((long)w * ch * depth + 7) / 8;
        long rawLen = (stride + 1) * h;
        if (rawLen > 300_000_000) throw new FormatException(Lang.T("The picture is too big", "ภาพใหญ่เกินไป"));
        var raw = new byte[rawLen];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            int got = 0;
            while (got < raw.Length)
            {
                int n = z.Read(raw, got, raw.Length - got);
                if (n <= 0) break;
                got += n;
            }
            if (got < raw.Length) throw new FormatException(Lang.T("The PNG file is damaged (picture data is incomplete)", "ไฟล์ PNG เสีย (ข้อมูลภาพไม่ครบ)"));
        }

        // Undo the per-row filters in place.
        int s = (int)stride;
        var none = new byte[s];
        for (int y = 0; y < h; y++)
        {
            int o = y * (s + 1);
            var row = raw.AsSpan(o + 1, s);
            ReadOnlySpan<byte> up = y > 0 ? raw.AsSpan(o - s, s) : none;
            int first = Math.Min(bpp, s);                       // the pixels with nothing to their left
            switch (raw[o])
            {
                case 0: break;
                case 1:
                    for (int i = first; i < row.Length; i++) row[i] += row[i - bpp];
                    break;
                case 2:
                    for (int i = 0; i < row.Length; i++) row[i] += up[i];
                    break;
                case 3:
                    for (int i = 0; i < first; i++) row[i] += (byte)(up[i] >> 1);
                    for (int i = first; i < row.Length; i++) row[i] += (byte)(row[i - bpp] + up[i] >> 1);
                    break;
                case 4:
                    for (int i = 0; i < first; i++) row[i] += up[i];
                    for (int i = first; i < row.Length; i++) row[i] += (byte)Paeth(row[i - bpp], up[i], up[i - bpp]);
                    break;
                default: throw new FormatException(Lang.T("The PNG file is damaged (unknown filter)", "ไฟล์ PNG เสีย (filter ไม่รู้จัก)"));
            }
        }

        var bmp = new Bitmap32(w, h);
        var px = bmp.Pixels;
        int max = (1 << depth) - 1;
        int Sample(int row, int index)
        {
            int o = row * (s + 1) + 1;
            if (depth == 8) return raw[o + index];
            if (depth == 16) return raw[o + index * 2]; // keep the high byte
            int bit = index * depth, v = raw[o + (bit >> 3)] >> (8 - depth - (bit & 7)) & max;
            return type == 3 ? v : v * 255 / max;
        }
        int Sample16(int row, int index)
        {
            int o = row * (s + 1) + 1;
            return depth == 16 ? raw[o + index * 2] << 8 | raw[o + index * 2 + 1] : -1;
        }
        if (type == 3)
        {
            // A colour table: every entry is worked out once.
            var table = new uint[256];
            for (int i = 0; i * 3 + 2 < plte!.Length && i < 256; i++) table[i] = Pack(plte[i * 3], plte[i * 3 + 1], plte[i * 3 + 2], trns is not null && i < trns.Length ? trns[i] : 255);
            for (int y = 0; y < h; y++)
            {
                var to = px.AsSpan(y * w, w);
                if (depth == 8) { var from = raw.AsSpan(y * (s + 1) + 1, w); for (int x = 0; x < to.Length; x++) to[x] = table[from[x]]; }
                else for (int x = 0; x < to.Length; x++) to[x] = table[Sample(y, x)];
            }
            return bmp;
        }
        int trnsGray = trns is { Length: >= 2 } && type == 0 ? trns[0] << 8 | trns[1] : -1;
        int tr = -1, tg = -1, tb = -1;
        if (trns is { Length: >= 6 } && type == 2) { tr = trns[0] << 8 | trns[1]; tg = trns[2] << 8 | trns[3]; tb = trns[4] << 8 | trns[5]; }

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int r, g, b, a = 255;
                switch (type)
                {
                    case 0:
                    {
                        r = g = b = Sample(y, x);
                        int raw16 = depth == 16 ? Sample16(y, x) : (depth == 8 ? r : Sample(y, x) * max / 255);
                        if (raw16 == trnsGray) a = 0;
                        break;
                    }
                    case 2:
                        r = Sample(y, x * 3); g = Sample(y, x * 3 + 1); b = Sample(y, x * 3 + 2);
                        if (tr >= 0)
                        {
                            bool hit = depth == 16
                                ? Sample16(y, x * 3) == tr && Sample16(y, x * 3 + 1) == tg && Sample16(y, x * 3 + 2) == tb
                                : r == tr && g == tg && b == tb;
                            if (hit) a = 0;
                        }
                        break;
                    case 4:
                        r = g = b = Sample(y, x * 2); a = Sample(y, x * 2 + 1);
                        break;
                    default:
                        r = Sample(y, x * 4); g = Sample(y, x * 4 + 1); b = Sample(y, x * 4 + 2); a = Sample(y, x * 4 + 3);
                        break;
                }
                px[y * w + x] = Pack(r, g, b, a);
            }
        return bmp;
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    /// <summary>Straight RGBA to premultiplied 0xAARRGGBB.</summary>
    internal static uint Pack(int r, int g, int b, int a)
    {
        if (a <= 0) return 0;
        if (a < 255) { r = r * a / 255; g = g * a / 255; b = b * a / 255; }
        return (uint)a << 24 | (uint)r << 16 | (uint)g << 8 | (uint)b;
    }

    /// <summary>Premultiplied pixel to straight (r, g, b, a).</summary>
    internal static (int R, int G, int B, int A) Unpack(uint c)
    {
        int a = (int)(c >> 24), r = (int)(c >> 16 & 255), g = (int)(c >> 8 & 255), b = (int)(c & 255);
        if (a is > 0 and < 255) { r = Math.Min(255, r * 255 / a); g = Math.Min(255, g * 255 / a); b = Math.Min(255, b * 255 / a); }
        return (r, g, b, a);
    }
}
