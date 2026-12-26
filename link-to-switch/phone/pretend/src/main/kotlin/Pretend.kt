// A phone that isn't one: made-up people and pictures, for trying the PC app. Arguments: the pairing link's address.
import os.switcher.link.core.*
import java.awt.*
import java.awt.geom.*
import java.awt.image.BufferedImage
import java.io.*
import java.net.InetSocketAddress
import javax.imageio.ImageIO

val now get() = System.currentTimeMillis()
const val MIN = 60_000L
fun jpg(w: Int, h: Int, seed: Int): ByteArray {
    val r = java.util.Random(seed.toLong()); val b = BufferedImage(w, h, BufferedImage.TYPE_INT_RGB); val g = b.createGraphics(); g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
    val hue = r.nextFloat(); g.paint = GradientPaint(0f, 0f, Color.getHSBColor(hue, .55f, .95f), 0f, h.toFloat(), Color.getHSBColor(hue + .12f, .7f, .45f)); g.fillRect(0, 0, w, h)
    g.color = Color(255, 244, 214); val s = w / 6; g.fillOval((w * (.2 + r.nextFloat() * .5)).toInt(), (h * .16).toInt(), s, s)
    for (i in 0..3) { val p = Path2D.Double(); val y0 = h * (.45 + i * .14); p.moveTo(0.0, h.toDouble()); p.lineTo(0.0, y0); var x = 0.0; while (x < w) { val nx = x + w * (.1 + r.nextDouble() * .15); p.quadTo((x + nx) / 2, y0 - h * r.nextDouble() * .16, nx, y0); x = nx }; p.lineTo(w.toDouble(), h.toDouble()); p.closePath(); g.color = Color.getHSBColor(hue + .3f + i * .03f, .5f, .55f - i * .12f); g.fill(p) }
    g.dispose(); return ByteArrayOutputStream().also { ImageIO.write(b, "jpg", it) }.toByteArray()
}
fun icon(size: Int, c: Int, letter: String): ByteArray { val b = BufferedImage(size, size, BufferedImage.TYPE_INT_ARGB); val g = b.createGraphics(); g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON); g.color = Color(c); g.fill(RoundRectangle2D.Double(0.0, 0.0, size.toDouble(), size.toDouble(), size * .45, size * .45)); g.color = Color.WHITE; g.font = Font("SansSerif", Font.BOLD, size * 6 / 10); val m = g.fontMetrics; g.drawString(letter, (size - m.stringWidth(letter)) / 2, (size + m.ascent - m.descent) / 2); g.dispose(); return ByteArrayOutputStream().also { ImageIO.write(b, "png", it) }.toByteArray() }

val apps = listOf(Triple("a.chat", "Chatter", 0x1fa855), Triple("a.mail", "Post", 0xd9483b), Triple("a.cal", "Calendar", 0x2f6fe4), Triple("a.music", "Tunes", 0x7b3ff2), Triple("a.maps", "Maps", 0x17a2a2), Triple("a.bank", "Bank", 0x1b2f6b), Triple("a.cam", "Camera", 0x555b66), Triple("a.clock", "Clock", 0xe08a00), Triple("a.game", "Block Party", 0xe0407b), Triple("a.photos", "Gallery", 0xf0b400), Triple("a.browse", "Browser", 0x3a86ff), Triple("a.notes", "Notes", 0xf2c14e))
class P(val name: String, val number: String, val face: Boolean)
val people = listOf(P("Priya Nair", "+1 555 010 2231", true), P("Mum", "+1 555 010 7788", true), P("Sam Okafor", "+1 555 010 4410", false), P("Jonas Weber", "+1 555 010 9034", true), P("Dentist", "+1 555 010 1200", false), P("Aiko Tan", "+1 555 010 6677", true), P("Marco Rossi", "+1 555 010 3095", false), P("Lena Fischer", "+1 555 010 8842", false), P("Work", "+1 555 010 5000", false), P("Zoe Carter", "+1 555 010 2718", true))
val chats = linkedMapOf(
    1L to mutableListOf(Triple(false, "Are we still on for tonight?", 95L), Triple(true, "Yes! 8 o'clock?", 92L), Triple(false, "Perfect. I'll bring the second controller and those crisps you like", 90L), Triple(true, "You're the best 😄", 60L), Triple(false, "Also, do you have the co-op one installed? It's a 60 GB download so maybe start it now, my connection took all of last night", 14L), Triple(false, "Leaving in ten", 3L)),
    2L to mutableListOf(Triple(false, "Happy holidays, love. Call me when you're up", 300L), Triple(true, "Will do ❤️", 280L)), 3L to mutableListOf(Triple(true, "Did the parcel arrive?", 1500L), Triple(false, "Just now, thanks", 1490L)), 5L to mutableListOf(Triple(false, "Reminder: your appointment is on 8 January at 09:40. Reply YES to confirm.", 4000L)))
