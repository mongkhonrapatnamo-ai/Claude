using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;
using Orientation = Android.Widget.Orientation;

namespace Mewander;

/// <summary>
/// A row of small buttons: food, toys, the feather wand and laser dot that a finger leads, and a chase for two cats. It comes up over a cat
/// that was tapped, on the screen as well as in the app's room.
/// </summary>
sealed class ToyBar : LinearLayout
{
    /// <summary>What was tapped. <see cref="CatCommand.ClearToys"/> is the last button: it ends the play, or puts the toys away.</summary>
    public event Action<CatCommand>? Chosen;

    static readonly CatCommand[] All = [CatCommand.Feed, CatCommand.ToggleYarn, CatCommand.AddMouse, CatCommand.ToggleWand, CatCommand.ToggleLaser, CatCommand.PlayTogether, CatCommand.ClearToys];
    readonly TextView[] _items = new TextView[All.Length];
    readonly Ui _ui;
    readonly double _wide;
    int _cats = -1;
    public const int High = 70;

    public ToyBar(Context c, double wide) : base(c)
    {
        _ui = new Ui(c); _wide = wide;
        Orientation = Orientation.Horizontal;
        Background = _ui.Round(_ui.Card, 22, edge: _ui.Soft);
        SetPadding(_ui.Dp(6), _ui.Dp(5), _ui.Dp(6), _ui.Dp(5));
        for (int i = 0; i < All.Length; i++)
        {
            var what = All[i];
            var t = _items[i] = _ui.Text("", 11, _ui.Ink);
            t.Gravity = GravityFlags.CenterHorizontal; t.SetSingleLine(true); t.SetPadding(0, _ui.Dp(5), 0, 0);
            var icon = new BitmapDrawable(c.Resources, Icon(what, c.Resources!.DisplayMetrics!.Density));
            icon.SetBounds(0, 0, _ui.Dp(Size), _ui.Dp(Size));
            t.SetCompoundDrawables(null, icon, null, null);
            t.Click += (_, _) => Chosen?.Invoke(what);
            AddView(t, new LayoutParams(0, _ui.Dp(High - 10)));
        }
        Playing = null;
        Cats = 1;
    }

    /// <summary>How many cats there are: it takes two to chase each other.</summary>
    public int Cats
    {
        set
        {
            if ((_cats > 1) == (value > 1) && _cats >= 0) return;
            _cats = value;
            int shown = All.Length - (value > 1 ? 0 : 1);
            for (int i = 0; i < All.Length; i++)
            {
                _items[i].Visibility = value > 1 || All[i] != CatCommand.PlayTogether ? ViewStates.Visible : ViewStates.Gone;
                _items[i].LayoutParameters!.Width = _ui.Dp(Math.Floor(Math.Min(56, (_wide - 16) / shown)));
            }
            Fit();
            RequestLayout();
        }
    }

    /// <summary>All labels in one size: a smaller one when one of them would not fit its button (a narrow screen, or large letters set on the phone).</summary>
    void Fit()
    {
        float usual = TypedValue.ApplyDimension(ComplexUnitType.Sp, 11, Resources!.DisplayMetrics), part = 1;
        using var p = new Paint(_items[0].Paint!) { TextSize = usual };
        foreach (var t in _items)
            if (t.Visibility == ViewStates.Visible && t.LayoutParameters is { Width: > 0 } at)
                part = Math.Min(part, (at.Width - _ui.Dp(4)) / Math.Max(1, p.MeasureText(t.Text ?? "")));
        foreach (var t in _items) t.SetTextSize(ComplexUnitType.Px, usual * Math.Max(.6f, part));
    }

