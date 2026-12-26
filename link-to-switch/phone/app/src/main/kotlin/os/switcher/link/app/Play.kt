package os.switcher.link.app

import android.Manifest
import android.annotation.SuppressLint
import android.content.Context
import android.content.pm.ActivityInfo
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.graphics.Rect
import android.graphics.RectF
import android.graphics.Typeface
import android.hardware.*
import android.os.*
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.res.ResourcesCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import kotlinx.coroutines.flow.MutableStateFlow
import os.switcher.link.core.*
import java.nio.ByteBuffer
import kotlin.math.*

// ---------------------------------------------------------------------- the menu

@Composable fun Play(a: MainActivity, s: LinkState) = Screen("Play", { a.page.value = Page.Home }) {
    val l = LocalLook.current; val on = s.phase == Phase.Linked; a.checked.intValue
    val hear by Sound.hear.collectAsState(); val mic by Sound.mic.collectAsState(); val outs by Sound.outputs.collectAsState(); var pick by remember { mutableStateOf(false) }
    if (!on) T("The PC isn't linked right now. These work again as soon as it is.", 16.sp, true, color = l.warn)
    Line('\uE7FC', Hue.Green, "Controller", "This phone as a controller. Games see an Xbox-style one", enabled = on) { a.page.value = Page.Pad }
    Line('\uE962', Hue.Blue, "Touchpad and keyboard", "Move the PC's pointer and type on it", enabled = on) { a.page.value = Page.Touch }
    Head("Sound")
    Line('\uE720', Hue.Pink, "Voice chat", if (!mic) "Talk with everyone who's linked, and through the PC" else "Your microphone is on", { Lever(mic) }, Role.Switch, on || mic) { if (mic) Sound.mic(false) else if (Hub.has(Manifest.permission.RECORD_AUDIO)) Sound.mic(true) else a.askMic() }
    if (mic) Meter()
    Line('\uE7F5', Hue.Violet, "Hear the PC here", "Game sound on this phone and its earphones", { Lever(hear) }, Role.Switch, on || hear) { Sound.hear(!hear) }
    if (outs.isNotEmpty()) {
        Line('\uE767', Hue.Teal, "The PC plays through", outs.firstOrNull { it.on }?.name ?: "Nothing picked", { Ic(if (pick) '\uE70E' else '\uE70D', 22.dp, l.mist) }) { pick = !pick }
        if (pick) outs.forEach { o -> Line(if (o.on) '\uE73E' else '\uE767', if (o.on) Hue.Green else Hue.Grey, o.name) { if (!o.on) Sound.output(o.id); pick = false } }
    }
    T("Use earphones while you talk. Otherwise the others hear their own voices come back.", 14.sp, color = l.mist)
}

@Composable private fun Meter() {
    val l = LocalLook.current; val v by Sound.level.collectAsState()
    Box(Modifier.fillMaxWidth().height(10.dp).background(l.tile, shape(5.dp))) { Box(Modifier.fillMaxWidth(sqrt(v).coerceIn(0f, 1f)).fillMaxHeight().background(l.go, shape(5.dp))) }
}

/** Fills the whole display while the controller or touchpad is open, and keeps it from going dark. */
@Composable private fun Whole(a: MainActivity, wide: Boolean) {
    val v = LocalView.current
    DisposableEffect(wide) {
        val c = WindowCompat.getInsetsController(a.window, v); val was = a.requestedOrientation
        a.window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); LinkService.live?.quick(true)
        if (wide) { a.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE; c.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE; c.hide(WindowInsetsCompat.Type.systemBars()) }
        onDispose { a.window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); LinkService.live?.quick(false); if (wide) { c.show(WindowInsetsCompat.Type.systemBars()); a.requestedOrientation = was } }
    }
}

// ---------------------------------------------------------------------- the controller

