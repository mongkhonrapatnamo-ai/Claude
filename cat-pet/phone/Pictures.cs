using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media;
using CatPet.Engine;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// The files of the user's own pictures and clips. Each is kept with the app just as good as it was, so it stays when the photo is moved or
/// deleted. Nothing leaves the phone.
/// </summary>
static class Pictures
{
    /// <summary>A clip's first picture is kept beside it, under its name with this at the end.</summary>
    public const string Still = ".still";
    const long Spare = 300L << 20;

    static string Folder(Context c) => System.IO.Path.Combine((c.ApplicationContext ?? c).FilesDir!.AbsolutePath, "pictures");
    public static string File(Context c, string name) => System.IO.Path.Combine(Folder(c), name);
    public static bool Has(Context c, Shot shot) => System.IO.File.Exists(File(c, shot.Id)) && (shot.Kind != ShotKind.Clip || System.IO.File.Exists(File(c, shot.Id + Still)));

    /// <summary>Where the picture itself is, or the clip; or, with <paramref name="still"/>, something that does not move.</summary>
    public static string Name(Shot shot, bool still) => still && shot.Kind == ShotKind.Clip ? shot.Id + Still : shot.Id;

    public enum Trouble { None, Unreadable, NoRoom }

    /// <summary>Takes a picture or a clip into the app. Takes a while: not for the main thread.</summary>
    public static (Shot? Shot, Trouble Why) Keep(Context c, Uri from)
    {
        string id = DateTime.UtcNow.Ticks.ToString("x") + Random.Shared.Next(4096).ToString("x3"), to = File(c, id);
        try
        {
            System.IO.Directory.CreateDirectory(Folder(c));
            if (new Android.OS.StatFs(Folder(c)).AvailableBytes < Size(c, from) + Spare) return (null, Trouble.NoRoom);
            string type = c.ContentResolver!.GetType(from) ?? "";
            var shot = type.StartsWith("video/") ? KeepClip(c, from, id, to) : KeepPicture(c, from, id, to) ?? (type.StartsWith("image/") ? null : KeepClip(c, from, id, to));
            if (shot is not null) return (shot, Trouble.None);
        }
        catch (Exception e) when (e is Java.Lang.Throwable or System.IO.IOException or UnauthorizedAccessException) { Android.Util.Log.Warn("Mewander", e.Message); }
        Drop(c, id);                                                                        // only the copy that was no use
        return (null, Trouble.Unreadable);
    }

    static long Size(Context c, Uri from)
    {
        try { using var f = c.ContentResolver!.OpenAssetFileDescriptor(from, "r"); return Math.Max(0, f?.Length ?? 0); }
        catch (Exception e) when (e is Java.Lang.Throwable or System.IO.IOException) { return 0; }
    }

    static bool Copy(Context c, Uri from, string to)
    {
        using var s = c.ContentResolver!.OpenInputStream(from);
        if (s is null) return false;
        using var file = System.IO.File.Create(to);
        s.CopyTo(file, 1 << 17);
        return true;
    }

    static Shot? KeepPicture(Context c, Uri from, string id, string to)
    {
        if (!Copy(c, from, to)) return null;
        var shot = new Shot(id);
        var seen = new Fit(64, 64, shot);
        if (Cut(c, Uri.FromFile(new Java.IO.File(to))!, seen) is not { } small) return null;
        small.Recycle();
        if (seen.Moves) shot.Kind = ShotKind.Moving;
        return shot;
    }

