package app.saltpaper.judge

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.RippleDrawable
import android.content.res.ColorStateList
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.LinearLayout
import android.widget.TextView
import org.json.JSONObject
import java.text.DateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.max
import kotlin.math.roundToInt

const val INK = 0xFF10151C.toInt(); const val SOFT = 0xFF58626F.toInt(); const val LINE = 0xFFDFE4EA.toInt(); const val SEA = 0xFF0068B0.toInt(); const val CORAL = 0xFFFF7657.toInt(); const val FOAM = 0xFFEEF6FB.toInt(); const val BACK = 0xFFEEF1F4.toInt(); const val RED = 0xFFC23B1E.toInt(); const val GREEN = 0xFF2F8F68.toInt()

/** The plain white look, made of a few pieces. */
class Look(private val c: Context) {
    val d = c.resources.displayMetrics.density
    fun dp(v: Number) = (v.toFloat() * d).roundToInt()
    private val faces = HashMap<Int, Typeface>()
    fun face(w: Int) = faces.getOrPut(w) { Typeface.createFromAsset(c.assets, "Anuphan-$w.ttf") }
    fun box(fill: Int, r: Number, line: Int = 0) = GradientDrawable().apply { setColor(fill); cornerRadius = dp(r).toFloat(); if (line != 0) setStroke(dp(1), line) }

    fun say(t: String, size: Number, weight: Int, color: Int) = TextView(c).apply { text = t; textSize = size.toFloat(); typeface = face(weight); setTextColor(color); includeFontPadding = false; setLineSpacing(0f, 1.08f) }
    fun pill(t: String, full: Boolean, f: () -> Unit) = say(t, 15, 600, if (full) -1 else INK).apply { gravity = Gravity.CENTER; background = RippleDrawable(ColorStateList.valueOf(0x22000000), box(if (full) INK else -1, 24, if (full) 0 else LINE), null); setOnClickListener { f() }; setPadding(dp(16), 0, dp(16), 0) }
    fun chip(t: String, on: Boolean, f: () -> Unit) = say(t, 14, 500, if (on) -1 else INK).apply { gravity = Gravity.CENTER; background = box(if (on) INK else BACK, 18); setPadding(dp(14), 0, dp(14), 0); setOnClickListener { f() } }
    fun column(pad: Int = 0) = LinearLayout(c).apply { orientation = LinearLayout.VERTICAL; setPadding(dp(pad), dp(pad), dp(pad), dp(pad)) }
    fun row() = LinearLayout(c).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
}
fun LinearLayout.put(v: View, top: Int = 0, h: Int = WRAP_CONTENT, w: Int = MATCH_PARENT, weight: Float = 0f, start: Int = 0) = addView(v, LinearLayout.LayoutParams(w, h, weight).apply { topMargin = top; marginStart = start })