/** What this phone's controller presses right now, and the packets that say so. */
object Pad {
    /** null: asked the PC, no answer yet. "": it's there. Otherwise why not. */
    val state = MutableStateFlow<String?>(null)
    @Volatile var open = false; private set
    var buttons = 0; val axes = IntArray(4); var lt = 0; var rt = 0; private var seq = 0
    private val h = Handler(HandlerThread("pad").apply { start() }.looper)
    private val beat = object : Runnable { override fun run() { if (open) { send(); h.postDelayed(this, 80) } } }
    private val shaker: Vibrator by lazy { if (Build.VERSION.SDK_INT >= 31) App.me.getSystemService(VibratorManager::class.java).defaultVibrator else @Suppress("DEPRECATION") App.me.getSystemService(Vibrator::class.java) }

    fun open() { if (!open) { open = true; clear(); h.post(beat) }; back() }
    fun back() { if (open) { state.value = null; Hub.send(msg("pad", "on" to true)) } }
    fun close() { if (!open) return; clear(); send(); open = false; Hub.send(msg("pad", "on" to false)); runCatching { shaker.cancel() } }
    fun answer(on: Boolean, why: String) { if (open) state.value = if (on) "" else why.ifEmpty { "The PC couldn't add a controller" } }
    fun clear() { buttons = 0; axes.fill(0); lt = 0; rt = 0 }
    @Synchronized fun send() {
        val b = ByteBuffer.allocate(17).put(Fast.PAD.toByte()).putInt(++seq).putShort(buttons.toShort()); for (v in axes) b.putShort(v.toShort())
        Hub.fast(b.put(lt.toByte()).put(rt.toByte()).array())
    }
    fun rumble(low: Int, high: Int) {
        if (!open || !Store.on("rumble")) return
        val v = max(low, high * 2 / 3).coerceIn(0, 255); runCatching { if (v < 8) shaker.cancel() else shaker.vibrate(if (shaker.hasAmplitudeControl()) VibrationEffect.createOneShot(1500, v) else VibrationEffect.createOneShot((v * 2L).coerceIn(30, 400), VibrationEffect.DEFAULT_AMPLITUDE)) }
    }
    fun tick() { runCatching { if (Build.VERSION.SDK_INT >= 29) shaker.vibrate(VibrationEffect.createPredefined(VibrationEffect.EFFECT_TICK)) } }
}

@Composable fun PadScreen(a: MainActivity, s: LinkState) {
    Whole(a, true); val l = LocalLook.current; val st by Pad.state.collectAsState(); var sure by remember { mutableLongStateOf(0L) }; val tilt = remember { mutableStateOf(Store.on("tilt", false)) }
    // The edge swipe that means "back" is easy to do by accident in a game, so it takes two.
    BackHandler { val now = SystemClock.uptimeMillis(); if (now - sure < 2500) a.page.value = Page.Play else { sure = now; App.toast("Once more to close the controller") } }
    LaunchedEffect(s.phase) { if (s.phase == Phase.Linked) Pad.open() }
    DisposableEffect(Unit) { onDispose { Pad.close() } }
    val gyro = remember { Tilt() }; DisposableEffect(tilt.value) { if (tilt.value) gyro.start(); onDispose { gyro.stop() } }
    Box(Modifier.fillMaxSize().background(l.ink)) {
        AndroidView({ c -> PadView(c) }, Modifier.fillMaxSize().semantics { contentDescription = "Controller. Sticks, buttons and triggers as on an Xbox-style controller" }, update = { it.dress(l) })
        Column(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.displayCutout).padding(top = 8.dp), Arrangement.spacedBy(10.dp), Alignment.CenterHorizontally) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Small('\uE711', "Close the controller", false) { a.page.value = Page.Play }
                Small('\uE7C2', "Tilt the phone to aim", tilt.value) { tilt.value = !tilt.value; Store.set("tilt", tilt.value); App.toast(if (tilt.value) "Tilt to aim is on: it moves the mouse" else "Tilt to aim is off") }
                val mic by Sound.mic.collectAsState(); Small('\uE720', "Microphone", mic) { if (mic) Sound.mic(false) else if (Hub.has(Manifest.permission.RECORD_AUDIO)) Sound.mic(true) else a.askMic() }
            }
            val say = if (s.phase != Phase.Linked) "Looking for the PC" else st ?: "Plugging in"
            if (say.isNotEmpty()) T(say, 15.sp, true, align = androidx.compose.ui.text.style.TextAlign.Center, modifier = Modifier.widthIn(max = 250.dp).background(l.panel, shape(14.dp)).padding(14.dp, 9.dp))
        }
    }
}
@Composable private fun Small(g: Char, what: String, on: Boolean, run: () -> Unit) = Press(run, Modifier.size(48.dp).semantics { contentDescription = what + if (on) ", on" else "" }, base = if (on) LocalLook.current.goDeep else LocalLook.current.tile.copy(alpha = .7f), corner = 24.dp) { Ic(g, 22.dp, modifier = Modifier.align(Alignment.Center)) }

