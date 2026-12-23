using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;
using Orientation = Android.Widget.Orientation;

namespace Mewander;

/// <summary>
/// A row of small buttons: food, toys, and the feather wand and laser dot that a finger leads. It comes up over a cat that was tapped, on
/// the screen as well as in the app's room.
/// </summary>
sealed class ToyBar : LinearLayout
{
    /// <summary>What was tapped. <see cref="CatCommand.ClearToys"/> is the last button: it ends the play, or puts the toys away.</summary>
    public event Action<CatCommand>? Chosen;

    static readonly CatCommand[] All = [CatCommand.Feed, CatCommand.ToggleYarn, CatCommand.AddMouse, CatCommand.ToggleWand, CatCommand.ToggleLaser, CatCommand.ClearToys];
    readonly TextView[] _items = new TextView[All.Length];
    readonly Ui _ui;
    public const int High = 70;

    public ToyBar(Context c, double wide) : base(c)
    {
        _ui = new Ui(c);
        Orientation = Orientation.Horizontal;
        Background = _ui.Round(_ui.Card, 22, edge: _ui.Soft);
        SetPadding(_ui.Dp(6), _ui.Dp(5), _ui.Dp(6), _ui.Dp(5));
        int each = _ui.Dp(Math.Min(56, (wide - 28) / All.Length));
        for (int i = 0; i < All.Length; i++)
        {
            var what = All[i];
            var t = _items[i] = _ui.Text("", 11, _ui.Ink);
            t.Gravity = GravityFlags.CenterHorizontal; t.SetSingleLine(true); t.SetPadding(0, _ui.Dp(5), 0, 0);
            var icon = new BitmapDrawable(c.Resources, Icon(what, c.Resources!.DisplayMetrics!.Density));
            icon.SetBounds(0, 0, _ui.Dp(Size), _ui.Dp(Size));
            t.SetCompoundDrawables(null, icon, null, null);
            t.Click += (_, _) => Chosen?.Invoke(what);
            AddView(t, new LayoutParams(each, _ui.Dp(High - 10)));
        }
        Playing = null;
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
                    _ => value is null ? Lang.T("Tidy up", "เก็บ") : Lang.T("Done", "เลิกเล่น"),
                };
                bool on = All[i] == value || (value is not null && All[i] == CatCommand.ClearToys);
                _items[i].Background = _ui.Round(All[i] == value ? _ui.Soft : _ui.Card, 14, press: true);
                _items[i].SetTextColor(on ? _ui.Teal : _ui.Ink);
            }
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
            default:
                using (var line = new Paint(PaintFlags.AntiAlias) { Color = Color.Rgb(160, 132, 112), StrokeWidth = 3 * d, StrokeCap = Paint.Cap.Round })
                {
                    c.DrawLine(11 * d, 11 * d, 23 * d, 23 * d, line);
                    c.DrawLine(23 * d, 11 * d, 11 * d, 23 * d, line);
                }
                break;
        }
        return b;
    }
}
