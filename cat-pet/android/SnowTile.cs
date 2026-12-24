using Android.App;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Service.QuickSettings;
using CatPet.Engine;

namespace Mewander;

/// <summary>The button in the panel that is pulled down from the top of the screen: snow on or off, without opening the app.</summary>
[Service(Name = SnowTile.Me)]         // the rest is in AndroidManifest.xml
public sealed class SnowTile : TileService
{
    const string Me = "app.mewander.cat.SnowTile";

    public override void OnStartListening() { base.OnStartListening(); Home.Changed += Show; Show(); }
    public override void OnStopListening() { Home.Changed -= Show; base.OnStopListening(); }

    public override void OnClick()
    {
        base.OnClick();
        var o = Home.Options(this);
        o.Snow = !o.Snow;
        Home.Save(this);
        Show();
    }

    void Show()
    {
        if (QsTile is not { } t) return;
        bool on = Home.Options(this).Snow;
        t.State = on ? TileState.Active : TileState.Inactive;
        t.Label = Name;
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) t.Subtitle = on ? Lang.T("On", "เปิดอยู่") : Lang.T("Off", "ปิดอยู่");
        t.UpdateTile();
    }

    static string Name => Lang.T("Mewander snow", "หิมะ Mewander");

    /// <summary>
    /// Lets the phone ask whether the button is to be put into the panel. Older phones have no such question: there it has to be dragged into
    /// it by hand. False = it is one of those.
    /// </summary>
    public static bool Offer(Context c)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) || c.GetSystemService(Context.StatusBarService) is not StatusBarManager bar) return false;
        try
        {
            bar.RequestAddTileService(new ComponentName(c, Me), Name, Icon.CreateWithResource(c, Resource.Drawable.ic_snow), c.MainExecutor!, new Answer());
            return true;
        }
        catch (Java.Lang.Exception) { return false; }
    }

    /// <summary>The phone tells itself whether it is there now.</summary>
    sealed class Answer : Java.Lang.Object, Java.Util.Functions.IConsumer { public void Accept(Java.Lang.Object? code) { } }
}
