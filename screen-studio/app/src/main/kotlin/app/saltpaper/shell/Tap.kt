package app.saltpaper.shell

import android.app.PendingIntent
import android.app.SearchManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.media.AudioManager
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.provider.AlarmClock
import android.provider.MediaStore
import android.provider.Settings
import android.speech.RecognizerIntent
import android.util.Log
import android.view.KeyEvent
import app.saltpaper.rust.MainActivity
import org.json.JSONObject

/** What a tap on a widget does. The words come from the designs, see `Layer.tap` in Rust. */
class Tap(private val c: Context, private val id: Int) {
    private val pm = c.packageManager
    private fun main() = Intent(c, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP)
    private fun setup() = Intent(c, WidgetSetup::class.java).putExtra(android.appwidget.AppWidgetManager.EXTRA_APPWIDGET_ID, id)

    fun at(n: Int, j: JSONObject): PendingIntent {
        val flags = PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT; val code = id * 64 + n; val t = j.optString("tap")
        if (t == "torch" || t.startsWith("music.") && t != "music.open") return PendingIntent.getBroadcast(c, code, Intent(c, TapReceiver::class.java).setAction(t), flags)
        val i = when {
            j.has("app") -> app(j.getString("app")) ?: setup()
            j.has("setup") -> setup()
            j.has("open") -> main().putExtra("open", j.getString("open"))
            else -> where(t)
        }
        return PendingIntent.getActivity(c, code, i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), flags)
    }

    private fun app(p: String) = pm.getLaunchIntentForPackage(p)
    private fun kind(category: String) = Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, category)
    /** The first of them that something on this phone answers to and that we may open. If only the permission is missing, the app that would answer is opened instead. */
    private fun first(vararg all: Intent?): Intent {
        for (i in all) {
            val a = pm.resolveActivity(i ?: continue, 0)?.activityInfo ?: continue
            if (a.exported && (a.permission == null || c.checkSelfPermission(a.permission) == PackageManager.PERMISSION_GRANTED)) return i
            app(a.packageName)?.let { return it }
        }
        return main()
    }
    private fun where(t: String): Intent = when {
        t.startsWith("app:") -> app(t.drop(4)) ?: main()
        t.startsWith("url:") -> Uri.parse(t.drop(4)).let { u -> if (u.scheme in listOf("http", "https", "mailto", "tel", "geo", "sms")) Intent(if (u.scheme == "tel") Intent.ACTION_DIAL else Intent.ACTION_VIEW, u) else main() }
        else -> when (t) {
            "alarms" -> first(Intent(AlarmClock.ACTION_SHOW_ALARMS), app("com.sec.android.app.clockpackage"), app("com.google.android.deskclock"), app("com.android.deskclock"))
            "timer" -> first(Intent(AlarmClock.ACTION_SHOW_TIMERS), Intent(AlarmClock.ACTION_SET_TIMER), Intent(AlarmClock.ACTION_SHOW_ALARMS))
            "calendar" -> first(kind(Intent.CATEGORY_APP_CALENDAR), app("com.samsung.android.calendar"), app("com.google.android.calendar"))
            "allow.calendar" -> main().putExtra("allow", "calendar")
            "camera" -> first(Intent(MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA))
            "calc" -> first(kind(Intent.CATEGORY_APP_CALCULATOR), app("com.sec.android.app.popupcalculator"), app("com.google.android.calculator"), app("com.android.calculator2"))
            "music.open" -> first(app(Music.app), kind(Intent.CATEGORY_APP_MUSIC), app("com.spotify.music"), app("com.google.android.apps.youtube.music"), app("com.sec.android.app.music"))
            "wifi" -> first(Intent(Settings.Panel.ACTION_WIFI), Intent(Settings.ACTION_WIFI_SETTINGS))
            "bluetooth" -> first(Intent(Settings.ACTION_BLUETOOTH_SETTINGS))
            "settings" -> first(Intent(Settings.ACTION_SETTINGS))
            "battery" -> first(Intent(Intent.ACTION_POWER_USAGE_SUMMARY), Intent(Settings.ACTION_BATTERY_SAVER_SETTINGS))
            "storage" -> first(Intent(Settings.ACTION_INTERNAL_STORAGE_SETTINGS), Intent(Settings.ACTION_SETTINGS))
            "search" -> first(Intent(SearchManager.INTENT_ACTION_GLOBAL_SEARCH), app("com.google.android.googlequicksearchbox"), Intent(Intent.ACTION_WEB_SEARCH), kind(Intent.CATEGORY_APP_BROWSER))
            "speak" -> first(Intent(RecognizerIntent.ACTION_WEB_SEARCH), Intent(Intent.ACTION_VOICE_COMMAND), Intent(Intent.ACTION_ASSIST))
            else -> main()
        }
    }
}

/** Taps that open nothing: the keys of a player and the torch. Neither needs a permission. */
class TapReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        when (i.action) {
            "music.play" -> key(c, KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE)
            "music.next" -> key(c, KeyEvent.KEYCODE_MEDIA_NEXT)
            "music.prev" -> key(c, KeyEvent.KEYCODE_MEDIA_PREVIOUS)
            "torch" -> torch(c)
        }
    }
    private fun key(c: Context, k: Int) {
        val m = c.getSystemService(AudioManager::class.java)
        for (a in listOf(KeyEvent.ACTION_DOWN, KeyEvent.ACTION_UP)) m.dispatchMediaKeyEvent(KeyEvent(a, k))
        // the players take a moment; then the widget shows what is on now
        val r = goAsync(); Handler(Looper.getMainLooper()).postDelayed({ Phone.work.execute { try { Phone.look(c.applicationContext) } finally { r?.finish() } } }, 900)
    }
    /** The camera tells at once whether its light is on; then it is turned over. */
    private fun torch(c: Context) {
        val m = c.getSystemService(CameraManager::class.java); val r = goAsync(); val main = Handler(Looper.getMainLooper()); var open = true
        val cam = runCatching { m.cameraIdList.firstOrNull { val q = m.getCameraCharacteristics(it); q.get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true && q.get(CameraCharacteristics.LENS_FACING) == CameraCharacteristics.LENS_FACING_BACK } }.getOrNull()
        if (cam == null) { r?.finish(); return }
        val call = object : CameraManager.TorchCallback() {
            fun end() { if (!open) return; open = false; m.unregisterTorchCallback(this); r?.finish() }
            override fun onTorchModeChanged(id: String, on: Boolean) { if (id == cam && open) { runCatching { m.setTorchMode(id, !on) }.onFailure { Log.w(TAG, "torch", it) }; end() } }
            override fun onTorchModeUnavailable(id: String) { if (id == cam) end() }
        }
        m.registerTorchCallback(call, main); main.postDelayed({ call.end() }, 3000)
    }
}
