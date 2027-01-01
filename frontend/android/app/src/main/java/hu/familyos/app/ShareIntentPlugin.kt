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
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.concurrent.TimeUnit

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
 * Code review 2027-01-01 javításai:
 * - **BLOKKOLÓ #3** (path traversal a DISPLAY_NAME-ből): a cache-fájl neve MINDIG
 *   generált `<uuid>.<ext>` ([ShareFileNaming.generateCacheFileName]), SOHA nem a
 *   provider által adott név; az eredeti név csak szanitizált metaadatként
 *   ([ShareFileNaming.sanitizeDisplayName]) megy a JS-nek.
 * - **SÚLYOS #6** (ANR/OOM/méretkorlát/cache-szivárgás): a másolás
 *   `Dispatchers.IO`-n fut (NEM a UI-szálon); MIME-fehérlista-ellenőrzés és
 *   méretkorlát A MÁSOLÁS MEGKEZDÉSE ELŐTT (ismert méretnél) ÉS közben (bounded
 *   copy, ismeretlen méretnél); a `clear()` most ténylegesen törli a cache-fájlokat
 *   is, nemcsak a memóriabeli listát; app-induláskor ([load]) egy háttérszálas
 *   takarítás törli a 24 óránál régebbi árva cache-fájlokat.
 *
 * Gradle/Android SDK build-lépés ezen a fejlesztői gépen NEM futott (nincs ANDROID_HOME) —
 * a fordítás/tesztelés emulátoron/fizikai eszközön igazolandó (lásd zárójelentés). A
 * [ShareFileNaming] tiszta függvényei JVM unit teszttel fedettek (`ShareFileNamingTest.kt`).
 */
@CapacitorPlugin(name = "ShareIntent")
class ShareIntentPlugin : Plugin() {

    override fun load() {
        super.load()
        // App-induláskor (a plugin-példány a Bridge-hez kötötten pontosan egyszer jön
        // létre): a 24 óránál régebbi árva share-cache-fájlok háttérben törlődnek — nem
        // blokkolja a bridge-inicializálást.
        val appContext = context.applicationContext
        pluginScope.launch { cleanupOrphans(appContext) }
    }

    companion object {
        private const val CACHE_SUBDIR = "shared-intents"

        /**
         * A szerver upload-limitjével megegyező méretkorlát. A backend NEM konfigurál
         * explicit `MaxRequestBodySize`-t a dokumentum-upload végponton (lásd
         * `DocumentsModule.cs`) — az érvényes korlát emiatt a Kestrel ASP.NET Core
         * alapértelmezése, 30 000 000 bájt (~28.6 MiB); az nginx `client_max_body_size`
         * 60m, tehát a Kestrel-korlát a szűkebb, ténylegesen érvényesülő határ. (A code
         * review 50 MB-ot feltételezett — az valójában sehol nincs konfigurálva; ezt a
         * pontos, talált értéket használjuk, hogy a kliens sose fogadjon el többet, mint
         * amit a szerver egyébként is elutasítana.)
         */
        private const val MAX_SHARE_FILE_SIZE_BYTES = 30_000_000L

        private val ORPHAN_MAX_AGE_MS = TimeUnit.HOURS.toMillis(24)
        private const val COPY_BUFFER_SIZE = 8 * 1024

        /** A MainActivity-n érkező SEND/SEND_MULTIPLE intenteket ide gyűjtjük, amíg a
         * JS-oldal le nem kérdezi és törli (`clear()`). Statikus/companion, mert az intent
         * a MainActivity-n érkezik (onCreate/onNewIntent), függetlenül a plugin-példány
         * Bridge-hez kötött életciklusától — egy singleTask Activityben ez egyértelmű.
         * Minden hozzáférés [lock]-kal védett, mert a másolás háttérszálon ([pluginScope])
         * fut, a lekérdezés/törlés pedig a Bridge szálán érkezhet. */
        private val pendingFiles = mutableListOf<JSObject>()
        private val lock = Any()

        /** Folyamat-élettartamú háttérszál-scope a content-URI másoláshoz — a UI-szál
         * SOHA nem végez file I/O-t. */
        private val pluginScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

        /** A `handleIntent()` által indított, még futó másolási jobok — a
         * `getPendingShares()` ezeket bevárja, mielőtt válaszol, hogy a JS-oldal ne
         * kérdezzen le egy még-nem-kész listát (a másolás aszinkron, de a hívónak
         * szinkronnak KELL látszania). */
        private val inFlightJobs = mutableListOf<Job>()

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
            if (uris.isEmpty()) {
                return
            }
            val appContext = context.applicationContext
            val job = pluginScope.launch {
                for (uri in uris) {
                    copyToCache(appContext, uri)?.let { result ->
                        synchronized(lock) { pendingFiles.add(result) }
                    }
                }
            }
            synchronized(lock) { inFlightJobs.add(job) }
            job.invokeOnCompletion {
                synchronized(lock) { inFlightJobs.remove(job) }
            }
        }

        private data class ContentMeta(val displayName: String?, val size: Long?)

        private fun queryContentMeta(context: Context, uri: Uri): ContentMeta {
            if (uri.scheme != "content") {
                return ContentMeta(uri.lastPathSegment, null)
            }
            try {
                context.contentResolver.query(uri, null, null, null, null)?.use { cursor ->
                    if (cursor.moveToFirst()) {
                        val nameIdx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                        val sizeIdx = cursor.getColumnIndex(OpenableColumns.SIZE)
                        val name = if (nameIdx >= 0) cursor.getString(nameIdx) else null
                        val size = if (sizeIdx >= 0 && !cursor.isNull(sizeIdx)) cursor.getLong(sizeIdx) else null
                        return ContentMeta(name ?: uri.lastPathSegment, size)
                    }
                }
            } catch (_: Exception) {
                // Best-effort — metaadat-lekérdezés hibája nem akadályozza a másolást,
                // csak a fallback (lastPathSegment/ismeretlen méret) érvényesül.
            }
            return ContentMeta(uri.lastPathSegment, null)
        }

