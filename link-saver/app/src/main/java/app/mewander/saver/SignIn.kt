package app.mewander.saver

import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.content.res.Configuration
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.RippleDrawable
import android.content.res.ColorStateList
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.webkit.CookieManager
import android.webkit.RenderProcessGoneDetail
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebStorage
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.activity.OnBackPressedCallback
import androidx.activity.enableEdgeToEdge
import androidx.compose.ui.graphics.toArgb
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat

/**
 * The site's own page for signing in, with the site's address above it. The app reads nothing that is typed there. As soon as the site has let the
 * user in, its cookies are kept for the engine ([Account.keep]), the page's own copy is wiped, and this closes with RESULT_OK.
 */
class SignIn : ComponentActivity() {
    private val app get() = application as SaverApp
    private val clock = Handler(Looper.getMainLooper())
    private val jar by lazy { CookieManager.getInstance() }
    private lateinit var account: Account
    private lateinit var web: WebView
    private var failed = false

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(saved: Bundle?) {
        super.onCreate(saved)
        enableEdgeToEdge()
        account = Account.all.find { it.name == intent.getStringExtra("account") } ?: return finish()
        val w = words(app.thai.value)
        val t = Tones(resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK == Configuration.UI_MODE_NIGHT_YES)
        val d = resources.displayMetrics.density
        fun px(dp: Int) = (dp * d).toInt()
        fun line(s: String, size: Float, color: Int, bold: Boolean) = TextView(this).apply { text = s; textSize = size; setTextColor(color); if (bold) typeface = Typeface.DEFAULT_BOLD }
        fun button(s: String, does: () -> Unit) = line(s, 15f, t.teal.toArgb(), true).apply {
            gravity = Gravity.CENTER; minHeight = px(48); setPadding(px(18), 0, px(18), 0)
            val shape = GradientDrawable().apply { cornerRadius = px(24).toFloat(); setColor(t.soft.toArgb()) }
            background = RippleDrawable(ColorStateList.valueOf(t.teal.copy(alpha = .2f).toArgb()), shape, null)
            isFocusable = true; setOnClickListener { does() }
            accessibilityDelegate = object : View.AccessibilityDelegate() {
                override fun onInitializeAccessibilityNodeInfo(v: View, i: android.view.accessibility.AccessibilityNodeInfo) { super.onInitializeAccessibilityNodeInfo(v, i); i.className = "android.widget.Button" }
            }
        }

        val address = line(host(account.door), 16f, t.ink.toArgb(), true).apply { maxLines = 1; ellipsize = android.text.TextUtils.TruncateAt.START }
        val busy = ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply { isIndeterminate = true; progressTintList = ColorStateList.valueOf(t.teal.toArgb()); indeterminateTintList = progressTintList }
        val sorry = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER; visibility = View.GONE
            addView(line(w.pageFailed, 15f, t.ink.toArgb(), false).apply { gravity = Gravity.CENTER; setPadding(px(24), 0, px(24), px(16)) })
            addView(button(w.retry) { failed = false; web.loadUrl(account.door) }, LinearLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT))
        }
        web = WebView(this).apply {
            settings.javaScriptEnabled = true
            settings.domStorageEnabled = true
            settings.allowFileAccess = false
            settings.allowContentAccess = false
            webViewClient = object : WebViewClient() {
                // The page offers to open the site's app. Signing in there would not help here.
                override fun shouldOverrideUrlLoading(v: WebView, r: WebResourceRequest) = !(r.url.scheme == "https" || BuildConfig.DEBUG && r.url.scheme == "http")
                override fun onPageStarted(v: WebView, url: String, icon: android.graphics.Bitmap?) { address.text = host(url); busy.visibility = View.VISIBLE }
                override fun onPageFinished(v: WebView, url: String) {
                    busy.visibility = View.INVISIBLE
                    v.visibility = if (failed) View.GONE else View.VISIBLE
                    sorry.visibility = if (failed) View.VISIBLE else View.GONE
                }
                override fun onReceivedError(v: WebView, r: WebResourceRequest, e: WebResourceError) { if (r.isForMainFrame) failed = true }
                // "Too many visits" comes as an empty page.
                override fun onReceivedHttpError(v: WebView, r: WebResourceRequest, a: WebResourceResponse) { if (r.isForMainFrame && (a.statusCode == 429 || a.statusCode >= 500)) failed = true }
                // Without this Android would end the whole app, with the downloads that are under way.
                override fun onRenderProcessGone(v: WebView, d: RenderProcessGoneDetail): Boolean { finish(); return true }
            }
        }
        val head = LinearLayout(this).apply {
            gravity = Gravity.CENTER_VERTICAL; setPadding(px(18), px(8), px(14), px(8))
            addView(LinearLayout(context).apply {
                orientation = LinearLayout.VERTICAL
                addView(address)
                addView(line(w.signInAbout(account.name), 13f, t.faint.toArgb(), false))
            }, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f).apply { marginEnd = px(12) })
            addView(button(w.close) { finish() })
        }
        val page = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; setBackgroundColor(t.back.toArgb())
            addView(head, MATCH_PARENT, WRAP_CONTENT)
            addView(busy, MATCH_PARENT, px(4))
            addView(web, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
            addView(sorry, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
        }
        ViewCompat.setOnApplyWindowInsetsListener(page) { v, all ->
            val bars = all.getInsets(WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout() or WindowInsetsCompat.Type.ime())
            v.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            WindowInsetsCompat.CONSUMED
        }
        setContentView(page)
        // Back goes to the page before this one, and from the first one out of here.
        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() { if (web.canGoBack()) { failed = false; web.goBack() } else finish() }
        })

        jar.setAcceptCookie(true)
        // Always from the start: an old sign-in that ran out would otherwise look like a new one.
        jar.removeAllCookies { if (!isDestroyed) { web.loadUrl(account.door); look() } }
    }

    private fun host(url: String) = Uri.parse(url).host.orEmpty()

    private fun look() {
        if (isDestroyed) return
        if (!account.keep(this, jar.getCookie(account.door), web.settings.userAgentString)) { clock.postDelayed(::look, 700); return }
        app.lookAtAccounts()
        wipe()
        setResult(RESULT_OK, Intent().putExtra("account", account.name))
        finish()
    }

    private fun wipe() {
        jar.removeAllCookies(null)
        jar.flush()
        WebStorage.getInstance().deleteAllData()
        web.clearCache(true)
    }

    override fun onDestroy() {
        clock.removeCallbacksAndMessages(null)
        if (::web.isInitialized) { (web.parent as? android.view.ViewGroup)?.removeView(web); web.destroy() }
        super.onDestroy()
    }

    companion object {
        fun page(c: Context, a: Account) = Intent(c, SignIn::class.java).putExtra("account", a.name)
    }
}
