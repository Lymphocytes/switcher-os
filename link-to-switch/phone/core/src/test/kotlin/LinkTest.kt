import os.switcher.link.core.*
import java.io.File
import java.net.*
import java.util.concurrent.*
import kotlin.test.*

/** The phone's connection code against the real PC code (started as a program of its own). */
class PcProcess(dir: String? = null, port: Int = 0) : AutoCloseable {
    private val p = ProcessBuilder(listOf("dotnet", (System.getenv("LINK_TEST_PC") ?: "../../pc/LinkTest/bin/Debug/net8.0/LinkTest.dll")) + (dir?.let { listOf(it, "$port") } ?: emptyList())).redirectError(ProcessBuilder.Redirect.DISCARD).start()
    private val q = LinkedBlockingQueue<String>(); private val o = p.outputStream.bufferedWriter()
    private val held = ArrayList<String>()
    init { Thread { p.inputStream.bufferedReader().forEachLine { q.put(it) } }.apply { isDaemon = true; start() } }
    fun wait(prefix: String, s: Long = 15): String {
        held.indexOfFirst { it.startsWith(prefix) }.takeIf { it >= 0 }?.let { return held.removeAt(it).substring(prefix.length).trim() }
        val end = System.nanoTime() + s * 1_000_000_000
        while (true) { val l = q.poll(end - System.nanoTime(), TimeUnit.NANOSECONDS) ?: fail("nothing starting with $prefix; saw $held"); if (l.startsWith(prefix)) return l.substring(prefix.length).trim(); held.add(l) }
    }
    fun tell(s: String) { o.write(s + "\n"); o.flush() }
    fun ask(s: String, prefix: String) = run { tell(s); wait(prefix) }
    val ready = wait("READY").split(" ")
    val port = ready[0].toInt(); val fp = ready[1]; val web = ready[2].toInt(); val dir = ready[3]
    fun link() = PairLink.read(ask("link", "LINK"))!!
    override fun close() { p.destroyForcibly(); p.waitFor() }
}

class LinkTest {
    val me = Me("0123456789abcdef0123", "My phone", "Pixel 9", 1, 36)
    val c = Client(me)
    open class Side : PhoneSide {
        val got = LinkedBlockingQueue<Msg>(); val fasts = LinkedBlockingQueue<ByteArray>()
        override fun message(link: Link, m: Msg) {
            if (m.str("t") == "file") {
                if (m.str("name") == "refuse") throw Exception("No room")
                link.job(m.str("job")).use { w ->
                    val b = java.io.ByteArrayOutputStream()
                    while (true) { val f = w.read(); if (f.kind == Wire.JSON) break; b.write(f.data) }
                    w.write(msg("ok", "sha" to sha256(b.toByteArray()).joinToString("") { "%02X".format(it) }))
                    w.read()
                }
            } else got.put(m)
        }
        override fun ask(link: Link, what: String, m: Msg): Msg = when (what) { "boom" -> throw Exception("Not allowed"); "slow" -> { Thread.sleep(7000); item() } else -> item("what" to what, "big" to "é".repeat(m.num("n2").toInt())) }
        override fun picture(what: String, key: String, size: Int) = if (what == "echo") "echo$key".toByteArray() else if (what == "none") null else ByteArray(key.toInt()) { it.toByte() }
        override fun fast(d: ByteArray) { fasts.put(d) }
    }
    fun open(pc: LinkedPc, s: PhoneSide = Side()): Link = Link(c, pc, s).also { l -> Thread { l.run() }.apply { isDaemon = true; start() } }
    fun until(s: Int = 10, what: () -> Boolean) { val e = System.nanoTime() + s * 1_000_000_000L; while (!what()) { if (System.nanoTime() > e) fail("took too long"); Thread.sleep(20) } }

    @Test fun `QR code pairs once and only while open`() = PcProcess().use { p ->
        val l = p.link()
        assertEquals("Test PC ä", l.name); assertEquals(p.fp, l.fingerprint)
        assertEquals("code", assertFailsWith<Refused> { c.pair(l.copy(secret = B64.to(ByteArray(16)))) }.why)
        assertFails { c.pair(l.copy(fingerprint = B64.to(ByteArray(32)))) }          // someone posing as the PC
        val pc = c.pair(l)
        assertEquals("Test PC ä", pc.name); assertEquals("My phone|Pixel 9", p.wait("PAIRED"))
        assertEquals("code", assertFailsWith<Refused> { c.pair(l) }.why)               // the same code again
        val l2 = p.link(); p.ask("unpair", "OK")
        assertEquals("code", assertFailsWith<Refused> { c.pair(l2) }.why)              // page closed
        assertEquals("unknown", assertFailsWith<Refused> { c.main(pc.copy(key = "x".repeat(43))) }.why)
        assertEquals("unknown", assertFailsWith<Refused> { Client(me.copy(id = "ffffffffffffffffffff")).main(pc) }.why)
        assertNull(PairLink.read("https://example.com/#v=1&a=1.2.3.4")); assertNull(PairLink.read("hello"))
        assertEquals(pc, LinkedPc.from(Wire.parse(pc.json().toString().toByteArray())))
    }

