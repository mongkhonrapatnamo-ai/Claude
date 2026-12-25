using Android.Graphics;

namespace Mewander;

/// <summary>Copies the engine's pictures (premultiplied 0xAARRGGBB) into Android bitmaps (R, G, B, A bytes).</summary>
static unsafe class Pixels
{
    /// <summary>Fills the whole bitmap from the part of the picture whose top left corner is at (x0, y0); outside the picture it is clear.</summary>
    public static void Copy(uint[] from, int fw, int fh, int x0, int y0, Bitmap to)
    {
        int w = to.Width, h = to.Height, stride = to.RowBytes / 4;
        var start = (uint*)to.LockPixels();
        if (start == null) return;
        try
        {
            int left = Math.Clamp(-x0, 0, w), right = Math.Clamp(fw - x0, left, w);
            for (int y = 0; y < h; y++)
            {
                var row = new Span<uint>(start + (long)y * stride, w);
                int sy = y + y0;
                if (sy < 0 || sy >= fh) { row.Clear(); continue; }
                row[..left].Clear(); row[right..].Clear();
                var src = from.AsSpan(sy * fw + left + x0, right - left);
                var dst = row[left..right];
                for (int i = 0; i < dst.Length; i++)
                {
                    uint c = src[i];
                    dst[i] = c & 0xFF00FF00u | c >> 16 & 0xFF | (c & 0xFF) << 16;
                }
            }
        }
        finally { to.UnlockPixels(); }
    }

    public static Bitmap New(int w, int h) => Bitmap.CreateBitmap(Math.Max(1, w), Math.Max(1, h), Bitmap.Config.Argb8888!);
}
