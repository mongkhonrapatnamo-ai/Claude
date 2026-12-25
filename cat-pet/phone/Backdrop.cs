using Android.Content;
using Android.Graphics;
using Android.Views;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>The size of the screen in its own pixels, and what the phone's bars take of it.</summary>
readonly record struct ScreenSize(int Width, int Height, int Left, int Right, int Navigation, int Status)
{
    public static ScreenSize Of(Context c, IWindowManager wm)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var m = wm.MaximumWindowMetrics;
            var bar = m.WindowInsets.GetInsetsIgnoringVisibility(WindowInsets.Type.NavigationBars());
            return new(m.Bounds.Width(), m.Bounds.Height(), bar.Left, bar.Right, bar.Bottom, m.WindowInsets.GetInsetsIgnoringVisibility(WindowInsets.Type.StatusBars()).Top);
        }
        var size = new Point();
#pragma warning disable CA1422
        wm.DefaultDisplay!.GetRealSize(size);
#pragma warning restore CA1422
        int High(string bar) => c.Resources!.GetIdentifier(bar, "dimen", "android") is var id and not 0 ? c.Resources.GetDimensionPixelSize(id) : 0;
        return new(size.X, size.Y, 0, 0, High("navigation_bar_height"), High("status_bar_height"));
    }
}

/// <summary>Reads pictures the user has picked, and tells how bright they are and which colour they have.</summary>
static class Backdrop
{
    /// <summary>Reads a picture, no more than about <paramref name="most"/> pixels high; null = it cannot be read.</summary>
    public static Bitmap? Read(Context c, Uri from, int most)
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(28))
                return ImageDecoder.DecodeBitmap(ImageDecoder.CreateSource(c.ContentResolver!, from), new Smaller(most));
            var size = new BitmapFactory.Options { InJustDecodeBounds = true };
            using (var s = c.ContentResolver!.OpenInputStream(from)) BitmapFactory.DecodeStream(s, null, size);
            int by = 1;
            while (size.OutHeight / (by * 2) >= most) by *= 2;
            using var again = c.ContentResolver!.OpenInputStream(from);
            return BitmapFactory.DecodeStream(again, null, new BitmapFactory.Options { InSampleSize = by });
        }
        catch (Exception e) when (e is Java.Lang.Exception or System.IO.IOException) { Android.Util.Log.Warn("Mewander", e.Message ?? ""); return null; }
    }

    sealed class Smaller(int most) : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
    {
        public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return;
            // Its pixels are read and drawn on, which a picture in the memory of the graphics chip does not allow.
            decoder.Allocator = ImageDecoderAllocator.Software;
            var s = info.Size;
            if (s.Height > most) decoder.SetTargetSize(Math.Max(1, (int)((long)s.Width * most / s.Height)), most);
        }
    }

    /// <summary>How bright a picture is on the whole, 0..1.</summary>
    public static double Light(Bitmap pic) { var m = Mean(pic); return (m.R * .3 + m.G * .59 + m.B * .11) / 255; }

    /// <summary>Its colour on the whole.</summary>
    public static CatPet.Engine.Rgb Mean(Bitmap pic)
    {
        const int N = 24;
        using var small = Bitmap.CreateScaledBitmap(pic, N, N, true)!;
        var px = new int[N * N];
        small.GetPixels(px, 0, N, 0, 0, N, N);
        return new(px.Average(p => p >> 16 & 255), px.Average(p => p >> 8 & 255), px.Average(p => p & 255));
    }

    /// <summary>The winter night, as much of it as fits.</summary>
    public static Bitmap? Winter(Context c, int w, int h)
    {
        if (BitmapFactory.DecodeResource(c.Resources, Resource.Drawable.winter_night, new BitmapFactory.Options { InScaled = false }) is not { } night) return null;
        var to = Pixels.New(w, h);
        float k = Math.Max(w / (float)night.Width, h / (float)night.Height);
        using (var canvas = new Canvas(to)) canvas.DrawBitmap(night, null, new RectF((w - night.Width * k) / 2, h - night.Height * k, (w + night.Width * k) / 2, h), new Paint(PaintFlags.FilterBitmap));
        night.Recycle();
        return to;
    }
}
