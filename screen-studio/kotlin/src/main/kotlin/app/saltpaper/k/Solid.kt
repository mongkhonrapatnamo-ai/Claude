package app.saltpaper.k

import android.content.Context
import android.graphics.Bitmap
import android.graphics.ColorSpace
import android.graphics.PixelFormat
import android.hardware.HardwareBuffer
import android.media.Image
import android.media.ImageReader
import android.opengl.Matrix
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import android.util.Log
import app.saltpaper.shell.Layer
import app.saltpaper.shell.Shell
import com.google.android.filament.Camera
import com.google.android.filament.ColorGrading
import com.google.android.filament.Colors
import com.google.android.filament.Engine
import com.google.android.filament.EntityManager
import com.google.android.filament.IndirectLight
import com.google.android.filament.LightManager
import com.google.android.filament.MaterialInstance
import com.google.android.filament.Renderer
import com.google.android.filament.Scene
import com.google.android.filament.SwapChain
import com.google.android.filament.Texture
import com.google.android.filament.ToneMapper
import com.google.android.filament.View
import com.google.android.filament.Viewport
import com.google.android.filament.gltfio.AssetLoader
import com.google.android.filament.gltfio.FilamentAsset
import com.google.android.filament.gltfio.Gltfio
import com.google.android.filament.gltfio.ResourceLoader
import com.google.android.filament.gltfio.UbershaderProvider
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.time.Duration
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin
import kotlin.math.sqrt

/** A model file as far as the pages have to know it: names of parts, colours and poses, and how big it all is. Names are made unique inside the file, so every thing can be found again. */
class Glb(raw: ByteArray) {
    class Colour(val name: String, val base: FloatArray, val metal: Float, val rough: Float)
    val parts: List<String>; val solid: List<String>; val colours: List<Colour>; val poses: List<String>; val parent: IntArray
    val centre = FloatArray(3); val radius: Float; val data: ByteBuffer

