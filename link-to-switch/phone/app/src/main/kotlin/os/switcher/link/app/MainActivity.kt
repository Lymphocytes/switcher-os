package os.switcher.link.app

import android.Manifest
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.*
import androidx.compose.animation.core.tween
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.net.toUri
import os.switcher.link.core.*
import java.util.concurrent.CompletableFuture

enum class Page { Home, Scan, Find, Allow, Options, Play, Pad, Touch, Report }

/** What the pairing screens are doing. */
sealed interface Pairing { data object No : Pairing; data class Busy(val pc: String) : Pairing; data class Numbers(val pc: String, val numbers: String, val answer: CompletableFuture<Boolean>, val waiting: Boolean = false) : Pairing; data class Failed(val why: String) : Pairing }

class MainActivity : ComponentActivity() {
    val page = mutableStateOf(Page.Home)
    val pairing = mutableStateOf<Pairing>(Pairing.No)
    /** Goes up when something was allowed, so the lists look again. */
    val checked = mutableIntStateOf(0)
    private val ask = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { r -> after(); r.entries.firstOrNull { !it.value && !shouldShowRequestPermissionRationale(it.key) && !Hub.has(it.key) }?.let { denied(it.key) } }
    val pick = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { l -> if (l.isNotEmpty()) App.toast(Phone.share(null, l)) }
    private var asked = 0L
    private var micNext = false
    /** Asks for the microphone, and turns it on when the answer is yes. */
    fun askMic() { micNext = true; request(Manifest.permission.RECORD_AUDIO) }

    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        enableEdgeToEdge(SystemBarStyle.dark(android.graphics.Color.TRANSPARENT), SystemBarStyle.dark(android.graphics.Color.TRANSPARENT))
        Hub.start(this)
        if (b == null) take(intent)
        setContent { Root(this) }
    }
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); take(i) }
    override fun onStart() { super.onStart(); visible = true; Hub.retry(); Update.tick() }
    override fun onStop() { visible = false; super.onStop() }
    override fun onResume() { super.onResume(); after() }

    private fun after() { if (micNext && Hub.has(Manifest.permission.RECORD_AUDIO)) { micNext = false; Sound.mic(true) }; checked.intValue++; Phone.observe(); Phone.tellFacts() }

    /** The download page's "Pair" button and the phone's own camera app land here. */
    private fun take(i: Intent?) {
        if (i?.getStringExtra("page") == "Options") page.value = Page.Options
        val u = i?.data ?: return; i.data = null
        val l = PairLink.read(u.toString())
        // A web page can open this too, so the person says yes first.
        if (l == null) pairing.value = Pairing.Failed("That code isn't from Link to Switch") else offer.value = l
    }
    val offer = mutableStateOf<PairLink?>(null)

    fun pair(l: PairLink) = work(l.name) { Client(Store.meNow).pair(l) }

    fun pair(f: FoundPc) = work(f.name) { Client(Store.meNow).pairByNumbers(f.address, f.port, { n, pc ->
        val a = CompletableFuture<Boolean>(); val s = Pairing.Numbers(pc, n, a); App.ui.post { pairing.value = s }
        val yes = runCatching { a.get(110, java.util.concurrent.TimeUnit.SECONDS) }.getOrDefault(false)
        if (yes) App.ui.post { pairing.value = s.copy(waiting = true) }
        yes
    }, f.name) }

    private fun work(name: String, run: () -> LinkedPc) {
        if (pairing.value is Pairing.Busy || pairing.value is Pairing.Numbers) return
        pairing.value = Pairing.Busy(name)
        Thread {
            val r = runCatching(run)
            App.ui.post {
                r.onSuccess { Store.put(it); LinkService.live?.let { Hub.link?.close() }; Hub.start(this); Hub.retry(); pairing.value = Pairing.No; page.value = if (Store.on("met", false)) Page.Home else Page.Allow; Store.set("met", true) }
                r.onFailure { e -> pairing.value = if ((e as? Refused)?.why == "phone said no") Pairing.No else Pairing.Failed(why(e)) }
            }
        }.start()
    }
    private fun why(e: Throwable) = when ((e as? Refused)?.why) {
        "code" -> "That code was already used or is too old. The PC shows a new one: scan that"
        "closed" -> "On the PC, open Link to Switch and choose Add a phone first"
        "busy" -> "The PC is pairing another phone right now"
        "pc said no" -> "The PC said no"
        "version" -> "The app on the phone and the one on the PC don't match. Update both"
        null -> "Can't reach the PC. Check that both are on the same Wi-Fi, and that a VPN isn't in the way"
        else -> "It took too long. Try again"
    }

    fun request(vararg p: String) { asked = System.currentTimeMillis(); ask.launch(p.filterNot(Hub::has).toTypedArray().ifEmpty { return }) }
    /** Android stops asking after two times no: then its own page is the only way. */
    private fun denied(p: String) { if (System.currentTimeMillis() - asked < 400) { App.toast("Turn it on under Permissions"); appPage() } }
    fun appPage() = go(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:$packageName".toUri()))
    fun go(i: Intent) { runCatching { startActivity(i) }.onFailure { runCatching { startActivity(Intent(Settings.ACTION_SETTINGS)) } } }

    companion object { @Volatile var visible = false }
}