    static Shot? KeepClip(Context c, Uri from, string id, string to)
    {
        // Without its sound: a wallpaper is silent, and the phone need not keep its loudspeaker ready. The pictures are copied as they are.
        if (!Silent(c, from, to) && !Copy(c, from, to)) return null;
        using var look = new MediaMetadataRetriever();
        try
        {
            look.SetDataSource(to);
            if (look.ExtractMetadata(MetadataKey.HasVideo) is not "yes" || look.GetFrameAtTime(0, Option.ClosestSync) is not { } first) return null;
            using (var file = System.IO.File.Create(to + Still)) first.Compress(Bitmap.CompressFormat.Jpeg!, 95, file);
            first.Recycle();
            return new Shot(id) { Kind = ShotKind.Clip, Length = long.TryParse(look.ExtractMetadata(MetadataKey.Duration), out long ms) ? ms / 1000.0 : 0 };
        }
        finally { look.Release(); }
    }

    /// <summary>Copies only the pictures of a clip, not its sound, without changing them. False = not possible with this kind of clip.</summary>
    static bool Silent(Context c, Uri from, string to)
    {
        MediaExtractor? read = null;
        MediaMuxer? write = null;
        try
        {
            read = new MediaExtractor();
            read.SetDataSource(c, from, null);
            int track = -1;
            for (int i = 0; i < read.TrackCount && track < 0; i++) if (read.GetTrackFormat(i).GetString(MediaFormat.KeyMime)?.StartsWith("video/") == true) track = i;
            if (track < 0) return false;
            var format = read.GetTrackFormat(track);
            string kind = format.GetString(MediaFormat.KeyMime)!;
            int Of(string key, int other) => format.ContainsKey(key) ? format.GetInteger(key) : other;
            write = new MediaMuxer(to, kind is "video/x-vnd.on2.vp8" or "video/x-vnd.on2.vp9" ? MuxerOutputType.Webm : MuxerOutputType.Mpeg4);
            write.SetOrientationHint(Of(MediaFormat.KeyRotation, 0));
            int at = write.AddTrack(format);
            write.Start();
            read.SelectTrack(track);
            using var part = Java.Nio.ByteBuffer.Allocate(Math.Clamp(Math.Max(Of(MediaFormat.KeyMaxInputSize, 0), Of(MediaFormat.KeyWidth, 1920) * Of(MediaFormat.KeyHeight, 1080) * 3 / 4), 1 << 20, 32 << 20))!;
            using var info = new MediaCodec.BufferInfo();
            long last = 0;
            for (int n; (n = read.ReadSampleData(part, 0)) >= 0; read.Advance())
            {
                info.Set(0, n, read.SampleTime, (read.SampleFlags & MediaExtractorSampleFlags.Sync) != 0 ? MediaCodecBufferFlags.KeyFrame : MediaCodecBufferFlags.None);
                write.WriteSampleData(at, part, info);
                last = Math.Max(last, read.SampleTime);
            }
            write.Stop();
            return last > 0 || read.SampleTime < 0;
        }
        catch (Exception e) when (e is Java.Lang.Throwable or System.IO.IOException) { Android.Util.Log.Info("Mewander", "kept with its sound: " + e.Message); return false; }
        finally
        {
            read?.Release();
            try { write?.Release(); } catch (Java.Lang.Throwable) { }
        }
    }

    /// <summary>The user does not want one any more: its copy here goes, the photo itself stays where it is.</summary>
    public static void Drop(Context c, string id)
    {
        foreach (string name in new[] { id, id + Still }) try { System.IO.File.Delete(File(c, name)); } catch (System.IO.IOException) { }
    }

    /// <summary>Decodes only the part that is to be seen, as large as it is shown.</summary>
    sealed class Fit(int width, int height, Shot shot) : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
    {
        public int Width => width;
        public int Height => height;
        public Shot Shot => shot;
        public bool Moves { get; private set; }