    init {
        val b = ByteBuffer.wrap(raw).order(ByteOrder.LITTLE_ENDIAN); val packed = raw.size > 20 && b.getInt(0) == 0x46546C67
        val n = if (packed) b.getInt(12) else raw.size; val j = JSONObject(String(raw, if (packed) 20 else 0, n)); val rest = if (packed) 20 + n else raw.size
        val nodes = j.list("nodes"); val mats = j.list("materials").toMutableList(); val meshes = j.list("meshes"); val acc = j.list("accessors")
        parts = names(nodes, "Part"); val cn = names(mats, "Colour"); poses = names(j.list("animations"), "Pose"); solid = parts.filterIndexed { i, _ -> nodes[i].has("mesh") }
        parent = IntArray(nodes.size) { -1 }; nodes.forEachIndexed { i, q -> q.ints("children").forEach { parent[it] = i } }
        colours = mats.mapIndexed { i, m -> val p = m.optJSONObject("pbrMetallicRoughness") ?: JSONObject(); val c = p.optJSONArray("baseColorFactor"); Colour(cn[i], FloatArray(4) { c?.getDouble(it)?.toFloat() ?: 1f }, p.optDouble("metallicFactor", 1.0).toFloat(), p.optDouble("roughnessFactor", 1.0).toFloat()) }
        nodes.forEachIndexed { i, q -> q.put("name", parts[i]) }; mats.forEachIndexed { i, q -> q.put("name", cn[i]) }

        var points = 0L; var plain = -1; for (m in meshes) for (p in m.list("primitives")) {
            points += acc[p.getJSONObject("attributes").getInt("POSITION")].getInt("count")
            if (!p.has("material")) { if (plain < 0) { plain = mats.size; mats += JSONObject("{\"name\":\"\",\"doubleSided\":true,\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"roughnessFactor\":0.7}}") }; p.put("material", plain) }
        }
        if (plain >= 0) j.put("materials", JSONArray(mats))
        require(points > 0) { "There is no solid shape in this file." }; require(points <= 3_000_000) { "The model is too big for a phone (over 3 million points)." }
        val skins = j.list("skins"); for (s in skins) { val c = s.getJSONArray("joints").length(); require(c <= 256) { "Too many bones ($c). The limit is 256." } }
        val far = (j.list("buffers") + j.list("images")).any { it.has("uri") && !it.getString("uri").startsWith("data:") }; require(!far) { "The file points to other files. Export it as one .glb file." }

        // the box around everything in its resting pose
        val world = arrayOfNulls<FloatArray>(nodes.size); fun at(i: Int): FloatArray = world[i] ?: local(nodes[i]).let { l -> if (parent[i] < 0) l else FloatArray(16).also { Matrix.multiplyMM(it, 0, at(parent[i]), 0, l, 0) } }.also { world[i] = it }
        val lo = FloatArray(3) { Float.MAX_VALUE }; val hi = FloatArray(3) { -Float.MAX_VALUE }; val v = FloatArray(4); val views = j.list("bufferViews")
        nodes.forEachIndexed { i, q -> if (!q.has("mesh")) return@forEachIndexed
            var t = at(i); if (q.has("skin")) { val s = skins[q.getInt("skin")]; t = at(s.getJSONArray("joints").getInt(0)); val a = s.optInt("inverseBindMatrices", -1)
                if (a >= 0 && packed) { val bv = views[acc[a].getInt("bufferView")]; val o = rest + 8 + bv.optInt("byteOffset") + acc[a].optInt("byteOffset"); t = FloatArray(16).also { Matrix.multiplyMM(it, 0, t, 0, FloatArray(16) { k -> b.getFloat(o + k * 4) }, 0) } } }
            for (p in meshes[q.getInt("mesh")].list("primitives")) { val a = acc[p.getJSONObject("attributes").getInt("POSITION")]; val mn = a.optJSONArray("min") ?: continue; val mx = a.getJSONArray("max")
                for (k in 0 until 8) { Matrix.multiplyMV(v, 0, t, 0, FloatArray(4) { if (it == 3) 1f else (if (k shr it and 1 > 0) mn else mx).getDouble(it).toFloat() }, 0); for (x in 0 until 3) { lo[x] = min(lo[x], v[x]); hi[x] = max(hi[x], v[x]) } } } }
        for (x in 0 until 3) centre[x] = (lo[x] + hi[x]) / 2; radius = max(sqrt((0 until 3).sumOf { ((hi[it] - lo[it]) * (hi[it] - lo[it])).toDouble() }).toFloat() / 2, 1e-4f)

        val text = j.toString().replace("\\/", "/").toByteArray(); val pad = -text.size and 3
        data = if (!packed) ByteBuffer.allocateDirect(text.size).put(text) else ByteBuffer.allocateDirect(20 + text.size + pad + raw.size - rest).order(ByteOrder.LITTLE_ENDIAN).putInt(0x46546C67).putInt(2).putInt(20 + text.size + pad + raw.size - rest)
            .putInt(text.size + pad).putInt(0x4E4F534A).put(text).also { d -> repeat(pad) { d.put(32) } }.put(raw, rest, raw.size - rest)
        data.flip()
    }

    fun hidden(i: Int, off: Set<String>): Boolean { var n = i; while (n >= 0) { if (parts[n] in off) return true; n = parent[n] }; return false }

    private companion object {
        fun JSONObject.list(k: String): List<JSONObject> = optJSONArray(k)?.let { a -> List(a.length()) { a.getJSONObject(it) } } ?: emptyList()
        fun JSONObject.ints(k: String): List<Int> = optJSONArray(k)?.let { a -> List(a.length()) { a.getInt(it) } } ?: emptyList()
        /** Same rule in both prototypes: unnamed things get a number, repeated names a counter. */
        fun names(all: List<JSONObject>, word: String): List<String> { val used = HashMap<String, Int>(); return all.mapIndexed { i, q -> val b = q.optString("name").trim().replace(":", " ").ifEmpty { "$word ${i + 1}" }; val c = (used[b] ?: 0) + 1; used[b] = c; if (c == 1) b else "$b $c" } }
        fun local(q: JSONObject): FloatArray {
            q.optJSONArray("matrix")?.let { a -> return FloatArray(16) { a.getDouble(it).toFloat() } }
            fun f(k: String, n: Int, d: Float) = q.optJSONArray(k).let { a -> FloatArray(n) { a?.getDouble(it)?.toFloat() ?: d } }
            val r = f("rotation", 4, 0f); if (!q.has("rotation")) r[3] = 1f; return compose(f("translation", 3, 0f), r, f("scale", 3, 1f))
        }
    }
}

