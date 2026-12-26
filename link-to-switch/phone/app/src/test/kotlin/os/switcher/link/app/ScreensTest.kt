package os.switcher.link.app

import android.graphics.Bitmap
import androidx.compose.ui.test.*
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File
import kotlin.test.*

/** Opens the real screens. With SHOTS=folder it also keeps pictures of them. */
@RunWith(RobolectricTestRunner::class) @GraphicsMode(GraphicsMode.Mode.NATIVE) @Config(sdk = [35], application = App::class, qualifiers = "w393dp-h851dp-440dpi")
class ScreensTest {
    @get:Rule val rule = createAndroidComposeRule<MainActivity>()
    private fun shot(n: String) { val d = System.getenv("SHOTS") ?: return; rule.waitForIdle(); val v = rule.activity.window.decorView; val b = Bitmap.createBitmap(v.width, v.height, Bitmap.Config.ARGB_8888); rule.runOnUiThread { v.draw(android.graphics.Canvas(b)) }; File(d, "$n.png").outputStream().use { b.compress(Bitmap.CompressFormat.PNG, 90, it) } }
    private fun open(p: Page) { rule.runOnUiThread { rule.activity.page.value = p }; rule.waitForIdle() }

    @Test fun settingsAndReport() {
        open(Page.Options); shot("settings")
        rule.onNodeWithText("Look for updates").performScrollTo().assertIsDisplayed()
        rule.onNodeWithText("Update by itself").performScrollTo().performClick(); assertFalse(Update.alone)
        rule.onNodeWithText("Report a problem").performScrollTo(); shot("settings2")
        rule.onNodeWithText("Report a problem").performClick(); shot("report1")
        rule.onNodeWithText("Sound or voice chat").performClick()
        rule.onNodeWithText("Open GitHub").performScrollTo().performClick(); assertNull(shadowOf(rule.activity).nextStartedActivity)
        rule.onNodeWithContentDescription("What happened").performScrollTo().performTextInput("Voice chat stops & crackles #2"); shot("report2")
        rule.onNodeWithText("Open GitHub").performScrollTo().performClick()
        val u = shadowOf(rule.activity).nextStartedActivity.data!!
        assertEquals("github.com", u.host); assertEquals("/Lymphocytes/switcher-os/issues/new", u.path)
        assertEquals("[Link to Switch] Voice chat stops & crackles #2", u.getQueryParameter("title"))
        val b = u.getQueryParameter("body")!!; println(b); assertTrue("Sound or voice chat" in b && "PC: none paired" in b)
        assertFalse(Store.name.length > 3 && Store.name != android.os.Build.MODEL && Store.name in b)
    }
    @Test fun looks() {
        Store.pcs = listOf(os.switcher.link.core.LinkedPc("aa", "Living room PC", "", "", emptyList(), 1))
        for ((n, l) in mapOf("main" to "main", "green" to "green", "orange" to ORANGE)) { rule.runOnUiThread { Hub.look.value = l; Hub.state.value = LinkState(Phase.Linked, "Living room PC") }; open(Page.Home); shot("home-$n"); open(Page.Play); shot("play-$n") }
    }
    private companion object { val ORANGE = System.getenv("LOOK") ?: "main" }
}
