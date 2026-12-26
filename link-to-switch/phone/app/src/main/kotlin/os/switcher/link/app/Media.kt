package os.switcher.link.app

import android.content.Context
import android.graphics.Bitmap
import android.media.AudioManager
import android.media.MediaMetadata
import android.media.session.*
import os.switcher.link.core.*

/** What's playing on the phone, for the PC to show and control. */
object Media {
    private var manager: MediaSessionManager? = null
    private var now: MediaController? = null
    private var said: Msg? = null
    private val changed = MediaSessionManager.OnActiveSessionsChangedListener { l -> pick(l.orEmpty()) }
    private val news = object : MediaController.Callback() {
        override fun onPlaybackStateChanged(s: PlaybackState?) { runCatching { manager?.getActiveSessions(NotifyListener.component(App.me)) }.getOrNull()?.let(::pick); tell() }
        override fun onMetadataChanged(m: MediaMetadata?) = tell()
        override fun onSessionDestroyed() { now = null; tell() }
    }

    fun watch(c: Context) {
        val m = c.getSystemService(MediaSessionManager::class.java) ?: return
        try { m.addOnActiveSessionsChangedListener(changed, NotifyListener.component(c), App.ui); manager = m; App.ui.post { runCatching { pick(m.getActiveSessions(NotifyListener.component(c))) } } } catch (e: SecurityException) { }
    }
    fun unwatch() { App.ui.post { manager?.removeOnActiveSessionsChangedListener(changed); now?.unregisterCallback(news); now = null; manager = null } }

    private fun pick(l: List<MediaController>) {
        val c = l.firstOrNull { it.playbackState?.state == PlaybackState.STATE_PLAYING } ?: l.firstOrNull { it.sessionToken == now?.sessionToken } ?: l.firstOrNull()
        if (c?.sessionToken != now?.sessionToken) { now?.unregisterCallback(news); now = c; c?.registerCallback(news, App.ui) }
        tell()
    }

    fun describe(): Msg {
        val c = now; val m = c?.metadata; val s = c?.playbackState
        if (c == null || m == null) return msg("media", "on" to false)
        fun t(vararg k: String) = k.firstNotNullOfOrNull { m.getText(it)?.toString()?.takeIf(String::isNotBlank) }.orEmpty().take(200)
        val title = t(MediaMetadata.METADATA_KEY_DISPLAY_TITLE, MediaMetadata.METADATA_KEY_TITLE); val who = t(MediaMetadata.METADATA_KEY_ARTIST, MediaMetadata.METADATA_KEY_ALBUM_ARTIST, MediaMetadata.METADATA_KEY_DISPLAY_SUBTITLE)
        return msg("media", "on" to title.isNotEmpty(), "title" to title, "artist" to who, "app" to NotifyListener.appName(App.me, c.packageName), "playing" to (s?.state == PlaybackState.STATE_PLAYING),
            "pos" to (s?.position ?: 0), "len" to m.getLong(MediaMetadata.METADATA_KEY_DURATION), "art" to (if (art() != null) (title + who).hashCode().toString() else ""))
    }
    fun tell(force: Boolean = false) { val d = describe(); if (force || d != said) { said = d; Hub.send(d) } }

    fun art(): Bitmap? = now?.metadata?.let { it.getBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART) ?: it.getBitmap(MediaMetadata.METADATA_KEY_ART) ?: it.getBitmap(MediaMetadata.METADATA_KEY_DISPLAY_ICON) }

    fun press(what: String) {
        val t = now?.transportControls
        when (what) {
            "play" -> if (now?.playbackState?.state == PlaybackState.STATE_PLAYING) t?.pause() else t?.play()
            "next" -> t?.skipToNext(); "back" -> t?.skipToPrevious()
        }
    }
    fun volume(step: Int) { App.me.getSystemService(AudioManager::class.java).adjustStreamVolume(AudioManager.STREAM_MUSIC, if (step > 0) AudioManager.ADJUST_RAISE else AudioManager.ADJUST_LOWER, 0) }
}
