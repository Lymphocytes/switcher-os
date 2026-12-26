package os.switcher.link.app

import android.app.Activity
import android.app.PendingIntent
import android.content.ClipboardManager
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.service.quicksettings.TileService
import android.widget.Toast
import os.switcher.link.core.*

/** The share button of any app: gives the PC a file, a link or a text. */
class ShareActivity : Activity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        @Suppress("DEPRECATION") val files = when (intent.action) { Intent.ACTION_SEND_MULTIPLE -> intent.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM).orEmpty(); else -> listOfNotNull(intent.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)) }
            // Another app can't use this door to have our own private files sent.
            .filter { it.scheme == "content" && it.authority != "$packageName.files" }
        val say = if (Store.pcs.isEmpty()) "Link your PC first" else Phone.share(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString(), files) { finish() }
        Toast.makeText(this, say, Toast.LENGTH_SHORT).show()
        if (Store.pcs.isEmpty()) startActivity(Intent(this, MainActivity::class.java))
        // The right to read the files ends with this screen, so it stays (unseen) until they're open.
        if (Store.pcs.isEmpty()) finish()
    }
}

/** Android only shows the clipboard to the app in front, so this comes to the front for a moment. */
class ClipActivity : Activity() {
    private var done = false
    override fun onWindowFocusChanged(has: Boolean) {
        super.onWindowFocusChanged(has)
        if (!has || done) return
        done = true
        val t = getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this)?.toString().orEmpty()
        val l = Hub.link
        Toast.makeText(this, when { l == null -> "The PC isn't linked right now"; t.isEmpty() -> "Copy something first"; else -> { l.send(msg("clip", "text" to t.take(500_000))); "Copied to ${l.pc.name}" } }, Toast.LENGTH_SHORT).show()
        finish()
    }
}

class ClipTile : TileService() {
    override fun onClick() {
        val i = Intent(this, ClipActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        if (Build.VERSION.SDK_INT >= 34) startActivityAndCollapse(PendingIntent.getActivity(this, 7, i, PendingIntent.FLAG_IMMUTABLE)) else @Suppress("DEPRECATION", "StartActivityAndCollapseDeprecated") startActivityAndCollapse(i)
    }
}