// ---------------------------------------------------------------------- the screens

@Composable fun Root(a: MainActivity) {
    val name by Hub.look.collectAsState(); val look = remember(name) { lookOf(name) }
    val s by Hub.state.collectAsState()
    CompositionLocalProvider(LocalLook provides look) {
        Box(Modifier.fillMaxSize().background(look.ink)) {
            Canvas(Modifier.fillMaxSize()) {
                drawRect(Brush.radialGradient(listOf(look.plate.copy(alpha = .38f), Color.Transparent), Offset(size.width * .85f, 0f), size.width * 1.1f))
                drawRect(Brush.radialGradient(listOf(look.goDeep.copy(alpha = .22f), Color.Transparent), Offset(0f, size.height), size.width))
            }
            val linked = s.phase != Phase.None || Store.pcs.isNotEmpty()
            BackHandler(a.page.value != Page.Home && a.page.value != Page.Pad) { a.page.value = if (a.page.value == Page.Touch) Page.Play else Page.Home }
            AnimatedContent(a.page.value, Modifier.fillMaxSize(), { fadeIn(tween(160)) togetherWith fadeOut(tween(90)) }, label = "page") { p ->
                Box(Modifier.fillMaxSize(), Alignment.TopCenter) { Box(Modifier.widthIn(max = 640.dp).fillMaxSize()) {
                    when (p) { Page.Home -> if (linked) Home(a, s) else Welcome(a); Page.Scan -> Scan(a); Page.Find -> Find(a); Page.Allow -> Allow(a); Page.Options -> Options(a); Page.Play -> Play(a, s); Page.Pad -> {}; Page.Touch -> TouchScreen(a, s); Page.Report -> ReportScreen(a) }
                } }
                if (p == Page.Pad) PadScreen(a, s)
            }
            Dialogs(a)
        }
    }
}

@Composable fun Screen(title: String, back: (() -> Unit)?, content: @Composable ColumnScope.() -> Unit) = Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).safeDrawingPadding().padding(horizontal = 20.dp, vertical = 12.dp), Arrangement.spacedBy(12.dp)) { Top(title, back); content() }

@Composable fun Top(title: String, back: (() -> Unit)?) = Row(Modifier.fillMaxWidth().heightIn(min = 56.dp), verticalAlignment = Alignment.CenterVertically) {
    if (back != null) { Press(back, Modifier.size(48.dp).semantics { contentDescription = "Back" }, base = Color.Transparent) { Ic('\uE72B', 26.dp, modifier = Modifier.align(Alignment.Center)) }; Spacer(Modifier.width(8.dp)) }
    T(title, 30.sp, true, head = true, modifier = Modifier.semantics { heading() })
}