    @Test fun `matching numbers pair without a camera`() = PcProcess().use { p ->
        assertEquals("closed", assertFailsWith<Refused> { c.pairByNumbers("127.0.0.1", p.port, { _, _ -> true }, "x") }.why)
        p.ask("numbers yes", "OK"); var shown = ""
        val pc = c.pairByNumbers("127.0.0.1", p.port, { n, _ -> shown = n; true }, "x")
        assertEquals(shown, p.wait("NUMBERS").take(6)); assertEquals(6, shown.length)
        open(pc).use { p.wait("CONNECTED") }
        p.ask("numbers no", "OK"); assertEquals("pc said no", assertFailsWith<Refused> { c.pairByNumbers("127.0.0.1", p.port, { _, _ -> true }, "x") }.why)
        p.ask("numbers wait", "OK"); assertEquals("phone said no", assertFailsWith<Refused> { c.pairByNumbers("127.0.0.1", p.port, { _, _ -> false }, "x") }.why)
        // someone in between has another certificate, so the numbers differ
        assertNotEquals(pairNumbers(ByteArray(32) { 1 }, ByteArray(16), ByteArray(16)), pairNumbers(ByteArray(32) { 2 }, ByteArray(16), ByteArray(16)))
    }

    @Test fun `messages questions pictures and files`() = PcProcess().use { p ->
        val side = Side(); val pc = c.pair(p.link()); val l = open(pc, side); p.wait("CONNECTED")
        assertEquals("Switcher", l.welcome.str("look"))
        l.send(msg("notif", "title" to "Hé 🎮", "n" to 5, "list" to listOf(item("a" to true)))); assertEquals("""{"t":"notif","title":"Hé 🎮","n":5,"list":[{"a":true}]}""", Wire.parse(p.wait("MSG").toByteArray()).toString())
        p.ask("""send {"t":"clip","text":"abc"}""", "OK"); assertEquals("abc", side.got.poll(5, TimeUnit.SECONDS)!!.str("text"))
        assertEquals(300000, Wire.parse(p.ask("""ask hi {"n2":300000}""", "ANSWER").toByteArray()).str("big").length)
        assertEquals("Not allowed", Wire.parse(p.ask("ask boom", "ANSWER").toByteArray()).str("error"))
        assertTrue(p.ask("ask slow", "ERROR").startsWith("TimeoutException"))
        assertTrue(p.ask("get size 5000000", "GOT").startsWith("5000000 ")); assertTrue(p.ask("get none x", "GOT").startsWith("0 "))
        assertEquals("good", p.ask("manyget", "MANY"))
        assertEquals("good", p.ask("file 20000003 a.bin", "FILE")); assertEquals("good", p.ask("file 0 empty", "FILE"))
        assertEquals("IOException No room", p.ask("file 5 refuse", "ERROR"))
        val b = ByteArray(9_000_001) { (it * 7).toByte() }
        l.put("name" to "foto.jpg", "size" to b.size).use { w -> var o = 0; while (o < b.size) { val n = minOf(65536, b.size - o); w.write(Wire.RAW, b, o, n); o += n }; assertEquals(sha256(b).joinToString("") { "%02X".format(it) }, w.readMsg().str("sha")) }
        assertEquals("foto.jpg 9000001", p.wait("PUT"))
        l.close(); p.wait("GONE"); Unit
    }

    @Test fun `quick lane works over UDP and falls back when it's blocked`() = PcProcess().use { p ->
        val side = Side(); val l = open(c.pair(p.link()), side); p.wait("CONNECTED")
        until { l.lane.works }; assertTrue(l.lane.ping in 0..200)
        repeat(500) { l.fast(byteArrayOf(4, it.toByte())); if (it % 20 == 0) Thread.sleep(1) }
        until { side.fasts.size > 490 }
        p.ask("deafudp", "OK"); until { !l.lane.works }
        side.fasts.clear(); repeat(10) { l.fast(byteArrayOf(4, 9)); Thread.sleep(5) }; until { side.fasts.size == 10 }
        l.close()
    }

