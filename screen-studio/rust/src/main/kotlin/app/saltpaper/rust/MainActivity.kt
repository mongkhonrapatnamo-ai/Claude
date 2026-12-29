package app.saltpaper.rust

import android.annotation.SuppressLint
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Build
import android.os.Bundle
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.view.WindowInsets
import android.view.WindowInsetsAnimation
import android.view.inputmethod.EditorInfo
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import android.window.OnBackInvokedDispatcher
import app.saltpaper.shell.Hand
import app.saltpaper.shell.Shell
import app.saltpaper.shell.State
import app.saltpaper.shell.Words
import org.json.JSONObject
import java.util.TimeZone

/** The one window of prototype R. What you see comes from Rust; this only does what Android alone can do. */
class MainActivity : Activity() {
    private lateinit var view: SaltView
    private lateinit var bar: TypeBar
    private lateinit var hand: Hand

    override fun onCreate(b: Bundle?) {
        super.onCreate(b); window.setDecorFitsSystemWindows(false)
        view = SaltView(this, ::act)
        bar = TypeBar(this) { t, done -> view.event(JSONObject().put("typed", t).put("done", done)) }
        hand = Hand(this, { view.event(JSONObject().put("open", it)) }, { view.event(JSONObject().put("toast", it.replace("\u200b", ""))) })
        setContentView(FrameLayout(this).apply { addView(view, MATCH_PARENT, MATCH_PARENT); addView(bar, FrameLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT, Gravity.BOTTOM)) })
        tell(); intent.getStringExtra("open")?.let { view.event(JSONObject().put("open", it)) }
        if (Build.VERSION.SDK_INT >= 33) onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT) { goBack() }
    }

    private fun tell() = view.event(State.json().put("tz", TimeZone.getDefault().getOffset(System.currentTimeMillis()) / 1000))
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); i.getStringExtra("open")?.let { view.event(JSONObject().put("open", it)) } }
    override fun onResume() { super.onResume(); tell(); view.event(JSONObject().put("library", true)) }
    @Deprecated("needed below Android 13") override fun onBackPressed() = goBack()
    private fun goBack() { if (bar.visibility == View.VISIBLE) bar.end() else view.event(JSONObject().put("back", true)) }
    @Deprecated("fits a plain window") override fun onActivityResult(code: Int, result: Int, data: Intent?) { @Suppress("DEPRECATION") super.onActivityResult(code, result, data); hand.result(code, result, data) }
    override fun onDestroy() { super.onDestroy(); view.close() }

    private fun act(j: JSONObject) {
        val id = j.optString("id")
        when (j.getString("do")) {
            "pick" -> hand.pick(j.optString("into"), j.optString("what"), j.optInt("swap"))
            "new" -> hand.fresh(j.getString("what")); "shark" -> hand.shark(id); "send" -> hand.send(id); "save_pic" -> hand.picture(id); "sheet" -> hand.sheet(j.getString("what"))
            "paper" -> hand.paper(j.getString("home"), j.getString("lock")); "pin" -> hand.pin(j.getString("kind"), j.getString("project")); "notices" -> hand.notices()
            "state" -> { for (k in j.keys()) when (k) { "lang" -> State.lang = j.getString(k); "home" -> State.home = j.getString(k); "lock" -> State.lock = j.getString(k); "last" -> State.last = j.getString(k) }; State.save() }
            "saved" -> hand.saved(id); "deleted" -> { if (State.last == id) State.last = ""; State.save() }
            "type" -> bar.begin(j.optString("text"), j.optBoolean("one"), j.optBoolean("all"))
            "again" -> tell(); "leave" -> finish()
        }
    }
}

/** A line to type in, right above the keyboard. Letters go to Rust as they are typed. */
@SuppressLint("ViewConstructor")
class TypeBar(c: Context, private val typed: (String, Boolean) -> Unit) : LinearLayout(c) {
    private val d = resources.displayMetrics.density; private fun dp(v: Int) = (v * d).toInt(); private var quiet = false
    private fun shape(fill: Int, r: Int) = GradientDrawable().apply { setColor(fill); cornerRadius = r * d }
    private fun face(n: Int) = Typeface.createFromAsset(context.assets, "font/Anuphan-$n.ttf")
    private val line = EditText(c).apply { background = shape(0xFFEEF1F4.toInt(), 22); setPadding(dp(18), dp(10), dp(18), dp(10)); textSize = 16f; typeface = face(500); setTextColor(0xFF10151C.toInt()); maxLines = 4; minHeight = dp(44) }
    private val done = TextView(c).apply { background = shape(0xFF10151C.toInt(), 22); setTextColor(-1); textSize = 15f; typeface = face(600); gravity = Gravity.CENTER; setPadding(dp(20), 0, dp(20), 0); setOnClickListener { end() } }

    init {
        setBackgroundColor(-1); setPadding(dp(12), dp(10), dp(12), dp(10)); visibility = View.GONE; isClickable = true
        addView(line, LayoutParams(0, WRAP_CONTENT, 1f)); addView(done, LayoutParams(WRAP_CONTENT, dp(44)).apply { marginStart = dp(8); gravity = Gravity.BOTTOM })
        line.addTextChangedListener(object : TextWatcher { override fun afterTextChanged(s: Editable) { if (!quiet) typed(s.toString(), false) }; override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}; override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {} })
        line.setOnEditorActionListener { _, a, _ -> if (a == EditorInfo.IME_ACTION_DONE) { end(); true } else false }
        fun lift(i: WindowInsets) { translationY = -i.getInsets(WindowInsets.Type.ime() or WindowInsets.Type.systemBars()).bottom.toFloat() }
        setOnApplyWindowInsetsListener { _, i -> lift(i); i }
        setWindowInsetsAnimationCallback(object : WindowInsetsAnimation.Callback(DISPATCH_MODE_STOP) { override fun onProgress(i: WindowInsets, a: MutableList<WindowInsetsAnimation>): WindowInsets { lift(i); return i } })
    }

    fun begin(text: String, one: Boolean, all: Boolean) {
        quiet = true; line.setText(text); quiet = false; done.text = Words["done"].replace("\u200b", ""); visibility = View.VISIBLE
        line.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES or if (one) 0 else InputType.TYPE_TEXT_FLAG_MULTI_LINE; line.typeface = face(500); line.imeOptions = EditorInfo.IME_ACTION_DONE or EditorInfo.IME_FLAG_NO_FULLSCREEN
        if (all) line.selectAll() else line.setSelection(line.length()); line.requestFocus(); post { windowInsetsController?.show(WindowInsets.Type.ime()) }
    }
    fun end() { if (visibility != View.VISIBLE) return; visibility = View.GONE; windowInsetsController?.hide(WindowInsets.Type.ime()); line.clearFocus(); typed(line.text.toString(), true) }
}