@Composable fun Big(text: String, glyph: Char? = null, hue: Hue = Hue.Blue, modifier: Modifier = Modifier, quiet: Boolean = false, onClick: () -> Unit) =
    Press(onClick, modifier.fillMaxWidth().heightIn(min = 60.dp), base = if (quiet) LocalLook.current.tile else hue.plate(), lit = LocalLook.current.go) {
        Row(Modifier.align(Alignment.Center).padding(horizontal = 20.dp, vertical = 12.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) { if (glyph != null) Ic(glyph, 26.dp); T(text, 19.sp, true, align = TextAlign.Center) }
    }

@Composable fun Line(glyph: Char, hue: Hue, title: String, sub: String = "", end: @Composable () -> Unit = {}, role: Role = Role.Button, enabled: Boolean = true, onClick: () -> Unit) =
    Press(onClick, Modifier.fillMaxWidth(), lit = hue.plate(), role = role, enabled = enabled) { down ->
        Row(Modifier.fillMaxWidth().padding(14.dp), Arrangement.spacedBy(14.dp), Alignment.CenterVertically) {
            Knob(glyph, hue, lit = down)
            Column(Modifier.weight(1f)) { T(title, 17.sp, true); if (sub.isNotEmpty()) T(sub, 14.sp, color = if (down) Color.White else LocalLook.current.mist) }
            end()
        }
    }

@Composable fun Welcome(a: MainActivity) = Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).safeDrawingPadding().padding(24.dp), Arrangement.spacedBy(14.dp)) {
    Spacer(Modifier.height(28.dp))
    Image(androidx.compose.ui.res.painterResource(R.drawable.icon_front), null, Modifier.size(112.dp).background(Color(0xff1c5ce0), RoundCorner))
    T("Link to Switch", 38.sp, true, head = true, modifier = Modifier.semantics { heading() })
    T("Your phone and your PC, together. Notifications, texts, calls, photos and this phone's screen on the big screen, straight over your own Wi-Fi.", 17.sp, color = LocalLook.current.mist)
    Spacer(Modifier.height(10.dp))
    T("On the PC, open Link to Switch and choose Add a phone.", 17.sp, true)
    Big("Scan the code on the PC", '\uED14') { a.page.value = Page.Scan }
    Big("Pair without the camera", '\uE721', quiet = true) { a.page.value = Page.Find }
}
private val RoundCorner = androidx.compose.foundation.shape.RoundedCornerShape(28.dp)

@Composable fun Home(a: MainActivity, s: LinkState) = Screen("Link to Switch", null) {
    val l = LocalLook.current; val on = s.phase == Phase.Linked; val sending by Phone.sending.collectAsState()
    a.checked.intValue
    Row(Modifier.fillMaxWidth().clip(shape(22.dp)).background(l.panel).padding(18.dp), Arrangement.spacedBy(16.dp), Alignment.CenterVertically) {
        Knob('\uE770', if (on) Hue.Green else Hue.Grey, 58.dp)
        Column(Modifier.weight(1f)) {
            T(s.pc.ifEmpty { Store.pcs.firstOrNull()?.name ?: "Your PC" }, 22.sp, true, lines = 1)
            T(if (on) "Linked" else "Looking for it", 16.sp, true, color = if (on) l.go else l.warn)
            if (s.hint.isNotEmpty()) T(s.hint, 14.sp, color = l.mist)
        }
    }
    if (!on) Big("Try again", '\uE72C', quiet = true) { Hub.start(a); Hub.retry() }
    sending?.let { p -> Column(Modifier.fillMaxWidth(), Arrangement.spacedBy(6.dp)) { T("Sending to the PC, ${(p * 100).toInt()}%", 15.sp, true); Box(Modifier.fillMaxWidth().height(8.dp).clip(shape(4.dp)).background(l.tile)) { Box(Modifier.fillMaxWidth(p.coerceIn(0f, 1f)).fillMaxHeight().background(l.go)) } } }
    val missing = allows(a).count { !it.on && !it.extra }
    if (missing > 0) Line('\uE7BA', Hue.Amber, "Finish setting up", if (missing == 1) "One thing isn't allowed yet" else "$missing things aren't allowed yet") { a.page.value = Page.Allow }
    Line('\uE7FC', Hue.Green, "Play", "Controller, touchpad, voice chat and sound") { a.page.value = Page.Play }
    Line('\uE7C3', Hue.Teal, "Send files", "They land in the PC's Downloads") { if (Hub.link == null) App.toast("The PC isn't linked right now") else a.pick.launch(arrayOf("*/*")) }
    Line('\uE77F', Hue.Violet, "Copy to PC", "Puts what you copied here on the PC's clipboard") { a.startActivity(Intent(a, ClipActivity::class.java)) }
    Line('\uE8EA', Hue.Pink, "Ring the PC", "Finds the PC's speakers, or whoever sits there") { Hub.send(msg("hey")) ?: App.toast("The PC isn't linked right now") }
    Spacer(Modifier.height(4.dp))
    Line('\uE713', Hue.Grey, "Settings", "PCs, permissions and what's shared") { a.page.value = Page.Options }
}