        /** Korlátozott másolás: a `maxBytes`-nál nagyobb tartalmat MEGSZAKÍTJA (az
         * eddig írt, félkész cél-fájlt a hívó törli) — ez a védelem akkor is él, ha a
         * content-provider nem adja meg előre a méretet (`queryContentMeta` size=null). */
        private fun copyBounded(input: InputStream, output: OutputStream, maxBytes: Long) {
            val buffer = ByteArray(COPY_BUFFER_SIZE)
            var total = 0L
            while (true) {
                val read = input.read(buffer)
                if (read == -1) break
                total += read
                if (total > maxBytes) {
                    throw IOException("Share fájl túl nagy (> $maxBytes bájt).")
                }
                output.write(buffer, 0, read)
            }
        }

        /** Dispatchers.IO-n fut (a hívó [handleIntent] `pluginScope.launch`-csal
         * ütemezi) — SOHA nem a UI-szálon. */
        private fun copyToCache(context: Context, uri: Uri): JSObject? {
            return try {
                val resolver = context.contentResolver
                val mimeType = resolver.getType(uri)
                // MIME-fehérlista: a nem-támogatott típusú megosztást MÉG A MÁSOLÁS
                // MEGKEZDÉSE ELŐTT elutasítjuk.
                val extension = ShareFileNaming.extensionForMime(mimeType) ?: return null
                val meta = queryContentMeta(context, uri)
                // Méretkorlát: ha a provider ismeri a méretet, már most elutasítjuk —
                // nem allokálunk/másolunk feleslegesen.
                if (meta.size != null && meta.size > MAX_SHARE_FILE_SIZE_BYTES) {
                    return null
                }
                val displayName = ShareFileNaming.sanitizeDisplayName(meta.displayName)
                val shareDir = File(context.cacheDir, CACHE_SUBDIR).apply { mkdirs() }
                val outFile = File(shareDir, ShareFileNaming.generateCacheFileName(extension))
                val input = resolver.openInputStream(uri) ?: return null
                try {
                    input.use { source ->
                        FileOutputStream(outFile).use { target ->
                            copyBounded(source, target, MAX_SHARE_FILE_SIZE_BYTES)
                        }
                    }
                } catch (e: Exception) {
                    outFile.delete()
                    throw e
                }
                JSObject().apply {
                    put("path", outFile.absolutePath)
                    put("mimeType", mimeType)
                    put("name", displayName)
                    put("size", outFile.length())
                }
            } catch (_: Exception) {
                // Best-effort — egy hibás/túl nagy/nem-támogatott megosztás nem omlaszthatja
                // el az appot; a fájl egyszerűen kimarad a listából.
                null
            }
        }

        /** App-induláskor ([load]) hívott, háttérszálas takarítás: a [CACHE_SUBDIR]-ban
         * maradt, [ORPHAN_MAX_AGE_MS]-nél régebbi fájlokat törli. Ezek csak akkor
         * keletkezhetnek, ha a JS-oldal `clear()` nélkül állt le (pl. force-stop) — a
         * normál flow ([clear]) már a lekérdezés után törli őket. */
        private fun cleanupOrphans(context: Context) {
            try {
                val shareDir = File(context.cacheDir, CACHE_SUBDIR)
                val cutoff = System.currentTimeMillis() - ORPHAN_MAX_AGE_MS
                shareDir.listFiles()?.forEach { file ->
                    if (file.isFile && file.lastModified() < cutoff) {
                        file.delete()
                    }
                }
            } catch (_: Exception) {
                // Best-effort — a takarítás hibája nem akadályozhatja a normál működést.
            }
        }
    }

    @PluginMethod
    fun getPendingShares(call: PluginCall) {
        // A `handleIntent()` aszinkron (Dispatchers.IO) másolhat még, amikor a JS lekérdez —
        // bevárjuk a pillanatnyilag futó jobokat, hogy a hívó egy TELJES listát kapjon,
        // a UI-szálat viszont nem blokkoljuk (a join egy külön IO-coroutine-ban fut).
        val jobsSnapshot = synchronized(lock) { inFlightJobs.toList() }
        if (jobsSnapshot.isEmpty()) {
            resolvePendingShares(call)
            return
        }
        pluginScope.launch {
            jobsSnapshot.forEach { it.join() }
            resolvePendingShares(call)
        }
    }

    private fun resolvePendingShares(call: PluginCall) {
        val snapshot = synchronized(lock) { pendingFiles.toList() }
        val files = JSArray()
        for (f in snapshot) {
            files.put(f)
        }
        val result = JSObject()
        result.put("files", files)
        call.resolve(result)
    }

    @PluginMethod
    fun clear(call: PluginCall) {
        // SÚLYOS #6 javítása: korábban csak a memóriabeli listát ürítette, a lemezen
        // másolt cache-fájlok soha nem törlődtek (korlátlanul nőhetett a cache). Mostantól
        // a ténylegesen másolt fájlokat is töröljük, háttérszálon.
        val toDelete = synchronized(lock) {
            val copy = pendingFiles.toList()
            pendingFiles.clear()
            copy
        }
        pluginScope.launch {
            for (f in toDelete) {
                try {
                    val path = f.getString("path")
                    if (!path.isNullOrBlank()) {
                        File(path).delete()
                    }
                } catch (_: Exception) {
                    // Best-effort — egy árva cache-fájl nem akadályozza a működést.
                }
            }
        }
        call.resolve()
    }
}
