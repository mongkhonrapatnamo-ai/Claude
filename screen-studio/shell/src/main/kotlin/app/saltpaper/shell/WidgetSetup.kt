package app.saltpaper.shell

import android.app.Activity
import android.appwidget.AppWidgetManager
import android.content.Intent
import android.graphics.BitmapFactory
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Bundle
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.BaseAdapter
import android.widget.GridView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.concurrent.thread

/** Chooses which design a widget shows and, for an icon, which app it opens. The same plain page in both prototypes. */
class WidgetSetup : Activity() {
    private var id = 0; private var kind = "clock"; private var project = ""; private var pinning = false
    private val d by lazy { resources.displayMetrics.density }
    private fun dp(v: Int) = (v * d).toInt()
    private class Cell(val name: String, val key: String, val picture: () -> android.graphics.drawable.Drawable?)

    override fun onCreate(b: Bundle?) {
        super.onCreate(b); setResult(RESULT_CANCELED)
        id = intent.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, 0); pinning = id == 0
        kind = if (pinning) intent.getStringExtra("kind") ?: "clock" else Widgets.kind(this, id); project = intent.getStringExtra("project") ?: ""
        if (project.isNotEmpty()) apps() else designs()
    }

    private fun page(title: String, cells: List<Cell>, columns: Int, tall: Int, go: (Cell) -> Unit) {
        val font = Typeface.createFromAsset(assets, "font/Anuphan-600.ttf"); val small = Typeface.createFromAsset(assets, "font/Anuphan-500.ttf")
        val head = TextView(this).apply { text = title; textSize = 26f; typeface = font; setTextColor(0xFF10151C.toInt()); setPadding(dp(20), dp(20), dp(20), dp(12)) }
        val grid = GridView(this).apply {
            numColumns = columns; verticalSpacing = dp(14); horizontalSpacing = dp(12); setPadding(dp(20), dp(8), dp(20), dp(24)); clipToPadding = false; selector = android.graphics.drawable.ColorDrawable(0)
            adapter = object : BaseAdapter() {
                override fun getCount() = cells.size; override fun getItem(i: Int) = cells[i]; override fun getItemId(i: Int) = i.toLong()
                override fun getView(i: Int, v: View?, p: ViewGroup): View {
                    val box = v as LinearLayout? ?: LinearLayout(context).apply { orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER_HORIZONTAL
                        addView(ImageView(context).apply { scaleType = ImageView.ScaleType.FIT_CENTER; background = GradientDrawable().apply { cornerRadius = 18 * d; setColor(0xFFEEF6FB.toInt()) }; setPadding(dp(8), dp(8), dp(8), dp(8)); clipToOutline = true }, LinearLayout.LayoutParams(-1, dp(tall)))
                        addView(TextView(context).apply { textSize = 13f; typeface = small; setTextColor(0xFF58626F.toInt()); gravity = Gravity.CENTER; maxLines = 1; ellipsize = android.text.TextUtils.TruncateAt.END; setPadding(0, dp(6), 0, 0) }) }
                    val c = cells[i]; (box.getChildAt(1) as TextView).text = c.name; val pic = box.getChildAt(0) as ImageView; pic.tag = c; pic.setImageDrawable(null); pic.contentDescription = c.name
                    thread { val x = runCatching { c.picture() }.getOrNull(); runOnUiThread { if (pic.tag === c) pic.setImageDrawable(x) } }
                    return box
                }
            }
            setOnItemClickListener { _, _, i, _ -> go(cells[i]) }
        }
        setContentView(LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setBackgroundColor(Color.WHITE); fitsSystemWindows = true; addView(head); addView(grid, LinearLayout.LayoutParams(-1, 0, 1f)) })
    }

    private fun designs() {
        val want = if (kind == "icon") "icon" else "widget"
        val list = Store.all().let { a -> a.filter { it.kind == want }.ifEmpty { a } }
        page(Words["choose"], list.map { p -> Cell(p.name, p.id) { Store.thumb(p.id)?.let { android.graphics.drawable.BitmapDrawable(resources, BitmapFactory.decodeFile(it.path)) } } }, 2, 130) { project = it.key; if (kind == "icon") apps() else done("", "") }
    }

    /** Reading the names of a hundred apps takes a moment, so the title comes first. */
    private fun apps() {
        val title = if (Shell.thai) "ไอคอนนี้เปิดแอปไหน" else "Which app should it open?"; page(title, emptyList(), 4, 72) {}
        thread {
            val list = packageManager.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0).map { it to it.loadLabel(packageManager).toString() }.sortedBy { it.second.lowercase() }
            runOnUiThread { page(title, list.map { (r, n) -> Cell(n, r.activityInfo.packageName) { r.loadIcon(packageManager) } }, 4, 72) { done(it.key, it.name) } }
        }
    }

    private fun done(app: String, label: String) {
        if (pinning) { Widgets.pin(this, kind, project, app, label); return finish() }
        State.widgets[id] = State.Widget(project, app, label); State.save()
        thread { runCatching { Widgets.update(this, id) }; runOnUiThread { setResult(RESULT_OK, Intent().putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)); finish() } }
    }
}