fun who(id: Long) = people[(id - 1).toInt()]
var dnd = false; var ringer = "on"; var playing = true; var filming: File? = null
val notices = LinkedHashMap<String, Msg>()
fun note(key: String, app: Int, title: String, text: String, ago: Long, vararg more: Pair<String, Any?>) = item("key" to key, "pkg" to apps[app].first, "app" to apps[app].second, "title" to title, "text" to text, "time" to now - ago * MIN, "clear" to true, *more).also { notices[key] = it }
fun act(vararg t: String) = t.mapIndexed { i, s -> item("i" to i, "title" to s) }

object Fake : PhoneSide {
    @Volatile var link: Link? = null
    override fun message(link: Link, m: Msg) { println("MSG $m"); when (m.str("t")) {
        "dismiss" -> { notices.remove(m.str("key")); link.send(msg("notifGone", "key" to m.str("key"))) }
        "dismissAll" -> { notices.clear(); link.send(msg("notifs", "list" to emptyList<Msg>())) }
        "ring" -> link.send(msg("ringing", "on" to m.flag("on")))
        "media" -> { if (m.str("do") == "play") playing = !playing; media() }
        "file" -> link.job(m.str("job")).use { w -> var n = 0L; while (true) { val f = w.read(); if (f.kind == Wire.JSON) break; n += f.data.size }; println("FILE ${m.str("name")} $n of ${m.num("size")}"); w.write(msg("ok")); runCatching { w.read() } }
        "screen" -> { val f = filming ?: throw Exception("The phone said no"); link.job(m.str("job")).use { w -> film(w, f) } }
    } }
    fun media() = link?.send(msg("media", "on" to true, "title" to "Neon Harbour", "artist" to "The Night Ferries", "app" to "Tunes", "playing" to playing, "pos" to 73_000, "len" to 214_000, "art" to "77"))
    fun film(w: Wire, f: File) {
        val d = f.readBytes(); w.write(msg("format", "w" to 720, "h" to 1600, "control" to true)); var from = 0; val t0 = System.nanoTime(); var n = 0
        Thread { runCatching { while (true) println("SCREEN " + w.readMsg()) } }.start()
        try { while (true) { var i = from + 5; while (i + 4 < d.size && !(d[i].toInt() == 0 && d[i + 1].toInt() == 0 && d[i + 2].toInt() == 0 && d[i + 3].toInt() == 1 && d[i + 4].toInt() and 31 == 9)) i++
            val end = if (i + 4 >= d.size) d.size else i; val b = d.copyOfRange(from, end); val key = (0 until minOf(b.size - 4, 200)).any { b[it].toInt() == 0 && b[it + 1].toInt() == 0 && b[it + 2].toInt() == 1 && b[it + 3].toInt() and 31 == 5 }
            w.write(Wire.RAW, java.nio.ByteBuffer.allocate(5 + b.size).put(if (key) 2 else 0).putInt((n * 33)).put(b).array()); n++; val due = t0 + n * 33_333_333L; val s = (due - System.nanoTime()) / 1_000_000; if (s > 0) Thread.sleep(s); from = if (end == d.size) 0 else end } } catch (e: IOException) { }
    }
    override fun ask(link: Link, what: String, m: Msg): Msg = when (what) {
        "threads" -> item("list" to chats.entries.sortedBy { it.value.last().third }.map { (k, v) -> val p = who(k); item("id" to k, "time" to now - v.last().third * MIN, "to" to listOf(p.number), "name" to p.name, "text" to v.last().second, "read" to (k != 1L), "face" to p.face) })
        "thread" -> { val id = m.num("id"); item("id" to id, "list" to chats[id]!!.mapIndexed { i, x -> item("id" to "s$id-$i", "from" to who(id).name, "text" to x.second, "time" to now - x.third * MIN, "mine" to x.first, "state" to "", "pic" to if (id == 3L && i == 1) "7" else "") }) }
        "sms" -> { Thread.sleep(400); if (m.str("text") == "fail") throw Exception("The phone has no signal"); val id = people.indexOfFirst { it.number == m.str("to") } + 1L; if (id > 0) chats.getOrPut(id) { mutableListOf() } += Triple(true, m.str("text"), 0L); println("SMS ${m.str("to")} ${m.str("text")}"); item("ok" to true) }
        "contacts" -> item("list" to people.sortedBy { it.name }.map { item("name" to it.name, "number" to it.number, "face" to it.face) })
        "calls" -> item("list" to listOf(Triple(0, "missed", 25L), Triple(1, "in", 310L), Triple(2, "out", 1600L), Triple(4, "in", 3000L), Triple(5, "declined", 4300L), Triple(3, "out", 9000L)).map { (p, k, t) -> item("number" to people[p].number, "name" to people[p].name, "known" to true, "face" to people[p].face, "time" to now - t * MIN, "secs" to if (k in listOf("in", "out")) 40 + t else 0, "kind" to k) })
        "photos" -> { val f = m.num("from").toInt(); item("total" to 137, "list" to (f until minOf(137, f + m.num("max", 60).toInt())).map { i -> item("id" to "$i", "name" to "IMG_$i.jpg", "time" to now - i * 400 * MIN, "w" to if (i % 3 == 0) 1500 else 2000, "h" to if (i % 3 == 0) 2000 else 1500, "size" to 2_500_000, "album" to "Camera") }) }
        "sendphoto" -> { val d = jpg(2000, 1500, m.str("id").toInt()); link.put("name" to "IMG_${m.str("id")}.jpg", "size" to d.size, "kind" to "photo").use { w -> w.write(Wire.RAW, d); w.write(msg("end", "size" to d.size)); if (w.readMsg().str("t") != "ok") throw Exception("no") }; item("ok" to true) }
        "apps" -> item("list" to apps.sortedBy { it.second }.map { item("pkg" to it.first, "name" to it.second) })
        "dnd" -> { dnd = m.flag("on"); link.send(Msg(msg("facts") + facts())); item("ok" to true) }
        "ringer" -> { ringer = m.str("to"); link.send(Msg(msg("facts") + facts())); item("ok" to true) }
        "answer" -> { call("active"); item("ok" to true) }; "hangup" -> { call("idle"); item("ok" to true) }
        else -> { println("ASK $what $m"); item("ok" to true) }
    }
    fun call(s: String) = link?.send(msg("call", "state" to s, "number" to people[0].number, "name" to people[0].name, "face" to true))
    override fun picture(what: String, key: String, size: Int): ByteArray? = when (what) {
        "thumb" -> key.toInt().let { if (it % 3 == 0) jpg(270, 360, it) else jpg(360, 270, it) }
        "photo" -> key.toInt().let { if (it % 3 == 0) jpg(size * 3 / 4, size, it) else jpg(size, size * 3 / 4, it) }
        "icon" -> apps.firstOrNull { it.first == key }?.let { icon(size, it.third, it.second.take(1)) }
        "face", "notice" -> jpg(size, size, key.hashCode()); "art" -> jpg(size, size, 77); "mms" -> jpg(640, 480, 9)
        else -> null }
    @Volatile var heard = 0; var loud = 0.0; var cross = 0; var last = 0
    override fun fast(d: ByteArray) { if (d[0].toInt() != Fast.PC_SOUND) return; heard++; val b = java.nio.ByteBuffer.wrap(d).order(java.nio.ByteOrder.LITTLE_ENDIAN); var i = 5; while (i + 3 < d.size) { val v = b.getShort(i).toInt(); loud += v.toDouble() * v; if (last < 0 && v >= 0) cross++; last = v; i += 4 } }
    fun tone(hz: Double, secs: Double) { var n = 0; val t0 = System.nanoTime(); for (q in 1..(secs * 200).toInt()) { val b = java.nio.ByteBuffer.allocate(485).put(5).putInt((System.nanoTime() / 100_000 % 1_000_000_000).toInt()); b.order(java.nio.ByteOrder.LITTLE_ENDIAN); repeat(240) { b.putShort((Math.sin(n++ * hz * 2 * Math.PI / 48000) * 9000).toInt().toShort()) }; link?.fast(b.array()); val w = (t0 + q * 5_000_000L - System.nanoTime()) / 1_000_000; if (w > 0) Thread.sleep(w) } }
}
fun facts() = item("maker" to "Google", "sw" to 1080, "sh" to 2424, "battery" to 78, "charging" to false, "carrier" to "Northline", "bars" to 3, "net" to "wifi", "wifi" to 3, "ringer" to ringer, "dnd" to dnd, "can" to listOf("notifications", "messages", "contacts", "calls", "dial", "photos", "control", "dnd", "sim"))

