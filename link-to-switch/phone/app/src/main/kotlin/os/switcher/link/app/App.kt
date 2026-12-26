package os.switcher.link.app

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.widget.Toast
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import os.switcher.link.core.*
import java.security.SecureRandom

class App : Application() {
    override fun onCreate() {
        super.onCreate(); me = this; Report.watch()
        getSystemService(NotificationManager::class.java).createNotificationChannels(listOf(
            NotificationChannel(LINK, "Connection", NotificationManager.IMPORTANCE_LOW).apply { description = "Shown while this phone is linked to your PC"; setShowBadge(false) },
            NotificationChannel(ASKS, "From your PC", NotificationManager.IMPORTANCE_HIGH).apply { description = "Your PC asks for something, such as showing this screen" },
            NotificationChannel(FILES, "Files", NotificationManager.IMPORTANCE_DEFAULT).apply { description = "Files that arrived from your PC"; setSound(null, null) },
        ))
    }
    companion object {
        const val LINK = "link"; const val ASKS = "asks"; const val FILES = "files"
        lateinit var me: App private set
        val ui = Handler(Looper.getMainLooper())
        fun toast(t: String) { ui.post { Toast.makeText(me, t, Toast.LENGTH_SHORT).show() } }
    }
}

/** What this phone remembers. The keys for your PCs stay in the app's private storage and are left out of backups. */
object Store {
    private val p get() = App.me.getSharedPreferences("link", Context.MODE_PRIVATE)
    val id: String get() = p.getString("id", null) ?: ByteArray(16).also { SecureRandom().nextBytes(it) }.joinToString("") { "%02x".format(it) }.also { p.edit().putString("id", it).apply() }
    val name: String get() = Settings.Global.getString(App.me.contentResolver, Settings.Global.DEVICE_NAME)?.takeIf { it.isNotBlank() } ?: Build.MODEL
    var look: String get() = p.getString("look", "main")!!; set(v) = p.edit().putString("look", v).apply()
    val meNow get() = Me(id, name, Build.MODEL, BuildConfig.VERSION_CODE, Build.VERSION.SDK_INT)

    var pcs: List<LinkedPc>
        get() = runCatching { (Json.parseToJsonElement(p.getString("pcs", "[]")!!) as JsonArray).mapNotNull { LinkedPc.from(it as JsonObject) } }.getOrDefault(emptyList())
        set(v) = p.edit().putString("pcs", JsonArray(v.map { it.json() }).toString()).apply()
    /** Puts this PC first: it's the one to connect to. */
    fun put(pc: LinkedPc) { pcs = listOf(pc) + pcs.filter { it.id != pc.id } }
    fun update(pc: LinkedPc) { pcs = pcs.map { if (it.id == pc.id) pc else it } }
    fun forget(id: String) { pcs = pcs.filter { it.id != id } }

    fun on(key: String, or: Boolean = true) = p.getBoolean("on $key", or)
    fun set(key: String, v: Boolean) = p.edit().putBoolean("on $key", v).apply()
    fun str(key: String, or: String = "") = p.getString("s $key", or)!!
    fun set(key: String, v: String) = p.edit().putString("s $key", v).apply()
    /** Apps whose notifications stay on the phone. */
    var muted: Set<String> get() = p.getStringSet("muted", emptySet())!!; set(v) = p.edit().putStringSet("muted", v).apply()
}
