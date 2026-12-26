package os.switcher.link.app

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.graphics.Path
import android.os.Build
import android.os.Bundle
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import os.switcher.link.core.*

/**
 * Taps, swipes and typing from the PC while it shows this phone's screen.
 * A finger that stays down is sent on in short pieces that join up, so dragging follows the mouse or stick live.
 */
class ControlService : AccessibilityService() {
    override fun onServiceConnected() { live = this; Phone.tellFacts() }
    override fun onUnbind(i: android.content.Intent?): Boolean { live = null; Phone.tellFacts(); return false }
    override fun onDestroy() { live = null; super.onDestroy() }
    override fun onAccessibilityEvent(e: AccessibilityEvent?) {}
    override fun onInterrupt() {}

    private var down = false; private var busy = false; private var x = 0f; private var y = 0f; private var tx = 0f; private var ty = 0f
    private var stroke: GestureDescription.StrokeDescription? = null; private var since = 0L

    fun act(m: Msg) = App.ui.post {
        // Only while the PC is really showing the screen: nothing can be pressed unseen.
        if (ScreenService.live == null) return@post
        when (m.str("t")) {
            "touch" -> touch(m.str("a"), m.dbl("x").toFloat(), m.dbl("y").toFloat())
            "nav" -> when (m.str("k")) {
                "back" -> performGlobalAction(GLOBAL_ACTION_BACK); "home" -> performGlobalAction(GLOBAL_ACTION_HOME); "recents" -> performGlobalAction(GLOBAL_ACTION_RECENTS)
                "shade" -> performGlobalAction(GLOBAL_ACTION_NOTIFICATIONS)
                "scroll" -> swipe(m.dbl("x").toFloat(), m.dbl("y").toFloat(), m.dbl("by").toFloat())
            }
            "type" -> type(m.str("text"), m.num("erase").toInt(), m.flag("enter"))
        }
    }

    private fun size() = ScreenService.realSize(this)

    private fun touch(a: String, fx: Float, fy: Float) {
        val s = size(); tx = (fx * s.x).coerceIn(0f, s.x - 1f); ty = (fy * s.y).coerceIn(0f, s.y - 1f)
        when (a) {
            "down" -> { release(); down = true; x = tx; y = ty; since = android.os.SystemClock.uptimeMillis(); step() }
            "move" -> if (down && !busy) step()
            "up" -> { down = false; if (!busy) step() }
        }
    }

    private fun step() {
        val last = stroke
        if (!down && last == null) return
        val p = Path().apply { moveTo(x, y); if (tx != x || ty != y) lineTo(tx, ty) }
        val ms = if (last == null && !down) 40L else if (tx != x || ty != y) 24L else 40L
        val next = try { last?.continueStroke(p, 0, ms, down) ?: GestureDescription.StrokeDescription(p, 0, ms, down) } catch (e: IllegalArgumentException) { release(); return }
        x = tx; y = ty; stroke = if (down) next else null; busy = true
        val ok = dispatchGesture(GestureDescription.Builder().addStroke(next).build(), object : GestureResultCallback() {
            override fun onCompleted(g: GestureDescription?) { busy = false; if (down || stroke != null) step() }
            override fun onCancelled(g: GestureDescription?) { busy = false; stroke = null; down = false }
        }, App.ui)
        if (!ok) { busy = false; stroke = null; down = false }
    }

    fun release() { down = false; stroke = null; busy = false }

    private fun swipe(fx: Float, fy: Float, by: Float) {
        val s = size(); val px = (fx * s.x).coerceIn(1f, s.x - 2f); val py = (fy * s.y).coerceIn(s.y * 0.1f, s.y * 0.9f); val to = (py + by * s.y).coerceIn(1f, s.y - 2f)
        if (kotlin.math.abs(to - py) < 2 || busy) return
        dispatchGesture(GestureDescription.Builder().addStroke(GestureDescription.StrokeDescription(Path().apply { moveTo(px, py); lineTo(px, to) }, 0, 120)).build(), null, null)
    }

    private fun type(text: String, erase: Int, enter: Boolean) {
        val n = findFocus(AccessibilityNodeInfo.FOCUS_INPUT)?.takeIf { it.isEditable } ?: run { Hub.send(msg("notype")); return }
        if (text.isNotEmpty() || erase > 0) {
            val was = if (n.isShowingHintText) "" else n.text?.toString().orEmpty()
            val a = n.textSelectionStart.let { if (it in 0..was.length) it else was.length }; val b = n.textSelectionEnd.let { if (it in a..was.length) it else a }
            val from = if (a == b) (a - erase).coerceAtLeast(0) else a
            val now = was.substring(0, from) + text + was.substring(b)
            n.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, Bundle().apply { putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, now) })
            n.performAction(AccessibilityNodeInfo.ACTION_SET_SELECTION, Bundle().apply { putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, from + text.length); putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, from + text.length) })
        }
        if (enter && Build.VERSION.SDK_INT >= 30) n.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.id)
    }

    companion object { @Volatile var live: ControlService? = null; private set }
}