/** The controller itself. Every finger holds what it landed on until it lifts; sliding over the buttons presses the next one. */
@SuppressLint("ViewConstructor")
class PadView(c: Context) : View(c) {
    private class Key(val bit: Int, val text: String, val color: Long, var x: Float = 0f, var y: Float = 0f, var r: Float = 0f, var wide: Float = 0f)
    private class Stick(val axis: Int, val click: Int, var x: Float = 0f, var y: Float = 0f, var r: Float = 0f, var id: Int = -1, var dx: Float = 0f, var dy: Float = 0f, var pressed: Boolean = false, var up: Long = 0, var moved: Boolean = false)
    private val a = Key(0, "A", 0xff2ddc70); private val b = Key(1, "B", 0xffff6a5a); private val x = Key(2, "X", 0xff5aa2ff); private val y = Key(3, "Y", 0xffffb83d)
    private val lb = Key(4, "LB", 0); private val rb = Key(5, "RB", 0); private val view = Key(6, "\uE7C4", 0); private val menu = Key(7, "\uE700", 0); private val guide = Key(14, "\uE80F", 0); private val lt = Key(16, "LT", 0); private val rt = Key(17, "RT", 0); private val l3 = Key(8, "L3", 0); private val r3 = Key(9, "R3", 0)
    private val keys = listOf(a, b, x, y, lb, rb, view, menu, guide, lt, rt, l3, r3); private val left = Stick(0, 8); private val right = Stick(2, 9)
    private var px = 0f; private var py = 0f; private var pr = 0f; private var u = 1f
    private val holds = HashMap<Int, Int>() // finger: the bits it holds; -1 a stick, -2 the d-pad
    private val dpad = HashSet<Int>()
    private val p = Paint(Paint.ANTI_ALIAS_FLAG).apply { textAlign = Paint.Align.CENTER }; private var look: Look? = null; private var icons: Typeface? = null; private var words: Typeface? = null; private val path = Path()

    fun dress(l: Look) { if (look !== l) { look = l; icons = ResourcesCompat.getFont(context, R.font.icons_fill); words = ResourcesCompat.getFont(context, R.font.f_main_b); invalidate() } }
    override fun onSizeChanged(w: Int, h: Int, ow: Int, oh: Int) = place()
    override fun onApplyWindowInsets(i: android.view.WindowInsets): android.view.WindowInsets { post { place() }; return super.onApplyWindowInsets(i) }
    private fun place() {
        if (width == 0 || height == 0) return
        val cut = ViewCompat.getRootWindowInsets(this)?.getInsets(WindowInsetsCompat.Type.displayCutout()); val x0 = (cut?.left ?: 0).toFloat(); val x1 = width - (cut?.right ?: 0).toFloat(); val w = x1 - x0; val h = height.toFloat()
        u = min(h / 400f, w / 780f); fun k(k: Key, cx: Float, cy: Float, r: Float, wide: Float = 0f) { k.x = cx; k.y = cy; k.r = r * u; k.wide = wide * u }
        k(lt, x0 + 78 * u, 40 * u, 27f, 40f); k(lb, x0 + 218 * u, 40 * u, 27f, 40f); k(rt, x1 - 78 * u, 40 * u, 27f, 40f); k(rb, x1 - 218 * u, 40 * u, 27f, 40f)
        left.x = x0 + 118 * u; left.y = h - 218 * u; left.r = 74 * u; px = x0 + 268 * u; py = h - 88 * u; pr = 74 * u
        val ax = x1 - 118 * u; val ay = h - 218 * u; k(a, ax, ay + 62 * u, 34f); k(b, ax + 62 * u, ay, 34f); k(x, ax - 62 * u, ay, 34f); k(y, ax, ay - 62 * u, 34f)
        right.x = x1 - 268 * u; right.y = h - 88 * u; right.r = 68 * u; val m = (x0 + x1) / 2
        k(view, m - 62 * u, h - 200 * u, 23f); k(guide, m, h - 200 * u, 27f); k(menu, m + 62 * u, h - 200 * u, 23f); k(l3, x0 + 60 * u, h - 62 * u, 25f); k(r3, x1 - 60 * u, h - 62 * u, 25f)
        systemGestureExclusionRects = listOf(Rect(0, height / 3, (60 * u).toInt(), height), Rect(width - (60 * u).toInt(), height / 3, width, height)); invalidate()
    }

