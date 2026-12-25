package app.mewander.saver

fun words(thai: Boolean): Words = if (thai) Thai else English

/** Everything the app says. English is what it starts with. */
interface Words {
    val otherLanguage: String
    val hint: String
    val paste: String
    val clear: String
    fun download(n: Int): String
    val quality: String
    val best: String
    val bestAbout: String
    val anyApp: String
    val anyAppAbout: String
    val downloads: String
    val none: String
    val clearFinished: String
    val cancel: String
    val retry: String
    val open: String
    val waiting: String
    val looking: String
    val joining: String
    val saving: String
    fun done(files: Int): String
    val cancelled: String
    val engine: String
    fun engineIs(s: EngineState, version: String): String
    val update: String
    fun updated(r: UpdateResult): String
    val copyLog: String
    val logAbout: String
    val copied: String
    val noLink: String
    val already: String
    val emptyClipboard: String
    val fair: String
    val forWalls: String
    val pasteAndGo: String
    val goesOn: String
    val wallpaper: String
    fun useThese(n: Int): String
    fun working(n: Int): String
    fun problem(p: Problem): String
}

object English : Words {
    override val otherLanguage = "ไทย"
    override val hint = "Paste links here, one or many"
    override val paste = "Paste"
    override val clear = "Clear"
    override fun download(n: Int) = if (n > 1) "Download $n links" else "Download"
    override val quality = "Quality"
    override val best = "Sharpest"
    override val bestAbout = "The largest the site has. Some older apps can't open it."
    override val anyApp = "Opens anywhere"
    override val anyAppAbout = "H.264. YouTube usually has it up to 1080p."
    override val downloads = "Downloads"
    override val none = "Nothing yet. You can also use Share in another app and pick Link Saver."
    override val clearFinished = "Clear finished"
    override val cancel = "Cancel"
    override val retry = "Try again"
    override val open = "Open"
    override val waiting = "Waiting"
    override val looking = "Reading the link"
    override val joining = "Joining picture and sound"
    override val saving = "Saving to the gallery"
    override fun done(files: Int) = if (files > 1) "$files files in the gallery" else "In the gallery"
    override val cancelled = "Cancelled"
    override val engine = "Download engine"
    override fun engineIs(s: EngineState, version: String) = when (s) {
        EngineState.Preparing -> "Getting ready. The first time takes up to a minute."
        EngineState.Updating -> "Updating…"
        EngineState.Broken -> "It doesn't start. Copy the log and send it."
        EngineState.Ready -> "yt-dlp $version"
    }
    override val update = "Update"
    override fun updated(r: UpdateResult) = when (r) {
        UpdateResult.Updated -> "Engine updated"
        UpdateResult.Newest -> "This is the newest engine"
        UpdateResult.Busy -> "Wait for the downloads to finish, then update"
        UpdateResult.Failed -> "Could not update. The old engine is still in use."
    }
    override val copyLog = "Copy log"
    override val logAbout = "Your links and what the engine said. No cookies or passwords."
    override val copied = "Log copied"
    override val noLink = "There is no link in that text"
    override val already = "That link is already in the list"
    override val emptyClipboard = "The clipboard has no text"
    override val fair = "For your own clips, or ones the owner lets you save."
    override val forWalls = "What you download here goes back to the wallpaper app by itself, in the size that suits this screen."
    override val pasteAndGo = "Paste and download"
    override val goesOn = "Still downloading. It will be in the gallery."
    override val wallpaper = "Use as wallpaper"
    override fun useThese(n: Int) = if (n > 1) "Use the $n files that came" else "Use the file that came"
    override fun working(n: Int) = if (n == 1) "Downloading 1 link" else "Downloading $n links"
    override fun problem(p: Problem) = when (p) {
        Problem.Login -> "The site wants a login for this one. The app can't do that yet."
        Problem.NoClip -> "No clip in this post. Pictures come in a later version."
        Problem.Unsupported -> "This site or page isn't supported"
        Problem.Offline -> "Can't reach the site. Check the internet and try again."
        Problem.Robot -> "The site is checking for robots. Try again later or on another network."
        Problem.Refused -> "The site refused. Update the engine, then try again."
        Problem.Gone -> "The clip is gone or not available here"
        Problem.Drm -> "The clip is copy-protected. This app doesn't open those."
        Problem.Space -> "The phone is out of space"
        Problem.Other -> "It didn't work. Copy the log to see why."
    }
}

