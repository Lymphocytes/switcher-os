package os.switcher.link.app

import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.*
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/** The looks of Switcher OS. The phone wears whichever one the PC has on. */
class Look(ink: Long, panel: Long, tile: Long, mist: Long, go: Long, goDeep: Long, plate: Long, val font: FontFamily, val head: FontFamily, icons: Int, val corner: Float, val scale: Float, knob: Long = 0, edge: Long = 0xffffffff) {
    val ink = Color(ink); val panel = Color(panel); val tile = Color(tile); val mist = Color(mist); val go = Color(go); val goDeep = Color(goDeep); val plate = Color(plate); val edge = Color(edge)
    val knob: Color? = if (knob == 0L) null else Color(knob); val icons = FontFamily(Font(icons)); private val iconFont = icons
    /** The same look in other colours. */
    fun tinted(c: List<Long>, corner: Float) = Look(c[0], c[1], c[2], c[3], c[4], c[5], c[6], font, head, iconFont, corner, scale, c[7], c[8])
    val text = Color(0xfff4f6ff); val bad = Color(0xffff7a6c); val warn = Color(0xffffb83d)
}

private fun fam(r: Int, b: Int) = FontFamily(Font(r, FontWeight.Normal), Font(b, FontWeight.Bold))
val looks: Map<String, Look> by lazy {
    mapOf(
        "main" to Look(0xff070d2b, 0xff0a1238, 0xff1a2766, 0xffb3bfec, 0xff23d366, 0xff0b8f42, 0xff1c5ce0, fam(R.font.f_main_r, R.font.f_main_b), fam(R.font.f_head_r, R.font.f_head_b), R.font.icons_fill, 1f, 1f),
        "green" to fam(R.font.f_green_r, R.font.f_green_b).let { Look(0xff0e0f10, 0xff17181a, 0xff2d2f32, 0xffbdc1c6, 0xff54b948, 0xff107c10, 0xff107c10, it, it, R.font.icons_regular, .5f, 1.04f, 0xff3b3e42) },
        "midnight" to fam(R.font.f_midnight_r, R.font.f_midnight_b).let { Look(0xff05070f, 0xff0b101d, 0xff19233a, 0xffaebbd4, 0xff3d9bff, 0xff0070d1, 0xff0062b8, it, it, R.font.icons_light, 1.1f, 1f, 0xff233252) },
        "slate" to fam(R.font.f_slate_r, R.font.f_slate_b).let { Look(0xff0e141b, 0xff171d25, 0xff23303e, 0xffa9b8c6, 0xff59bf40, 0xff3c8f2a, 0xff1a77d4, it, it, R.font.icons_fill, .35f, 1.04f, 0xff66c0f4) },
        "red" to fam(R.font.f_red_r, R.font.f_red_b).let { Look(0xff1b1b1d, 0xff28282b, 0xff3a3a3e, 0xffc4c4ca, 0xff00c3e3, 0xff008ba3, 0xffd3000f, it, it, R.font.icons_bold, 1.35f, .92f, 0xfff2f2f4, 0xff2fe3ff) },
    )
}
/** A look by name, or a usual one in colours of its own: "green|ink,panel,tile,mist,go,deep,plate,knob,edge,corner". */
fun lookOf(s: String): Look {
    val base = looks[s.substringBefore('|')] ?: looks.getValue("main"); val c = s.substringAfter('|', "").split(','); if (c.size != 10) return base
    val rgb = c.take(9).map { it.toLongOrNull(16)?.takeIf { v -> v in 0..0xffffff }?.or(0xff000000) ?: return base }
    return base.tinted(rgb, (c[9].toFloatOrNull() ?: return base).coerceIn(0f, 2f))
}
val LocalLook = compositionLocalOf<Look> { error("no look") }

