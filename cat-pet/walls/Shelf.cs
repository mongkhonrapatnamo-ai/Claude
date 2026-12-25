using Android.Content;
using Android.Graphics;
using Android.Views;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;

namespace Mewander;

/// <summary>Small pictures for the page. Those of the user's are kept on the phone, so that the page is there at once next time.</summary>
static class Shelf
{
    public static Bitmap? Small(Context c, Shot shot, int w, int h)
    {
        string dir = System.IO.Path.Combine(c.CacheDir!.AbsolutePath, "small"), file = System.IO.Path.Combine(dir, $"{shot.Key.Replace(':', '_')}_{w}_{h}.jpg");
        if (System.IO.File.Exists(file) && BitmapFactory.DecodeFile(file) is { } there) return there;
        if (Pictures.Cut(c, Walls.Where(c, shot), shot, w, h) is not { } pic) return null;
        try
        {
            System.IO.Directory.CreateDirectory(dir);
            foreach (string old in System.IO.Directory.GetFiles(dir, $"{shot.Id}_*_{w}_{h}.jpg")) System.IO.File.Delete(old);
            using var to = System.IO.File.Create(file);
            pic.Compress(Bitmap.CompressFormat.Jpeg!, 88, to);
        }
        catch (System.IO.IOException) { }
        return pic;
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

/// <summary>A small phone that shows what is on the home screen or on the lock screen.</summary>
sealed class Phone(Context c, Ui ui, bool locked, bool on) : View(c)
{
    readonly Paint _smooth = new(PaintFlags.FilterBitmap | PaintFlags.AntiAlias), _fill = new(PaintFlags.AntiAlias), _text = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    readonly Android.Graphics.Path _screen = new();
    Bitmap? _pic;

    public void Show(Bitmap b) { _pic = b; Invalidate(); }

    protected override void OnDraw(Canvas canvas)
    {
        float edge = ui.Dp(4), r = ui.Dp(20);
        _fill.Color = on ? ui.Teal : ui.Soft;
        canvas.DrawRoundRect(0, 0, Width, Height, r, r, _fill);
        _screen.Reset();
        _screen.AddRoundRect(edge, edge, Width - edge, Height - edge, r - edge, r - edge, Android.Graphics.Path.Direction.Cw!);
        canvas.Save();
        canvas.ClipPath(_screen);
        if (_pic is { } p) canvas.DrawBitmap(p, null, new RectF(0, 0, Width, Height), _smooth); else canvas.DrawColor(ui.Card);
        _fill.Color = Color.Argb(150, 255, 255, 255);
        if (locked)
        {
            _text.Color = Color.White; _text.TextSize = ui.Dp(24); _text.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal));
            _text.SetShadowLayer(ui.Dp(2), 0, 0, Color.Argb(120, 0, 0, 0));
            canvas.DrawText(DateTime.Now.ToString("H:mm"), Width / 2f, Height * .2f, _text);
        }
        else
            for (int i = 0; i < 4; i++)
            {
                float s = Width * .15f, x = Width * (.14f + i * .24f) - s / 2 + Width * .005f, y = Height - edge - s * 1.6f;
                canvas.DrawRoundRect(x, y, x + s, y + s, s * .32f, s * .32f, _fill);
            }
        canvas.Restore();
    }
}
