package app.saltpaper.shell

import android.appwidget.AppWidgetManager
import android.content.Intent
import android.os.Bundle
import app.saltpaper.rust.Page
import org.json.JSONObject

/** Chooses which design a widget on the home screen shows and, for an icon, which app it opens. */
class WidgetSetup : Page() {
    private var id = 0
    override fun onCreate(b: Bundle?) {
        super.onCreate(b); setResult(RESULT_CANCELED); id = intent.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, 0); if (id == 0) return finish()
        val s = Widgets.sizes(this, id).first(); view.event(JSONObject().put("setup", JSONObject().put("id", id).put("kind", Widgets.kind(this, id)).put("w", s.width.toDouble()).put("h", s.height.toDouble())))
    }
    override fun act(j: JSONObject) {
        when (j.getString("do")) {
            "setup" -> if (j.optBoolean("ok")) Phone.later { runCatching { Widgets.update(this, id) }; runOnUiThread { setResult(RESULT_OK, Intent().putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)); finish() } } else finish()
            else -> super.act(j)
        }
    }
}
