package os.switcher.link.app

import android.Manifest
import android.app.Notification
import android.app.PendingIntent
import android.app.Service
import android.content.*
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.net.*
import android.net.wifi.WifiManager
import android.os.*
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import kotlinx.coroutines.flow.MutableStateFlow
import os.switcher.link.core.*
import java.net.DatagramSocket
import java.net.Socket
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

enum class Phase { None, Looking, Linked }
data class LinkState(val phase: Phase = Phase.None, val pc: String = "", val hint: String = "")

/** The connection as the rest of the app sees it. */
object Hub {
    val state = MutableStateFlow(LinkState())
    /** The PC's look, by its plain name. */
    val look = MutableStateFlow(Store.look)
    /** The look the PC uses now: its plain name, then its own colours if it has any. It stays while the PC is away. */
    fun dress(name: String, colors: String) { val l = if (colors.isEmpty()) name else "$name|$colors"; if (l.length < 200 && l != look.value) { look.value = l; Store.look = l } }
    @Volatile var link: Link? = null
    fun send(m: Msg) = link?.send(m)
    fun fast(d: ByteArray) = link?.fast(d)
    private val nudge = LinkedBlockingQueue<Unit>(1)
    /** Try again now instead of at the next turn. */
    fun retry() { nudge.offer(Unit) }
    internal fun pause(ms: Long) { nudge.poll(ms, TimeUnit.MILLISECONDS) }

    fun has(p: String) = ContextCompat.checkSelfPermission(App.me, p) == PackageManager.PERMISSION_GRANTED

    fun start(c: Context) {
        if (Store.pcs.isEmpty()) return
        try { ContextCompat.startForegroundService(c, Intent(c, LinkService::class.java)) } catch (e: IllegalStateException) { } // Android says no from the background; opening the app starts it
    }
}

/** Keeps the phone linked: connects, notices when the PC is gone, and looks for it again. */
class LinkService : Service() {
    @Volatile private var stop = false
    private var worker: Thread? = null; @Volatile private var last = 0
    private var low: WifiManager.WifiLock? = null
    private val cm by lazy { getSystemService(ConnectivityManager::class.java) }
    @Volatile private var wifi: Network? = null
    private val watch = object : ConnectivityManager.NetworkCallback() {
        override fun onAvailable(n: Network) { wifi = n; Hub.retry() }
        override fun onLost(n: Network) { if (wifi == n) wifi = null }
    }

    /** Looks for updates now and then, while nobody uses the phone for the PC. */
    private val now = object : Runnable { override fun run() { Update.tick(); App.ui.postDelayed(this, 3600_000) } }

    override fun onBind(i: Intent?) = null

    override fun onCreate() {
        super.onCreate(); live = this; front() // first: Android gives ten seconds for it, and a slow phone needs them
        // Wi-Fi or cable only: the PC is on the home network, and mobile data can't reach it.
        val want = NetworkRequest.Builder().clearCapabilities().addTransportType(NetworkCapabilities.TRANSPORT_WIFI).addTransportType(NetworkCapabilities.TRANSPORT_ETHERNET).build()
        runCatching { cm.registerNetworkCallback(want, watch) }
        Phone.watch(this); App.ui.postDelayed(now, 60_000)
    }

    override fun onStartCommand(i: Intent?, flags: Int, id: Int): Int {
        front()
        if (Store.pcs.isEmpty()) { stopSelf(); return START_NOT_STICKY }
        last = id
        if (worker?.isAlive != true) worker = Thread(::loop, "link").apply { start() } else Hub.retry()
        return START_STICKY
    }

    /** Which kinds of work this service does right now; Android wants to know about the microphone and sound. */
    fun front() {
        var t = if (Build.VERSION.SDK_INT >= 34) ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE else 0
        if (Build.VERSION.SDK_INT >= 30) { if (Sound.micOn && Hub.has(Manifest.permission.RECORD_AUDIO)) t = t or ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE }
        if (Sound.playing) t = t or ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK
        if (t == 0 && Build.VERSION.SDK_INT >= 29) t = ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE
        try { ServiceCompat.startForeground(this, 1, note(), t) } catch (e: Exception) { runCatching { ServiceCompat.startForeground(this, 1, note(), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE) } }
    }

