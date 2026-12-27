package os.switcher.link.app

import android.Manifest
import android.app.Activity
import android.app.PendingIntent
import android.content.*
import android.net.Uri
import android.provider.CallLog
import android.provider.ContactsContract
import android.provider.Telephony
import android.telephony.PhoneNumberUtils
import android.telephony.SmsManager
import androidx.core.content.ContextCompat
import os.switcher.link.core.*
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger

/** Texts, contacts and calls. Chats that an app keeps to itself (RCS, WhatsApp and so on) only come through as notifications. */
object Texts {
    private val r get() = App.me.contentResolver
    private val names = HashMap<String, Pair<String, String>>()
    fun forgetNames() = synchronized(names) { names.clear() }

    private fun need(p: String, what: String) { if (!Hub.has(p)) throw Exception("Allow $what on the phone first") }

    /** Name and picture address that go with a number. */
    fun who(number: String): Pair<String, String> {
        if (number.isBlank()) return "" to ""
        synchronized(names) { names[number] }?.let { return it }
        var f = "" to ""
        if (Hub.has(Manifest.permission.READ_CONTACTS)) runCatching {
            r.query(Uri.withAppendedPath(ContactsContract.PhoneLookup.CONTENT_FILTER_URI, Uri.encode(number)), arrayOf("display_name", "photo_thumb_uri"), null, null, null)?.use { c -> if (c.moveToFirst()) f = c.getString(0).orEmpty() to c.getString(1).orEmpty() }
        }
        synchronized(names) { names[number] = f }
        return f
    }

    private fun shown(n: String) = who(n).first.ifEmpty { PhoneNumberUtils.formatNumber(n, java.util.Locale.getDefault().country.ifEmpty { "US" }) ?: n }

    private fun people(recipients: String): List<String> = recipients.split(' ').filter { it.isNotBlank() }.mapNotNull { id ->
        runCatching { r.query(Uri.parse("content://mms-sms/canonical-address/$id"), null, null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } }.getOrNull()
    }

    fun threads(max: Int): Msg {
        need(Manifest.permission.READ_SMS, "messages")
        val l = ArrayList<Msg>()
        r.query(Uri.parse("content://mms-sms/conversations?simple=true"), arrayOf("_id", "date", "recipient_ids", "snippet", "read"), null, null, "date DESC")?.use { c ->
            while (c.moveToNext() && l.size < max) {
                val who = people(c.getString(2).orEmpty()); if (who.isEmpty()) continue
                l += item("id" to c.getLong(0), "time" to c.getLong(1), "to" to who, "name" to who.joinToString(", ") { shown(it) }, "text" to c.getString(3).orEmpty().take(200).ifEmpty { "Picture" }, "read" to (c.getInt(4) != 0), "face" to (who.size == 1 && who(who[0]).second.isNotEmpty()))
            }
        }
        return item("list" to l)
    }

    fun thread(id: Long, max: Int): Msg {
        need(Manifest.permission.READ_SMS, "messages")
        val l = ArrayList<Pair<Long, Msg>>()
        r.query(Telephony.Sms.CONTENT_URI, arrayOf("_id", "address", "body", "date", "type"), "thread_id=?", arrayOf("$id"), "date DESC")?.use { c ->
            while (c.moveToNext() && l.size < max) { val t = c.getInt(4); if (t == 3) continue
                l += c.getLong(3) to item("id" to "s${c.getLong(0)}", "from" to shown(c.getString(1).orEmpty()), "text" to c.getString(2).orEmpty(), "time" to c.getLong(3), "mine" to (t != 1), "state" to when (t) { 5 -> "failed"; 4, 6 -> "sending"; else -> "" }) }
        }
        runCatching { r.query(Telephony.Mms.CONTENT_URI, arrayOf("_id", "date", "msg_box"), "thread_id=?", arrayOf("$id"), "date DESC")?.use { c ->
            var n = 0
            while (c.moveToNext() && n++ < max) {
                val m = c.getLong(0); val mine = c.getInt(2) != 1; var text = ""; var pic = ""; var other = ""
                r.query(Uri.parse("content://mms/part"), arrayOf("_id", "ct", "text", "_data"), "mid=?", arrayOf("$m"), null)?.use { p ->
                    while (p.moveToNext()) { val ct = p.getString(1).orEmpty()
                        if (ct == "text/plain") text += p.getString(2).orEmpty() else if (ct.startsWith("image/")) { if (pic.isEmpty()) pic = p.getString(0) } else if (ct != "application/smil") other = "Attachment, see your phone" }
                }
                val from = if (mine) "" else r.query(Uri.parse("content://mms/$m/addr"), arrayOf("address"), "type=137", null, null)?.use { if (it.moveToFirst()) it.getString(0) else null }.orEmpty()
                l += c.getLong(1) * 1000 to item("id" to "m$m", "from" to shown(from), "text" to text.ifEmpty { if (pic.isEmpty()) other else "" }, "pic" to pic, "time" to c.getLong(1) * 1000, "mine" to mine, "state" to "")
            }
        } }
        return item("id" to id, "list" to l.sortedByDescending { it.first }.take(max).reversed().map { it.second })
    }

