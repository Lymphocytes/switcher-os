package os.switcher.link.app

import android.app.NotificationManager
import android.app.PendingIntent
import android.content.*
import android.content.pm.PackageInstaller
import android.content.pm.PackageManager
import android.net.ConnectivityManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.app.NotificationCompat
import androidx.core.content.IntentCompat
import kotlinx.coroutines.flow.MutableStateFlow
import os.switcher.link.core.Releases
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/** Looks on GitHub for a newer Link to Switch, checks the file and hands it to Android. Android asks the person the first time, and checks that it's signed by the same people. */
object Update {
    enum class Step { Idle, Looking, Loading, Ready, Installing }
    data class State(val step: Step = Step.Idle, val say: String = "Looks on GitHub once a day", val version: String = "")
    val state = MutableStateFlow(State())
    private const val DAY = 24 * 3600_000L; private const val NOTE = 7
    private val file get() = File(App.me.cacheDir, "update/LinkToSwitch.apk")
    @Volatile private var busy = false
    /** Android wants its own question on the screen; it's kept until the app is in front. */
    @Volatile private var question: Intent? = null
    var alone: Boolean get() = Store.on("update"); set(v) = Store.set("update", v)
    private fun say(s: Step, t: String, v: String = state.value.version) { state.value = State(s, t, v) }

    /** Called now and then. Looks at most once a day, only without mobile data, and never in the way of a game or the screen. */
    fun tick() {
        val last = Store.str("looked", "0").toLongOrNull() ?: 0; val now = System.currentTimeMillis()
        if (!alone || busy) return
        if (state.value.step == Step.Ready) { if (idle()) install(false); return }
        if (now - last in 0 until DAY || App.me.getSystemService(ConnectivityManager::class.java).isActiveNetworkMetered) return
        look(false)
    }
    private fun idle() = !MainActivity.visible && !Sound.micOn && !Sound.playing && ScreenService.live == null

    /** asked: the person pressed the button, so say what happened and go on to installing. */
    fun look(asked: Boolean) {
        if (busy) return; busy = true
        Thread({
            try {
                say(Step.Looking, "Looking…", "")
                val f = Releases.newest(get(Releases.API, 4_000_000).decodeToString(), BuildConfig.VERSION_NAME)
                Store.set("looked", System.currentTimeMillis().toString())
                if (f == null) { file.delete(); say(Step.Idle, "This is the newest version", ""); return@Thread }
                say(Step.Loading, "Downloading ${f.version}…", f.version)
                if (!same(f)) { file.parentFile!!.mkdirs(); load(f) }
                if (!same(f)) { file.delete(); say(Step.Idle, "The download didn't match, so it was thrown away", ""); return@Thread }
                val p = App.me.packageManager.getPackageArchiveInfo(file.path, 0)
                @Suppress("DEPRECATION") if (p == null || p.packageName != App.me.packageName || p.versionCode <= BuildConfig.VERSION_CODE) { file.delete(); say(Step.Idle, "The download isn't a newer Link to Switch, so it was thrown away", ""); return@Thread }
                say(Step.Ready, "${f.version} is ready. Tap to put it in", f.version)
                if (asked || idle()) install(asked)
            } catch (e: Exception) { say(Step.Idle, "GitHub didn't answer. Is this phone online?", "") } finally { busy = false }
        }, "update").start()
    }

    private fun open(u: String) = (URL(u).openConnection() as HttpURLConnection).apply { connectTimeout = 15000; readTimeout = 20000; setRequestProperty("User-Agent", "LinkToSwitch-Updater"); if (responseCode != 200) { disconnect(); throw java.io.IOException("$responseCode") } }
    private fun get(u: String, most: Int): ByteArray { val c = open(u); try { val o = java.io.ByteArrayOutputStream(); val b = ByteArray(16384); c.inputStream.use { i -> while (true) { val n = i.read(b); if (n < 0) break; o.write(b, 0, n); if (o.size() > most) throw java.io.IOException("too long") } }; return o.toByteArray() } finally { c.disconnect() } }
    private fun load(f: Releases.Found) {
        val c = open(f.url)
        try { c.inputStream.use { i -> file.outputStream().use { o -> val b = ByteArray(65536); var all = 0L; var pc = -1
            while (true) { val n = i.read(b); if (n < 0) break; all += n; if (all > f.size) throw java.io.IOException("too long"); o.write(b, 0, n); (all * 100 / f.size).toInt().let { if (it != pc) { pc = it; say(Step.Loading, "Downloading ${f.version}, $it%", f.version) } } } } } } finally { c.disconnect() }
    }
    private fun same(f: Releases.Found): Boolean {
        if (file.length() != f.size) return false
        val d = MessageDigest.getInstance("SHA-256"); file.inputStream().use { i -> val b = ByteArray(65536); while (true) { val n = i.read(b); if (n < 0) break; d.update(b, 0, n) } }
        return d.digest().joinToString("") { "%02x".format(it) } == f.sha256
    }

