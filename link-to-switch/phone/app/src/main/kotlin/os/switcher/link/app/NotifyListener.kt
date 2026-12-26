package os.switcher.link.app

import android.app.Notification
import android.app.RemoteInput
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.os.Bundle
import android.provider.Settings
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import os.switcher.link.core.*

/** Passes this phone's notifications to the PC, and does there what the PC asks: dismiss, press a button, answer. */
class NotifyListener : NotificationListenerService() {
    override fun onListenerConnected() { live = this; all(); Media.watch(this) }
    override fun onListenerDisconnected() { live = null; Media.unwatch() }
    override fun onDestroy() { live = null; Media.unwatch(); super.onDestroy() }

    override fun onNotificationPosted(n: StatusBarNotification) { if (wanted(n)) Hub.send(Msg(msg("notif") + describe(n))) }
    override fun onNotificationRemoved(n: StatusBarNotification) { Hub.send(msg("notifGone", "key" to n.key)) }

    /** Everything that's there now, for a PC that just connected. */
    fun all() {
        val l = runCatching { activeNotifications?.toList() }.getOrNull().orEmpty().filter(::wanted).sortedBy { it.postTime }.takeLast(60)
        Hub.send(msg("notifs", "list" to l.map(::describe)))
    }

    private fun wanted(n: StatusBarNotification): Boolean {
        val x = n.notification
        if (!Store.on("notifications") || n.packageName == packageName || n.packageName in Store.muted) return false
        if (n.isOngoing || x.flags and Notification.FLAG_GROUP_SUMMARY != 0 || x.category == Notification.CATEGORY_TRANSPORT || x.category == Notification.CATEGORY_SERVICE) return false
        val r = Ranking(); if (currentRanking?.getRanking(n.key, r) == true && r.importance <= android.app.NotificationManager.IMPORTANCE_MIN) return false
        return title(x).isNotEmpty() || text(x).isNotEmpty()
    }

    private fun title(n: Notification) = (n.extras.getCharSequence(Notification.EXTRA_CONVERSATION_TITLE) ?: n.extras.getCharSequence(Notification.EXTRA_TITLE))?.toString().orEmpty().take(200)
    private fun text(n: Notification): String {
        val e = n.extras
        @Suppress("DEPRECATION") val chat = e.getParcelableArray(Notification.EXTRA_MESSAGES)
        if (chat != null && chat.isNotEmpty()) {
            val group = e.getCharSequence(Notification.EXTRA_CONVERSATION_TITLE) != null
            return Notification.MessagingStyle.Message.getMessagesFromBundleArray(chat).takeLast(4).joinToString("\n") { m -> (if (group) m.senderPerson?.name?.let { "$it: " }.orEmpty() else "") + (m.text ?: "") }.take(2000)
        }
        return (e.getCharSequence(Notification.EXTRA_BIG_TEXT) ?: e.getCharSequence(Notification.EXTRA_TEXT) ?: e.getCharSequenceArray(Notification.EXTRA_TEXT_LINES)?.joinToString("\n"))?.toString().orEmpty().take(2000)
    }

    private fun describe(s: StatusBarNotification): Msg {
        val n = s.notification
        return item(
            "key" to s.key, "pkg" to s.packageName, "app" to appName(this, s.packageName), "title" to title(n), "text" to text(n), "time" to s.postTime,
            "reply" to (answer(n) != null), "clear" to s.isClearable, "face" to (n.getLargeIcon() != null), "code" to code(text(n)),
            "quiet" to (Ranking().let { r -> currentRanking?.getRanking(s.key, r) == true && r.importance < android.app.NotificationManager.IMPORTANCE_DEFAULT }),
            "actions" to n.actions.orEmpty().mapIndexedNotNull { i, a -> if (a.remoteInputs?.any { it.allowFreeFormInput } == true || a.title.isNullOrBlank()) null else item("i" to i, "title" to a.title.toString().take(40)) }.take(3),
        )
    }

    /** A sign-in code in the text, so the PC can offer to copy it. */
    private fun code(t: String): String = if (!Regex("code|pin|otp|verif|passcode|código|kód", RegexOption.IGNORE_CASE).containsMatchIn(t)) "" else Regex("""(?<![\d$€£.,-])\d{4,8}(?![\d.,%-]*\d)""").find(t)?.value.orEmpty()

    private fun answer(n: Notification) = n.actions.orEmpty().firstOrNull { a -> a.remoteInputs?.any { it.allowFreeFormInput } == true }
    private fun find(key: String) = runCatching { getActiveNotifications(arrayOf(key)) }.getOrNull()?.firstOrNull() ?: throw Exception("That notification is gone")

    fun dismiss(key: String) = cancelNotification(key)
    fun dismissAll() = cancelAllNotifications()
    fun press(key: String, i: Int) { find(key).notification.actions?.getOrNull(i)?.actionIntent?.send() ?: throw Exception("That button is gone") }
    fun reply(key: String, text: String) {
        val a = answer(find(key).notification) ?: throw Exception("This one can't be answered")
        val fill = Intent().addFlags(Intent.FLAG_RECEIVER_FOREGROUND); val b = Bundle()
        a.remoteInputs.filter { it.allowFreeFormInput }.forEach { b.putCharSequence(it.resultKey, text) }
        RemoteInput.addResultsToIntent(a.remoteInputs, fill, b); RemoteInput.setResultsSource(fill, RemoteInput.SOURCE_FREE_FORM_INPUT)
        a.actionIntent.send(this, 0, fill)
    }
    fun face(key: String): Icon? = runCatching { find(key).notification.getLargeIcon() }.getOrNull()

    companion object {
        @Volatile var live: NotifyListener? = null; private set
        fun component(c: Context) = ComponentName(c, NotifyListener::class.java)
        fun allowed(c: Context) = Settings.Secure.getString(c.contentResolver, "enabled_notification_listeners").orEmpty().split(':').any { ComponentName.unflattenFromString(it) == component(c) }
        private val names = HashMap<String, String>()
        fun appName(c: Context, pkg: String): String = synchronized(names) { names.getOrPut(pkg) { runCatching { c.packageManager.run { getApplicationLabel(getApplicationInfo(pkg, 0)).toString() } }.getOrDefault(pkg.substringAfterLast('.')) } }
    }
}