    /** Sends and waits until the phone has handed the text to the network. */
    fun send(to: String, text: String): Msg {
        need(Manifest.permission.SEND_SMS, "messages")
        if (text.isBlank()) throw Exception("There's nothing to send")
        if (!to.any { it.isDigit() } && !to.contains('@')) throw Exception("That isn't a number")
        val c = App.me; val sms = if (android.os.Build.VERSION.SDK_INT >= 31) c.getSystemService(SmsManager::class.java) else @Suppress("DEPRECATION") SmsManager.getDefault()
        val parts = sms.divideMessage(text); val done = CountDownLatch(parts.size); val bad = AtomicInteger()
        val act = "os.switcher.link.SENT." + System.nanoTime()
        val rec = object : BroadcastReceiver() { override fun onReceive(x: Context, i: Intent) { if (resultCode != Activity.RESULT_OK) bad.set(if (resultCode == 0) -1 else resultCode); done.countDown() } }
        ContextCompat.registerReceiver(c, rec, IntentFilter(act), ContextCompat.RECEIVER_NOT_EXPORTED)
        try {
            val pi = ArrayList(parts.indices.map { PendingIntent.getBroadcast(c, it, Intent(act).setPackage(c.packageName), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_ONE_SHOT) })
            sms.sendMultipartTextMessage(to, null, parts, pi, null)
            if (!done.await(25, TimeUnit.SECONDS)) return item("ok" to true, "note" to "Still sending")
            if (bad.get() != 0) throw Exception(when (bad.get()) { SmsManager.RESULT_ERROR_NO_SERVICE -> "The phone has no signal"; SmsManager.RESULT_ERROR_RADIO_OFF -> "The phone is in airplane mode"; else -> "The phone couldn't send it" })
            return item("ok" to true)
        } finally { c.unregisterReceiver(rec) }
    }

    fun contacts(): Msg {
        need(Manifest.permission.READ_CONTACTS, "contacts")
        val l = LinkedHashMap<String, Msg>()
        r.query(ContactsContract.CommonDataKinds.Phone.CONTENT_URI, arrayOf("display_name", "data1", "photo_thumb_uri", "starred"), null, null, "starred DESC, sort_key")?.use { c ->
            while (c.moveToNext() && l.size < 3000) { val n = c.getString(1).orEmpty(); val name = c.getString(0).orEmpty(); if (n.isBlank()) continue
                l.getOrPut(name + PhoneNumberUtils.normalizeNumber(n)) { item("name" to name.ifEmpty { n }, "number" to n, "face" to !c.getString(2).isNullOrEmpty(), "star" to (c.getInt(3) != 0)) } }
        }
        return item("list" to l.values.toList())
    }

    fun calls(max: Int): Msg {
        need(Manifest.permission.READ_CALL_LOG, "calls")
        val l = ArrayList<Msg>()
        r.query(CallLog.Calls.CONTENT_URI, arrayOf("number", "date", "duration", "type"), null, null, "date DESC")?.use { c ->
            while (c.moveToNext() && l.size < max) { val n = c.getString(0).orEmpty()
                l += item("number" to n, "name" to if (n.isEmpty()) "Private number" else shown(n), "known" to who(n).first.isNotEmpty(), "face" to who(n).second.isNotEmpty(), "time" to c.getLong(1), "secs" to c.getLong(2), "kind" to when (c.getInt(3)) { CallLog.Calls.INCOMING_TYPE -> "in"; CallLog.Calls.OUTGOING_TYPE -> "out"; CallLog.Calls.VOICEMAIL_TYPE -> "voicemail"; CallLog.Calls.REJECTED_TYPE -> "declined"
                    CallLog.Calls.BLOCKED_TYPE -> "blocked"; CallLog.Calls.ANSWERED_EXTERNALLY_TYPE -> "elsewhere"; else -> "missed" }) }
        }
        return item("list" to l)
    }
    fun name(n: String) = shown(n)
}
