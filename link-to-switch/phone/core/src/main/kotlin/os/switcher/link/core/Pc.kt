package os.switcher.link.core

import java.net.URLDecoder
import java.security.MessageDigest
import java.util.Base64

object B64 {
    fun to(d: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(d)
    fun from(s: String): ByteArray = try { Base64.getUrlDecoder().decode(s.trimEnd('=')) } catch (e: IllegalArgumentException) { ByteArray(0) }
}

/** What the QR code on the PC says: where the PC is, who it is, and the one-time secret that lets this phone in. */
data class PairLink(val addresses: List<String>, val port: Int, val fingerprint: String, val secret: String, val name: String) {
    companion object {
        /** Reads the code's whole address (or only the part after #). Null when it isn't one of ours. */
        fun read(text: String): PairLink? {
            val part = text.substringAfter('#', text.substringAfter('?', "")).trim()
            val m = part.split('&').mapNotNull { p -> p.split('=', limit = 2).takeIf { it.size == 2 }?.let { it[0] to it[1] } }.toMap()
            if (m["v"] != "1") return null
            val f = m["f"] ?: return null; val s = m["s"] ?: return null
            if (B64.from(f).size != 32 || B64.from(s).size != 16) return null
            val a = (m["a"] ?: "").split(',').map { it.trim() }.filter { ip -> ip.matches(Regex("""\d{1,3}(\.\d{1,3}){3}""")) }.take(6)
            val p = m["p"]?.toIntOrNull()?.takeIf { it in 1..65535 } ?: return null
            if (a.isEmpty()) return null
            val n = runCatching { URLDecoder.decode(m["n"] ?: "", "UTF-8") }.getOrDefault("").filter { !it.isISOControl() }.take(60)
            return PairLink(a, p, f, s, n.ifBlank { "PC" })
        }
    }
}

/** A PC this phone is linked to. */
data class LinkedPc(val id: String, val name: String, val fingerprint: String, val key: String, val addresses: List<String>, val port: Int) {
    fun json() = item("id" to id, "name" to name, "f" to fingerprint, "key" to key, "a" to addresses, "p" to port)
    companion object {
        fun from(o: Msg): LinkedPc? = LinkedPc(o.str("id"), o.str("name"), o.str("f"), o.str("key"), o.strings("a"), o.num("p").toInt()).takeIf { it.id.isNotEmpty() && it.key.isNotEmpty() && it.port in 1..65535 }
    }
}

/** This phone, as it introduces itself. */
data class Me(val id: String, val name: String, val model: String, val app: Int, val android: Int)

fun sha256(vararg parts: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").let { d -> parts.forEach(d::update); d.digest() }

/** The six numbers both screens show when pairing without a QR code. */
fun pairNumbers(fingerprint: ByteArray, mine: ByteArray, theirs: ByteArray): String {
    val h = sha256("LTS1".toByteArray(), fingerprint, mine, theirs)
    val n = ((h[0].toLong() and 255) shl 24) or ((h[1].toLong() and 255) shl 16) or ((h[2].toLong() and 255) shl 8) or (h[3].toLong() and 255)
    return (n % 1_000_000).toString().padStart(6, '0')
}