fun compose(t: FloatArray, q: FloatArray, s: FloatArray): FloatArray { val (x, y, z, w) = q
    return floatArrayOf((1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y + z * w) * s[0], 2 * (x * z - y * w) * s[0], 0f, 2 * (x * y - z * w) * s[1], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z + x * w) * s[1], 0f,
        2 * (x * z + y * w) * s[2], 2 * (y * z - x * w) * s[2], (1 - 2 * (x * x + y * y)) * s[2], 0f, t[0], t[1], t[2], 1f) }
/** Turns around x, then y, then z of the part itself. */
private fun turn(x: Float, y: Float, z: Float) = FloatArray(16).also { m -> Matrix.setIdentityM(m, 0); Matrix.rotateM(m, 0, x, 1f, 0f, 0f); Matrix.rotateM(m, 0, y, 0f, 1f, 0f); Matrix.rotateM(m, 0, z, 0f, 0f, 1f) }
private fun linear(c: Int): Float { val v = c / 255f; return if (v <= 0.04045f) v / 12.92f else ((v + 0.055f) / 1.055f).pow(2.4f) }
private fun towards(yaw: Float, pitch: Float): FloatArray { val y = Math.toRadians(yaw.toDouble()); val p = Math.toRadians(pitch.toDouble()); return floatArrayOf((sin(y) * cos(p)).toFloat(), sin(p).toFloat(), (cos(y) * cos(p)).toFloat()) }

/** Google's Filament draws the models. One thread owns it; everybody else asks. */
object Solid {
    private fun thread(n: String) = Handler(HandlerThread(n, Process.THREAD_PRIORITY_DISPLAY).apply { start() }.looper)
    val hand = thread("solid")
    /** Waits for finished pictures, so that the next one can be started meanwhile. */
    val post = thread("solid-post")
    lateinit var engine: Engine private set
    lateinit var loader: AssetLoader private set
    lateinit var files: ResourceLoader private set
    lateinit var tone: ColorGrading private set
    lateinit var reflections: Texture private set
    val soft = FloatArray(27)
    @Volatile var name = ""; private set
    private var open = false; private var works: (() -> Unit)? = null
    /** The first picture has come out well. */
    fun drawn() = hand.post { works?.invoke(); works = null }

    fun open() {
        if (open) return; open = true; Gltfio.init(); val p = Shell.app.getSharedPreferences("graphics", Context.MODE_PRIVATE)
        // if the phone's graphics driver took the app down last time, the other way of drawing is used from then on
        val vulkan = p.getBoolean("vulkan", false) != p.getBoolean("trying", false); p.edit().putBoolean("vulkan", vulkan).putBoolean("trying", true).commit(); works = { p.edit().putBoolean("trying", false).apply() }
        engine = Engine.create(if (vulkan) Engine.Backend.VULKAN else Engine.Backend.DEFAULT); loader = AssetLoader(engine, UbershaderProvider(engine), EntityManager.get()); files = ResourceLoader(engine, true); name = "Filament, ${engine.backend}"
        tone = ColorGrading.Builder().toneMapper(ToneMapper.PBRNeutral()).build(engine)
        // the same soft studio light the other prototype uses
        val b = Shell.app.assets.open("models/light.bin").readBytes(); val d = ByteBuffer.wrap(b).order(ByteOrder.LITTLE_ENDIAN); val size = d.getInt(4); val levels = d.getInt(8); for (i in 0 until 27) soft[i] = d.getFloat(12 + i * 4)
        reflections = Texture.Builder().width(size).height(size).levels(levels).sampler(Texture.Sampler.SAMPLER_CUBEMAP).format(Texture.InternalFormat.R11F_G11F_B10F).build(engine); var at = 12 + 27 * 4
        for (l in 0 until levels) { val n = size shr l; val bytes = n * n * 4 * 6; val p = ByteBuffer.allocateDirect(bytes).order(ByteOrder.nativeOrder()); p.put(b, at, bytes); p.flip(); reflections.setImage(engine, l, 0, 0, 0, n, n, 6, Texture.PixelBufferDescriptor(p, Texture.Format.RGB, Texture.Type.UINT_10F_11F_11F_REV)); at += bytes }
    }
}