    private fun at(fx: Float, fy: Float): Key? = keys.minByOrNull { away(it, fx, fy) }?.takeIf { away(it, fx, fy) < 16 * u }
    private fun away(k: Key, fx: Float, fy: Float) = hypot((abs(fx - k.x) - k.wide).coerceAtLeast(0f), fy - k.y) - k.r
    private fun down(id: Int, fx: Float, fy: Float) {
        val k = at(fx, fy); val now = SystemClock.uptimeMillis()
        val s = listOf(left, right).filter { it.id < 0 }.minByOrNull { hypot(fx - it.x, fy - it.y) }?.takeIf { hypot(fx - it.x, fy - it.y) < it.r * 1.35f }
        when {
            k != null && (s == null || away(k, fx, fy) < 0) -> { holds[id] = 1 shl k.bit; Pad.tick() }
            hypot(fx - px, fy - py) < pr * 1.25f -> { holds[id] = -2; dpad += id; cross(id, fx, fy) }
            s != null -> { s.id = id; holds[id] = -1; s.moved = false; if (now - s.up < 280) { s.pressed = true; Pad.tick() }; stick(s, fx, fy) } // twice quickly: the stick's own click
        }
    }
    private var crossBits = 0
    private fun cross(id: Int, fx: Float, fy: Float) {
        val dx = fx - px; val dy = fy - py; var bits = 0
        if (hypot(dx, dy) > pr * .22f) { val t = atan2(-dy, dx) * 8 / (2 * PI).toFloat(); val k = ((t.roundToInt() % 8) + 8) % 8; if (k == 0 || k == 1 || k == 7) bits = bits or (1 shl 13); if (k in 1..3) bits = bits or (1 shl 10); if (k in 3..5) bits = bits or (1 shl 12); if (k in 5..7) bits = bits or (1 shl 11) }
        if (bits != crossBits) { crossBits = bits; if (bits != 0) Pad.tick() }
    }
    private fun stick(s: Stick, fx: Float, fy: Float) { val dx = (fx - s.x) / s.r; val dy = (fy - s.y) / s.r; val d = hypot(dx, dy); val f = if (d > 1) 1 / d else 1f; s.dx = dx * f; s.dy = dy * f; if (d > .35f) s.moved = true }
    private fun up(id: Int) {
        val h = holds.remove(id) ?: return
        if (h == -2) { dpad -= id; crossBits = 0 } else if (h == -1) for (s in listOf(left, right)) if (s.id == id) { s.id = -1; s.dx = 0f; s.dy = 0f; s.up = if (s.moved || s.pressed) 0 else SystemClock.uptimeMillis(); s.pressed = false }
    }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        val i = e.actionIndex
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> { requestUnbufferedDispatch(e); letAll(); down(e.getPointerId(i), e.getX(i), e.getY(i)) }
            MotionEvent.ACTION_POINTER_DOWN -> down(e.getPointerId(i), e.getX(i), e.getY(i))
            MotionEvent.ACTION_MOVE -> for (n in 0 until e.pointerCount) {
                val id = e.getPointerId(n); val h = holds[id] ?: continue
                if (h == -2) cross(id, e.getX(n), e.getY(n)) else if (h == -1) (if (left.id == id) left else right).let { stick(it, e.getX(n), e.getY(n)) }
                else { val k = at(e.getX(n), e.getY(n)); val face = 1 or 2 or 4 or 8; if (k != null && 1 shl k.bit != h && h and face != 0 && 1 shl k.bit and face != 0) { holds[id] = 1 shl k.bit; Pad.tick() } }
            }
            MotionEvent.ACTION_POINTER_UP -> up(e.getPointerId(i))
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> letAll()
        }
        say(); invalidate(); return true
    }
    private fun letAll() { holds.keys.toList().forEach(::up); crossBits = 0 }
    private fun say() {
        var v = 0; for (h in holds.values) if (h > 0) v = v or h
        if (left.pressed) v = v or (1 shl 8); if (right.pressed) v = v or (1 shl 9); v = v or crossBits
        fun n(f: Float): Int { val m = abs(f); return if (m < .08f) 0 else (sign(f) * 32767 * ((m - .08f) / .92f).coerceIn(0f, 1f)).toInt() }
        Pad.axes[0] = n(left.dx); Pad.axes[1] = n(-left.dy); Pad.axes[2] = n(right.dx); Pad.axes[3] = n(-right.dy); Pad.lt = if (v shr 16 and 1 != 0) 255 else 0; Pad.rt = if (v shr 17 and 1 != 0) 255 else 0; Pad.buttons = v and 0x7fff; Pad.send()
    }
    override fun onDetachedFromWindow() { letAll(); super.onDetachedFromWindow() }

    override fun onDraw(g: Canvas) {
        val l = look ?: return; val tile = l.tile.toArgb(); val held = holds.values.filter { it > 0 }.fold(0) { x, v -> x or v } or (if (left.pressed) 1 shl 8 else 0) or (if (right.pressed) 1 shl 9 else 0)
        fun word(t: String, x: Float, y: Float, size: Float, color: Int, icon: Boolean) { p.typeface = if (icon) icons else words; p.textSize = size; p.color = color; g.drawText(t, x, y - (p.ascent() + p.descent()) / 2, p) }
        for (k in keys) {
            val on = held shr k.bit and 1 != 0; val c = if (k.color != 0L) k.color.toInt() else l.go.toArgb(); p.color = if (on) c else tile
            g.drawRoundRect(RectF(k.x - k.wide - k.r, k.y - k.r, k.x + k.wide + k.r, k.y + k.r), k.r, k.r, p)
            val icon = k.text[0] >= '\uE000'; word(k.text, k.x, k.y, if (icon) k.r else k.r * if (k.color != 0L) 1f else .72f, if (on) l.ink.toArgb() else if (k.color != 0L) c else l.text.toArgb(), icon)
        }
        for (s in listOf(left, right)) { p.color = l.panel.toArgb(); g.drawCircle(s.x, s.y, s.r, p); p.color = if (s.pressed) l.go.toArgb() else if (s.id >= 0) l.plate.toArgb() else tile; g.drawCircle(s.x + s.dx * s.r * .55f, s.y + s.dy * s.r * .55f, s.r * .58f, p) }
        p.color = l.panel.toArgb(); g.drawCircle(px, py, pr, p); val w = pr * .27f; p.color = tile; g.drawRoundRect(RectF(px - w, py - pr * .86f, px + w, py + pr * .86f), 8 * u, 8 * u, p); g.drawRoundRect(RectF(px - pr * .86f, py - w, px + pr * .86f, py + w), 8 * u, 8 * u, p)
        for ((bit, dx, dy) in listOf(Triple(10, 0, -1), Triple(11, 0, 1), Triple(12, -1, 0), Triple(13, 1, 0))) {
            val on = crossBits shr bit and 1 != 0; if (on) { p.color = l.go.toArgb(); g.drawCircle(px + dx * pr * .57f, py + dy * pr * .57f, w * .95f, p) }
            p.color = if (on) l.ink.toArgb() else l.mist.toArgb(); val cx = px + dx * pr * .6f; val cy = py + dy * pr * .6f; val t = 8 * u
            path.reset(); path.moveTo(cx + dx * t, cy + dy * t); path.lineTo(cx - dx * t * .6f + dy * t, cy - dy * t * .6f + dx * t); path.lineTo(cx - dx * t * .6f - dy * t, cy - dy * t * .6f - dx * t); path.close(); g.drawPath(path, p)
        }
    }
}

