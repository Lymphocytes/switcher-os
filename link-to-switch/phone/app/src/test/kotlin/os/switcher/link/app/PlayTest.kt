package os.switcher.link.app

import android.os.SystemClock
import android.view.MotionEvent
import android.view.View
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.annotation.Config
import kotlin.test.*

@RunWith(RobolectricTestRunner::class) @Config(sdk = [34], application = App::class)
class PlayTest {
    /** Fingers on a view, by number. */
    private class Hand(val v: View) {
        val f = sortedMapOf<Int, Pair<Float, Float>>(); var t0 = SystemClock.uptimeMillis(); var t = t0
        fun send(a: Int, i: Int = 0) { val p = f.keys.map { k -> MotionEvent.PointerProperties().apply { id = k; toolType = 1 } }.toTypedArray(); val c = f.values.map { q -> MotionEvent.PointerCoords().apply { x = q.first; y = q.second } }.toTypedArray()
            val e = MotionEvent.obtain(t0, t, a or (i shl 8), f.size, p, c, 0, 0, 1f, 1f, 0, 0, 0x1002, 0); v.dispatchTouchEvent(e); e.recycle() }
        fun down(id: Int, x: Float, y: Float) { t += 8; if (f.isEmpty()) t0 = t; f[id] = x to y; if (f.size == 1) send(0) else send(5, f.keys.indexOf(id)) }
        fun move(id: Int, x: Float, y: Float) { t += 8; f[id] = x to y; send(2) }
        fun up(id: Int) { t += 8; if (f.size == 1) send(1) else send(6, f.keys.indexOf(id)); f.remove(id) }
    }
    private lateinit var v: PadView; private lateinit var h: Hand
    @Before fun make() { Pad.clear(); v = PadView(RuntimeEnvironment.getApplication()); v.layout(0, 0, 2400, 1080); h = Hand(v) }
    // 2400 x 1080: u = 2.7; the places below are worked out from the layout by hand
    private val u = 2.7f; private val ax = 2400 - 118 * u; private val ay = 1080 - 218 * u; private val sx = 118 * u; private val sy = 1080 - 218 * u
    private fun bit(b: Int) = Pad.buttons shr b and 1 == 1

    @Test fun everyButton() {
        val m = 1200f; val places = mapOf(0 to (ax to ay + 62 * u), 1 to (ax + 62 * u to ay), 2 to (ax - 62 * u to ay), 3 to (ax to ay - 62 * u), 4 to (218 * u to 40 * u), 5 to (2400 - 218 * u to 40 * u), 6 to (m - 62 * u to 1080 - 200 * u), 7 to (m + 62 * u to 1080 - 200 * u), 14 to (m to 1080 - 200 * u), 8 to (60 * u to 1080 - 62 * u), 9 to (2400 - 60 * u to 1080 - 62 * u))
        for ((b, p) in places) { h.down(0, p.first, p.second); assertEquals(1 shl b, Pad.buttons, "button $b"); h.up(0); assertEquals(0, Pad.buttons) }
        h.down(0, 78 * u, 40 * u); assertEquals(255, Pad.lt); h.down(1, 2400 - 78 * u, 40 * u); assertEquals(255, Pad.rt); h.up(0); h.up(1); assertEquals(0, Pad.lt + Pad.rt)
    }
    @Test fun cross() {
        val x = 268 * u; val y = 1080 - 88 * u; val d = 50 * u
        for ((dx, dy, bits) in listOf(Triple(0, -1, listOf(10)), Triple(0, 1, listOf(11)), Triple(-1, 0, listOf(12)), Triple(1, 0, listOf(13)), Triple(1, -1, listOf(13, 10)), Triple(-1, 1, listOf(12, 11)))) { h.down(0, x + dx * d, y + dy * d); assertEquals(bits.sumOf { 1 shl it }, Pad.buttons); h.up(0); assertEquals(0, Pad.buttons) }
    }
    @Test fun stickAndButtonsTogether() {
        h.down(0, sx, sy); h.move(0, sx, sy - 200 * u); assertEquals(0, Pad.axes[0]); assertEquals(32767, Pad.axes[1])
        h.down(1, ax, ay + 62 * u); assertTrue(bit(0)); h.move(1, ax + 62 * u, ay); assertTrue(bit(1) && !bit(0), "sliding from A to B")
        h.down(2, 2400 - 268 * u, 1080 - 88 * u); h.move(2, 2400f, 1080 - 88 * u); assertEquals(32767, Pad.axes[2])
        assertEquals(32767, Pad.axes[1]); h.up(0); assertEquals(0, Pad.axes[1]); assertTrue(bit(1)); assertEquals(32767, Pad.axes[2]); h.up(1); h.up(2); assertEquals(0, Pad.buttons); assertEquals(0, Pad.axes[2])
    }
    @Test fun stickClick() { h.down(0, sx, sy); h.up(0); SystemClock.sleep(80); h.down(0, sx, sy); assertTrue(bit(8)); h.up(0); assertFalse(bit(8)) }
    @Test fun cancelLetsGo() { h.down(0, ax, ay + 62 * u); h.send(3); h.f.clear(); assertEquals(0, Pad.buttons) }

    @Test fun typing() {
        assertEquals(0 to "a", TypeBox.change("", "a")); assertEquals(3 to "the", TypeBox.change("teh", "the").let { it.first + 1 to "t" + it.second }); assertEquals(1 to "", TypeBox.change("hi", "h"))
        assertEquals(1 to "", TypeBox.change("a\uD83D\uDE00", "a")); assertEquals(1 to "\uD83D\uDE01", TypeBox.change("\uD83D\uDE00", "\uD83D\uDE01")); assertEquals(0 to "", TypeBox.change("x", "x"))
    }
    @Test fun ring() {
        val r = SoundRing(480 * 4, 480 * 14); val o = ShortArray(480); r.put(ShortArray(480)); assertFalse(r.take(o)); repeat(3) { r.put(ShortArray(480) { 5 }) }; assertTrue(r.take(o))
        repeat(40) { r.put(ShortArray(480) { 7 }) }; assertTrue(r.waiting <= 480 * 14); assertTrue(r.take(o)); assertEquals(7, o[0]); while (r.take(o)); assertEquals(0, r.waiting); r.put(ShortArray(480)); assertFalse(r.take(o))
    }
}
