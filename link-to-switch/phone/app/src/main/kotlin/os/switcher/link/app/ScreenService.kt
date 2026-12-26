package os.switcher.link.app

import android.app.*
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.Point
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.*
import android.media.projection.*
import android.os.*
import android.view.Display
import android.view.Surface
import android.view.WindowManager
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import os.switcher.link.core.*
import java.nio.ByteBuffer
import java.util.concurrent.LinkedBlockingQueue

/** Asks, with Android's own question, whether the PC may show this screen. Every time: Android allows no other way. */
class ScreenActivity : Activity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        if (Build.VERSION.SDK_INT >= 27) { setShowWhenLocked(false); setTurnScreenOn(true) }
        if (b != null || waiting == null) { if (waiting == null) finish(); return }
        val pm = getSystemService(MediaProjectionManager::class.java)
        val i = if (Build.VERSION.SDK_INT >= 34) pm.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay()) else pm.createScreenCaptureIntent()
        @Suppress("DEPRECATION") startActivityForResult(i, 1)
    }
    @Deprecated("") override fun onActivityResult(q: Int, result: Int, data: Intent?) {
        val m = waiting; waiting = null
        if (m != null) {
            if (result == RESULT_OK && data != null) ContextCompat.startForegroundService(this, Intent(this, ScreenService::class.java).putExtra("ok", data).putExtra("job", m.str("job")).putExtra("size", m.num("size", 1600).toInt()).putExtra("fps", m.num("fps", 60).toInt()).putExtra("rate", m.num("rate", 12_000_000).toInt()))
            else Hub.send(msg("nojob", "job" to m.str("job"), "why" to "The phone said no"))
        }
        finish()
    }
    companion object {
        @Volatile private var waiting: Msg? = null
        fun ask(link: Link, m: Msg) {
            ScreenService.live?.end()
            waiting?.let { link.send(msg("nojob", "job" to it.str("job"), "why" to "Asked again")) }
            waiting = m
            Phone.show(Intent(App.me, ScreenActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION), "Show this screen on ${link.pc.name}?", "Tap to answer", 5)
            link.send(msg("screenasked", "tap" to (ControlService.live == null && !MainActivity.visible)))
        }
    }
}

/** Films the screen and sends it to the PC as video while the PC shows it. */
class ScreenService : Service() {
    private var projection: MediaProjection? = null; private var display: VirtualDisplay? = null
    private var codec: MediaCodec? = null; private var surface: Surface? = null; private var wire: Wire? = null
    private val h = HandlerThread("screen").apply { start() }.let { Handler(it.looper) }
    private val out = LinkedBlockingQueue<Pair<Int, ByteArray>>(90)
    @Volatile private var ended = false; @Volatile private var skip = false
    private var max = 1600; private var fps = 60; private var rate = 12_000_000; private var now = Point()
    private val turned = object : DisplayManager.DisplayListener {
        override fun onDisplayAdded(i: Int) {}; override fun onDisplayRemoved(i: Int) {}
        override fun onDisplayChanged(i: Int) { if (i == Display.DEFAULT_DISPLAY && !ended && realSize(this@ScreenService) != now) runCatching { film() }.onFailure { end() } }
    }

    override fun onBind(i: Intent?) = null

