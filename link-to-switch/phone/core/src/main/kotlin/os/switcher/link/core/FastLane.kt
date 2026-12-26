package os.switcher.link.core

import java.io.Closeable
import java.net.*
import java.nio.ByteBuffer
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

object Fast { const val PING = 1; const val PONG = 2; const val TOUCH = 3; const val PAD = 4; const val MIC = 5; const val PC_SOUND = 6; const val PHONE_SOUND = 7 }

/** Seals and opens the quick packets. Each direction has its own key, and a packet number is never used twice. */
class FastCrypt(private val session: Int, up: ByteArray, down: ByteArray) {
    private val upKey = SecretKeySpec(up, "AES"); private val downKey = SecretKeySpec(down, "AES")
    private val seal = Cipher.getInstance("AES/GCM/NoPadding"); private val open = Cipher.getInstance("AES/GCM/NoPadding")
    private var next = 0L; private var seen = 0L; private var window = 0L

    @Synchronized fun seal(plain: ByteArray): ByteArray {
        val head = ByteBuffer.allocate(13).put(0x4C).putInt(session).putLong(++next).array()
        seal.init(Cipher.ENCRYPT_MODE, upKey, GCMParameterSpec(128, nonce(next)))
        seal.updateAAD(head)
        return head + seal.doFinal(plain)
    }

    fun open(p: ByteArray, len: Int): ByteArray? = synchronized(open) {
        if (len < 29 || p[0].toInt() != 0x4C) return null
        val b = ByteBuffer.wrap(p, 0, len); b.get(); if (b.int != session) return null
        val n = b.long
        if (n <= 0 || n + 63 < seen || n <= seen && (window ushr (seen - n).toInt() and 1L) != 0L) return null
        val plain = try {
            open.init(Cipher.DECRYPT_MODE, downKey, GCMParameterSpec(128, nonce(n)))
            open.updateAAD(p, 0, 13); open.doFinal(p, 13, len - 13)
        } catch (e: java.security.GeneralSecurityException) { return null }
        if (n > seen) { val d = n - seen; window = if (d >= 64) 1 else (window shl d.toInt()) or 1; seen = n } else window = window or (1L shl (seen - n).toInt())
        plain
    }

    private fun nonce(n: Long) = ByteBuffer.allocate(12).putInt(0).putLong(n).array()
}

/** The UDP side of a connection. [works] turns true once the PC answers over it. */
class FastLane(address: String, port: Int, session: Int, up: ByteArray, down: ByteArray, private val got: (ByteArray) -> Unit, socket: DatagramSocket = DatagramSocket()) : Closeable {
    private val s = socket
    private val to = InetSocketAddress(address, port)
    private val c = FastCrypt(session, up, down)
    @Volatile private var lastPong = 0L
    /** Round trip of the last ping in milliseconds, or -1. */
    @Volatile var ping = -1; private set
    @Volatile var closed = false; private set
    val works get() = lastPong != 0L && System.nanoTime() / 1_000_000 - lastPong < 4000

    init {
        runCatching { s.receiveBufferSize = 1 shl 19; s.trafficClass = 0xB8 } // "voice" priority on Wi-Fi
        Thread({
            val b = ByteArray(2048); val p = DatagramPacket(b, b.size)
            while (!closed) {
                try { p.length = b.size; s.receive(p) } catch (e: Exception) { if (closed || s.isClosed) return@Thread; Thread.sleep(20); continue }
                val d = c.open(b, p.length) ?: continue
                if (d.isEmpty()) continue
                if (d[0].toInt() == Fast.PONG && d.size >= 9) { val now = System.nanoTime(); lastPong = now / 1_000_000; ping = ((now - ByteBuffer.wrap(d, 1, 8).long) / 1_000_000).toInt().coerceIn(0, 9999) }
                else try { got(d) } catch (e: Exception) { }
            }
        }, "link udp").apply { isDaemon = true; start() }
        Thread({ while (!closed) { send(ByteBuffer.allocate(9).put(Fast.PING.toByte()).putLong(System.nanoTime()).array()); try { Thread.sleep(if (works) 1500 else 700) } catch (e: InterruptedException) { return@Thread } } }, "link ping").apply { isDaemon = true; start() }
    }

    fun send(plain: ByteArray): Boolean = try { val d = c.seal(plain); s.send(DatagramPacket(d, d.size, to)); true } catch (e: Exception) { false }

    override fun close() { closed = true; s.close() }
}

/** Finding PCs on the network: asks everyone, and the ones running Link to Switch answer with their name. */
data class FoundPc(val id: String, val name: String, val address: String, val port: Int, val pairing: Boolean)

object Finder {
    fun find(ms: Int = 1500, port: Int = 47811, extra: List<InetAddress> = emptyList(), socket: DatagramSocket = DatagramSocket(), found: (FoundPc) -> Unit) {
        socket.use { s ->
            s.broadcast = true; s.soTimeout = 150
            val ask = "LTS?1".toByteArray(); val seen = HashSet<String>()
            val end = System.nanoTime() + ms * 1_000_000L; var next = 0L
            val b = ByteArray(1500); val p = DatagramPacket(b, b.size)
            while (System.nanoTime() < end) {
                if (System.nanoTime() >= next) {
                    next = System.nanoTime() + 500_000_000L
                    (broadcasts() + extra).distinct().forEach { runCatching { s.send(DatagramPacket(ask, ask.size, it, port)) } }
                }
                try { p.length = b.size; s.receive(p) } catch (e: SocketTimeoutException) { continue }
                val t = String(b, 0, p.length)
                if (!t.startsWith("LTS!1")) continue
                val m = runCatching { Wire.parse(t.substring(5).toByteArray()) }.getOrNull() ?: continue
                val a = p.address.hostAddress ?: continue
                if (seen.add(m.str("id") + a)) found(FoundPc(m.str("id"), m.str("name", "PC").filter { !it.isISOControl() }.take(60), a, m.num("port").toInt().takeIf { it in 1..65535 } ?: continue, m.flag("pair")))
            }
        }
    }

    private fun broadcasts(): List<InetAddress> = runCatching {
        NetworkInterface.getNetworkInterfaces().toList().filter { it.isUp && !it.isLoopback }.flatMap { it.interfaceAddresses }.mapNotNull { it.broadcast }
    }.getOrDefault(emptyList()) + InetAddress.getByName("255.255.255.255")
}