    /// <summary>The wand or the laser while the user plays with it.</summary>
    public CatCommand? Playing
    {
        set
        {
            for (int i = 0; i < All.Length; i++)
            {
                _items[i].Text = All[i] switch
                {
                    CatCommand.Feed => Lang.T("Feed", "ให้อาหาร"), CatCommand.ToggleYarn => Lang.T("Yarn", "ไหมพรม"), CatCommand.AddMouse => Lang.T("Mouse", "หนู"),
                    CatCommand.ToggleWand => Lang.T("Feather", "ไม้ตกแมว"), CatCommand.ToggleLaser => Lang.T("Laser", "เลเซอร์"),
                    CatCommand.PlayTogether => Lang.T("Chase", "ไล่กัน"),
                    _ => value is null ? Lang.T("Tidy up", "เก็บ") : Lang.T("Done", "เลิกเล่น"),
                };
                bool on = All[i] == value || (value is not null && All[i] == CatCommand.ClearToys);
                _items[i].Background = _ui.Round(All[i] == value ? _ui.Soft : _ui.Card, 14, press: true);
                _items[i].SetTextColor(on ? _ui.Teal : _ui.Ink);
            }
            Fit();
        }
    }

    const int Size = 34;

    static Bitmap Icon(CatCommand what, float d)
    {
        var b = Pixels.New((int)(Size * d), (int)(Size * d));
        using var c = new Canvas(b);
        void Put(Sprite s, double x, double y)
        {
            using var t = Pixels.New(s.Width, s.Height);
            Pixels.Copy(s.Pixels, s.Width, s.Height, 0, 0, t);
            c.DrawBitmap(t, (float)(x * d - s.AnchorX), (float)(y * d - s.AnchorY), null);
        }
        switch (what)
        {
            case CatCommand.Feed: Put(Sprites.Bowl(1, d * .66), 17, 26); break;
            case CatCommand.ToggleYarn: Put(Sprites.Yarn(10, .5, 0, d), 20, 17); break;
            case CatCommand.AddMouse: Put(Sprites.ToyMouse(6.5, 1, 0, d * .9), 16, 21); break;
            case CatCommand.ToggleWand:
                var w = new CatWorld();
                w.SetScreens([new ScreenArea(0, new RectD(0, 0, 400, 800), new RectD(0, 0, 400, 760))]);
                w.ToggleWand();
                Put(Sprites.Wand(w.Wand, d * .85), 17, -42);
                break;
            case CatCommand.ToggleLaser: Put(Sprites.LaserDot(d * 1.25), 17, 17); break;
            case CatCommand.PlayTogether: Head(12, 20.5, 8, Color.Rgb(236, 150, 84)); Head(23.5, 13.5, 8, Color.Rgb(112, 130, 162)); break;
            default:
                using (var line = new Paint(PaintFlags.AntiAlias) { Color = Color.Rgb(160, 132, 112), StrokeWidth = 3 * d, StrokeCap = Paint.Cap.Round })
                {
                    c.DrawLine(11 * d, 11 * d, 23 * d, 23 * d, line);
                    c.DrawLine(23 * d, 11 * d, 11 * d, 23 * d, line);
                }
                break;
        }
        return b;

        // The face of a cat: ears, eyes, nose.
        void Head(double x, double y, double r, Color fur)
        {
            using var p = new Paint(PaintFlags.AntiAlias) { Color = fur };
            using var ears = new Android.Graphics.Path();
            foreach (int side in new[] { -1, 1 })
            {
                ears.MoveTo((float)((x + side * r * .98) * d), (float)((y - r * .05) * d));
                ears.LineTo((float)((x + side * r * .86) * d), (float)((y - r * 1.36) * d));
                ears.LineTo((float)((x + side * r * .12) * d), (float)((y - r * .8) * d));
                ears.Close();
            }
            c.DrawPath(ears, p);
            c.DrawOval((float)((x - r) * d), (float)((y - r * .88) * d), (float)((x + r) * d), (float)((y + r * .88) * d), p);
            p.Color = Color.Rgb(48, 34, 30);
            foreach (int side in new[] { -1, 1 }) c.DrawCircle((float)((x + side * r * .42) * d), (float)((y - r * .02) * d), (float)(r * .15 * d), p);
            p.Color = Color.Rgb(250, 196, 188);
            c.DrawCircle((float)(x * d), (float)((y + r * .3) * d), (float)(r * .12 * d), p);
        }
    }
}