    override fun onStartCommand(i: Intent?, f: Int, id: Int): Int {
        val stop = PendingIntent.getBroadcast(this, 6, Intent(this, ButtonReceiver::class.java).setAction("screen off"), PendingIntent.FLAG_IMMUTABLE)
        ServiceCompat.startForeground(this, 2, NotificationCompat.Builder(this, App.LINK).setSmallIcon(R.drawable.ic_note).setOngoing(true).setContentTitle("Your PC is showing this screen").addAction(0, "Stop", stop).build(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION)
        @Suppress("DEPRECATION") val ok = i?.getParcelableExtra<Intent>("ok"); val link = Hub.link
        if (ok == null || link == null) { end(); return START_NOT_STICKY }
        max = i.getIntExtra("size", max).coerceIn(480, 2560); fps = i.getIntExtra("fps", fps).coerceIn(10, 120); rate = i.getIntExtra("rate", rate).coerceIn(500_000, 40_000_000)
        live = this; LinkService.live?.quick(true)
        h.post { try { begin(ok, link, i.getStringExtra("job")!!) } catch (e: Exception) { link.send(msg("nojob", "job" to i.getStringExtra("job"), "why" to "The phone couldn't film its screen")); end() } }
        return START_NOT_STICKY
    }

    private fun begin(ok: Intent, link: Link, job: String) {
        val p = getSystemService(MediaProjectionManager::class.java).getMediaProjection(Activity.RESULT_OK, ok) ?: throw Exception("not allowed"); projection = p
        p.registerCallback(object : MediaProjection.Callback() { override fun onStop() = end() }, h)
        val w = link.job(job); wire = w
        Thread({
            try { while (!ended) { val m = out.take(); if (m.first < 0) break; w.write(m.first, m.second) } } catch (e: Exception) { } finally { end() }
        }, "screen out").start()
        Thread({ // the PC says when it lost the picture, and hangs up when it's done
            try { while (!ended) if (w.readMsg().str("t") == "key") again() } catch (e: Exception) { } finally { end() }
        }, "screen in").start()
        film()
        getSystemService(DisplayManager::class.java).registerDisplayListener(turned, h)
    }

    private fun again() { runCatching { codec?.setParameters(Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0) }) } }

    /** Starts filming at the screen's size now, and again when the phone is turned. */
    private fun film() {
        now = realSize(this)
        val k = minOf(1f, max.toFloat() / maxOf(now.x, now.y)); val w = (now.x * k).toInt() / 16 * 16; val hh = (now.y * k).toInt() / 16 * 16
        val old = codec; codec = null
        val c = MediaCodec.createEncoderByType("video/avc")
        fun format(extra: Boolean) = MediaFormat.createVideoFormat("video/avc", w, hh).apply {
            setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface); setInteger(MediaFormat.KEY_BIT_RATE, rate); setInteger(MediaFormat.KEY_FRAME_RATE, fps)
            setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 10); setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 100_000)
            if (extra) { setInteger(MediaFormat.KEY_PRIORITY, 0); setInteger(MediaFormat.KEY_LATENCY, 1); setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0); setInteger(MediaFormat.KEY_PROFILE, MediaCodecInfo.CodecProfileLevel.AVCProfileBaseline); setInteger(MediaFormat.KEY_LEVEL, MediaCodecInfo.CodecProfileLevel.AVCLevel42)
                setInteger(MediaFormat.KEY_COLOR_STANDARD, MediaFormat.COLOR_STANDARD_BT709); setInteger(MediaFormat.KEY_COLOR_RANGE, MediaFormat.COLOR_RANGE_LIMITED); setInteger(MediaFormat.KEY_COLOR_TRANSFER, MediaFormat.COLOR_TRANSFER_SDR_VIDEO) }
        }
        val calls = object : MediaCodec.Callback() {
            override fun onInputBufferAvailable(c: MediaCodec, i: Int) {}
            override fun onOutputFormatChanged(c: MediaCodec, f: MediaFormat) {}
            override fun onError(c: MediaCodec, e: MediaCodec.CodecException) { if (c === codec) end() }
            override fun onOutputBufferAvailable(c: MediaCodec, i: Int, n: MediaCodec.BufferInfo) {
                if (c !== codec) return
                val config = n.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0; val key = n.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME != 0
                val b = c.getOutputBuffer(i)
                if (b != null && n.size > 0) {
                    b.position(n.offset); b.limit(n.offset + n.size)
                    val d = ByteBuffer.allocate(5 + n.size).put(((if (config) 1 else 0) or (if (key) 2 else 0)).toByte()).putInt((n.presentationTimeUs / 1000).toInt()).put(b).array()
                    // When the network can't keep up, leave frames out until the next whole picture instead of falling behind.
                    if (key || config) skip = false
                    if (!skip && out.size > 45 && !config) { skip = true; out.removeAll { it.first == Wire.RAW && it.second[0].toInt() == 0 }; again() }
                    if (!skip) out.offer(Wire.RAW to d)
                }
                c.releaseOutputBuffer(i, false)
            }
        }
        c.setCallback(calls, h)
        try { c.configure(format(true), null, null, MediaCodec.CONFIGURE_FLAG_ENCODE) } catch (e: Exception) { c.reset(); c.setCallback(calls, h); c.configure(format(false), null, null, MediaCodec.CONFIGURE_FLAG_ENCODE) }
        val s = c.createInputSurface(); codec = c
        out.offer(Wire.JSON to msg("format", "w" to w, "h" to hh, "control" to (ControlService.live != null)).toString().toByteArray())
        c.start()
        val d = display
        if (d == null) display = projection!!.createVirtualDisplay("Link to Switch", w, hh, resources.displayMetrics.densityDpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, s, null, h)
        else { d.resize(w, hh, resources.displayMetrics.densityDpi); d.surface = s }
        surface?.release(); surface = s
        old?.let { runCatching { it.stop() }; it.release() }
    }

    fun end() {
        synchronized(this) { if (ended) return; ended = true }
        live = null; LinkService.live?.quick(false); ControlService.live?.let { App.ui.post(it::release) }
        out.clear(); out.offer(-1 to ByteArray(0)); wire?.close()
        h.post {
            runCatching { getSystemService(DisplayManager::class.java).unregisterDisplayListener(turned) }
            val c = codec; codec = null; runCatching { display?.release() }; runCatching { projection?.stop() }; c?.let { runCatching { it.stop() }; it.release() }; surface?.release()
            stopSelf(); h.looper.quitSafely()
        }
    }
    override fun onDestroy() { end(); super.onDestroy() }

    companion object {
        @Volatile var live: ScreenService? = null; private set
        /** The whole screen in pixels, the way the phone is held now. */
        @Suppress("DEPRECATION") fun realSize(c: Context): Point = Point().also { c.getSystemService(DisplayManager::class.java).getDisplay(Display.DEFAULT_DISPLAY).getRealSize(it) }
    }
}
