package app.saltpaper.judge

/** Every sentence in English and Thai. */
object Words {
    var thai = false
    operator fun get(k: String): String { val p = ALL[k] ?: return k; return if (thai) p.second else p.first }

    private val ALL = mapOf(
        "title" to ("Kotlin or Rust?" to "Kotlin หรือ Rust?"),
        "what" to ("Two apps, one plan. This referee starts both, lets you see them at the same time and measures them in turn." to "สองแอปทำจากแผนเดียวกัน แอปนี้เปิดให้ทั้งคู่ ให้คุณดูพร้อมกัน แล้ววัดทีละตัวสลับกัน"),
        "ready" to ("Installed" to "ติดตั้งแล้ว"), "missing" to ("Install this one first" to "ติดตั้งตัวนี้ก่อน"), "other" to ("Another version than the first one" to "คนละเวอร์ชันกับอีกตัว"),
        "both" to ("See both together" to "ดูพร้อมกัน"), "measure" to ("Measure" to "วัดผล"), "results" to ("Results" to "ผลที่วัดแล้ว"), "none_yet" to ("Nothing measured yet." to "ยังไม่เคยวัด"),
        "paper" to ("Wallpaper" to "วอลเปเปอร์"), "flat" to ("120 layers" to "120 ชั้น"), "solid" to ("3D model" to "โมเดล 3D"), "scroll" to ("500 pictures" to "500 รูป"),
        "paper_long" to ("Wallpaper, 30 pictures a second" to "วอลเปเปอร์ 30 ภาพต่อวินาที"), "flat_long" to ("120 moving layers" to "ภาพ 2D 120 ชั้นขยับพร้อมกัน"), "solid_long" to ("3D model, 100,000 triangles" to "โมเดล 3D 100,000 สามเหลี่ยม"), "scroll_long" to ("Scrolling through 500 pictures" to "เลื่อนดูคลัง 500 รูป"),
        "again" to ("Start both again" to "เริ่มใหม่พร้อมกัน"), "both_note" to ("They share the phone here, so this is only for your eyes. Numbers come from Measure." to "ตรงนี้สองตัวแย่งเครื่องกันอยู่ ดูด้วยตาเท่านั้น ตัวเลขอยู่ในหน้าวัดผล"), "wait" to ("Getting ready…" to "กำลังเตรียม…"), "no_answer" to ("No answer" to "ไม่ตอบ"),
        "before" to ("Before we start" to "ก่อนเริ่มวัด"),
        "c_plug" to ("Charger unplugged" to "ถอดสายชาร์จ"), "c_level" to ("Battery above 50 %" to "แบตเกิน 50%"), "c_save" to ("Power saving is off" to "ปิดโหมดประหยัดแบต"), "c_heat" to ("The phone is cool, below 38\u00a0°C (now\u00a0%d\u00a0°C)" to "เครื่องไม่ร้อน ต่ำกว่า 38\u00a0°C (ตอนนี้\u00a0%d\u00a0°C)"), "c_apps" to ("Both apps, same version" to "มีครบสองแอป เวอร์ชันเดียวกัน"),
        "slow" to ("The screen only shows %d pictures a second, but it could do %d. Turn on the smooth screen in Settings > Display, then start again. Already on? Just start again, it goes on then." to "จอแสดงแค่ %d ภาพต่อวินาที ทั้งที่ทำได้ %d เปิดโหมดจอลื่นในการตั้งค่า > จอภาพ แล้วเริ่มใหม่ ถ้าเปิดอยู่แล้ว กดเริ่มอีกครั้งได้เลย จะวัดต่อให้"),
        "slowly" to ("The screen only ran at %d of %d pictures a second here, for both apps. That is why more pictures count as late than your eye sees." to "ตอนวัดจอวิ่งแค่ %d จาก %d ภาพต่อวินาที เหมือนกันทั้งสองแอป ช่องภาพที่มาไม่ทันจึงสูงกว่าที่ตาเห็น"),
        "c_note" to ("Brightness is set by the referee. Don't touch the phone until it is done." to "ความสว่างแอปตั้งให้เอง ระหว่างวัดอย่าแตะเครื่องจนกว่าจะจบ"),
        "short" to ("Quick look" to "วัดเร็ว"), "short_t" to ("about 3 minutes" to "ราว 3 นาที"), "full" to ("Full test" to "วัดเต็ม"), "full_t" to ("about 20 minutes, this one counts" to "ราว 20 นาที ใช้ตัดสินจริง"),
        "go" to ("Start" to "เริ่มวัด"), "not_yet" to ("Fix the lines with a red mark first." to "แก้ข้อที่เป็นสีแดงก่อน"),
        "running" to ("Measuring" to "กำลังวัด"), "of" to ("%d of %d" to "%d จาก %d"), "making" to ("Making the same scenes in both apps" to "กำลังสร้างฉากเดียวกันในทั้งสองแอป"), "stop" to ("Stop" to "หยุด"), "stopped" to ("Stopped. Nothing was saved." to "หยุดแล้ว ไม่ได้บันทึกผล"), "failed" to ("%s did not finish: %s" to "%s วัดไม่จบ: %s"), "fell" to ("the app closed by itself (%s)" to "แอปปิดเอง (%s)"), "prepare_long" to ("making the scenes" to "ตอนสร้างฉาก"), "on" to ("Carry on" to "ทำต่อ"),
        "result" to ("Result" to "ผล"), "v_kotlin" to ("Kotlin is better" to "Kotlin ดีกว่า"), "v_draw" to ("A draw, so Kotlin" to "เสมอ เลือก Kotlin"), "v_rust" to ("Rust is better" to "Rust ดีกว่า"), "v_mix" to ("Kotlin pages, Rust drawing" to "หน้าแอป Kotlin ส่วนวาด Rust"), "v_none" to ("Not enough numbers" to "ตัวเลขยังไม่ครบ"),
        "w_kotlin" to ("It wins where it counts: battery, smoothness and memory." to "ชนะในเรื่องที่นับมากสุด คือ แบต ความลื่น และ RAM"), "w_draw" to ("Both are within 15 % of each other. Then the common language wins, because it is easier to build on." to "ต่างกันไม่ถึง 15% แบบนี้เลือกภาษาที่ใช้ทั่วไป เพราะทำต่อง่ายกว่า"),
        "w_rust" to ("It wins in the pages and in drawing: battery, smoothness and memory." to "ชนะทั้งหน้าแอปและส่วนวาด นับแบต ความลื่น และ RAM"), "w_mix" to ("Rust only wins when drawing. The two can be joined." to "Rust ชนะเฉพาะตอนวาด ซึ่งเอาสองส่วนมารวมกันได้"), "w_none" to ("Measure again without touching the phone." to "วัดใหม่โดยไม่แตะเครื่อง"),
        "power" to ("Battery" to "แบต"), "power_u" to ("mW, whole phone" to "mW ทั้งเครื่อง"), "late" to ("Pictures that came late" to "ภาพที่มาไม่ทัน"), "late_u" to ("% of all pictures" to "% ของภาพทั้งหมด"), "ram" to ("Memory (RAM)" to "หน่วยความจำ (RAM)"), "ram_u" to ("MB" to "MB"),
        "cpu" to ("Processor" to "CPU"), "cpu_u" to ("% of one core" to "% ของหนึ่งแกน"), "start" to ("Opening from zero" to "เปิดจากศูนย์"), "open" to ("Opening the 3D model" to "เปิดโมเดล 3D"), "ms" to ("ms" to "ms"), "size" to ("Size of the app" to "ขนาดแอป"),
        "less" to ("%s: %d %% less" to "%s น้อยกว่า %d%%"), "draw" to ("Draw" to "เสมอ"), "unknown" to ("not measured while charging" to "ไม่ได้วัด เพราะเสียบสายชาร์จ"), "scenes" to ("Scene by scene" to "แยกตามฉาก"), "more" to ("Also measured" to "ที่วัดเพิ่ม"), "columns" to ("late · longest wait · mW" to "มาไม่ทัน · รอนานสุด · mW"),
        "tomorrow" to ("Android tunes Kotlin apps at night while charging. Measure once more tomorrow: Kotlin may then be faster." to "Android จะปรับแอป Kotlin ให้เร็วขึ้นตอนกลางคืนระหว่างชาร์จ พรุ่งนี้ลองวัดอีกครั้ง Kotlin อาจเร็วขึ้น"),
        "copy" to ("Copy all numbers" to "คัดลอกตัวเลขทั้งหมด"), "copied" to ("Copied" to "คัดลอกแล้ว"),
        "share" to ("Share as a picture" to "แชร์เป็นรูป"), "k_quick" to ("quick look" to "วัดเร็ว"), "k_full" to ("full test" to "วัดเต็ม"), "runs" to ("%d runs" to "%d รอบ"),
    )
}