/**
 * One model layer as a picture. [picture] gives the newest finished one; a new one is asked for whenever something changed.
 * Without [later] the caller waits when the picture on hand is not the right one.
 */
class Shot(private val file: File, val w: Int, val h: Int, private val later: (() -> Unit)?) {
    /** Names and size, once the file has been read. */
    @Volatile var info: Glb? = null; private set
    @Volatile var wrong: String? = null; private set
    private class Ask(val sig: Int, val at: Int, val ms: Long, val clip: Int, val secs: Float, val v: FloatArray, val looks: Map<String, Triple<Int?, Float?, Float?>>, val off: Set<String>, val moved: Map<String, FloatArray>)
    private class Done(val sig: Int, val b: Bitmap)
    @Volatile private var done: Done? = null; private var asked = 0; private var soft: Pair<Int, Bitmap>? = null
    @Volatile private var next: Ask? = null; @Volatile private var closed = false
    /** Marks of the pictures on their way. */
    private val going = ArrayDeque<Int>(); private val lock = Object()

    // everything below is only touched on the 3D thread
    private var reader: ImageReader? = null; private var chain: SwapChain? = null; private lateinit var renderer: Renderer; private lateinit var view: View; private lateinit var scene: Scene; private lateinit var camera: Camera; private lateinit var glow: IndirectLight
    private var eye = 0; private var sun = 0; private var asset: FilamentAsset? = null; private var ent = IntArray(0); private var rest = emptyArray<FloatArray>(); private var mats = emptyMap<String, MaterialInstance>(); private val held = ArrayDeque<Image>(); private var pose = -2; private var changed = HashSet<String>()

    init { Solid.hand.post { runCatching { start() }.onFailure { Log.w("Saltpaper", "model ${file.name}", it); wrong = if (it is IllegalArgumentException) it.message else "This file can't be opened."; later?.invoke() } } }

    /** The picture for this moment. [still] gives a copy the processor can read. */
    fun picture(l: Layer, at: Int, ms: Long, still: Boolean): Bitmap? {
        val m = l.model ?: return null; if (wrong != null) return null; val secs = if (m.clip >= 0) ms / 1000f * m.speed else 0f; val v = FloatArray(8) { l.value(app.saltpaper.shell.Model.FIELDS[it], at) }
        val names = m.parts.keys + l.keys.keys.filter { it.startsWith("p:") }.map { it.substring(2, it.lastIndexOf(':')) }
        val moved = names.associateWith { n -> FloatArray(7) { l.value("p:$n:" + app.saltpaper.shell.Part.FIELDS[it], at) } }; val looks = m.mats.mapValues { (_, q) -> Triple(q.c, q.m, q.r) }; val off = m.parts.filter { !it.value.on }.keys.toSet()
        val sig = listOf(secs, m.clip, v.contentHashCode(), looks, off, moved.keys.toList(), moved.values.map { it.contentHashCode() }).hashCode().let { if (it == 0) 1 else it }
        if (sig != asked) { asked = sig; next = Ask(sig, at, ms, m.clip, secs, v, looks, off, moved); Solid.hand.post { draw() } }
        // a moving scene takes the newest picture there is; a still one waits for its own
        if (later == null) { val moving = l.keys.isNotEmpty() || m.clip >= 0 && m.speed != 0f; val end = System.nanoTime() + (if (still) 20 else 6) * 1_000_000_000L; while (wrong == null && (done == null || (!moving || still) && done!!.sig != sig) && System.nanoTime() < end) synchronized(lock) { lock.wait(50) } }
        val d = done ?: return null; if (!still) return d.b
        return (soft?.takeIf { it.first == d.sig } ?: (d.sig to d.b.copy(Bitmap.Config.ARGB_8888, false)).also { soft = it }).second
    }

