package hu.familyos.app

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.OpenableColumns
import com.getcapacitor.JSArray
import com.getcapacitor.JSObject
import com.getcapacitor.Plugin
import com.getcapacitor.PluginCall
import com.getcapacitor.PluginMethod
import com.getcapacitor.annotation.CapacitorPlugin
import java.io.File
import java.io.FileOutputStream

/**
 * Android-port M4.2 (08-android-port-terv-full.md, M4 kártya) — share-target fogadó.
 *
 * A `@capacitor/app` `appUrlOpen` eseménye NEM elég `ACTION_SEND`/`SEND_MULTIPLE`-höz
 * (csak deep-link URL-eket ad át) — ez a plugin a `MainActivity.onCreate`/`onNewIntent`
 * bejövő intentjeit fogja be ([handleIntent], a MainActivity hívja), a `content://`
 * forrásokat az app cache-mappájába másolja (mert a JS-oldal nem tud közvetlenül
 * `content://` URI-t olvasni a Capacitor Filesystem-mel), és a JS-oldal (`share-intent.plugin.ts`
 * / `ShareIntentService`) ezt kérdezi le `getPendingShares()`-szel.
 *
 * Gradle/Android SDK build-lépés ezen a fejlesztői gépen NEM futott (nincs ANDROID_HOME) —
 * a fordítás/tesztelés emulátoron/fizikai eszközön igazolandó (lásd zárójelentés).
 */
@CapacitorPlugin(name = "ShareIntent")
class ShareIntentPlugin : Plugin() {

    companion object {
        private const val CACHE_SUBDIR = "shared-intents"

        /** A MainActivity-n érkező SEND/SEND_MULTIPLE intenteket ide gyűjtjük, amíg a
         * JS-oldal le nem kérdezi és törli (`clear()`). Statikus/companion, mert az intent
         * a MainActivity-n érkezik (onCreate/onNewIntent), függetlenül a plugin-példány
         * Bridge-hez kötött életciklusától — egy singleTask Activityben ez egyértelmű. */
        private val pendingFiles = mutableListOf<JSObject>()

        /** A MainActivity onCreate()-je (a kezdő intenttel) és onNewIntent()-je (a
         * singleTask Activity újra-aktiválásakor kapott intenttel) hívja. Csendben no-op,
         * ha az intent nem SEND/SEND_MULTIPLE, vagy nincs MIME-típusa. */
        @JvmStatic
        fun handleIntent(context: Context, intent: Intent?) {
            if (intent == null || intent.type == null) {
                return
            }
            val uris: List<Uri> = when (intent.action) {
                Intent.ACTION_SEND -> {
                    @Suppress("DEPRECATION")
                    val uri = intent.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)
                    if (uri != null) listOf(uri) else emptyList()
                }
                Intent.ACTION_SEND_MULTIPLE -> {
                    @Suppress("DEPRECATION")
                    intent.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM) ?: emptyList()
                }
                else -> emptyList()
            }
            for (uri in uris) {
                copyToCache(context, uri)?.let { pendingFiles.add(it) }
            }
        }

        private fun copyToCache(context: Context, uri: Uri): JSObject? {
            return try {
                val resolver = context.contentResolver
                val mimeType = resolver.getType(uri) ?: "application/octet-stream"
                val name = queryDisplayName(context, uri) ?: "megosztott-fajl-${System.currentTimeMillis()}"
                val shareDir = File(context.cacheDir, CACHE_SUBDIR).apply { mkdirs() }
                val outFile = File(shareDir, "${System.currentTimeMillis()}-$name")
                val input = resolver.openInputStream(uri) ?: return null
                input.use { source ->
                    FileOutputStream(outFile).use { target -> source.copyTo(target) }
                }
                JSObject().apply {
                    put("path", outFile.absolutePath)
                    put("mimeType", mimeType)
                    put("name", name)
                    put("size", outFile.length())
                }
            } catch (_: Exception) {
                // Best-effort — egy hibás megosztás nem omlaszthatja el az appot; a fájl
                // egyszerűen kimarad a listából.
                null
            }
        }

        private fun queryDisplayName(context: Context, uri: Uri): String? {
            if (uri.scheme != "content") {
                return uri.lastPathSegment
            }
            context.contentResolver.query(uri, null, null, null, null)?.use { cursor ->
                val idx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                if (idx >= 0 && cursor.moveToFirst()) {
                    return cursor.getString(idx)
                }
            }
            return uri.lastPathSegment
        }
    }

    @PluginMethod
    fun getPendingShares(call: PluginCall) {
        val files = JSArray()
        for (f in pendingFiles) {
            files.put(f)
        }
        val result = JSObject()
        result.put("files", files)
        call.resolve(result)
    }

    @PluginMethod
    fun clear(call: PluginCall) {
        pendingFiles.clear()
        call.resolve()
    }
}
