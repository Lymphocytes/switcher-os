import os.switcher.link.core.Releases
import kotlin.test.*

class ReleasesTest {
    private val h = "sha256:" + "ab".repeat(32)
    private fun file(name: String, url: String = Releases.FILES + "v2.0.1/$name", digest: String? = h, size: Long = 5) = """{"name":"$name","browser_download_url":"$url","digest":${digest?.let { "\"$it\"" }},"size":$size}"""
    private fun rel(tag: String, vararg files: String, more: String = "") = """{"tag_name":"$tag"$more,"assets":[${files.joinToString(",")}]}"""
    private fun find(vararg r: String, have: String = "1.1") = Releases.newest(r.joinToString(",", "[", "]"), have)?.version

    @Test fun picksTheNewestFile() = assertEquals("1.10", find(rel("v2.0.1", file("SwitcherOS-Setup.exe"), file("LinkToSwitch-1.2.apk"), file("LinkToSwitch-PC-3.0.zip")), rel("v2.0.2", file("LinkToSwitch-1.10.apk")), rel("v2.0.3", file("SwitcherOS-Setup.exe"))))
    @Test fun theReleaseNumberSaysNothing() { assertNull(find(rel("v2.0.1", file("SwitcherOS-Setup.exe"), file("LinkToSwitch-1.1.apk")))); assertNull(find(rel("v9.0"))); assertNull(find()) }
    @Test fun leavesOutTheRest() = assertNull(find(rel("v3", file("LinkToSwitch-9.0.apk"), more = ""","draft":true"""), rel("v3", file("LinkToSwitch-9.0.apk"), more = ""","prerelease":true"""),
        rel("v3", file("LinkToSwitch-9.0.apk", url = "https://example.com/LinkToSwitch-9.0.apk"), file("LinkToSwitch-9.0.apk", digest = null), file("LinkToSwitch-9.0.apk", digest = "sha256:12"), file("LinkToSwitch-9.0.apk", size = 0),
            file("LinkToSwitch-9.x.apk"), file("LinkToSwitch-9.0-beta.apk"), file("LinkToSwitch-.apk"), file("LinkToSwitch.apk"), file("LinkToSwitch-9.apk"), file("LinkToSwitch-PC-9.0.zip"), file("LinkToSwitch-PC-9.0.apk"))))
    @Test fun survivesNonsense() { assertNull(Releases.newest("""{"message":"rate limit"}""", "1.1")); assertNull(Releases.newest("[1,null,{}]", "1.1")) }
}
