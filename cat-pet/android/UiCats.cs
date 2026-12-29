using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Paint = Android.Graphics.Paint;

namespace Mewander;

/// <summary>What only the page of the cats has: pictures of cats and furniture, and samples of coats.</summary>
sealed partial class Ui
{
    /// <summary>One of the user's cats in the coat and the clothes it has now, to fit into a tile. Null when its model cannot be read.</summary>
    public async Task<Bitmap?> Picture(Pet pet)
    {
        var (look, own) = (pet.Look.Clone(), pet.Own);
        int w = Dp(76), h = Dp(64);
        CatPet.Engine.Sprite? s;
        try
        {
            var pack = await Models.Load(c, look.Model);
            s = await Task.Run(() =>
            {
                if (own) pack.ApplyOwnColors(look);
                return CatPet.Engine.CatPortrait.Of(pack, look.Sanitized(), w, h);
            });
        }
        catch (Exception e) when (e is CatPet.Engine.ModelPack.LoadException or System.IO.IOException or Java.IO.IOException) { return null; }
        if (s is null) return null;
        var b = Pixels.New(s.Width, s.Height);
        Pixels.Copy(s.Pixels, s.Width, s.Height, 0, 0, b);
        b.Density = (int)c.Resources!.DisplayMetrics!.DensityDpi;       // so that it is not enlarged once more
        return b;
    }

    /// <summary>A piece of furniture as it stands on the screen, in whole pixels, to fit into a <see cref="Tile(LinearLayout, Bitmap, string, bool, Action)"/>.</summary>
    public Bitmap Picture(CatPet.Engine.DecorKind kind)
    {
        var one = CatPet.Engine.Sprites.Decor(kind, 1 / 3.0);
        double k = Math.Max(1, Math.Floor(Math.Min(76 * _density / one.Width, 64 * _density / one.Height)));
        var s = CatPet.Engine.Sprites.Decor(kind, k / 3);
        var b = Pixels.New(s.Width, s.Height);
        Pixels.Copy(s.Pixels, s.Width, s.Height, 0, 0, b);
        b.Density = (int)c.Resources!.DisplayMetrics!.DensityDpi;       // so that it is not enlarged once more
        return b;
    }

    /// <summary>
    /// A slider that is followed while it moves, with a button at each end for one step at a time. What comes back sets it from outside.
    /// </summary>
    /// <param name="moved">With every step.</param>
    /// <param name="done">Once the finger is off it.</param>
    public Action<int> Fine(LinearLayout to, string label, (string Sign, string Name) less, (string Sign, string Name) more, int min, int max, int value, Func<int, string> show, Action<int> moved, Action done)
    {
        var head = new LinearLayout(c);
        head.AddView(Text(label, 16, Ink), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        var now = Text(show(value), 15, Teal, bold: true);
        head.AddView(now);
        to.AddView(head, Wide(12));
        var row = new LinearLayout(c);
        row.SetGravity(GravityFlags.CenterVertical);
        var bar = new SeekBar(c) { Max = max - min, Progress = Math.Clamp(value, min, max) - min, ContentDescription = label };
        bar.ProgressTintList = bar.ThumbTintList = Android.Content.Res.ColorStateList.ValueOf(Teal);
        bar.SetMinimumHeight(Dp(48));
        bar.ProgressChanged += (_, e) => { now.Text = show(e.Progress + min); moved(e.Progress + min); };
        bar.StopTrackingTouch += (_, _) => done();
        TextView Step(string sign, string name, int by)
        {
            var t = Text(sign, 20, Teal, bold: true);
            t.Gravity = GravityFlags.Center;
            t.Background = Round(Soft, 24, press: true);
            Choice(t, name, false, () => { bar.Progress += by; done(); });
            return t;
        }
        row.AddView(Step(less.Sign, less.Name, -1), new LinearLayout.LayoutParams(Dp(48), Dp(48)));
        row.AddView(bar, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        row.AddView(Step(more.Sign, more.Name, 1), new LinearLayout.LayoutParams(Dp(48), Dp(48)));
        to.AddView(row, Wide(2));
        return v => bar.Progress = Math.Clamp(v, min, max) - min;
    }

    /// <summary>A round sample of a coat: its main colour, and the second one in the corner.</summary>
    public void Swatch(LinearLayout row, string name, Color a, Color b, bool on, Action click)
    {
        var v = new Dot(c, a, b, on, Teal, Color.Argb(70, Ink.R, Ink.G, Ink.B), _density);
        Choice(v, name, on, click);
        row.AddView(v, new LinearLayout.LayoutParams(Dp(48), Dp(48)) { RightMargin = Dp(4) });
    }

    sealed class Dot(Context c, Color a, Color b, bool on, Color ring, Color edge, float density) : View(c)
    {
        readonly Paint _p = new(PaintFlags.AntiAlias);

        protected override void OnDraw(Canvas canvas)
        {
            float x = Width / 2f, y = Height / 2f, r = 16 * density;
            _p.SetStyle(Paint.Style.Fill);
            _p.Color = a; canvas.DrawCircle(x, y, r, _p);
            _p.Color = b; canvas.DrawArc(x - r, y - r, x + r, y + r, 0, 90, true, _p);
            _p.SetStyle(Paint.Style.Stroke);
            _p.StrokeWidth = density; _p.Color = edge; canvas.DrawCircle(x, y, r, _p);
            if (on) { _p.StrokeWidth = 2.5f * density; _p.Color = ring; canvas.DrawCircle(x, y, r + 4 * density, _p); }
        }
    }
}
