using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Views;
using Android.Widget;
using Paint = Android.Graphics.Paint;
using Orientation = Android.Widget.Orientation;
using Switch = Android.Widget.Switch;

namespace Mewander;

/// <summary>The look of the page (the colours of the Mewander logo, light and dark) and the few controls it is made of.</summary>
sealed class Ui(Context c, bool? dark = null)
{
    public readonly bool Dark = dark ?? (c.Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;
    readonly float _density = c.Resources!.DisplayMetrics!.Density;

    public Color Back => Dark ? Color.Rgb(23, 17, 14) : Color.Rgb(255, 250, 242);
    public Color Card => Dark ? Color.Rgb(38, 29, 24) : Color.Rgb(255, 255, 255);
    public Color Soft => Dark ? Color.Rgb(56, 43, 36) : Color.Rgb(247, 237, 224);
    public Color Ink => Dark ? Color.Rgb(252, 242, 230) : Color.Rgb(59, 38, 30);
    public Color Faint => Dark ? Color.Rgb(203, 178, 158) : Color.Rgb(122, 92, 72);
    public Color Teal => Dark ? Color.Rgb(74, 190, 182) : Color.Rgb(30, 110, 118);
    /// <summary>For something that is still missing.</summary>
    public Color Warn => Dark ? Color.Rgb(255, 170, 110) : Color.Rgb(178, 72, 16);
    public Color OnTeal => Dark ? Color.Rgb(12, 34, 36) : Color.White;

    public int Dp(double v) => (int)Math.Round(v * _density);

    public LinearLayout.LayoutParams Wide(int top = 0, int h = ViewGroup.LayoutParams.WrapContent) =>
        new(ViewGroup.LayoutParams.MatchParent, h) { TopMargin = Dp(top) };

    public Drawable Round(Color fill, double radius, bool press = false, Color? edge = null)
    {
        var d = new GradientDrawable();
        d.SetColor(fill); d.SetCornerRadius(Dp(radius));
        if (edge is { } e) d.SetStroke(Dp(2), e);
        return press ? new RippleDrawable(ColorStateList.ValueOf(Color.Argb(50, Ink.R, Ink.G, Ink.B)), d, d) : d;
    }

    public TextView Text(string s, float size, Color color, bool bold = false)
    {
        var t = new TextView(c) { Text = s, TextSize = size };
        t.SetTextColor(color);
        if (bold) t.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Bold);
        return t;
    }

    public LinearLayout Column() => new(c) { Orientation = Orientation.Vertical };

    /// <summary>A titled card; add its rows to what is returned.</summary>
    public LinearLayout Section(LinearLayout page, string title)
    {
        var t = Text(title, 17, Ink, bold: true);
        t.SetPadding(Dp(6), 0, 0, 0);
        if (OperatingSystem.IsAndroidVersionAtLeast(28)) t.AccessibilityHeading = true;
        page.AddView(t, Wide(22));
        var card = Column();
        card.Background = Round(Card, 20);
        card.SetPadding(Dp(16), Dp(8), Dp(16), Dp(12));
        page.AddView(card, Wide(8));
        return card;
    }

    public void Label(LinearLayout to, string s, int top = 12) => to.AddView(Text(s, 14, Faint), Wide(top));

    public Switch Toggle(LinearLayout to, string label, string? about, bool on, Action<bool> changed)
    {
        var row = new LinearLayout(c) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(Dp(52));
        var words = Column();
        words.AddView(Text(label, 16, Ink));
        if (about is not null) words.AddView(Text(about, 13, Faint));
        words.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        var sw = new Switch(c) { Checked = on, ContentDescription = about is null ? label : $"{label}. {about}" };
        int[][] states = [[Android.Resource.Attribute.StateChecked], []];
        sw.ThumbTintList = new ColorStateList(states, [Teal, Dark ? Color.Rgb(170, 150, 136) : Color.Rgb(250, 246, 240)]);
        sw.TrackTintList = new ColorStateList(states, [Color.Argb(150, Teal.R, Teal.G, Teal.B), Color.Argb(110, Faint.R, Faint.G, Faint.B)]);
        sw.CheckedChange += (_, e) => changed(e.IsChecked);
        row.AddView(sw);
        row.Click += (_, _) => sw.Toggle();
        to.AddView(row, Wide(4));
        return sw;
    }