fun main(a: Array<String>) {
    val me = Me("pretend-phone-" + a.getOrElse(1) { "0001" }.hashCode(), a.getOrElse(1) { "Pixel 9" }, "Pixel 9", 1, 36); val c = Client(me); val keep = File(a.getOrElse(2) { "/tmp/pretend.json" })
    val l = PairLink.read(a[0]); var pc = if (l != null) c.pair(l).also { keep.writeText(it.json().toString()); println("PAIRED ${it.name}") } else if (a[0] == "numbers") c.pairByNumbers("127.0.0.1", 47811, { n, _ -> println("NUMBERS $n"); true }, "PC").also { keep.writeText(it.json().toString()); println("PAIRED") } else LinkedPc.from(Wire.parse(keep.readBytes()))!!
    note("k5", 5, "Card payment", "You paid 12.40 at Corner Bakery", 190); note("k4", 2, "Dentist", "Tomorrow at 09:40, 12 Harbour Street", 120, "actions" to act("Snooze")); note("k3", 1, "Your order is on its way", "Parcel 4 of 4 left the depot this morning and should arrive between 14:00 and 16:00. You can follow the driver on the map, or ask them to leave it with a neighbour if you're out.", 48, "actions" to act("Archive", "Mark as read"))
    note("k2", 5, "Sign-in code", "Your code is 482913. Never share it with anyone.", 6, "code" to "482913"); note("k1", 0, "Priya Nair", "Leaving in ten", 3, "reply" to true, "face" to true, "actions" to act("Mark as read"))
    Thread { while (true) { val s = readlnOrNull()?.split(' ', limit = 2) ?: return@Thread; val k = Fake.link ?: continue
        runCatching { when (s[0]) {
            "note" -> k.send(Msg(msg("notif") + note("n${System.nanoTime()}", 0, "Sam Okafor", s.getOrElse(1) { "Anyone up for a quick match?" }, 0, "reply" to true)))
            "call" -> Fake.call(s.getOrElse(1) { "ringing" }); "clip" -> k.send(msg("clip", "text" to s[1])); "link" -> k.send(msg("link", "url" to s[1])); "hey" -> k.send(msg("hey"))
            "sms" -> { chats[2]!! += Triple(false, s[1], 0L); k.send(msg("changed", "what" to "messages")) }
            "film" -> filming = File(s[1]); "drop" -> k.close(); "raw" -> k.send(Wire.parse(s[1].toByteArray()))
            "put" -> { val size = s[1].toLong(); k.put("name" to "Holiday video.mp4", "size" to size, "kind" to "file").use { w -> val b = ByteArray(65536); var n = 0L; while (n < size) { val x = minOf(65536L, size - n).toInt(); w.write(Wire.RAW, b, 0, x); n += x }; w.write(msg("end", "size" to size)); println("PUT " + w.readMsg()) } }
            "evil" -> k.put("name" to s[1], "size" to 3, "kind" to "file").use { w -> w.write(Wire.RAW, ByteArray(3)); w.write(msg("end", "size" to 3)); println("PUT " + w.readMsg()) }
            "tone" -> { val x = s[1].split(' '); Thread { Fake.tone(x[0].toDouble(), x[1].toDouble()); println("TONE done") }.start() }
            "heard" -> { Fake.heard = 0; Fake.loud = 0.0; Fake.cross = 0; Thread.sleep(2000); println("HEARD ${Fake.heard} packets, level ${if (Fake.heard > 0) Math.sqrt(Fake.loud / (Fake.heard * 240)).toInt() else 0}, ${Fake.cross / 2} Hz") }
            "mouse" -> { val x = s[1].split(' ').map(String::toInt); k.fast(java.nio.ByteBuffer.allocate(26).put(3).putInt(x[0]).putInt(77).putInt(x[1]).putInt(x[2]).putInt(0).putInt(x[3]).put(x[4].toByte()).array()) }
            "quit" -> kotlin.system.exitProcess(0)
        } }.onFailure { println("ERR $it") } } }.apply { isDaemon = true }.start()
    while (true) {
        try { val k = Link(c, pc, Fake, "facts" to facts()); Fake.link = k; println("LINKED ${k.welcome}"); k.send(msg("notifs", "list" to notices.values.toList())); Fake.media(); k.run(); println("GONE") } catch (e: Refused) { println("REFUSED ${e.why}"); return } catch (e: IOException) { println("NO $e") }
        Fake.link = null; Thread.sleep(1500)
    }
}
