package os.switcher.link.core

import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.*
import javax.net.ssl.*

/** The PC said no. [why] is one of: unknown, version, code, closed, busy, numbers, pc said no, timeout. */
class Refused(val why: String) : IOException("The PC said no: $why")

/** Connecting to the PC. Every call blocks; none belongs on the screen's thread. */
class Client(private val me: Me, private val sockets: () -> Socket = { Socket() }) {

    private class Pin(private val want: ByteArray?) : X509TrustManager {
        @Volatile var seen: ByteArray? = null
        override fun checkClientTrusted(c: Array<out X509Certificate>?, a: String?) = throw CertificateException("not used")
        override fun checkServerTrusted(c: Array<out X509Certificate>?, a: String?) {
            val f = sha256((c?.firstOrNull() ?: throw CertificateException("no certificate")).encoded)
            // The PC's certificate isn't signed by a company: the phone knows this exact one from pairing. Anything else is refused.
            if (want != null && !java.security.MessageDigest.isEqual(f, want)) throw CertificateException("This isn't the PC that was paired")
            seen = f
        }
        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
    }

    class Open(val wire: Wire, val fingerprint: ByteArray, val address: String, val socket: Socket)

    private fun tls(address: String, port: Int, fingerprint: ByteArray?, timeout: Int): Open {
        val raw = sockets()
        try {
            raw.tcpNoDelay = true
            raw.connect(InetSocketAddress(address, port), timeout)
            raw.soTimeout = 12000
            val pin = Pin(fingerprint)
            val ctx = SSLContext.getInstance("TLS").apply { init(null, arrayOf(pin), SecureRandom()) }
            val s = ctx.socketFactory.createSocket(raw, address, port, true) as SSLSocket
            s.enabledProtocols = arrayOf("TLSv1.3")
            s.startHandshake()
            return Open(Wire(s.inputStream, s.outputStream) { raw.close() }, pin.seen ?: throw IOException("no certificate"), address, raw)
        } catch (e: Throwable) { runCatching { raw.close() }; throw e }
    }

    /** Tries every address at nearly the same time and keeps the first that proves to be the right PC. */
    fun connect(addresses: List<String>, port: Int, fingerprint: ByteArray?, timeout: Int = 4000): Open {
        if (addresses.isEmpty()) throw IOException("No address for the PC")
        if (addresses.size == 1) return tls(addresses[0], port, fingerprint, timeout)
        val pool = Executors.newCachedThreadPool { r -> Thread(r, "link connect").apply { isDaemon = true } }
        val done = LinkedBlockingQueue<Result<Open>>()
        val won = java.util.concurrent.atomic.AtomicBoolean()
        try {
            addresses.forEachIndexed { i, a -> pool.execute {
                Thread.sleep(i * 120L)
                if (won.get()) return@execute
                val r = runCatching { tls(a, port, fingerprint, timeout) }
                if (r.isSuccess && !won.compareAndSet(false, true)) r.getOrThrow().wire.close() else done.put(r)
            } }
            var last: Throwable? = null
            repeat(addresses.size) { val r = done.poll(timeout + 14000L, TimeUnit.MILLISECONDS) ?: throw IOException("The PC didn't answer"); r.onSuccess { return it }; last = r.exceptionOrNull() }
            throw last ?: IOException("The PC didn't answer")
        } finally { pool.shutdown() }
    }

    private fun answer(w: Wire, want: String): Msg { val m = w.readMsg(65536); if (m.str("t") == "no") throw Refused(m.str("why")); if (m.str("t") != want) throw IOException("unexpected ${m.str("t")}"); return m }

    private fun linked(o: Open, m: Msg, addresses: List<String>, port: Int): LinkedPc =
        LinkedPc(m.str("pc"), m.str("name", "PC"), B64.to(o.fingerprint), m.str("key"), listOf(o.address) + (addresses - o.address), port)
            .also { if (it.key.length < 40) throw IOException("no key") }

    fun pair(l: PairLink): LinkedPc {
        val o = connect(l.addresses, l.port, B64.from(l.fingerprint))
        o.wire.use { w ->
            w.write(msg("pair", "v" to VERSION, "secret" to l.secret, "id" to me.id, "name" to me.name, "model" to me.model))
            return linked(o, answer(w, "paired"), l.addresses, l.port)
        }
    }

    /** Pairing without a camera. [confirm] shows the numbers and gives the person's answer. */
    fun pairByNumbers(address: String, port: Int, confirm: (numbers: String, pc: String) -> Boolean, pcName: String): LinkedPc {
        val o = connect(listOf(address), port, null)
        o.wire.use { w ->
            val mine = ByteArray(16).also { SecureRandom().nextBytes(it) }
            w.write(msg("pair?", "v" to VERSION, "commit" to B64.to(sha256(mine)), "id" to me.id, "name" to me.name, "model" to me.model))
            val theirs = B64.from(answer(w, "nonce").str("nonce"))
            if (theirs.size != 16) throw IOException("bad nonce")
            w.write(msg("nonce", "nonce" to B64.to(mine)))
            val yes = confirm(pairNumbers(o.fingerprint, mine, theirs), pcName)
            w.write(msg(if (yes) "yes" else "cancel"))
            if (!yes) throw Refused("phone said no")
            o.socket.soTimeout = 125000
            return linked(o, answer(w, "paired"), listOf(address), port)
        }
    }

    private fun hello(ch: String, pc: LinkedPc, more: Array<out Pair<String, Any?>>) =
        msg("hello", "v" to VERSION, "ch" to ch, "id" to me.id, "key" to pc.key, "name" to me.name, "model" to me.model, "app" to me.app, "android" to me.android, *more)

    /** The main connection. Returns it with the PC's welcome. */
    fun main(pc: LinkedPc, vararg more: Pair<String, Any?>): Pair<Open, Msg> {
        val o = connect(pc.addresses, pc.port, B64.from(pc.fingerprint))
        try { o.wire.write(hello("main", pc, more)); val m = answer(o.wire, "welcome"); o.socket.soTimeout = 35000; return o to m } catch (e: Throwable) { o.wire.close(); throw e }
    }

    /** Another connection next to the main one: "data", "job" or "put". */
    fun side(ch: String, pc: LinkedPc, address: String, vararg more: Pair<String, Any?>): Open {
        val o = connect(listOf(address), pc.port, B64.from(pc.fingerprint))
        try { o.wire.write(hello(ch, pc, more)); answer(o.wire, "welcome"); o.socket.soTimeout = 0; return o } catch (e: Throwable) { o.wire.close(); throw e }
    }

    companion object { const val VERSION = 1 }
}