/** The whole answer on one page. It is drawn by hand, so the same page can be shared as a picture. */
class ResultView(c: Context, private val look: Look, private val o: JSONObject) : View(c) {
    private val v = Verdict(o.getJSONArray("runs")); private val p = Paint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG); private var y = 0f; private val side = look.dp(20).toFloat()
    private fun dp(q: Number) = q.toFloat() * look.d
    override fun onMeasure(a: Int, b: Int) { val w = MeasureSpec.getSize(a); setMeasuredDimension(w, page(null, w.toFloat()).roundToInt()) }
    override fun onDraw(c: Canvas) { page(c, width.toFloat()) }

    private fun text(c: Canvas?, t: String, x: Float, base: Float, size: Number, weight: Int, color: Int, align: Paint.Align = Paint.Align.LEFT): Float { p.typeface = look.face(weight); p.textSize = dp(size); p.color = color; p.textAlign = align; c?.drawText(t, x, base, p); return p.measureText(t) }
    /** Text over several lines; Thai is cut between whole letters where no space fits. */
    private fun words(c: Canvas?, t: String, x: Float, w: Float, size: Number, weight: Int, color: Int) {
        p.typeface = look.face(weight); p.textSize = dp(size); val it = java.text.BreakIterator.getLineInstance(if (Words.thai) Locale.forLanguageTag("th") else Locale.ENGLISH); it.setText(t); var from = 0; var last = 0; var n = it.next()
        while (n != java.text.BreakIterator.DONE) { if (p.measureText(t, from, n) > w && last > from) { y += dp(size) * 1.35f; text(c, t.substring(from, last).trim(), x, y - dp(size) * 0.3f, size, weight, color); from = last }; last = n; n = it.next() }
        if (from < t.length) { y += dp(size) * 1.35f; text(c, t.substring(from).trim(), x, y - dp(size) * 0.3f, size, weight, color) }
    }
    private fun box(c: Canvas?, x: Float, a: Float, w: Float, h: Float, r: Number, color: Int, line: Boolean = false) { p.color = color; if (line) { p.style = Paint.Style.STROKE; p.strokeWidth = dp(1) }; c?.drawRoundRect(x, a, x + w, a + h, dp(r), dp(r), p); p.style = Paint.Style.FILL }
    private fun number(q: Double) = if (!q.isFinite()) "–" else if (q >= 100) "%,.0f".format(Locale.US, q) else "%.1f".format(Locale.US, q)

    /** Two bars above each other and who needs less. */
    private fun pair(c: Canvas?, w: Float, name: String, unit: String, t: Two, near: Double, big: Boolean) {
        val x = side; val full = w - side * 2; val best = t.better(near); val top = y; y += dp(if (big) 40 else 30)
        val n = text(c, name, x + if (big) dp(18) else 0f, y - dp(12), if (big) 16 else 14, 600, INK); text(c, unit, x + n + dp(8) + if (big) dp(18) else 0f, y - dp(12), 12, 400, SOFT)
        if (!t.known) { text(c, Words["unknown"], x + if (big) dp(18) else 0f, y + dp(12), 13, 400, SOFT); y += dp(34); if (big) { box(c, x, top, full, y - top, 20, LINE, true); y += dp(12) }; return }
        val a = x + if (big) dp(18) else 0f; val room = full - (if (big) dp(36) else 0f) - dp(100); val most = max(max(t.k, t.r), 1e-6)
        for ((i, q) in listOf(t.k, t.r).withIndex()) { text(c, if (i == 0) "K" else "R", a, y + dp(12), 13, 700, if (i == 0) SEA else CORAL); val long = (room * (q / most)).toFloat().coerceAtLeast(dp(4)); box(c, a + dp(20), y + dp(2), long, dp(11), 5.5, if (i == 0) SEA else CORAL); text(c, number(q), w - side - if (big) dp(18) else 0f, y + dp(12), 14, if (best == i + 1) 700 else 500, INK, Paint.Align.RIGHT); y += dp(20) }
        if (big) { text(c, if (best == 0) Words["draw"] else Words["less"].format(if (best == 1) "Kotlin" else "Rust", (t.apart * 100).roundToInt()), a, y + dp(14), 13, 500, if (best == 0) SOFT else GREEN); y += dp(32); box(c, x, top, full, y - top, 20, LINE, true); y += dp(12) } else y += dp(8)
    }

    /** Draws the page on [c], or only finds out how high it gets. */
    private fun page(c: Canvas?, w: Float): Float {
        y = dp(4); val full = w - side * 2; val top = y; y += dp(20)
        fun head(cc: Canvas?) { words(cc, Words["v_${v.answer}"], side + dp(18), full - dp(36), 24, 700, INK); y += dp(6); words(cc, Words["w_${v.answer}"], side + dp(18), full - dp(36), 14, 400, SOFT); if (o.optBoolean("tried")) { y += dp(6); words(cc, Words["tried"], side + dp(18), full - dp(36), 14, 600, RED) } }
        val from = y; head(null); y += dp(18); box(c, side, top, full, y - top, 20, FOAM); val end = y; y = from; head(c); y = end + dp(12)
        pair(c, w, Words["power"], Words["power_u"], v.power(), 20.0, true); pair(c, w, Words["late"], Words["late_u"], v.late(), 1.0, true); pair(c, w, Words["ram"], Words["ram_u"], v.ram(), 5.0, true)

        y += dp(30); text(c, Words["scenes"], side, y, 18, 600, INK); y += dp(18); text(c, Words["columns"].replace("%%", "%"), w - side, y, 11.5, 400, SOFT, Paint.Align.RIGHT); y += dp(8)
        for (s in Verdict.ALL) { val one = listOf(s); val late = v.late(one); val slow = v.worst(one); val mw = v.power(one); y += dp(22); text(c, Words["${s}_long"], side, y, 14, 600, INK)
            for (i in 0..1) { y += dp(19); val g = { t: Two -> number(if (i == 0) t.k else t.r) }; text(c, if (i == 0) "K" else "R", side, y, 13, 700, if (i == 0) SEA else CORAL); val at = w - side; text(c, g(mw), at, y, 13, 500, INK, Paint.Align.RIGHT); text(c, g(slow) + " ms", at - dp(72), y, 13, 500, INK, Paint.Align.RIGHT); text(c, g(late) + " %", at - dp(160), y, 13, 500, INK, Paint.Align.RIGHT) }; y += dp(10) }

        y += dp(26); text(c, Words["more"], side, y, 18, 600, INK); y += dp(10)
        pair(c, w, Words["cpu"], Words["cpu_u"], v.cpu(), 1.0, false); pair(c, w, Words["start"], Words["ms"], v.start(), 20.0, false); pair(c, w, Words["open"], Words["ms"], v.open(), 20.0, false); pair(c, w, Words["size"], "MB", Two(o.optDouble("sizeK"), o.optDouble("sizeR")), 0.5, false)
        y += dp(12); words(c, Words["tomorrow"], side, full, 13, 400, SOFT); y += dp(10)
        val kind = Words[if (o.optBoolean("full")) "k_full" else "k_quick"]; words(c, "${o.optString("phone")} · ${DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT, if (Words.thai) Locale.forLanguageTag("th-TH-u-ca-gregory") else Locale.UK).format(Date(o.optLong("at")))} · $kind · ${Words["runs"].format(v.runs.length())}", side, full, 12, 400, SOFT); y += dp(14); return y
    }
}