        public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return;
            Moves = info.IsAnimated;
            // Its pixels are read and drawn on, which a picture in the memory of the graphics chip does not allow.
            decoder.Allocator = ImageDecoderAllocator.Software;
            var (w, h) = (info.Size.Width, info.Size.Height);
            var part = Album.Part(w, h, width, height, shot.X, shot.Y, shot.Zoom);
            double k = width / part.Width;
            int tw = Math.Max(width, (int)Math.Round(w * k)), th = Math.Max(height, (int)Math.Round(h * k));
            decoder.SetTargetSize(tw, th);
            int x = Math.Clamp((int)Math.Round(part.X * k), 0, tw - width), y = Math.Clamp((int)Math.Round(part.Y * k), 0, th - height);
            decoder.Crop = new Rect(x, y, x + width, y + height);
        }
    }

    /// <summary>The part of a picture that is to be seen, of this size. Null = it cannot be opened. Takes a while.</summary>
    public static Bitmap? Cut(Context c, Uri from, Shot shot, int width, int height) => Cut(c, from, new Fit(width, height, shot));

    static Bitmap? Cut(Context c, Uri from, Fit fit)
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(28)) return ImageDecoder.DecodeBitmap(Source(c, from), fit);
            var size = new BitmapFactory.Options { InJustDecodeBounds = true };
            using (var s = c.ContentResolver!.OpenInputStream(from)) BitmapFactory.DecodeStream(s, null, size);
            if (size.OutWidth < 1) return null;
            var part = Album.Part(size.OutWidth, size.OutHeight, fit.Width, fit.Height, fit.Shot.X, fit.Shot.Y, fit.Shot.Zoom);
            int by = 1;
            while (part.Width / (by * 2) >= fit.Width) by *= 2;
            using var again = c.ContentResolver!.OpenInputStream(from);
            if (BitmapFactory.DecodeStream(again, null, new BitmapFactory.Options { InSampleSize = by }) is not { } pic) return null;
            var to = Pixels.New(fit.Width, fit.Height);
            float k = (float)(fit.Width / part.Width), z = k * size.OutWidth / pic.Width;
            using (var canvas = new Canvas(to))
            {
                canvas.Translate((float)-part.X * k, (float)-part.Y * k);
                canvas.Scale(z, z);
                canvas.DrawBitmap(pic, 0, 0, new Android.Graphics.Paint(PaintFlags.FilterBitmap));
            }
            pic.Recycle();
            return to;
        }
        catch (Exception e) when (e is Java.Lang.Throwable or System.IO.IOException) { Android.Util.Log.Warn("Mewander", e.Message); return null; }
    }

    /// <summary>A picture that moves keeps its file open. One of the other app's must not make this app hang on that one meanwhile.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    static ImageDecoder.Source Source(Context c, Uri from)
    {
        if (Family.Open(c, from) is not { } file) return ImageDecoder.CreateSource(c.ContentResolver!, from);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) return ImageDecoder.CreateSource(new Opened(file));
        using var s = new Android.OS.ParcelFileDescriptor.AutoCloseInputStream(file);
        using var all = new Java.IO.ByteArrayOutputStream();
        var part = new byte[1 << 16];
        for (int n; (n = s.Read(part)) > 0; ) all.Write(part, 0, n);
        return ImageDecoder.CreateSource(Java.Nio.ByteBuffer.Wrap(all.ToByteArray()!)!);
    }

    sealed class Opened(Android.OS.ParcelFileDescriptor file) : Java.Lang.Object, Java.Util.Concurrent.ICallable
    {
        public Java.Lang.Object? Call() => new Android.Content.Res.AssetFileDescriptor(file, 0, Android.Content.Res.AssetFileDescriptor.UnknownLength);
    }

    /// <summary>A picture that moves, cut like <see cref="Cut(Context, Uri, Shot, int, int)"/>. Null = it does not.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    public static AnimatedImageDrawable? Moving(Context c, Uri from, Shot shot, int width, int height)
    {
        try { return ImageDecoder.DecodeDrawable(Source(c, from), new Fit(width, height, shot)) as AnimatedImageDrawable; }
        catch (Java.Lang.Throwable e) { Android.Util.Log.Warn("Mewander", e.Message ?? ""); return null; }
    }
}