// ---------------------------------------------------------------------- pairing without the camera

@Composable fun Find(a: MainActivity) = Screen("Find my PC", { a.page.value = Page.Home }) {
    val found = remember { mutableStateMapOf<String, FoundPc>() }; var looking by remember { mutableStateOf(true) }
    DisposableEffect(Unit) {
        var go = true
        val lock = a.applicationContext.getSystemService(android.net.wifi.WifiManager::class.java)?.createMulticastLock("find")?.apply { runCatching { acquire() } }
        Thread { while (go) { runCatching { Finder.find(2000) { f -> App.ui.post { found[f.id] = f } } }; App.ui.post { looking = false } ; Thread.sleep(400) } }.start()
        onDispose { go = false; runCatching { lock?.release() } }
    }
    T("On the PC, open Link to Switch and choose Add a phone. Then pick the PC here. Both screens show the same numbers.", 16.sp, color = LocalLook.current.mist)
    found.values.sortedByDescending { it.pairing }.forEach { f -> Line('\uE770', if (f.pairing) Hue.Green else Hue.Grey, f.name, if (f.pairing) "Ready to pair" else "Open Add a phone on it first") { a.pair(f) } }
    if (found.isEmpty()) T(if (looking) "Looking on this Wi-Fi…" else "No PC found yet. Check that both are on the same Wi-Fi. A VPN on either one can hide them from each other.", 16.sp, true)
}

@Composable fun Dialogs(a: MainActivity) {
    val l = LocalLook.current; val p = a.pairing.value; val o = a.offer.value
    if (p is Pairing.No && o == null) return
    BackHandler { (p as? Pairing.Numbers)?.answer?.complete(false); if (p !is Pairing.Busy) { a.pairing.value = Pairing.No; a.offer.value = null } }
    Box(Modifier.fillMaxSize().background(Color(0xcc000000)).clickable(null, null) {}, Alignment.Center) {
        Column(Modifier.safeDrawingPadding().padding(24.dp).widthIn(max = 460.dp).clip(shape(26.dp)).background(l.panel).verticalScroll(rememberScrollState()).padding(24.dp), Arrangement.spacedBy(14.dp)) {
            when {
                p is Pairing.Busy -> { T("Pairing with ${p.pc}…", 22.sp, true); T("This takes a moment.", 16.sp, color = l.mist) }
                p is Pairing.Numbers -> {
                    T(if (p.waiting) "Now say yes on the PC" else "Do both screens show this?", 22.sp, true)
                    T(p.numbers.chunked(3).joinToString(" "), 46.sp, true, head = true, modifier = Modifier.fillMaxWidth(), align = TextAlign.Center)
                    if (!p.waiting) {
                        T("If ${p.pc} shows other numbers, choose No.", 16.sp, color = l.mist)
                        Big("Yes, they match", '\uE73E', Hue.Green) { p.answer.complete(true) }
                        Big("No", quiet = true) { p.answer.complete(false) }
                    }
                }
                p is Pairing.Failed -> { T("That didn't work", 22.sp, true); T(p.why, 16.sp, color = l.mist); Big("OK") { a.pairing.value = Pairing.No } }
                o != null -> {
                    T("Pair with ${o.name}?", 22.sp, true)
                    T("Only say yes to your own PC. It will see this phone's notifications, and the messages, calls and photos you allow.", 16.sp, color = l.mist)
                    Big("Pair", '\uE71B', Hue.Green) { a.offer.value = null; a.pair(o) }
                    Big("Not now", quiet = true) { a.offer.value = null }
                }
            }
        }
    }
}