object Thai : Words {
    override val otherLanguage = "English"
    override val hint = "วางลิงก์ที่นี่ กี่ลิงก์ก็ได้"
    override val paste = "วาง"
    override val clear = "ล้าง"
    override fun download(n: Int) = if (n > 1) "โหลด $n ลิงก์" else "โหลด"
    override val quality = "คุณภาพ"
    override val best = "ชัดที่สุด"
    override val bestAbout = "ตัวใหญ่ที่สุดที่เว็บมี แอปเก่าบางตัวอาจเปิดไม่ได้"
    override val anyApp = "เปิดได้ทุกแอป"
    override val anyAppAbout = "H.264 ใน YouTube มักมีถึง 1080p"
    override val downloads = "รายการโหลด"
    override val none = "ยังไม่มีรายการ กดแชร์จากแอปอื่นแล้วเลือก Link Saver ก็ได้"
    override val clearFinished = "ล้างที่เสร็จแล้ว"
    override val cancel = "ยกเลิก"
    override val retry = "ลองใหม่"
    override val open = "เปิด"
    override val waiting = "รอคิว"
    override val looking = "กำลังอ่านลิงก์"
    override val joining = "กำลังรวมภาพกับเสียง"
    override val saving = "กำลังบันทึกลงแกลเลอรี"
    override fun done(files: Int) = if (files > 1) "อยู่ในแกลเลอรีแล้ว $files ไฟล์" else "อยู่ในแกลเลอรีแล้ว"
    override val cancelled = "ยกเลิกแล้ว"
    override val engine = "เครื่องยนต์โหลด"
    override fun engineIs(s: EngineState, version: String) = when (s) {
        EngineState.Preparing -> "กำลังเตรียม ครั้งแรกอาจใช้เวลาถึงหนึ่งนาที"
        EngineState.Updating -> "กำลังอัปเดต…"
        EngineState.Broken -> "เปิดไม่ขึ้น คัดลอกบันทึกแล้วส่งมา"
        EngineState.Ready -> "yt-dlp $version"
    }
    override val update = "อัปเดต"
    override fun updated(r: UpdateResult) = when (r) {
        UpdateResult.Updated -> "อัปเดตเครื่องยนต์แล้ว"
        UpdateResult.Newest -> "เป็นรุ่นล่าสุดอยู่แล้ว"
        UpdateResult.Busy -> "รอให้โหลดเสร็จก่อนแล้วค่อยอัปเดต"
        UpdateResult.Failed -> "อัปเดตไม่ได้ ยังใช้เครื่องยนต์เดิมอยู่"
    }
    override val copyLog = "คัดลอกบันทึก"
    override val logAbout = "มีลิงก์ของคุณและข้อความจากเครื่องยนต์ ไม่มีคุกกี้หรือรหัสผ่าน"
    override val copied = "คัดลอกบันทึกแล้ว"
    override val noLink = "ไม่พบลิงก์ในข้อความนี้"
    override val already = "ลิงก์นี้อยู่ในรายการแล้ว"
    override val emptyClipboard = "ไม่มีข้อความในคลิปบอร์ด"
    override val fair = "ใช้กับคลิปของตัวเอง หรือที่เจ้าของอนุญาต"
    override val forWalls = "โหลดเสร็จแล้วจะกลับไปที่แอปวอลเปเปอร์เอง ในขนาดที่พอดีกับจอนี้"
    override val pasteAndGo = "วางแล้วโหลดเลย"
    override val goesOn = "ยังโหลดต่ออยู่ เสร็จแล้วจะอยู่ในแกลเลอรี"
    override val wallpaper = "ใช้เป็นวอลเปเปอร์"
    override fun useThese(n: Int) = if (n > 1) "ใช้ $n ไฟล์ที่ได้มา" else "ใช้ไฟล์ที่ได้มา"
    override fun working(n: Int) = "กำลังโหลด $n ลิงก์"
    override fun problem(p: Problem) = when (p) {
        Problem.Login -> "เว็บนี้ให้ล็อกอินก่อน แอปยังทำไม่ได้ในรุ่นนี้"
        Problem.NoClip -> "โพสต์นี้ไม่มีคลิป ส่วนรูปจะมาในรุ่นถัดไป"
        Problem.Unsupported -> "ยังไม่รองรับเว็บหรือหน้านี้"
        Problem.Offline -> "ต่อกับเว็บไม่ได้ ดูอินเทอร์เน็ตแล้วลองใหม่"
        Problem.Robot -> "เว็บกำลังตรวจว่าเป็นหุ่นยนต์ไหม ลองใหม่ทีหลังหรือเปลี่ยนเน็ต"
        Problem.Refused -> "เว็บไม่ให้โหลด อัปเดตเครื่องยนต์แล้วลองใหม่"
        Problem.Gone -> "คลิปถูกลบ หรือดูจากที่นี่ไม่ได้"
        Problem.Drm -> "คลิปนี้มีการป้องกันการคัดลอก แอปนี้ไม่เปิดให้"
        Problem.Space -> "พื้นที่ในมือถือเต็ม"
        Problem.Other -> "ไม่สำเร็จ คัดลอกบันทึกเพื่อดูสาเหตุ"
    }
}