    public void Slider(LinearLayout to, string label, int min, int max, int value, Func<int, string> show, Action<int> changed)
    {
        var head = new LinearLayout(c);
        head.AddView(Text(label, 16, Ink), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        var now = Text(show(value), 15, Teal, bold: true);
        head.AddView(now);
        to.AddView(head, Wide(12));
        var bar = new SeekBar(c) { Max = max - min, Progress = value - min, ContentDescription = label };
        bar.ProgressTintList = bar.ThumbTintList = ColorStateList.ValueOf(Teal);
        bar.ProgressChanged += (_, e) => now.Text = show(e.Progress + min);
        bar.StopTrackingTouch += (_, e) => changed(e.SeekBar!.Progress + min);
        bar.SetMinimumHeight(Dp(44));
        to.AddView(bar, Wide(2));
    }

    public Button Button(string text, bool strong, Action click)
    {
        var b = new Button(c) { Text = text, TextSize = strong ? 17 : 15, StateListAnimator = null };
        b.SetAllCaps(false);
        b.SetTextColor(strong ? OnTeal : Teal);
        b.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Bold);
        b.Background = Round(strong ? Teal : Soft, 26, press: true);
        b.SetPadding(Dp(18), 0, Dp(18), 0);
        b.SetMinHeight(Dp(48)); b.SetMinimumHeight(Dp(48));
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Shows on a button whether something is on, with its sign.</summary>
    public void Fill(Button b, bool on, int sign)
    {
        var text = on ? OnTeal : Teal;
        b.SetTextColor(text);
        b.Background = Round(on ? Teal : Soft, 26, press: true);
        var d = c.GetDrawable(sign)!.Mutate();
        d.SetTint(text); d.SetBounds(0, 0, Dp(22), Dp(22));
        b.SetCompoundDrawablesRelative(d, null, null, null);
        b.CompoundDrawablePadding = Dp(4);
    }

    /// <summary>A row that scrolls sideways.</summary>
    public LinearLayout Strip(LinearLayout to, int top = 8)
    {
        var scroll = new HorizontalScrollView(c) { HorizontalScrollBarEnabled = false };
        scroll.SetClipToPadding(false);
        var row = new LinearLayout(c);
        row.SetGravity(GravityFlags.CenterVertical);
        scroll.AddView(row);
        to.AddView(scroll, Wide(top));
        return row;
    }

    public void Chip(LinearLayout row, string text, bool on, Action click)
    {
        var t = Text(text, 15, on ? OnTeal : Ink);
        t.Gravity = GravityFlags.Center;
        t.SetPadding(Dp(16), 0, Dp(16), 0);
        t.SetMinHeight(Dp(44));
        t.Background = Round(on ? Teal : Soft, 22, press: true);
        Choice(t, text, on, click);
        row.AddView(t, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = Dp(8) });
    }

    /// <summary>A picture with a name under it.</summary>
    public Tiled Tile(LinearLayout row, int picture, string text, bool on, Action click) => Tile(row, picture, null, text, on, click);
    public Tiled Tile(LinearLayout row, Bitmap picture, string text, bool on, Action click) => Tile(row, 0, picture, text, on, click);

    /// <summary>A tile that is there already, to change what it shows.</summary>
    public sealed class Tiled(LinearLayout box, ImageView picture, TextView text)
    {
        public void Show(Bitmap b) { picture.SetImageBitmap(b); picture.SetScaleType(ImageView.ScaleType.Center); }

        public void Show(string name)
        {
            text.Text = name;
            box.ContentDescription = name;
            if (OperatingSystem.IsAndroidVersionAtLeast(26)) box.TooltipText = name;
        }
    }

    Tiled Tile(LinearLayout row, int picture, Bitmap? drawn, string text, bool on, Action click)
    {
        var box = Column();
        box.SetGravity(GravityFlags.CenterHorizontal);
        box.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
        box.Background = Round(Soft, 16, press: true, edge: on ? Teal : Soft);
        var img = new ImageView(c);
        if (drawn is not null) { img.SetImageBitmap(drawn); img.SetScaleType(ImageView.ScaleType.Center); }
        else if (picture != 0) img.SetImageResource(picture);
        else
        {
            img.SetImageResource(Resource.Drawable.ic_add);
            img.ImageTintList = ColorStateList.ValueOf(Teal);
        }
        box.AddView(img, new LinearLayout.LayoutParams(Dp(76), Dp(64)));
        var t = Text(text, 13, Ink, bold: on);
        t.SetMaxLines(1); t.Ellipsize = TextUtils.TruncateAt.End; t.Gravity = GravityFlags.Center;
        box.AddView(t, new LinearLayout.LayoutParams(Dp(92), ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4) });
        Choice(box, text, on, click);
        row.AddView(box, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = Dp(8) });
        return new Tiled(box, img, t);
    }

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

    /// <summary>A round sample of a coat: its main colour, and the second one in the corner.</summary>
    public void Swatch(LinearLayout row, string name, Color a, Color b, bool on, Action click)
    {
        var v = new Dot(c, a, b, on, Teal, Color.Argb(70, Ink.R, Ink.G, Ink.B), _density);
        Choice(v, name, on, click);
        row.AddView(v, new LinearLayout.LayoutParams(Dp(48), Dp(48)) { RightMargin = Dp(4) });
    }

    static void Choice(View v, string name, bool on, Action click)
    {
        v.ContentDescription = name; v.Selected = on; v.Clickable = v.Focusable = true;
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) v.TooltipText = name;
        v.Click += (_, _) => click();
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