/** Turning the phone moves the mouse, for aiming. */
class Tilt : SensorEventListener {
    private val m = App.me.getSystemService(SensorManager::class.java); private var last = 0L
    fun start() { last = 0; val s = m.getDefaultSensor(Sensor.TYPE_GYROSCOPE); if (s == null) App.toast("This phone has no sensor for that") else { Mouse.open(); m.registerListener(this, s, SensorManager.SENSOR_DELAY_GAME) } }
    fun stop() { m.unregisterListener(this) }
    override fun onAccuracyChanged(s: Sensor?, a: Int) {}
    override fun onSensorChanged(e: SensorEvent) {
        val dt = if (last == 0L) 0f else ((e.timestamp - last) / 1e9f).coerceAtMost(.05f); last = e.timestamp
        // The phone lies on its side in the hands; which side decides the signs.
        val turned = App.me.getSystemService(android.hardware.display.DisplayManager::class.java).getDisplay(android.view.Display.DEFAULT_DISPLAY).rotation == android.view.Surface.ROTATION_270
        val f = if (turned) -1f else 1f; val yaw = -e.values[0] * f; val pitch = e.values[1] * f
        fun soft(v: Float) = if (abs(v) < .015f) 0f else v
        Mouse.move(soft(yaw) * dt * 900f, soft(pitch) * dt * 900f); Mouse.send()
    }
}