    private fun start() {
        val g = Glb(file.readBytes()); Solid.open(); if (closed) return; val e = Solid.engine
        val a = requireNotNull(Solid.loader.createAsset(g.data)) { "The file is packed in a way this prototype can't open. Export without compression." }; asset = a; Solid.files.loadResources(a); Solid.files.evictResourceData(); a.releaseSourceData()
        reader = ImageReader.newInstance(w, h, PixelFormat.RGBA_8888, 4, HardwareBuffer.USAGE_GPU_SAMPLED_IMAGE or HardwareBuffer.USAGE_GPU_COLOR_OUTPUT).also { it.setOnImageAvailableListener({ r -> arrived(r) }, Solid.post) }
        chain = e.createSwapChain(reader!!.surface, SwapChain.CONFIG_TRANSPARENT); renderer = e.createRenderer(); renderer.clearOptions = Renderer.ClearOptions().apply { clear = true; clearColor = doubleArrayOf(0.0, 0.0, 0.0, 0.0) }
        scene = e.createScene(); eye = EntityManager.get().create(); camera = e.createCamera(eye); camera.setExposure(16f, 1 / 125f, 100f)
        sun = EntityManager.get().create(); LightManager.Builder(LightManager.Type.DIRECTIONAL).color(1f, 1f, 1f).intensity(100_000f).castShadows(false).build(e, sun); scene.addEntity(sun)
        glow = IndirectLight.Builder().reflections(Solid.reflections).irradiance(3, Solid.soft).intensity(23_800f).build(e); scene.indirectLight = glow; scene.addEntities(a.entities)
        view = e.createView().also { v -> v.scene = scene; v.camera = camera; v.viewport = Viewport(0, 0, w, h); v.blendMode = View.BlendMode.TRANSLUCENT; v.antiAliasing = View.AntiAliasing.NONE; v.dithering = View.Dithering.NONE; v.isShadowingEnabled = false; v.isFrustumCullingEnabled = false; v.colorGrading = Solid.tone
            v.multiSampleAntiAliasingOptions = View.MultiSampleAntiAliasingOptions().apply { enabled = true; sampleCount = 4 } }
        val tm = e.transformManager; ent = IntArray(g.parts.size) { a.getFirstEntityByName(g.parts[it]) }; rest = Array(ent.size) { i -> if (ent[i] == 0 || !tm.hasComponent(ent[i])) FloatArray(0) else tm.getTransform(tm.getInstance(ent[i]), FloatArray(16)) }
        mats = a.instance.materialInstances.associateBy { it.name }; info = g; later?.invoke(); if (next != null) draw()
    }

