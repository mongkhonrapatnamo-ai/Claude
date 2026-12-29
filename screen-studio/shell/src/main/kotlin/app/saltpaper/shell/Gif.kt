package app.saltpaper.shell

/** Reads a GIF into full pictures with their times. Both prototypes get the result as ordinary pictures. */
object Gif {
    /** Gives each finished picture to [each]; stops early when it returns false. */
    fun read(b: ByteArray, each: (w: Int, h: Int, px: IntArray, ms: Int) -> Boolean) {
        var p = 6
        fun u8() = b[p++].toInt() and 255
        fun u16() = u8() or (u8() shl 8)
        fun table(n: Int) = IntArray(n) { (255 shl 24) or (u8() shl 16) or (u8() shl 8) or u8() }
        require(b.size > 13 && b[0] == 'G'.code.toByte() && b[1] == 'I'.code.toByte() && b[2] == 'F'.code.toByte()) { "not a GIF" }
        val w = u16(); val h = u16(); val flags = u8(); p += 2
        require(w > 0 && h > 0 && w.toLong() * h <= 16_000_000) { "too big" }
        val shared = if (flags and 128 != 0) table(2 shl (flags and 7)) else null
        val page = IntArray(w * h)
        var clear = -1; var dispose = 0; var wait = 100
        while (p < b.size) when (u8()) {
            0x21 -> {
                if (u8() == 0xF9) { p++; val f = u8(); val d = u16(); val c = u8(); p++; clear = if (f and 1 != 0) c else -1; dispose = f shr 2 and 7; wait = if (d <= 1) 100 else d * 10 }
                else while (true) { val n = u8(); if (n == 0) break; p += n }
            }
            0x2C -> {
                val x0 = u16(); val y0 = u16(); val fw = u16(); val fh = u16(); val f = u8()
                val pal = if (f and 128 != 0) table(2 shl (f and 7)) else shared ?: intArrayOf()
                val before = if (dispose == 3) page.copyOf() else null
                val idx = lzw(b, p, fw * fh); p = idx.second
                val rows = if (f and 64 != 0) IntArray(fh).also { r -> var i = 0; for ((s, d) in listOf(0 to 8, 4 to 8, 2 to 4, 1 to 2)) { var y = s; while (y < fh) { r[i++] = y; y += d } } } else IntArray(fh) { it }
                for (j in 0 until fh) { val y = y0 + rows[j]; if (y >= h) continue
                    for (i in 0 until fw) { val x = x0 + i; if (x >= w) break; val c = idx.first[j * fw + i].toInt() and 255; if (c != clear && c < pal.size) page[y * w + x] = pal[c] } }
                if (!each(w, h, page.copyOf(), wait)) return
                when (dispose) { 2 -> for (y in y0 until minOf(h, y0 + fh)) page.fill(0, y * w + minOf(x0, w), y * w + minOf(w, x0 + fw)); 3 -> before!!.copyInto(page) }
                clear = -1; dispose = 0; wait = 100
            }
            0x3B -> return
            else -> {}
        }
    }

    private fun lzw(b: ByteArray, start: Int, size: Int): Pair<ByteArray, Int> {
        var p = start; val min = b[p++].toInt() and 255; require(min in 1..8) { "broken GIF" }
        val out = ByteArray(size); var n = 0
        val prev = ShortArray(4096); val last = ByteArray(4096); val len = ShortArray(4096); val clear = 1 shl min
        for (i in 0 until clear) { last[i] = i.toByte(); len[i] = 1; prev[i] = -1 }
        var next = clear + 2; var bits = min + 1; var old = -1; var acc = 0; var have = 0; var block = 0; var end = false
        while (p < b.size) {
            if (block == 0) { block = b[p++].toInt() and 255; if (block == 0) break }
            acc = acc or ((b[p++].toInt() and 255) shl have); have += 8; block--
            while (have >= bits && !end) {
                val c = acc and (1 shl bits) - 1; acc = acc ushr bits; have -= bits
                if (c == clear) { next = clear + 2; bits = min + 1; old = -1; continue }
                if (c == clear + 1 || n >= size) { end = true; break }
                if (old < 0) { if (c >= clear) { end = true; break }; out[n++] = c.toByte(); old = c; continue }
                if (c > next || c >= 4096) { end = true; break }
                var q = if (c < next) c else old; val l = len[q].toInt() + if (c < next) 0 else 1
                var i = n + l - 1; if (c >= next) i--
                var first = 0.toByte(); while (q >= 0) { first = last[q]; if (i < size) out[i] = first; i--; q = prev[q].toInt() }
                if (c >= next && n + l - 1 < size) out[n + l - 1] = first
                n += l
                if (next < 4096) { prev[next] = old.toShort(); last[next] = first; len[next] = (len[old] + 1).toShort(); next++; if (next == 1 shl bits && bits < 12) bits++ }
                old = c
            }
        }
        return out to p
    }
}