// ---------------------------------------------------------------------- the touchpad

/** The pointer as running totals, so a packet that gets lost leaves no gap. */
object Mouse {
    /** Windows is dropping what we send, because of the program in front. */
    val guarded = MutableStateFlow(false)
    private var run = 0; private var seq = 0; private var x = 0.0; private var y = 0.0; private var sx = 0.0; private var sy = 0.0; var buttons = 0; private set
    private val beat = object : Runnable { override fun run() { if (buttons != 0) { send(); App.ui.postDelayed(this, 120) } } }
    fun open() { if (run == 0) run = kotlin.random.Random.nextInt(1, Int.MAX_VALUE); send() }
    fun move(dx: Float, dy: Float) { x += dx; y += dy }
    fun scroll(dx: Float, dy: Float) { sx += dx; sy += dy }
    fun hold(i: Int, down: Boolean) {
        val was = buttons; buttons = if (down) buttons or (1 shl i) else buttons and (1 shl i).inv(); if (was == buttons) return
        send(); App.ui.postDelayed(::send, 12); App.ui.removeCallbacks(beat); if (buttons != 0) App.ui.postDelayed(beat, 120)
    }
    fun click(i: Int) { hold(i, true); App.ui.postDelayed({ hold(i, false) }, 35) }
    @Synchronized fun send() { Hub.fast(ByteBuffer.allocate(26).put(Fast.TOUCH.toByte()).putInt(++seq).putInt(run).putInt(x.toInt()).putInt(y.toInt()).putInt(sx.toInt()).putInt(sy.toInt()).put(buttons.toByte()).array()) }
}

