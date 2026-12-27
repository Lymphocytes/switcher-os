package os.switcher.link.app

import kotlin.test.*

class TypingTest {
    @Test fun `typing goes in at the cursor`() {
        assertEquals("abc" to 2, Typing.edit("ac", 1, 1, "b", 0))
        assertEquals("xc" to 1, Typing.edit("abc", 0, 2, "x", 0))
        assertEquals("abc" to 3, Typing.edit("ab", -1, -1, "c", 0))
        assertEquals("" to 0, Typing.edit("", 0, 0, "", 1))
    }

    @Test fun `backspace takes a whole emoji`() {
        assertEquals("a" to 1, Typing.edit("a😀", 3, 3, "", 1))
        assertEquals("ab" to 1, Typing.edit("a😀b", 3, 3, "", 1))
        assertEquals("a" to 1, Typing.edit("abc", 3, 3, "", 2))
    }

    @Test fun `dots are never taken for the password`() {
        assertEquals("", Typing.behind("••••", null))
        assertEquals("hun", Typing.behind("•••", "hun"))
        assertEquals("hun", Typing.behind(null, "hun"))
        assertEquals("", Typing.behind("", "hun"))
        var typed: String? = null; var box = ""
        for (c in "s3cret") { val (now, _) = Typing.edit(Typing.behind("•".repeat(box.length), typed), box.length, box.length, "$c", 0); typed = now; box = now }
        assertEquals("s3cret", box)
    }
}
