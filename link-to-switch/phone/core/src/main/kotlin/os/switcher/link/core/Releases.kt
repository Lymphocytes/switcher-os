package os.switcher.link.core

import kotlinx.serialization.json.*

/** Finds the newest Link to Switch among the releases on GitHub. Its files sit in the releases of Switcher OS and carry their own version in their name: LinkToSwitch-1.2.apk. The release's own number says nothing about them. The PC app has the same rules. */
object Releases {
    const val REPO = "Lymphocytes/switcher-os"
    const val API = "https://api.github.com/repos/$REPO/releases?per_page=50"; const val FILES = "https://github.com/$REPO/releases/download/"
    data class Found(val version: String, val url: String, val sha256: String, val size: Long)

    /** 1.2 becomes [1, 2, 0]; anything that isn't a plain version becomes null. */
    fun read(v: String): List<Int>? = v.split('.').takeIf { it.size in 2..3 && it.all { n -> n.length in 1..6 && n.all { c -> c in '0'..'9' } } }?.map { it.toInt() }?.let { it + List(3 - it.size) { 0 } }
    fun above(a: List<Int>, b: List<Int>): Boolean { for (i in 0..2) if (a[i] != b[i]) return a[i] > b[i]; return false }

    /** The newest app above a version, in any published release. Drafts, try-outs, files from elsewhere and files without a checksum don't count. */
    fun newest(json: String, have: String): Found? {
        var best: Found? = null; var top = read(have) ?: return null
        for (r in Json.parseToJsonElement(json) as? JsonArray ?: return null) {
            if (r !is JsonObject || r.yes("draft") || r.yes("prerelease")) continue
            for (a in r["assets"] as? JsonArray ?: continue) {
                if (a !is JsonObject) continue
                val name = a.text("name")?.takeIf { it.startsWith("LinkToSwitch-") && it.endsWith(".apk") }?.removePrefix("LinkToSwitch-")?.removeSuffix(".apk") ?: continue
                val v = read(name)?.takeIf { above(it, top) } ?: continue
                val u = a.text("browser_download_url")?.takeIf { it.startsWith(FILES) } ?: continue
                val h = a.text("digest")?.lowercase()?.takeIf { Regex("sha256:[0-9a-f]{64}").matches(it) } ?: continue
                val n = (a["size"] as? JsonPrimitive)?.longOrNull?.takeIf { it in 1..200_000_000 } ?: continue
                best = Found(name, u, h.removePrefix("sha256:"), n); top = v
            }
        }
        return best
    }
    private fun JsonObject.yes(k: String) = (this[k] as? JsonPrimitive)?.booleanOrNull == true
    private fun JsonObject.text(k: String) = (this[k] as? JsonPrimitive)?.takeIf { it.isString }?.content
}
