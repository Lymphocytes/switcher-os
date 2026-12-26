package os.switcher.link.app

import android.Manifest
import android.annotation.SuppressLint
import android.media.*
import android.media.audiofx.AcousticEchoCanceler
import android.os.PowerManager
import android.os.Process
import kotlinx.coroutines.flow.MutableStateFlow
import os.switcher.link.core.*
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** One place the PC can play its sound. */
data class Output(val id: String, val name: String, val on: Boolean)

/** The PC's sound on this phone, and this phone's microphone in the voice chat. */
object Sound {
    /** What the person picked. It stays picked through a short break in the link. */
    val hear = MutableStateFlow(false); val mic = MutableStateFlow(false)
    val outputs = MutableStateFlow<List<Output>>(emptyList())
    /** How loud the microphone is right now, 0 to 1, for the meter. */
    val level = MutableStateFlow(0f)
    val micOn get() = mic.value
    /** The voice chat is heard here too, even with the PC's sound off. */
    val playing get() = hear.value || mic.value

    private val ring = SoundRing(480 * 4, 480 * 14)
    @Volatile private var lastIn = 0; private var player: Thread? = null; private var recorder: Thread? = null
    private var awake: PowerManager.WakeLock? = null; private var quick = false
    /** During a phone call the microphone and the speaker belong to the call. */
    private val inCall get() = App.me.getSystemService(AudioManager::class.java).mode.let { it != AudioManager.MODE_NORMAL }

    fun hear(on: Boolean) { if (hear.value != on) { hear.value = on; again() } }
    fun mic(on: Boolean) { if (on && !Hub.has(Manifest.permission.RECORD_AUDIO)) return; if (mic.value != on) { mic.value = on; again() } }
    fun output(id: String) { Hub.send(msg("output", "id" to id)) }

    /** The link came up: say again what's wanted, the PC forgot. */
    fun back() { App.ui.removeCallbacks(giveUp); lastIn = 0; ring.clear(); if (playing) tell() }
    /** The link broke. Usually it's back in seconds; after that the microphone doesn't stay on for nobody. */
    fun stop() { ring.clear(); Mouse.guarded.value = false; outputs.value = emptyList(); App.ui.removeCallbacks(giveUp); App.ui.postDelayed(giveUp, 30_000) }
    private val giveUp = Runnable { if (playing) { hear.value = false; mic.value = false; again() } }

    private fun tell() { Hub.send(msg("audio", "hear" to hear.value, "mic" to mic.value)) }

    @Synchronized private fun again() {
        LinkService.live?.front(); tell()
        if (playing && player?.isAlive != true) player = Thread(::play, "pc sound").apply { start() }
        if (mic.value && recorder?.isAlive != true) recorder = Thread(::record, "mic").apply { start() }
        if (playing != quick) {
            quick = playing; LinkService.live?.quick(quick)
            @SuppressLint("WakelockTimeout") if (quick) awake = App.me.getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "link:sound").apply { acquire() } else { awake?.release(); awake = null }
        }
    }

    fun message(m: Msg) {
        when (m.str("t")) {
            "hear" -> hear(m.flag("on"))
            "outputs" -> outputs.value = m.list("list").map { Output(it.str("id"), it.str("name"), it.flag("on")) }
            "padis" -> Pad.answer(m.flag("on"), m.str("why"))
            "guarded" -> Mouse.guarded.value = m.flag("on")
            "rumble" -> Pad.rumble(m.num("l").toInt(), m.num("s").toInt())
        }
    }

    fun got(d: ByteArray) {
        if (d.size < 9 || d[0].toInt() != Fast.PC_SOUND || !playing) return
        val b = ByteBuffer.wrap(d); val q = b.getInt(1); if (lastIn != 0 && q - lastIn <= 0) return; lastIn = q
        b.order(ByteOrder.LITTLE_ENDIAN).position(5); val s = ShortArray((d.size - 5) / 4 * 2); b.asShortBuffer().get(s); ring.put(s)
    }

    private fun play() {
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
        val form = AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(48000).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build()
        val least = AudioTrack.getMinBufferSize(48000, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT)
        val t = try { AudioTrack.Builder().setAudioFormat(form).setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY).setBufferSizeInBytes(least.coerceAtLeast(480 * 2 * 4))
            .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_GAME).setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build()).build() } catch (e: Exception) { App.toast("This phone can't play the sound right now"); return }
        val s = ShortArray(480); var n = 0; var quiet = false
        try {
            t.play()
            while (playing) {
                if (n++ % 40 == 0) quiet = inCall
                s.fill(0); ring.take(s); if (quiet) s.fill(0)
                if (t.write(s, 0, s.size) < 0) break
            }
        } catch (e: IllegalStateException) { } finally { t.release() }
    }

    @SuppressLint("MissingPermission")
    private fun record() {
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
        val least = AudioRecord.getMinBufferSize(48000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT)
        val r = try { AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION, 48000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, least.coerceAtLeast(960 * 4)).also { check(it.state == AudioRecord.STATE_INITIALIZED); it.startRecording(); check(it.recordingState == AudioRecord.RECORDSTATE_RECORDING) } }
            catch (e: Exception) { App.toast("The microphone is in use or blocked"); mic(false); return }
        val echo = if (AcousticEchoCanceler.isAvailable()) runCatching { AcousticEchoCanceler.create(r.audioSessionId)?.apply { enabled = true } }.getOrNull() else null
        val s = ShortArray(240); var q = 0; var n = 0; var quiet = false; var top = 0f
        try {
            while (mic.value) {
                val k = r.read(s, 0, s.size); if (k < 0) break; if (k == 0) continue
                if (n++ % 40 == 0) quiet = inCall
                if (quiet) continue
                var m = 0; for (i in 0 until k) m = maxOf(m, kotlin.math.abs(s[i].toInt())); top = maxOf(top * .9f, m / 32768f); if (n % 12 == 0) level.value = top
                val b = ByteBuffer.allocate(5 + k * 2).put(Fast.MIC.toByte()).putInt(++q); b.order(ByteOrder.LITTLE_ENDIAN); for (i in 0 until k) b.putShort(s[i]); Hub.fast(b.array())
            }
        } finally { echo?.release(); runCatching { r.stop() }; r.release(); level.value = 0f; if (mic.value) { App.toast("The microphone stopped"); mic(false) } }
    }
}

/** Evens out the network's hiccups: begins once there's a little in store, and drops the oldest when too much waits. */
class SoundRing(private val start: Int, private val max: Int) {
    private val b = ShortArray(max * 4); private var r = 0; private var n = 0; private var going = false
    @Synchronized fun put(s: ShortArray) {
        for (v in s) { if (n == b.size) { r = (r + 1) % b.size; n-- }; b[(r + n++) % b.size] = v }
        if (n > max) { val drop = (n - start - s.size) and 1.inv(); if (drop > 0) { r = (r + drop) % b.size; n -= drop } }
        if (n >= start) going = true
    }
    @Synchronized fun take(to: ShortArray): Boolean {
        if (!going) return false
        val k = minOf(n, to.size); for (i in 0 until k) to[i] = b[(r + i) % b.size]; r = (r + k) % b.size; n -= k; if (k < to.size) going = false; return k > 0
    }
    @Synchronized fun clear() { n = 0; going = false }
    val waiting @Synchronized get() = n
}