/** Fingers on the touchpad: one moves, two scroll, a tap clicks, two fingers right-click, tap and then hold drags. */
@SuppressLint("ViewConstructor")
class TouchView(c: Context) : View(c) {
    private var lx = 0f; private var ly = 0f; private var fingers = 0; private var most = 0; private var far = 0f; private var t0 = 0L; private var tapped = 0L; private var drag = false; private val d = resources.displayMetrics.density
    private fun mid(e: MotionEvent, skip: Int = -1): Pair<Float, Float> { var x = 0f; var y = 0f; var n = 0; for (i in 0 until e.pointerCount) if (i != skip) { x += e.getX(i); y += e.getY(i); n++ }; return x / max(n, 1) to y / max(n, 1) }
    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        val now = e.eventTime
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> { requestUnbufferedDispatch(e); Mouse.open(); fingers = 1; most = 1; far = 0f; t0 = now; lx = e.x; ly = e.y; if (now - tapped < 260) { drag = true; App.ui.removeCallbacks(late); Mouse.hold(0, true) } }
            MotionEvent.ACTION_POINTER_DOWN -> { fingers = e.pointerCount; most = max(most, fingers); mid(e).let { lx = it.first; ly = it.second } }
            MotionEvent.ACTION_POINTER_UP -> { fingers = e.pointerCount - 1; mid(e, e.actionIndex).let { lx = it.first; ly = it.second } }
            MotionEvent.ACTION_MOVE -> {
                val (x, y) = mid(e); val dx = (x - lx) / d; val dy = (y - ly) / d; lx = x; ly = y; far += hypot(dx, dy); if (far < 5f && most == 1 && !drag || fingers < most) return true
                if (fingers >= 2) Mouse.scroll(-dx * 3.2f, dy * 3.2f) else { val v = hypot(dx, dy); val k = 1.3f + (v / 9f).coerceAtMost(2.6f); Mouse.move(dx * k, dy * k) }; Mouse.send()
            }
            MotionEvent.ACTION_UP -> {
                val tap = now - t0 < 230 && far < 9f
                if (drag) { drag = false; Mouse.hold(0, false); if (tap) { Mouse.click(0) }; tapped = 0 }
                else if (tap && most == 1) { tapped = now; App.ui.postDelayed(late, 180) } else if (tap && most == 2) { Mouse.click(1) } else if (tap && most == 3) Mouse.click(2)
            }
            MotionEvent.ACTION_CANCEL -> { if (drag) { drag = false; Mouse.hold(0, false) } }
        }
        return true
    }
    /** A single tap clicks a moment later, once it's clear it isn't the start of a drag. */
    private val late = Runnable { tapped = 0; Mouse.click(0) }
    override fun onDetachedFromWindow() { if (drag) Mouse.hold(0, false); super.onDetachedFromWindow() }
}

@Composable fun TouchScreen(a: MainActivity, s: LinkState) {
    Whole(a, false); val l = LocalLook.current; val held = remember { mutableStateListOf<String>() }; var box by remember { mutableStateOf<TypeBox?>(null) }
    fun keys(key: String = "", text: String = "", erase: Int = 0) { Hub.send(msg("keys", "key" to key, "text" to text, "erase" to erase, "with" to held.toList())); if (key.isNotEmpty() || text.isNotEmpty()) held.clear() }
    Column(Modifier.fillMaxSize().safeDrawingPadding().imePadding().padding(12.dp), Arrangement.spacedBy(8.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) { Box(Modifier.weight(1f)) { Top("Touchpad") { a.page.value = Page.Play } }; if (s.phase != Phase.Linked) T("Looking for the PC", 15.sp, true, color = l.warn) }
        Box(Modifier.fillMaxWidth().weight(1f).background(l.panel, shape(22.dp)).border(2.dp, l.tile, shape(22.dp))) {
            T("One finger moves, a tap clicks\nTwo fingers scroll, or tap to right-click\nTap, then hold to drag", 15.sp, color = l.mist, align = androidx.compose.ui.text.style.TextAlign.Center, modifier = Modifier.align(Alignment.Center))
            AndroidView({ c -> TouchView(c) }, Modifier.fillMaxSize().semantics { contentDescription = "Touchpad" })
        }
        val guarded by Mouse.guarded.collectAsState()
        if (guarded) T("Windows ignores the phone while a program that runs as administrator is in front. On the PC, open Link to Switch, go to Play and turn on \"Touchpad and keyboard work everywhere\".", 15.sp, color = l.warn, lines = 6)
        Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp)) { Hold(0, "Left", Modifier.weight(2f)); Hold(2, "Middle", Modifier.weight(1f)); Hold(1, "Right", Modifier.weight(2f)) }
        AndroidView({ c -> TypeBox(c).also { b -> box = b } }, Modifier.fillMaxWidth().height(52.dp).background(l.tile, shape(14.dp)), update = { it.dress(l); it.out = ::keys })
        Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(6.dp)) {
            for (m in listOf("ctrl", "alt", "shift", "win")) Cap(m.replaceFirstChar(Char::uppercase), m in held) { if (m in held) held -= m else held += m }
            for ((t, k) in listOf("Esc" to "esc", "Tab" to "tab", "←" to "left", "↑" to "up", "↓" to "down", "→" to "right", "Enter" to "enter", "⌫" to "back", "Del" to "del", "Home" to "home", "End" to "end", "Page ↑" to "pgup", "Page ↓" to "pgdn", "Vol −" to "voldown", "Vol +" to "volup", "Mute" to "mute", "Play" to "play")) Cap(t, false) { keys(k) }
            for (i in 1..12) Cap("F$i", false) { keys("f$i") }
        }
    }
}
@Composable private fun Cap(t: String, on: Boolean, run: () -> Unit) = Press(run, Modifier.heightIn(min = 48.dp).widthIn(min = 52.dp), base = if (on) LocalLook.current.goDeep else LocalLook.current.tile, corner = 12.dp) { T(t, 15.sp, true, modifier = Modifier.align(Alignment.Center).padding(horizontal = 12.dp), lines = 1) }