    private fun note(): Notification {
        val s = Hub.state.value
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val b = NotificationCompat.Builder(this, App.LINK).setSmallIcon(R.drawable.ic_note).setOngoing(true).setShowWhen(false).setSilent(true).setContentIntent(open)
            .setContentTitle(if (s.phase == Phase.Linked) "Linked to ${s.pc}" else "Looking for ${s.pc.ifEmpty { "your PC" }}")
        if (s.phase == Phase.Linked) b.addAction(0, "Copy to PC", PendingIntent.getActivity(this, 1, Intent(this, ClipActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE))
        if (Sound.micOn) b.addAction(0, "Stop microphone", PendingIntent.getBroadcast(this, 2, Intent(this, ButtonReceiver::class.java).setAction("mic off"), PendingIntent.FLAG_IMMUTABLE))
        return b.build()
    }

    private fun say(s: LinkState) { if (Hub.state.value == s) return; Hub.state.value = s; if (!stop) App.ui.post { if (!stop) getSystemService(android.app.NotificationManager::class.java).notify(1, note()) } }

    /** Sockets that use Wi-Fi even when the phone would rather use mobile data. */
    private fun socket() = Socket().also { s -> wifi?.let { n -> runCatching { n.bindSocket(s) } } }

    private fun loop() {
        var misses = 0
        while (!stop) {
            val pcs = Store.pcs
            if (pcs.isEmpty()) break
            val first = pcs.first()
            say(LinkState(Phase.Looking, first.name, if (wifi == null) "Connect this phone to the same Wi-Fi as your PC" else if (misses > 3) "Is Link to Switch running on the PC? Both need the same network" else ""))
            var link: Link? = null
            for (pc in pcs) {
                try { link = Link(Client(Store.meNow, ::socket), pc, Phone, "facts" to Phone.facts()); break }
                catch (e: Refused) { if (e.why == "unknown") { Store.forget(pc.id); App.toast("${pc.name} no longer knows this phone. Pair it again") } else if (e.why == "version") say(LinkState(Phase.Looking, pc.name, "Update Link to Switch on the phone and the PC")) }
                catch (e: Exception) { }
                if (stop) return
            }
            if (link == null) {
                misses++
                look(pcs)
                Hub.pause(when { misses < 5 -> 2000L; misses < 20 -> 8000L; else -> 30000L })
                continue
            }
            misses = 0
            val pc = link.pc.copy(name = link.welcome.str("name", link.pc.name), addresses = (listOf(link.address) + link.welcome.strings("at") + link.pc.addresses).distinct().take(6))
            Store.update(pc)
            Hub.link = link; Hub.dress(link.welcome.str("look", "main"), link.welcome.str("colors"))
            say(LinkState(Phase.Linked, pc.name))
            Phone.connected(link)
            link.run()
            Hub.link = null
            Phone.gone()
            say(LinkState(Phase.Looking, pc.name))
            Hub.pause(700)
        }
        Hub.state.value = LinkState()
        App.ui.post { stopSelf(last) } // not when it was asked to start again meanwhile
    }

    /** The PC may have a new address: ask the network who is there. Being found isn't enough, the PC still has to prove itself. */
    private fun look(pcs: List<LinkedPc>) {
        val lock = getSystemService(WifiManager::class.java)?.createMulticastLock("link")?.apply { setReferenceCounted(false); runCatching { acquire() } }
        try {
            val s = DatagramSocket(); wifi?.let { n -> runCatching { n.bindSocket(s) } }
            Finder.find(1200, pcs.first().port, socket = s) { f -> pcs.find { it.id == f.id }?.let { Store.update(it.copy(addresses = (listOf(f.address) + it.addresses).distinct().take(6), port = f.port)); Hub.retry() } }
        } catch (e: Exception) { } finally { runCatching { lock?.release() } }
    }

    /** Touch, controller, screen and sound want Wi-Fi without its power-saving pauses. */
    fun quick(on: Boolean) {
        if (on && low == null) low = getSystemService(WifiManager::class.java)?.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "link")?.apply { setReferenceCounted(true) }
        runCatching { if (on) low?.acquire() else if (low?.isHeld == true) low?.release() }
    }

    override fun onDestroy() {
        stop = true; live = null; App.ui.removeCallbacks(now)
        Hub.link?.close(); Hub.retry(); worker?.interrupt()
        runCatching { cm.unregisterNetworkCallback(watch) }
        Phone.unwatch(this); Hub.state.value = LinkState()
        super.onDestroy()
    }

    companion object { @Volatile var live: LinkService? = null; private set }
}

class BootReceiver : BroadcastReceiver() { override fun onReceive(c: Context, i: Intent) { if (i.action == Intent.ACTION_BOOT_COMPLETED || i.action == Intent.ACTION_MY_PACKAGE_REPLACED) Hub.start(c) } }

class ButtonReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) { when (i.action) { "stop ring" -> Phone.ring(false); "mic off" -> Sound.mic(false); "screen off" -> ScreenService.live?.end() } }
}