    /** asked: the person is looking. Otherwise only a notification may come up. */
    fun install(asked: Boolean) {
        val c = App.me; val v = state.value.version
        if (!c.packageManager.canRequestPackageInstalls()) {
            if (asked) App.ui.post { say(Step.Ready, "Android first wants you to allow updates from this app. Then tap here again", v); App.toast("Allow it here, then go back"); c.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${c.packageName}")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } else tell(v)
            return
        }
        question?.let { q -> if (asked) { ask(q); return } }
        say(Step.Installing, "Putting $v in…", v)
        try {
            val pi = c.packageManager.packageInstaller; pi.mySessions.forEach { runCatching { pi.abandonSession(it.sessionId) } }
            val p = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply { setAppPackageName(c.packageName); setSize(file.length()); setInstallReason(PackageManager.INSTALL_REASON_USER); if (Build.VERSION.SDK_INT >= 31) setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED) }
            pi.openSession(pi.createSession(p)).use { s ->
                s.openWrite("app", 0, file.length()).use { o -> file.inputStream().use { it.copyTo(o, 65536) }; s.fsync(o) }
                val back = Intent(c, UpdateReceiver::class.java).setPackage(c.packageName).putExtra("asked", asked)
                s.commit(PendingIntent.getBroadcast(c, NOTE, back, PendingIntent.FLAG_UPDATE_CURRENT or if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0).intentSender)
            }
        } catch (e: Exception) { say(Step.Ready, "That didn't work. Tap to try again", v) }
    }
    /** What Android said about it. When it worked, this app has already been replaced and started again. */
    internal fun answer(i: Intent) {
        val v = state.value.version
        when (i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION -> { val q = IntentCompat.getParcelableExtra(i, Intent.EXTRA_INTENT, Intent::class.java) ?: return; question = q; say(Step.Ready, "$v is ready. Tap to put it in", v); if (MainActivity.visible && i.getBooleanExtra("asked", false)) ask(q) else tell(v) }
            PackageInstaller.STATUS_SUCCESS -> {}
            PackageInstaller.STATUS_FAILURE_ABORTED -> { question = null; say(Step.Ready, "$v is ready. Tap to put it in", v) }
            PackageInstaller.STATUS_FAILURE_CONFLICT, PackageInstaller.STATUS_FAILURE_INCOMPATIBLE, PackageInstaller.STATUS_FAILURE_INVALID -> { question = null; file.delete(); say(Step.Idle, "Android didn't accept the update, so nothing changed", "") }
            PackageInstaller.STATUS_FAILURE_STORAGE -> { question = null; say(Step.Ready, "Not enough space on this phone. Tap to try again", v) }
            else -> { question = null; say(Step.Ready, "Android stopped the update. Tap to try again", v) }
        }
    }
    private fun ask(q: Intent) { question = null; runCatching { App.me.startActivity(q.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } }
    private fun tell(v: String) {
        if (Store.str("told") == v) return; Store.set("told", v) // once for each version
        val open = PendingIntent.getActivity(App.me, 3, Intent(App.me, MainActivity::class.java).putExtra("page", "Options"), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        runCatching { App.me.getSystemService(NotificationManager::class.java).notify(NOTE, NotificationCompat.Builder(App.me, App.FILES).setSmallIcon(R.drawable.ic_note).setContentTitle("Link to Switch $v is ready").setContentText("Tap to put it in").setContentIntent(open).setAutoCancel(true).build()) }
    }
}

class UpdateReceiver : BroadcastReceiver() { override fun onReceive(c: Context, i: Intent) = Update.answer(i) }
