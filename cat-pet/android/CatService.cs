using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using CatPet.Engine;

namespace Mewander;

/// <summary>Keeps the cats out while other apps are open. Android shows a notification for as long as it runs; its buttons work the cats.</summary>
[Service(Name = "app.mewander.cat.CatService")]         // the rest is in AndroidManifest.xml
public sealed class CatService : Service
{
    const string Away = "app.mewander.cat.AWAY", FeedCats = "app.mewander.cat.FEED", CallCats = "app.mewander.cat.CALL", Channel = "cats";

    Roam? _roam;
    Screen? _screen;
    /// <summary>Asked to start, and not there yet. Asked a second time meanwhile, Android would want a second answer from a service that may be on its way out.</summary>
    static bool _coming;

    public static bool Allowed(Context c) => Settings.CanDrawOverlays(c);

    public static void Start(Context c)
    {
        if (_coming) return;
        c.StartForegroundService(new Intent(c, typeof(CatService)));
        _coming = true;
    }

    public static void Stop(Context c) => c.StopService(new Intent(c, typeof(CatService)));

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();
        // Android ends the app when the notification does not come soon after the start. So a plain one goes up before anything is read
        // from files or drawn; the one with the names and the buttons takes its place in a moment.
        try
        {
            MakeChannel();
            ToFront(new Notification.Builder(this, Channel).SetSmallIcon(Resource.Drawable.ic_cat)!.SetContentTitle("Mewander")!.SetOngoing(true)!.SetShowWhen(false)!);
        }
        catch (Java.Lang.IllegalStateException) { }         // OnStartCommand meets the same and stops
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        _coming = false;
        // Android may start the service again by itself after it had to make room, and then not let it stay: the cats wait in the app.
        try { ShowNotification(); }
        catch (Java.Lang.IllegalStateException) when (_roam is null) { StopSelf(); return StartCommandResult.NotSticky; }
        if (intent?.Action == Away || !Allowed(this)) { StopSelf(); return StartCommandResult.NotSticky; }
        if (_roam is null)
        {
            _roam = new Roam(this, Home.Options(this));
            _roam.Start();
            var on = new IntentFilter(Intent.ActionScreenOff); on.AddAction(Intent.ActionScreenOn); on.AddAction(Intent.ActionUserPresent);
#pragma warning disable CA1422                          // no longer for apps to send; the system still does
            on.AddAction(Intent.ActionCloseSystemDialogs);
#pragma warning restore CA1422
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) RegisterReceiver(_screen = new Screen(_roam), on, ReceiverFlags.Exported); else RegisterReceiver(_screen = new Screen(_roam), on);
            Home.Changed += OptionsChanged;
            Home.SetOut(true);
        }
        if (intent?.Action == FeedCats) _roam.Feed();
        if (intent?.Action == CallCats) _roam.Call();
        return StartCommandResult.Sticky;
    }

    async void OptionsChanged()
    {
        if (_roam is not { } r) return;
        ShowNotification();                 // its language may have changed
        await r.Apply();
    }

    public override void OnConfigurationChanged(Configuration? newConfig)
    {
        base.OnConfigurationChanged(newConfig!);
        _roam?.ScreenChanged();
    }

    public override void OnDestroy()
    {
        _coming = false;
        Home.Changed -= OptionsChanged;
        if (_screen is not null) UnregisterReceiver(_screen);
        _screen = null;
        _roam?.Close();
        _roam = null;
        Home.SetOut(false);
        base.OnDestroy();
    }

    void MakeChannel() => GetSystemService(NotificationService).JavaCast<NotificationManager>()!
        .CreateNotificationChannel(new NotificationChannel(Channel, Lang.T("Cats on the screen", "แมวบนหน้าจอ"), NotificationImportance.Low));

    void ToFront(Notification.Builder b)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) b.SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate);
        if (OperatingSystem.IsAndroidVersionAtLeast(34)) StartForeground(1, b.Build()!, ForegroundService.TypeSpecialUse);
        else StartForeground(1, b.Build()!);
    }

    void ShowNotification()
    {
        MakeChannel();
        Notification.Action Button(string text, string action, int code) => new Notification.Action.Builder(Icon.CreateWithResource(this, Resource.Drawable.ic_cat), text,
            PendingIntent.GetService(this, code, new Intent(this, typeof(CatService)).SetAction(action), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)).Build()!;
        int n = Home.Options(this).Cats.Count;
        var b = new Notification.Builder(this, Channel)
            .SetSmallIcon(Resource.Drawable.ic_cat)!
            .SetContentTitle(n == 1 ? Lang.T($"{Home.Options(this).Cats[0].Look.Name} is out for a walk", $"{Home.Options(this).Cats[0].Look.Name} ออกมาเดินเล่นอยู่")
                : Lang.T($"{n} cats are out for a walk", $"แมว {n} ตัวออกมาเดินเล่นอยู่"))!
            .SetContentText(Lang.T("Tap to dress them up or change settings", "แตะเพื่อแต่งตัวแมวหรือตั้งค่า"))!
            .SetOngoing(true)!.SetShowWhen(false)!.SetColor(unchecked((int)0xFF1E6E76))!
            .SetContentIntent(PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.NewTask | ActivityFlags.ReorderToFront), PendingIntentFlags.Immutable))!
            .AddAction(Button(Lang.T("Feed", "ให้อาหาร"), FeedCats, 1))!
            .AddAction(Button(Lang.T("Call", "เรียกแมว"), CallCats, 2))!
            .AddAction(Button(Lang.T("Put away", "เก็บแมว"), Away, 3))!;
        ToFront(b);
    }

    /// <summary>Nothing is drawn while the screen is off. The home button ends a game that has the whole screen.</summary>
    sealed class Screen(Roam roam) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.Action is Intent.ActionScreenOff or Intent.ActionScreenOn or Intent.ActionUserPresent) roam.Awake(intent.Action != Intent.ActionScreenOff);
            else if (intent?.GetStringExtra("reason") is "homekey" or "recentapps") roam.StopPlay();
        }
    }
}
