package os.switcher.link.app

import android.content.Intent
import android.net.Uri
import android.os.Build
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import os.switcher.link.core.Releases
import java.io.File

/** Report a problem: pick what's wrong, say more, see all of it, then GitHub opens with the issue filled in. Nothing is sent before the person presses the button there. */
object Report {
    class Kind(val glyph: Char, val hue: Hue, val name: String)
    val kinds = listOf(Kind('\uE8EA', Hue.Blue, "Linking or pairing"), Kind('\uEA8F', Hue.Amber, "Notifications, texts or calls"), Kind('\uE7F4', Hue.Teal, "The phone's screen"), Kind('\uE7FC', Hue.Green, "Phone as a controller or touchpad"),
        Kind('\uE767', Hue.Violet, "Sound or voice chat"), Kind('\uE8B7', Hue.Pink, "Files, photos or copying"), Kind('\uE946', Hue.Grey, "Something else, or an idea"))

    private val crash get() = File(App.me.filesDir, "crash.txt")
    /** Keeps the last crash on the phone, so a report can say where it went wrong. */
    fun watch() {
        val old = Thread.getDefaultUncaughtExceptionHandler()
        Thread.setDefaultUncaughtExceptionHandler { t, e ->
            // Only kinds and places: the message of an error can hold a name or a number.
            runCatching { val b = StringBuilder("Version ${BuildConfig.VERSION_NAME}\n"); var x: Throwable? = e; repeat(3) { x?.let { y -> b.append(y.javaClass.name).append('\n'); y.stackTrace.take(8).forEach { s -> b.append("  ").append(s).append('\n') }; x = y.cause } }; crash.writeText(b.toString().take(2500)) }
            old?.uncaughtException(t, e)
        }
    }
    fun facts(allowed: List<Permit>): String = buildString {
        append("App: Link to Switch ${BuildConfig.VERSION_NAME} on the phone\n")
        append("Phone: ${Build.MANUFACTURER} ${Build.MODEL}, Android ${Build.VERSION.RELEASE}\n")
        append("PC: ${if (Store.pcs.isEmpty()) "none paired" else if (Hub.link != null) "linked" else "not linked"}\n")
        append("Not allowed: ${allowed.filter { !it.on }.joinToString { it.title }.ifEmpty { "nothing" }}")
        runCatching { if (crash.exists()) append("\n\nLast crash:\n" + crash.readText().trim().take(1500)) }
    }
    fun body(kind: String, said: String, facts: String) = "**About:** $kind\n\n$said\n\n```\n$facts\n```\n"
    fun url(kind: String, said: String, facts: String): String {
        val one = said.replace('\n', ' ').let { if (it.length > 60) it.take(60) + "…" else it }; var s = said
        while (true) { val u = "https://github.com/${Releases.REPO}/issues/new?title=${Uri.encode("[Link to Switch] $one")}&body=${Uri.encode(body(kind, s, facts))}"; if (u.length < 7000 || s.length < 100) return u; s = s.take(s.length * 3 / 4) }
    }
}

@Composable fun ReportScreen(a: MainActivity) {
    var kind by rememberSaveable { mutableIntStateOf(-1) }; var said by rememberSaveable { mutableStateOf("") }; val l = LocalLook.current
    val back = { if (kind >= 0) kind = -1 else a.page.value = Page.Options }
    androidx.activity.compose.BackHandler { back() }
    Screen("Report a problem", back) {
        if (kind < 0) { T("What is it about?", 18.sp, true); Report.kinds.forEachIndexed { i, k -> Line(k.glyph, k.hue, k.name) { kind = i } }; return@Screen }
        val k = Report.kinds[kind]; val facts = remember { Report.facts(allows(a)) }
        T(k.name, 18.sp, true); T("What happened? Leave out names and numbers.", 16.sp, color = l.mist)
        BasicTextField(said, { said = it.take(3000) }, Modifier.fillMaxWidth().heightIn(min = 120.dp).clip(shape(18.dp)).background(l.tile).padding(16.dp).semantics { contentDescription = "What happened" },
            textStyle = TextStyle(color = l.text, fontSize = 17.sp, fontFamily = l.font), cursorBrush = SolidColor(l.go))
        T("This goes with it", 16.sp, true, color = l.mist)
        T(facts, 14.sp, color = l.mist, modifier = Modifier.fillMaxWidth().clip(shape(18.dp)).background(l.panel).padding(16.dp))
        T("It becomes a public issue on GitHub. Your browser opens with it filled in, and you press Create there. You need a GitHub account.", 15.sp, color = l.mist)
        Big("Open GitHub", '\uE8A7', Hue.Green) { if (said.isBlank()) App.toast("Say what happened first") else runCatching { a.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(Report.url(k.name, said.trim(), facts)))) }.onFailure { App.toast("No browser opened") } }
    }
}