enum class Hue(val knob: Long, val plate: Long) { Green(0xff2ddc70, 0xff0b8f42), Blue(0xff5aa2ff, 0xff1c5ce0), Violet(0xffab84ff, 0xff6b38e6), Pink(0xffff72b0, 0xffd02a78), Teal(0xff2ad4c4, 0xff07857f), Amber(0xffffb83d, 0xffb56400), Red(0xffff6a5a, 0xffcf3026), Grey(0xffaab6e6, 0xff47549a) }
@Composable fun Hue.knob() = LocalLook.current.knob ?: Color(knob)
@Composable fun Hue.plate() = if (LocalLook.current.knob == null) Color(plate) else if (this == Hue.Red) Color(0xffb3261e) else LocalLook.current.plate
@Composable fun shape(d: Dp) = RoundedCornerShape(d * LocalLook.current.corner)

@Composable fun T(s: String, size: TextUnit = 16.sp, bold: Boolean = false, color: Color = LocalLook.current.text, modifier: Modifier = Modifier, align: TextAlign = TextAlign.Start, lines: Int = Int.MAX_VALUE, head: Boolean = false) {
    val l = LocalLook.current
    BasicText(s, modifier, TextStyle(color = color, fontSize = size * l.scale, lineHeight = size * l.scale * 1.32f, fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal, fontFamily = if (head) l.head else l.font, textAlign = align), maxLines = lines, overflow = TextOverflow.Ellipsis)
}
/** A picture from the icon font. Never read aloud: the words next to it say it. */
@Composable fun Ic(glyph: Char, size: Dp = 24.dp, color: Color = LocalLook.current.text, modifier: Modifier = Modifier) {
    val l = LocalLook.current
    Box(modifier.size(size).clearAndSetSemantics {}, Alignment.Center) { BasicText(glyph.toString(), style = TextStyle(color = color, fontSize = with(androidx.compose.ui.platform.LocalDensity.current) { size.toSp() }, fontFamily = l.icons), softWrap = false, overflow = TextOverflow.Visible) }
}

@Composable fun Knob(glyph: Char, hue: Hue, size: Dp = 44.dp, lit: Boolean = false) {
    val l = LocalLook.current; val k = hue.knob()
    val ink = if (lit) hue.plate() else if (k.luminance() > .4f) l.ink else Color.White
    Box(Modifier.size(size).background(if (lit) Color.White else k, CircleShape), Alignment.Center) { Ic(glyph, size * .56f, ink) }
}

/** The lever from the start-up scene as an on/off switch. */
@Composable fun Lever(on: Boolean) {
    val l = LocalLook.current; val v by animateFloatAsState(if (on) 1f else 0f, label = "lever")
    Canvas(Modifier.size(56.dp, 40.dp)) {
        val k = density * .62f; val cx = size.width / 2; val y = size.height * .78f
        drawRoundRect(l.ink.copy(alpha = .75f), Offset(cx - 34 * k, y - 8 * k), androidx.compose.ui.geometry.Size(68 * k, 16 * k), androidx.compose.ui.geometry.CornerRadius(8 * k))
        drawRoundRect(l.go.copy(alpha = v), Offset(cx - 34 * k, y - 8 * k), androidx.compose.ui.geometry.Size(68 * k, 16 * k), androidx.compose.ui.geometry.CornerRadius(8 * k))
        val a = Math.toRadians((-40 + 80 * v).toDouble()); val e = Offset(cx + (Math.sin(a) * 36 * k).toFloat(), y - (Math.cos(a) * 36 * k).toFloat())
        drawLine(Color(0xffe8ecff), Offset(cx, y), e, 8 * k, StrokeCap.Round); drawCircle(lerp(l.mist, l.go, v), 14 * k, e)
    }
}

@Composable fun Press(onClick: () -> Unit, modifier: Modifier = Modifier, enabled: Boolean = true, lit: Color = LocalLook.current.plate, base: Color = LocalLook.current.tile, corner: Dp = 18.dp, role: Role = Role.Button, content: @Composable BoxScope.(Boolean) -> Unit) {
    val i = remember { MutableInteractionSource() }; val down by i.collectIsPressedAsState()
    val c by animateColorAsState(if (down) lit else base, label = "press"); val f = LocalLook.current.edge
    var focus by remember { mutableStateOf(false) }
    Box(modifier.clip(shape(corner)).background(c).then(if (focus) Modifier.border(2.dp, f, shape(corner)) else Modifier).onFocusChanged { focus = it.isFocused }.clickable(i, null, enabled, role = role, onClick = onClick), content = { content(down) })
}
