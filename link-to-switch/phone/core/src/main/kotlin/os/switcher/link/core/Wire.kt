package os.switcher.link.core

import kotlinx.serialization.json.*
import java.io.*

/** Reading and making messages. A missing or odd value gives the fallback instead of an error. */
typealias Msg = JsonObject

fun JsonObject.str(k: String, or: String = ""): String = (this[k] as? JsonPrimitive)?.takeIf { it.isString }?.content ?: or
fun JsonObject.num(k: String, or: Long = 0): Long = (this[k] as? JsonPrimitive)?.let { it.longOrNull ?: it.doubleOrNull?.toLong() } ?: or
fun JsonObject.dbl(k: String, or: Double = 0.0): Double = (this[k] as? JsonPrimitive)?.doubleOrNull ?: or
fun JsonObject.flag(k: String, or: Boolean = false): Boolean = (this[k] as? JsonPrimitive)?.booleanOrNull ?: or
fun JsonObject.obj(k: String): JsonObject? = this[k] as? JsonObject
fun JsonObject.list(k: String): List<JsonObject> = (this[k] as? JsonArray)?.filterIsInstance<JsonObject>() ?: emptyList()
fun JsonObject.strings(k: String): List<String> = (this[k] as? JsonArray)?.mapNotNull { (it as? JsonPrimitive)?.contentOrNull } ?: emptyList()

private fun el(v: Any?): JsonElement = when (v) {
    null -> JsonNull
    is JsonElement -> v
    is String -> JsonPrimitive(v)
    is Number -> JsonPrimitive(v)
    is Boolean -> JsonPrimitive(v)
    is Collection<*> -> JsonArray(v.map(::el))
    else -> JsonPrimitive(v.toString())
}

fun msg(t: String, vararg more: Pair<String, Any?>): Msg = item("t" to t, *more)
fun item(vararg more: Pair<String, Any?>): JsonObject = JsonObject(more.associateTo(LinkedHashMap()) { (k, v) -> k to el(v) })

/** One encrypted connection cut into frames: length (4 bytes), kind (1 byte), content. One thread reads, any thread may write. */
class Wire(input: InputStream, output: OutputStream, private val onClose: () -> Unit) : Closeable {
    private val i = DataInputStream(BufferedInputStream(input, 64 * 1024))
    private val o = output
    @Volatile var closed = false; private set

    class Frame(val kind: Int, val data: ByteArray)

    fun read(max: Int = MAX): Frame {
        val n = i.readInt()
        if (n < 0 || n > max) throw IOException("frame of $n bytes")
        val k = i.readUnsignedByte()
        val d = ByteArray(n); i.readFully(d)
        return Frame(k, d)
    }

    fun readMsg(max: Int = MAX): Msg = read(max).let { if (it.kind != JSON) throw IOException("expected a message"); parse(it.data) }

    fun write(kind: Int, d: ByteArray, off: Int = 0, len: Int = d.size) {
        val b = ByteArray(len + 5)
        b[0] = (len ushr 24).toByte(); b[1] = (len ushr 16).toByte(); b[2] = (len ushr 8).toByte(); b[3] = len.toByte(); b[4] = kind.toByte()
        System.arraycopy(d, off, b, 5, len)
        synchronized(o) { o.write(b); o.flush() }
    }

    fun write(m: Msg) = write(JSON, m.toString().toByteArray())

    override fun close() { if (!closed) { closed = true; runCatching(onClose) } }

    companion object {
        const val MAX = 8 * 1024 * 1024
        const val JSON = 0
        const val RAW = 1
        fun parse(d: ByteArray): Msg = try { Json.parseToJsonElement(String(d)) as JsonObject } catch (e: Exception) { throw IOException("bad message", e) }
    }
}