// ---------------------------------------------------------------------- what's allowed

/** One thing the person can allow. extra: nice to have, the rest works without it. */
class Permit(val glyph: Char, val hue: Hue, val title: String, val sub: String, val on: Boolean, val extra: Boolean = false, val hard: Boolean = false, val run: () -> Unit)

fun allows(a: MainActivity): List<Permit> = buildList {
    val sim = a.packageManager.hasSystemFeature("android.hardware.telephony")
    if (Build.VERSION.SDK_INT >= 33) add(Permit('\uE71B', Hue.Green, "Stay linked", "Shows that the phone is linked, and asks before the PC shows this screen", Hub.has("android.permission.POST_NOTIFICATIONS")) { a.request("android.permission.POST_NOTIFICATIONS") })
    add(Permit('\uEA8F', Hue.Amber, "Notifications", "See and answer them on the PC. Also shows what's playing", NotifyListener.allowed(a), hard = true) {
        a.go(if (Build.VERSION.SDK_INT >= 30) Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS).putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, NotifyListener.component(a).flattenToString()) else Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) })
    if (sim) {
        add(Permit('\uE8BD', Hue.Blue, "Messages", "Read and send texts from the PC", Hub.has(Manifest.permission.READ_SMS) && Hub.has(Manifest.permission.SEND_SMS), hard = true) { a.request(Manifest.permission.READ_SMS, Manifest.permission.SEND_SMS) })
        add(Permit('\uE717', Hue.Green, "Calls", "See who's calling, answer, hang up and dial. You talk through the phone", Hub.has(Manifest.permission.READ_CALL_LOG) && Hub.has(Manifest.permission.CALL_PHONE) && Hub.has(Manifest.permission.ANSWER_PHONE_CALLS) && Hub.has(Manifest.permission.READ_PHONE_STATE)) { a.request(Manifest.permission.READ_PHONE_STATE, Manifest.permission.CALL_PHONE, Manifest.permission.ANSWER_PHONE_CALLS, Manifest.permission.READ_CALL_LOG) })
    }
    add(Permit('\uE77B', Hue.Violet, "Contacts", "Names instead of numbers", Hub.has(Manifest.permission.READ_CONTACTS)) { a.request(Manifest.permission.READ_CONTACTS) })
    add(Permit('\uE91B', Hue.Pink, "Photos", "Look at them on the PC and save them there", Phone.photosAllowed()) { a.request(*if (Build.VERSION.SDK_INT >= 34) arrayOf(Manifest.permission.READ_MEDIA_IMAGES, "android.permission.READ_MEDIA_VISUAL_USER_SELECTED") else if (Build.VERSION.SDK_INT >= 33) arrayOf(Manifest.permission.READ_MEDIA_IMAGES) else arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE)) })
    add(Permit('\uE962', Hue.Teal, "Control from the PC", "Tap, swipe and type here while the PC shows this screen. Under Accessibility, Link to Switch", ControlService.live != null, extra = true, hard = true) { a.go(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)) })
    add(Permit('\uE708', Hue.Grey, "Do Not Disturb", "Switch it from the PC", a.getSystemService(android.app.NotificationManager::class.java).isNotificationPolicyAccessGranted, extra = true) { a.go(Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS)) })
    add(Permit('\uE83F', Hue.Red, "Stay linked while asleep", "Without this, Android may cut the link when the phone lies still", a.getSystemService(android.os.PowerManager::class.java).isIgnoringBatteryOptimizations(a.packageName), extra = true) {
        @android.annotation.SuppressLint("BatteryLife") val i = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:${a.packageName}".toUri()); a.go(i) })
}

@Composable fun Allow(a: MainActivity) = Screen("What the PC may see", { a.page.value = Page.Home }) {
    a.checked.intValue; val all = allows(a); val l = LocalLook.current
    T("Pick what you want. Everything goes straight to your own PC, encrypted, and nowhere else.", 16.sp, color = l.mist)
    all.forEach { p -> Line(p.glyph, p.hue, p.title, p.sub, end = { if (p.on) Ic('\uE73E', 26.dp, l.go) else T("Allow", 16.sp, true, color = l.go) }) { if (p.on) App.toast("Already allowed") else p.run() } }
    if (Build.VERSION.SDK_INT >= 33 && all.any { it.hard && !it.on }) Column(Modifier.fillMaxWidth().clip(shape(18.dp)).background(l.panel).padding(16.dp), Arrangement.spacedBy(10.dp)) {
        T("Does Android say \"Restricted setting\"?", 17.sp, true)
        T("It does that for apps that don't come from a store. Try to allow it once, then open this app's page below, tap ⋮ at the top right, choose Allow restricted settings, and try again here.", 15.sp, color = l.mist)
        Big("Open this app's page", quiet = true) { a.appPage() }
    }
    Big("Done", '\uE73E', Hue.Green) { a.page.value = Page.Home }
}

@Composable fun Options(a: MainActivity) = Screen("Settings", { a.page.value = Page.Home }) {
    val l = LocalLook.current; var pcs by remember { mutableStateOf(Store.pcs) }; val s by Hub.state.collectAsState(); var sure by remember { mutableStateOf("") }
    Head("PCs")
    pcs.forEachIndexed { i, pc ->
        Line('\uE770', if (i == 0) Hue.Green else Hue.Grey, pc.name, if (sure == pc.id) "Tap again to remove it from this phone" else if (i == 0) (if (s.phase == Phase.Linked) "Linked" else "Used first") + ". Tap to remove" else "Tap to use this one") {
            if (i > 0 && sure != pc.id) { Store.put(pc); pcs = Store.pcs; Hub.link?.close() ?: Hub.retry() }
            else if (sure == pc.id) { Store.forget(pc.id); pcs = Store.pcs; sure = ""; Hub.link?.close(); Hub.retry(); if (pcs.isEmpty()) a.page.value = Page.Home } else sure = pc.id
        }
    }
    Line('\uED14', Hue.Blue, "Add a PC", "Scan the code it shows") { a.page.value = Page.Scan }
    Head("Shared with the PC")
    var on by remember { mutableStateOf(Store.on("notifications")) }
    Line('\uEA8F', Hue.Amber, "Send notifications", if (on) "On" else "Off", { Lever(on) }, Role.Switch) { on = !on; Store.set("notifications", on); NotifyListener.live?.all() }
    Line('\uE72E', Hue.Violet, "What the PC may see", "Messages, calls, photos and more") { a.page.value = Page.Allow }
    Head("About")
    val u by Update.state.collectAsState(); var alone by remember { mutableStateOf(Update.alone) }
    Line('\uE72C', Hue.Blue, if (u.step == Update.Step.Ready) "Update to ${u.version}" else "Look for updates", u.say, { if (u.step == Update.Step.Ready) Ic('\uE896', 26.dp, l.go) }) { when (u.step) { Update.Step.Ready -> Update.install(true); Update.Step.Idle -> Update.look(true); else -> {} } }
    Line('\uE895', Hue.Teal, "Update by itself", if (alone) "Once a day, on Wi-Fi. Android may ask you" else "Off", { Lever(alone) }, Role.Switch) { alone = !alone; Update.alone = alone }
    Line('\uE8BD', Hue.Pink, "Report a problem", "Sends us an issue on GitHub. You see all of it first") { a.page.value = Page.Report }
    T("Link to Switch ${BuildConfig.VERSION_NAME}. Your phone and PC talk over your own network only. There are no accounts, ads or statistics. The app goes online only to look for updates on GitHub. Not made by or connected to Microsoft, Google or any phone maker.", 14.sp, color = l.mist)
}
@Composable fun Head(t: String) = T(t, 16.sp, true, color = LocalLook.current.mist, modifier = Modifier.padding(start = 4.dp, top = 8.dp).semantics { heading() })