    private fun draw() {
        val a = next ?: return; val g = info ?: return; if (closed) return; next = null; val e = Solid.engine; val tm = e.transformManager; val rm = e.renderableManager; val as0 = asset!!; val an = as0.instance.animator
        // back to the resting pose, then the pose of the file, then the user's own changes
        val anew = pose != a.clip; if (anew) { pose = a.clip; for (i in ent.indices) if (rest[i].isNotEmpty()) tm.setTransform(tm.getInstance(ent[i]), rest[i]) }
        for (n in changed) { val i = g.parts.indexOf(n); if (i >= 0 && rest[i].isNotEmpty()) tm.setTransform(tm.getInstance(ent[i]), rest[i]) }
        if (a.clip in 0 until an.animationCount) { val long = an.getAnimationDuration(a.clip).coerceAtLeast(0.001f); an.applyAnimation(a.clip, a.secs.mod(long)) }
        changed = HashSet(a.moved.keys)
        for ((n, v) in a.moved) { val i = g.parts.indexOf(n); if (i < 0 || rest[i].isEmpty()) continue; val t = tm.getInstance(ent[i]); val m = tm.getTransform(t, FloatArray(16)); val o = FloatArray(16)
            // position and own scale stay outside the turn, as in the other prototype
            val s = FloatArray(3) { c -> sqrt(m[c * 4] * m[c * 4] + m[c * 4 + 1] * m[c * 4 + 1] + m[c * 4 + 2] * m[c * 4 + 2]).coerceAtLeast(1e-9f) }; if (det(m) < 0) s[0] = -s[0]
            val r = FloatArray(16) { k -> if (k == 15) 1f else if (k > 11 || k % 4 == 3) 0f else m[k] / s[k / 4] }; Matrix.multiplyMM(o, 0, r, 0, turn(v[3], v[4], v[5]), 0); val big = max(v[6], 0.001f)
            for (c in 0 until 3) for (k in 0 until 3) o[c * 4 + k] *= s[c] * big; for (k in 0 until 3) o[12 + k] = m[12 + k] + v[k] * g.radius / 100; tm.setTransform(t, o) }
        an.updateBoneMatrices()
        for (i in ent.indices) if (ent[i] != 0 && rm.hasComponent(ent[i])) rm.setLayerMask(rm.getInstance(ent[i]), 0xff, if (g.hidden(i, a.off)) 0 else 1)
        for (c in g.colours) { val m = mats[c.name] ?: continue; val q = a.looks[c.name]; val rgb = q?.first
            if (rgb == null) m.setParameter("baseColorFactor", Colors.RgbaType.LINEAR, c.base[0], c.base[1], c.base[2], c.base[3]) else m.setParameter("baseColorFactor", Colors.RgbaType.LINEAR, linear(rgb shr 16 and 255), linear(rgb shr 8 and 255), linear(rgb and 255), c.base[3])
            runCatching { m.setParameter("metallicFactor", q?.second ?: c.metal); m.setParameter("roughnessFactor", q?.third ?: c.rough) } }

        val (yaw, pitch0, dist) = a.v; val pitch = pitch0.coerceIn(-89f, 89f); val fov = a.v[3].coerceIn(5f, 100f); val aspect = w / h.toFloat(); val far = g.radius * 0.86 / sin(Math.toRadians(fov / 2.0)) * max(dist, 0.05f) / min(aspect, 1f); val d = towards(yaw, pitch); val c = g.centre
        camera.setProjection(fov.toDouble(), aspect.toDouble(), max(far - g.radius * 3.0, far * 0.02), far + g.radius * 3.0, Camera.Fov.VERTICAL); camera.lookAt(c[0] + d[0] * far, c[1] + d[1] * far, c[2] + d[2] * far, c[0].toDouble(), c[1].toDouble(), c[2].toDouble(), 0.0, 1.0, 0.0)
        val l = towards(yaw + a.v[4], a.v[5]); val lm = e.lightManager; val li = lm.getInstance(sun); lm.setDirection(li, -l[0], -l[1], -l[2]); lm.setIntensity(li, 100_000f * a.v[6]); glow.intensity = 23_800f * a.v[7]
        val y = Math.toRadians(yaw.toDouble()); val cy = cos(y).toFloat(); val sy = sin(y).toFloat(); glow.setRotation(floatArrayOf(cy, 0f, -sy, 0f, 1f, 0f, sy, 0f, cy))
        synchronized(lock) { going.addLast(a.sig) }; renderer.beginFrame(chain!!, System.nanoTime()); renderer.render(view); renderer.endFrame(); if (Build.VERSION.SDK_INT < 33) e.flushAndWait() else e.flush()
    }

    /** Pictures come in the order they were asked for. */
    private fun arrived(r: ImageReader) {
        val i = runCatching { r.acquireNextImage() }.getOrNull() ?: return; val sig = synchronized(lock) { going.removeFirstOrNull() ?: 0 }; if (closed) { i.close(); return }
        if (Build.VERSION.SDK_INT >= 33) runCatching { i.fence.use { it.await(Duration.ofSeconds(2)) } }
        val b = i.hardwareBuffer!!.use { Bitmap.wrapHardwareBuffer(it, ColorSpace.get(ColorSpace.Named.SRGB)) }; Solid.drawn()
        synchronized(lock) { if (closed) { i.close(); return }; held.addLast(i); while (held.size > 2) held.removeFirst().close(); if (b != null) done = Done(sig, b); lock.notifyAll() }; later?.invoke()
    }

    fun close() { Solid.hand.post { if (closed) return@post; closed = true; val e = Solid.takeIf { chain != null }?.engine
        if (e != null) { scene.removeEntities(asset!!.entities); e.destroyView(view); e.destroyScene(scene); e.destroyRenderer(renderer); e.destroyIndirectLight(glow); e.destroyEntity(sun); e.destroyCameraComponent(eye); EntityManager.get().destroy(sun); EntityManager.get().destroy(eye); e.destroySwapChain(chain!!); Solid.loader.destroyAsset(asset!!); e.flushAndWait() }
        else asset?.let { Solid.loader.destroyAsset(it) }
        synchronized(lock) { held.forEach { it.close() }; held.clear(); reader?.close(); lock.notifyAll() } } }
    private fun det(m: FloatArray) = m[0] * (m[5] * m[10] - m[6] * m[9]) - m[4] * (m[1] * m[10] - m[2] * m[9]) + m[8] * (m[1] * m[6] - m[2] * m[5])
}
