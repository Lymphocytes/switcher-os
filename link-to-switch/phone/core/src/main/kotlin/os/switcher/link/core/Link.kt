package os.switcher.link.core

import java.io.Closeable
import java.io.IOException
import java.nio.ByteBuffer
import java.util.concurrent.*

/** What the phone does for the PC. Every call comes in on a background thread. */
interface PhoneSide {
    /** Any message that isn't one of the below. */
    fun message(link: Link, m: Msg)
    /** A question; the result is sent back. Throw to answer with an error. */
    fun ask(link: Link, what: String, m: Msg): Msg
    /** A picture: "thumb", "photo", "icon" and so on. Null when there is none. */
    fun picture(what: String, key: String, size: Int): ByteArray?
    fun fast(d: ByteArray)
}

/** A live connection with the PC: one main line, one for pictures and a quick lane, until [closed]. */
class Link(private val client: Client, val pc: LinkedPc, private val side: PhoneSide, vararg hello: Pair<String, Any?>) : Closeable {
    val address: String; val welcome: Msg
    private val main: Wire
    private val out = LinkedBlockingQueue<Pair<Int, ByteArray>>(4000)
    val lane: FastLane
    private val work = ThreadPoolExecutor(4, 4, 30, TimeUnit.SECONDS, LinkedBlockingQueue()) { r -> Thread(r, "link work").apply { isDaemon = true } }.apply { allowCoreThreadTimeOut(true) }
    private val pictures = LinkedBlockingDeque<Msg>()
    @Volatile var closed = false; private set

    init {
        val (o, w) = client.main(pc, *hello)
        main = o.wire; address = o.address; welcome = w
        val u = w.obj("udp") ?: throw IOException("no quick lane")
        lane = FastLane(address, u.num("port").toInt(), u.num("s").toInt(), B64.from(u.str("up")), B64.from(u.str("down")), side::fast)
        thread("link out") { while (!closed) { val m = out.poll(10, TimeUnit.SECONDS) ?: (Wire.JSON to msg("beat").toString().toByteArray()); main.write(m.first, m.second) } }
        thread("link pictures") {
            var data: Wire? = null
            try {
                while (!closed) {
                    val g = pictures.poll(5, TimeUnit.SECONDS) ?: continue
                    val d = runCatching { side.picture(g.str("what"), g.str("key"), g.num("size").toInt()) }.getOrNull()
                    if (d == null || d.isEmpty() || d.size > Wire.MAX - 8) { send(msg("none", "n" to g.num("n"))); continue }
                    if (data == null || data.closed) data = client.side("data", pc, address).wire
                    data.write(Wire.RAW, ByteBuffer.allocate(8 + d.size).putLong(g.num("n")).put(d).array())
                }
            } finally { data?.close() }
        }
    }

    private fun thread(name: String, run: () -> Unit) = Thread({ try { run() } catch (e: Exception) { close() } }, name).apply { isDaemon = true; start() }

    /** Reads until the connection ends. Call on a thread of its own. */
    fun run() {
        try {
            while (!closed) {
                val f = main.read()
                if (f.kind == Wire.RAW) { if (f.data.isNotEmpty() && f.data[0].toInt() != Fast.PONG) side.fast(f.data); continue }
                val m = Wire.parse(f.data)
                when (m.str("t")) {
                    "beat" -> {}
                    "get" -> pictures.putFirst(m) // newest first: what's on the PC's screen now matters most
                    "ask" -> work.execute {
                        val a = try { side.ask(this, m.str("what"), m) } catch (e: Exception) { item("error" to (e.message ?: e.javaClass.simpleName)) }
                        send(Msg(mapOf<String, kotlinx.serialization.json.JsonElement>() + a + msg("answer", "n" to m.num("n"))))
                    }
                    else -> work.execute { try { side.message(this, m) } catch (e: Exception) { if (m.str("job").isNotEmpty()) send(msg("nojob", "job" to m.str("job"), "why" to (e.message ?: "It didn't work"))) } }
                }
            }
        } catch (e: IOException) { } finally { close() }
    }

    fun send(m: Msg) { if (!closed && !out.offer(Wire.JSON to m.toString().toByteArray())) close() }

    /** Touch, controller and sound. Goes over UDP when that works. */
    fun fast(d: ByteArray) { if (lane.works) lane.send(d) else if (!closed && out.size < 60) out.offer(Wire.RAW to d) }

    /** Opens the connection the PC asked for with a job number. */
    fun job(id: String): Wire = client.side("job", pc, address, "job" to id).wire
    /** Opens a connection to give the PC a file. */
    fun put(vararg about: Pair<String, Any?>): Wire = client.side("put", pc, address, *about).wire

    override fun close() { if (closed) return; closed = true; main.close(); lane.close(); work.shutdown() }
}