    @Test fun `forged and repeated quick packets are ignored`() {
        val up = ByteArray(32) { 1 }; val a = FastCrypt(7, up, up); val b = FastCrypt(7, up, up)
        val p1 = a.seal(byteArrayOf(1, 2)); val p2 = a.seal(byteArrayOf(3))
        assertContentEquals(byteArrayOf(3), b.open(p2, p2.size)); assertContentEquals(byteArrayOf(1, 2), b.open(p1, p1.size))
        assertNull(b.open(p1, p1.size)); assertNull(b.open(p2, p2.size))
        val p3 = a.seal(byteArrayOf(5)); p3[14] = (p3[14] + 1).toByte(); assertNull(b.open(p3, p3.size))
        repeat(100) { a.seal(byteArrayOf(0)) }; val late = a.seal(byteArrayOf(9)); repeat(70) { val x = a.seal(byteArrayOf(0)); b.open(x, x.size) }; assertNull(b.open(late, late.size))
        assertNull(b.open(ByteArray(5), 5))
    }

    @Test fun `coming back replaces the old connection and a restart keeps the pairing`() {
        val (pc, dir) = PcProcess().use { p ->
            val pc = c.pair(p.link()); val a = open(pc); p.wait("CONNECTED"); val b = open(pc); p.wait("CONNECTED")
            until { a.closed }; assertFalse(b.closed); assertEquals("1 1", p.ask("count", "COUNT")); pc to p.dir
        }
        PcProcess(dir, pc.port).use { p ->
            assertEquals(pc.fingerprint, p.fp); val side = Side(); val l = open(pc, side); p.wait("CONNECTED")
            p.ask("forget", "OK"); until { l.closed }; assertEquals("forgotten", side.got.poll(3, TimeUnit.SECONDS)!!.str("t"))
            assertEquals("unknown", assertFailsWith<Refused> { c.main(pc) }.why)
        }
    }

    @Test fun `noise on the ports does no harm`() = PcProcess().use { p ->
        val l = p.link(); val rnd = java.util.Random(4)
        val socks = (0 until 60).mapNotNull { runCatching { Socket("127.0.0.1", p.port).apply { getOutputStream().write(ByteArray(300).also(rnd::nextBytes)) } }.getOrNull() }
        DatagramSocket().use { s -> repeat(300) { val b = ByteArray(rnd.nextInt(200) + 1).also(rnd::nextBytes); if (it % 2 == 0) b[0] = 0x4C; s.send(DatagramPacket(b, b.size, InetAddress.getLoopbackAddress(), p.port)) } }
        Thread.sleep(300); socks.forEach { runCatching { it.close() } }; Thread.sleep(300)
        val pc = c.pair(l); open(pc).use { until { it.lane.works } }
        val found = ArrayList<FoundPc>(); Finder.find(600, p.port, listOf(InetAddress.getLoopbackAddress())) { synchronized(found) { found.add(it) } }
        assertTrue(found.any { it.name == "Test PC ä" && it.id == pc.id })
    }

    @Test fun `the app can be downloaded only while pairing is open`() = PcProcess().use { p ->
        p.link(); val u = URI("http://127.0.0.1:${p.web}/LinkToSwitch.apk").toURL()
        fun get(url: URL, range: String? = null) = (url.openConnection(Proxy.NO_PROXY) as HttpURLConnection).apply { range?.let { setRequestProperty("Range", it) } }
        val all = get(u).inputStream.readBytes(); assertContentEquals(File(p.dir, "a.apk").readBytes(), all)
        get(u, "bytes=1000000-").let { assertEquals(206, it.responseCode); assertContentEquals(all.copyOfRange(1000000, all.size), it.inputStream.readBytes()) }
        assertEquals(404, get(URI("http://127.0.0.1:${p.web}/../phones.json").toURL()).responseCode)
        p.ask("unpair", "OK"); assertFails { get(u).inputStream.readBytes() }; Unit
    }

    @Test fun `several addresses find the right PC quickly`() = PcProcess().use { p ->
        val pc = c.pair(p.link()); val t = System.nanoTime()
        val o = c.connect(listOf("203.0.113.9", "127.0.0.2", "127.0.0.1"), pc.port, B64.from(pc.fingerprint)); o.wire.close()
        assertTrue((System.nanoTime() - t) / 1e9 < 3)
    }
}