/** A mouse button that stays down for as long as the finger does. */
@Composable private fun Hold(i: Int, t: String, m: Modifier) {
    val l = LocalLook.current; val src = remember { androidx.compose.foundation.interaction.MutableInteractionSource() }; val down by src.collectIsPressedAsStateNow()
    LaunchedEffect(down) { if (down) Mouse.open(); Mouse.hold(i, down) }; DisposableEffect(Unit) { onDispose { Mouse.hold(i, false) } }
    Box(m.height(56.dp).background(if (down) l.plate else l.tile, shape(16.dp)).clickable(src, null) {}, Alignment.Center) { T(t, 15.sp, true) }
}
@Composable private fun androidx.compose.foundation.interaction.InteractionSource.collectIsPressedAsStateNow(): State<Boolean> {
    val p = remember { mutableStateOf(false) }
    LaunchedEffect(this) { interactions.collect { when (it) { is androidx.compose.foundation.interaction.PressInteraction.Press -> p.value = true; is androidx.compose.foundation.interaction.PressInteraction.Release, is androidx.compose.foundation.interaction.PressInteraction.Cancel -> p.value = false } } }
    return p
}

/** A text box whose typing appears on the PC as it happens. Swiping, suggestions and dictation work because it's the phone's own keyboard. */
@SuppressLint("AppCompatCustomView")
class TypeBox(c: Context) : EditText(c) {
    var out: (String, String, Int) -> Unit = { _, _, _ -> }; private var was = ""; private var mine = false
    init {
        background = null; hint = "Type on the PC"; isSingleLine = true; setPadding((16 * resources.displayMetrics.density).toInt(), 0, 16, 0); textSize = 17f; inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_AUTO_CORRECT
        imeOptions = EditorInfo.IME_ACTION_SEND or EditorInfo.IME_FLAG_NO_EXTRACT_UI or EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
        addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {} override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun afterTextChanged(e: Editable) { if (mine) return; val now = e.toString(); val (erase, add) = change(was, now); was = now; if (erase > 0 || add.isNotEmpty()) out("", add, erase) }
        })
        setOnEditorActionListener { _, id, e -> if (id == EditorInfo.IME_ACTION_SEND || e?.action == KeyEvent.ACTION_DOWN) { out("enter", "", 0); empty() }; true }
        setOnKeyListener { _, k, e -> if (k == KeyEvent.KEYCODE_DEL && text.isEmpty()) { if (e.action == KeyEvent.ACTION_DOWN) out("back", "", 0); true } else false }
    }
    private fun empty() { mine = true; text.clear(); was = ""; mine = false }
    fun dress(l: Look) { setTextColor(l.text.toArgb()); setHintTextColor(l.mist.toArgb()); typeface = ResourcesCompat.getFont(context, R.font.f_main_r) }
    companion object {
        /** What to rub out and what to type to get from one text to the other, counted in whole characters. */
        fun change(a: String, b: String): Pair<Int, String> {
            var n = 0; while (n < a.length && n < b.length && a[n] == b[n]) n++
            if (n > 0 && a[n - 1].isHighSurrogate()) n--
            return a.codePointCount(n, a.length) to b.substring(n)
        }
    }
}
