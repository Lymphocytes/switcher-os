package os.switcher.link.app

import android.Manifest
import android.annotation.SuppressLint
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.*
import android.database.ContentObserver
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.drawable.Drawable
import android.media.*
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.Uri
import android.os.*
import android.provider.CallLog
import android.provider.ContactsContract
import android.provider.MediaStore
import android.telecom.TelecomManager
import android.telephony.TelephonyManager
import android.webkit.MimeTypeMap
import androidx.core.app.NotificationCompat
import androidx.core.content.FileProvider
import androidx.core.net.toUri
import os.switcher.link.core.*
import java.io.ByteArrayOutputStream
import java.io.File

/** Everything the phone tells the PC and does for it. */
object Phone : PhoneSide {
    private val app get() = App.me

    // ------------------------------------------------------------------ how the phone is doing

    fun facts(): Msg {
        val b = app.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
        val level = b?.let { it.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) * 100 / it.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1) } ?: -1
        val tm = app.getSystemService(TelephonyManager::class.java)
        val cm = app.getSystemService(ConnectivityManager::class.java); val nc = cm.getNetworkCapabilities(cm.activeNetwork)
        val am = app.getSystemService(AudioManager::class.java)
        val nm = app.getSystemService(NotificationManager::class.java)
        return item(
            "battery" to level, "charging" to ((b?.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) ?: 0) != 0),
            "carrier" to runCatching { tm.networkOperatorName }.getOrNull().orEmpty(), "bars" to (runCatching { tm.signalStrength?.level }.getOrNull() ?: -1),
            "net" to when { nc == null -> "none"; nc.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> "wifi"; nc.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> "mobile"; else -> "other" },
            "wifi" to wifiBars(cm), "ringer" to when (am.ringerMode) { AudioManager.RINGER_MODE_SILENT -> "silent"; AudioManager.RINGER_MODE_VIBRATE -> "vibrate"; else -> "on" },
            "dnd" to (nm.currentInterruptionFilter != NotificationManager.INTERRUPTION_FILTER_ALL && nm.currentInterruptionFilter != NotificationManager.INTERRUPTION_FILTER_UNKNOWN),
            "can" to can(), "maker" to Build.MANUFACTURER, "sw" to size.first, "sh" to size.second,
        )
    }

    /** The screen, held upright, so the PC can draw this phone in its own shape. */
    private val size: Pair<Int, Int> by lazy {
        val d = app.getSystemService(android.hardware.display.DisplayManager::class.java).getDisplay(android.view.Display.DEFAULT_DISPLAY).mode
        minOf(d.physicalWidth, d.physicalHeight) to maxOf(d.physicalWidth, d.physicalHeight)
    }

    private fun wifiBars(cm: ConnectivityManager): Int {
        @Suppress("DEPRECATION") val w = cm.allNetworks.mapNotNull(cm::getNetworkCapabilities).firstOrNull { it.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) } ?: return -1
        val s = w.signalStrength; return if (s == NetworkCapabilities.SIGNAL_STRENGTH_UNSPECIFIED) 3 else if (s > -60) 3 else if (s > -72) 2 else 1
    }

    /** What the person has allowed, so the PC can say what's missing instead of showing an empty list. */
    fun can(): List<String> = buildList {
        if (NotifyListener.allowed(app)) add("notifications")
        if (Hub.has(Manifest.permission.READ_SMS) && Hub.has(Manifest.permission.SEND_SMS)) add("messages")
        if (Hub.has(Manifest.permission.READ_CONTACTS)) add("contacts")
        if (Hub.has(Manifest.permission.READ_CALL_LOG)) add("calls")
        if (Hub.has(Manifest.permission.CALL_PHONE)) add("dial")
        if (photosAllowed()) add("photos")
        if (ControlService.live != null) add("control")
        if (app.getSystemService(NotificationManager::class.java).isNotificationPolicyAccessGranted) add("dnd")
        if (app.packageManager.hasSystemFeature("android.hardware.telephony")) add("sim")
    }

    fun photosAllowed() = if (Build.VERSION.SDK_INT >= 33) Hub.has(Manifest.permission.READ_MEDIA_IMAGES) || Build.VERSION.SDK_INT >= 34 && Hub.has("android.permission.READ_MEDIA_VISUAL_USER_SELECTED") else Hub.has(Manifest.permission.READ_EXTERNAL_STORAGE)

    // ------------------------------------------------------------------ noticing changes

    private val timer = Handler(HandlerThread("link watch").apply { start() }.looper)
    private fun soon(what: String, ms: Long = 600, run: () -> Unit) { timer.removeCallbacksAndMessages(what); timer.postDelayed(run, what, ms) }
    fun tellFacts() = soon("facts", 400) { if (Hub.link != null) Hub.send(Msg(msg("facts") + facts())) }

    private fun observer(what: String) = object : ContentObserver(timer) { override fun onChange(self: Boolean) = soon(what) { if (what == "contacts") Texts.forgetNames(); Hub.send(msg("changed", "what" to what)) } }
    private val observers = HashMap<String, ContentObserver>()

    private val news = object : BroadcastReceiver() {
        override fun onReceive(c: Context, i: Intent) {
            if (i.action == TelephonyManager.ACTION_PHONE_STATE_CHANGED) call(i) else if (i.action == Intent.ACTION_BATTERY_CHANGED) { val l = i.getIntExtra("level", -1) to i.getIntExtra("plugged", 0); if (l != lastBattery) { lastBattery = l; tellFacts() } } else tellFacts()
        }
    }
    private var lastBattery = 0 to 0

    fun watch(c: Context) {
        val f = IntentFilter().apply { addAction(Intent.ACTION_BATTERY_CHANGED); addAction(AudioManager.RINGER_MODE_CHANGED_ACTION); addAction(NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED); addAction(TelephonyManager.ACTION_PHONE_STATE_CHANGED) }
        c.registerReceiver(news, f)
        observe()
    }
    /** Starts watching whatever has been allowed by now. */
    fun observe() {
        fun add(what: String, uri: Uri, ok: Boolean) { if (ok && what !in observers) runCatching { val o = observer(what); app.contentResolver.registerContentObserver(uri, true, o); observers[what] = o } }
        add("messages", Uri.parse("content://mms-sms/"), Hub.has(Manifest.permission.READ_SMS))
        add("photos", MediaStore.Images.Media.EXTERNAL_CONTENT_URI, photosAllowed())
        add("calls", CallLog.Calls.CONTENT_URI, Hub.has(Manifest.permission.READ_CALL_LOG))
        add("contacts", ContactsContract.Contacts.CONTENT_URI, Hub.has(Manifest.permission.READ_CONTACTS))
    }
    fun unwatch(c: Context) { runCatching { c.unregisterReceiver(news) }; observers.values.forEach(app.contentResolver::unregisterContentObserver); observers.clear() }

    fun connected(link: Link) { Texts.forgetNames(); NotifyListener.live?.all(); Media.tell(true); if (lastCall != null) link.send(lastCall!!); link.send(Msg(msg("facts") + facts())); Sound.back(); Pad.back() }
    fun gone() { ring(false); ScreenService.live?.end(); Sound.stop(); ControlService.live?.release() }

    // ------------------------------------------------------------------ calls

    @Volatile private var lastCall: Msg? = null
    @Suppress("DEPRECATION")
    private fun call(i: Intent) {
        val s = i.getStringExtra(TelephonyManager.EXTRA_STATE) ?: return
        val hasNumber = i.hasExtra(TelephonyManager.EXTRA_INCOMING_NUMBER)
        if (!hasNumber && Hub.has(Manifest.permission.READ_CALL_LOG)) return // Android sends this twice; the second one has the number
        val n = i.getStringExtra(TelephonyManager.EXTRA_INCOMING_NUMBER).orEmpty()
        val state = when (s) { TelephonyManager.EXTRA_STATE_RINGING -> "ringing"; TelephonyManager.EXTRA_STATE_OFFHOOK -> "active"; else -> "idle" }
        val m = msg("call", "state" to state, "number" to n, "name" to if (n.isEmpty()) "" else Texts.name(n), "face" to (n.isNotEmpty() && Texts.who(n).second.isNotEmpty()))
        lastCall = m.takeIf { state != "idle" }
        Hub.send(m)
    }

    @SuppressLint("MissingPermission")
    private fun dial(number: String) {
        if (!Hub.has(Manifest.permission.CALL_PHONE)) throw Exception("Allow calls on the phone first")
        if (number.none { it.isDigit() }) throw Exception("That isn't a number")
        // *#...# codes can change settings or erase some phones; only plain numbers go through.
        if (number.any { it == '*' || it == '#' }) throw Exception("Dial codes with * or # on the phone itself")
        app.getSystemService(TelecomManager::class.java).placeCall(Uri.fromParts("tel", number, null), Bundle())
    }
    @SuppressLint("MissingPermission") @Suppress("DEPRECATION")
    private fun answer(yes: Boolean) {
        if (!Hub.has(Manifest.permission.ANSWER_PHONE_CALLS)) throw Exception("Allow calls on the phone first")
        val t = app.getSystemService(TelecomManager::class.java); if (yes) t.acceptRingingCall() else t.endCall()
    }

    // ------------------------------------------------------------------ what the PC asks for

    override fun ask(link: Link, what: String, m: Msg): Msg = when (what) {
        "facts" -> facts()
        "threads" -> Texts.threads(m.num("max", 60).toInt())
        "thread" -> Texts.thread(m.num("id"), m.num("max", 60).toInt())
        "sms" -> Texts.send(m.str("to"), m.str("text"))
        "contacts" -> Texts.contacts()
        "calls" -> Texts.calls(m.num("max", 80).toInt())
        "dial" -> { dial(m.str("number")); done() }
        "answer" -> { answer(true); done() }
        "hangup" -> { answer(false); done() }
        "photos" -> photos(m.num("from").toInt(), m.num("max", 60).toInt())
        "sendphoto" -> { sendPhoto(link, m.str("id")); done() }
        "apps" -> apps()
        "launch" -> { launch(m.str("pkg")); done() }
        "reply" -> { listener().reply(m.str("key"), m.str("text")); done() }
        "press" -> { listener().press(m.str("key"), m.num("i").toInt()); done() }
        "dnd" -> { dnd(m.flag("on")); done() }
        "ringer" -> { ringer(m.str("to")); done() }
        "clip" -> { setClip(m.str("text")); done() }
        "open" -> { open(m.str("url")); done() }
        else -> throw Exception("This phone's app is older than the PC's. Update it")
    }
    private fun done() = item("ok" to true)
    private fun listener() = NotifyListener.live ?: throw Exception("Allow notifications on the phone first")

    override fun message(link: Link, m: Msg) {
        when (m.str("t")) {
            "dismiss" -> NotifyListener.live?.dismiss(m.str("key"))
            "dismissAll" -> NotifyListener.live?.dismissAll()
            "media" -> App.ui.post { Media.press(m.str("do")) }
            "volume" -> Media.volume(m.num("step").toInt())
            "ring" -> ring(m.flag("on"))
            "file" -> receive(link, m)
            "screen" -> ScreenActivity.ask(link, m)
            "touch", "nav", "type" -> ControlService.live?.act(m)
            "look" -> Hub.dress(m.str("name", "main"), m.str("colors"))
            "forgotten" -> { Store.forget(link.pc.id); App.toast("${link.pc.name} removed this phone") }
            else -> Sound.message(m)
        }
    }

    override fun fast(d: ByteArray) = Sound.got(d)

    // ------------------------------------------------------------------ small things

    private var player: MediaPlayer? = null
    /** Rings loudly until it's found, also when the phone is on silent. */
    @Synchronized fun ring(on: Boolean) {
        val nm = app.getSystemService(NotificationManager::class.java)
        player?.let { runCatching { it.stop(); it.release() } }; player = null; nm.cancel(3)
        timer.removeCallbacksAndMessages("ring")
        if (!on) { Hub.send(msg("ringing", "on" to false)); return }
        val am = app.getSystemService(AudioManager::class.java)
        runCatching { am.setStreamVolume(AudioManager.STREAM_ALARM, am.getStreamMaxVolume(AudioManager.STREAM_ALARM), 0) }
        val uri = RingtoneManager.getActualDefaultRingtoneUri(app, RingtoneManager.TYPE_RINGTONE) ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM) ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION)
        player = MediaPlayer().apply { setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build()); setDataSource(app, uri); isLooping = true; prepare(); start() }
        val stop = PendingIntent.getBroadcast(app, 3, Intent(app, ButtonReceiver::class.java).setAction("stop ring"), PendingIntent.FLAG_IMMUTABLE)
        nm.notify(3, NotificationCompat.Builder(app, App.ASKS).setSmallIcon(R.drawable.ic_note).setContentTitle("Here I am").setContentText("Your PC is ringing this phone").setDeleteIntent(stop).setContentIntent(stop).addAction(0, "Stop", stop).setAutoCancel(true).build())
        Hub.send(msg("ringing", "on" to true))
        timer.postDelayed({ ring(false) }, "ring", 60000)
    }

    private fun dnd(on: Boolean) {
        val nm = app.getSystemService(NotificationManager::class.java)
        if (!nm.isNotificationPolicyAccessGranted) throw Exception("Allow Do Not Disturb on the phone first")
        nm.setInterruptionFilter(if (on) NotificationManager.INTERRUPTION_FILTER_PRIORITY else NotificationManager.INTERRUPTION_FILTER_ALL); tellFacts()
    }
    private fun ringer(to: String) {
        try { app.getSystemService(AudioManager::class.java).ringerMode = when (to) { "silent" -> AudioManager.RINGER_MODE_SILENT; "vibrate" -> AudioManager.RINGER_MODE_VIBRATE; else -> AudioManager.RINGER_MODE_NORMAL } }
        catch (e: SecurityException) { throw Exception("Allow Do Not Disturb on the phone first") }
    }

    @Volatile var clipFromPc = ""
    private fun setClip(t: String) { clipFromPc = t; App.ui.post { runCatching { app.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("From your PC", t)) } } }

    /** Starting something on screen from the background only works while the control permission is on; otherwise the phone shows a notification to tap. */
    fun show(i: Intent, title: String, text: String, id: Int = 4) {
        i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        val c = ControlService.live
        if (c != null || MainActivity.visible) { (c ?: app).startActivity(i); return }
        val p = PendingIntent.getActivity(app, id, i, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        app.getSystemService(NotificationManager::class.java).notify(id, NotificationCompat.Builder(app, App.ASKS).setSmallIcon(R.drawable.ic_note).setContentTitle(title).setContentText(text).setPriority(NotificationCompat.PRIORITY_MAX).setCategory(NotificationCompat.CATEGORY_CALL).setContentIntent(p).setAutoCancel(true).setTimeoutAfter(90000).build())
    }

    private fun open(url: String) { val u = url.toUri(); if (u.scheme != "https" && u.scheme != "http") throw Exception("Only web pages can be opened"); show(Intent(Intent.ACTION_VIEW, u), "Open from your PC", url) }

    private fun apps(): Msg {
        val pm = app.packageManager
        val l = pm.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0).filter { it.activityInfo.packageName != app.packageName }.distinctBy { it.activityInfo.packageName }
        return item("list" to l.map { item("pkg" to it.activityInfo.packageName, "name" to it.loadLabel(pm).toString()) }.sortedBy { it.str("name").lowercase() })
    }
    private fun launch(pkg: String) { show(app.packageManager.getLaunchIntentForPackage(pkg) ?: throw Exception("That app is gone"), NotifyListener.appName(app, pkg), "Tap to open it") }

    // ------------------------------------------------------------------ pictures

    private fun photos(from: Int, max: Int): Msg {
        if (!photosAllowed()) throw Exception("Allow photos on the phone first")
        val l = ArrayList<Msg>(); var total = 0
        app.contentResolver.query(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, arrayOf("_id", "_display_name", "date_added", "width", "height", "_size", "orientation", "bucket_display_name", "datetaken"), null, null, "date_added DESC, _id DESC")?.use { c ->
            total = c.count
            if (c.moveToPosition(from)) do { val turned = c.getInt(6) % 180 != 0
                l += item("id" to c.getLong(0).toString(), "name" to c.getString(1).orEmpty(), "time" to (c.getLong(8).takeIf { it > 0 } ?: (c.getLong(2) * 1000)), "w" to c.getInt(if (turned) 4 else 3), "h" to c.getInt(if (turned) 3 else 4), "size" to c.getLong(5), "album" to c.getString(7).orEmpty()) } while (l.size < max && c.moveToNext())
        }
        return item("total" to total, "from" to from, "list" to l)
    }

    private fun photoUri(id: String) = ContentUris.withAppendedId(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, id.toLong())

    /** A picture no bigger than size, upright. */
    private fun load(u: Uri, size: Int): Bitmap? = try {
        android.graphics.ImageDecoder.decodeBitmap(android.graphics.ImageDecoder.createSource(app.contentResolver, u)) { d, i, _ ->
            d.allocator = android.graphics.ImageDecoder.ALLOCATOR_SOFTWARE
            val k = minOf(1f, size.toFloat() / maxOf(i.size.width, i.size.height)); d.setTargetSize((i.size.width * k).toInt().coerceAtLeast(1), (i.size.height * k).toInt().coerceAtLeast(1))
        }
    } catch (e: Exception) { null }

    private fun jpg(b: Bitmap?, q: Int = 82) = b?.let { ByteArrayOutputStream().also { o -> it.compress(Bitmap.CompressFormat.JPEG, q, o) }.toByteArray() }
    private fun png(b: Bitmap?) = b?.let { ByteArrayOutputStream().also { o -> it.compress(Bitmap.CompressFormat.PNG, 100, o) }.toByteArray() }
    private fun draw(d: Drawable?, size: Int) = d?.let { Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888).also { b -> val c = Canvas(b); d.setBounds(0, 0, size, size); d.draw(c) } }
    private fun small(b: Bitmap?, size: Int) = b?.let { val k = minOf(1f, size.toFloat() / maxOf(it.width, it.height)); val s = if (it.config == Bitmap.Config.HARDWARE) it.copy(Bitmap.Config.ARGB_8888, false) else it; if (k < 1) Bitmap.createScaledBitmap(s, (s.width * k).toInt().coerceAtLeast(1), (s.height * k).toInt().coerceAtLeast(1), true) else s }

    override fun picture(what: String, key: String, size: Int): ByteArray? {
        val s = size.coerceIn(16, 4096)
        return when (what) {
            "thumb" -> { if (!photosAllowed()) return null; jpg(runCatching { app.contentResolver.loadThumbnail(photoUri(key), android.util.Size(s, s), null) }.getOrNull() ?: load(photoUri(key), s), 80) }
            "photo" -> if (photosAllowed()) jpg(load(photoUri(key), s), 88) else null
            "icon" -> png(draw(runCatching { app.packageManager.getApplicationIcon(key) }.getOrNull(), s))
            "face" -> { val u = Texts.who(key).second; if (u.isEmpty()) null else jpg(load(u.toUri(), s)) }
            "notice" -> png(draw(NotifyListener.live?.face(key)?.loadDrawable(app), s))
            "art" -> jpg(small(Media.art(), s))
            "mms" -> if (Hub.has(Manifest.permission.READ_SMS)) jpg(load("content://mms/part/${key.toLong()}".toUri(), s)) else null
            else -> null
        }
    }

    // ------------------------------------------------------------------ files

    private fun sendPhoto(link: Link, id: String) {
        if (!photosAllowed()) throw Exception("Allow photos on the phone first")
        send(link, open(photoUri(id)), "photo")
    }

    /** A file that's open for reading, so it can still be sent after the app that shared it is gone. */
    class Give(val name: String, val size: Long, val type: String, val from: java.io.InputStream)

    fun open(u: Uri): Give {
        var name = "file"; var size = -1L
        runCatching { app.contentResolver.query(u, arrayOf("_display_name", "_size"), null, null, null)?.use { if (it.moveToFirst()) { name = it.getString(0) ?: name; if (!it.isNull(1)) size = it.getLong(1) } } }
        val type = app.contentResolver.getType(u).orEmpty()
        if ('.' !in name) MimeTypeMap.getSingleton().getExtensionFromMimeType(type)?.let { name += ".$it" }
        return Give(name, size, type, app.contentResolver.openInputStream(u) ?: throw Exception("The file can't be opened"))
    }

    /** Gives a file to the PC and waits until it has all of it. */
    fun send(link: Link, g: Give, kind: String = "file", progress: (Float) -> Unit = {}) = g.from.use { f ->
        link.put("name" to g.name, "size" to g.size, "kind" to kind, "type" to g.type).use { w ->
            val b = ByteArray(64 * 1024); var n = 0L
            while (true) { val k = f.read(b); if (k < 0) break; w.write(Wire.RAW, b, 0, k); n += k; if (g.size > 0) progress(n.toFloat() / g.size) }
            w.write(msg("end", "size" to n))
            val a = w.readMsg(); if (a.str("t") != "ok") throw Exception(a.str("why", "The PC couldn't save it"))
        }
    }

    /** A file from the PC, saved in Downloads. */
    private fun receive(link: Link, m: Msg) {
        val name = m.str("name", "file").replace(Regex("""[\\/:*?"<>|\p{Cntrl}]"""), "_").trimStart('.').take(120).ifEmpty { "file" }; val size = m.num("size")
        if (size > app.filesDir.usableSpace - 50_000_000) throw Exception("The phone has no room for it")
        val r = app.contentResolver; val type = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"
        val u = r.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply { put("_display_name", name); put("mime_type", type); put("relative_path", Environment.DIRECTORY_DOWNLOADS + "/Link to Switch"); put("is_pending", 1) }) ?: throw Exception("The phone couldn't save it")
        var ok = false
        try {
            link.job(m.str("job")).use { w ->
                var n = 0L
                r.openOutputStream(u)!!.use { o -> while (true) { val f = w.read(); if (f.kind == Wire.JSON) break; o.write(f.data); n += f.data.size } }
                if (n != size) throw Exception("The file didn't arrive complete")
                r.update(u, ContentValues().apply { put("is_pending", 0) }, null, null); ok = true
                w.write(msg("ok")); runCatching { w.read() }
            }
        } finally { if (!ok) r.delete(u, null, null) }
        val view = PendingIntent.getActivity(app, u.hashCode(), Intent(Intent.ACTION_VIEW).setDataAndType(u, type).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        app.getSystemService(NotificationManager::class.java).notify(u.hashCode(), NotificationCompat.Builder(app, App.FILES).setSmallIcon(R.drawable.ic_note).setContentTitle(name).setContentText("From your PC, in Downloads").setContentIntent(view).setAutoCancel(true).build())
    }

    /** How far the files on their way to the PC are, 0 to 1, or null. */
    val sending = kotlinx.coroutines.flow.MutableStateFlow<Float?>(null)

    /** A link, a text or files for the PC, from another app's share button. [opened] is called when the files are open and that app may go. */
    fun share(text: String?, files: List<Uri>, opened: () -> Unit = {}): String {
        val l = Hub.link
        if (l == null) { opened(); return "The PC isn't linked right now" }
        if (files.isNotEmpty()) {
            Thread {
                val give = files.mapNotNull { runCatching { open(it) }.getOrNull() }; App.ui.post(opened)
                var n = 0
                try {
                    give.forEachIndexed { i, g -> send(l, g) { p -> sending.value = (i + p) / give.size }; n++ }
                    App.toast(if (give.size < files.size) "${files.size - give.size} couldn't be opened, $n sent" else if (n == 1) "Sent to ${l.pc.name}" else "$n files sent to ${l.pc.name}")
                } catch (e: Exception) { App.toast(if (n > 0) "Stopped after $n of ${files.size}: ${e.message}" else "Not sent: ${e.message}") }
                finally { sending.value = null; give.forEach { runCatching { it.from.close() } } }
            }.start()
            return "Sending to ${l.pc.name}"
        }
        opened()
        val t = text?.trim().orEmpty(); if (t.isEmpty()) return "There's nothing to send"
        val url = Regex("""https?://\S+""").find(t)?.value
        if (url != null && t.length < url.length + 200) l.send(msg("link", "url" to url)) else l.send(msg("clip", "text" to t.take(500_000)))
        return "Sent to ${l.pc.name}"
    }
}
