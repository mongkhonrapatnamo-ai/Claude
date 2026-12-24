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

/// <summary>Pictures the user has chosen: read once, made smaller, and kept with the app. Nothing leaves the phone.</summary>
static class Backdrop
{
    /// <summary>The user's own picture for the wallpaper.</summary>
    public static string File(Context c) => System.IO.Path.Combine((c.ApplicationContext ?? c).FilesDir!.AbsolutePath, "backdrop.jpg");
    /// <summary>Goes up when there is a new one.</summary>
    public static int Version { get; private set; }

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

    /// <summary>Makes a picture the wallpaper: cut to the shape of the screen. False = it cannot be read.</summary>
    public static bool Take(Context c, Uri from, int width, int height)
    {
        if (Read(c, from, Math.Max(width, height) * 3 / 2) is not { } pic) return false;
        using var to = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
        float k = Math.Max(width / (float)pic.Width, height / (float)pic.Height), w = pic.Width * k, h = pic.Height * k;
        using (var canvas = new Canvas(to))
            canvas.DrawBitmap(pic, null, new RectF((width - w) / 2, (height - h) / 2, (width + w) / 2, (height + h) / 2), new Android.Graphics.Paint(PaintFlags.FilterBitmap));
        try
        {
            using (var file = System.IO.File.Create(File(c) + ".new")) to.Compress(Bitmap.CompressFormat.Jpeg!, 93, file);
            System.IO.File.Move(File(c) + ".new", File(c), overwrite: true);
        }
        catch (System.IO.IOException) { return false; }
        finally { pic.Recycle(); to.Recycle(); }
        Version++;
        return true;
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

    /// <summary>The system's own picker: it hands over only the one picture that is tapped, so the app needs no permission.</summary>
    public static Intent Pick(Context c)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            var pick = new Intent(Android.Provider.MediaStore.ActionPickImages).SetType("image/*")!;
            if (pick.ResolveActivity(c.PackageManager!) is not null) return pick;
        }
        return new Intent(Intent.ActionGetContent).SetType("image/*")!.AddCategory(Intent.CategoryOpenable)!;
    }
}
