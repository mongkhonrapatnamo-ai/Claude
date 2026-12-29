package app.saltpaper.shell

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.DashPathEffect
import android.graphics.Paint
import android.graphics.Typeface

/** A see-through page of the right size with guide lines, to draw on in another app. */
object Sheet {
    fun draw(what: String): Bitmap {
        val (w, h) = Make.size(what); val b = Bitmap.createBitmap(w.toInt(), h.toInt(), Bitmap.Config.ARGB_8888); val c = Canvas(b); val u = w / 1080f * if (what == "paper") 1f else 1.6f
        val line = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeWidth = 3f * u; color = 0xB00068B0.toInt() }
        val dash = Paint(line).apply { pathEffect = DashPathEffect(floatArrayOf(18f * u, 12f * u), 0f) }
        val soft = Paint(dash).apply { color = 0x660068B0 }
        val word = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = 0xB00068B0.toInt(); textSize = 30f * u; typeface = Typeface.createFromAsset(Shell.app.assets, "font/Anuphan-500.ttf") }
        fun say(s: String, x: Float, y: Float) = c.drawText(s, x, y, word)
        if (what == "paper") {
            val top = 0.043f * h; val low = h - 0.054f * h
            c.drawRect(2f, 2f, w - 2, h - 2, line)
            c.drawLine(0f, top, w, top, dash); say(if (Shell.thai) "แถบบน" else "Top bar", 24f, top - 28f)
            c.drawRoundRect(0.14f * w, 0.085f * h, 0.86f * w, 0.24f * h, 40f, 40f, dash); say(if (Shell.thai) "นาฬิกาหน้าล็อก" else "Lock screen clock", 0.16f * w, 0.115f * h)
            val cw = w / 4; val ch = 275f / 252f * cw; val y0 = low - ch * 6.4f
            for (r in 0 until 6) for (i in 0 until 4) c.drawRoundRect(cw * i + 55, y0 + ch * r + 35, cw * (i + 1) - 55, y0 + ch * r + 35 + cw - 110, 44f, 44f, soft)
            say(if (Shell.thai) "ไอคอนมักอยู่แถวนี้" else "Icons are usually here", 24f, y0)
            c.drawLine(0f, low, w, low, dash); say(if (Shell.thai) "ปุ่มล่าง" else "Buttons", 24f, low + 60f)
            c.drawLine(w / 2, h / 2 - 40, w / 2, h / 2 + 40, line); c.drawLine(w / 2 - 40, h / 2, w / 2 + 40, h / 2, line)
        } else {
            val r = if (what == "icon") 60f else 72f; val m = if (what == "icon") 14f else 32f
            c.drawRoundRect(2f, 2f, w - 2, h - 2, r, r, line); c.drawRoundRect(m, m, w - m, h - m, r - m / 2, r - m / 2, dash)
            c.drawLine(w / 2, m, w / 2, h - m, soft); c.drawLine(m, h / 2, w - m, h / 2, soft)
        }
        return b
    }
}
