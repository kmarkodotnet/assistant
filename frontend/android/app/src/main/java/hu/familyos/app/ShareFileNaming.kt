package hu.familyos.app

import java.util.UUID

/**
 * Code review 2027-01-01, BLOKKOLÓ #3 javítása — path traversal a content-provider
 * `DISPLAY_NAME`-jéből ([ShareIntentPlugin]: `File(shareDir, timestamp-name)` szanitizálás
 * nélkül fűzte össze a nevet; egy rosszindulatú megosztó app `"a/../../../shared_prefs/
 * CapacitorStorage.xml"`-t adva kiléphetett a cache-könyvtárból).
 *
 * TISZTA (Android-SDK-függőség nélküli) segédfüggvények — szándékosan NEM importálnak
 * semmit az `android.*` csomagból, hogy sima JVM unit teszttel (`app/src/test`, emulátor/
 * Android-build nélkül) ellenőrizhetők legyenek.
 */
object ShareFileNaming {

    /** A megosztáshoz elfogadott dokumentum-/képtípusok — ugyanaz a kör, amit az
     * `AndroidManifest.xml` SEND/SEND_MULTIPLE intent-filtere hirdet
     * (`application/pdf` és az összes `image/…` típus — a Kotlin kommentekben a
     * per-csillag sorozat beágyazott kommentet nyitna, ezért itt nem írjuk ki), kiegészítve a dokumentum-feltöltésnél elfogadott
     * szöveg/Word típusokkal. Minden más MIME-típusú megosztást a hívó ELUTASÍT, MÉG A
     * MÁSOLÁS ELŐTT. */
    private val MIME_TO_EXTENSION: Map<String, String> = mapOf(
        "application/pdf" to "pdf",
        "image/jpeg" to "jpg",
        "image/png" to "png",
        "image/heic" to "heic",
        "image/heif" to "heic",
        "text/plain" to "txt",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" to "docx",
    )

    private const val MAX_NAME_LENGTH = 120
    private const val FALLBACK_BASENAME = "megosztott-fajl"

    /** A content-provider MIME-típusából fehérlistázott kiterjesztést ad vissza, vagy
     * `null`-t, ha a típus nincs a fehérlistán — ekkor a hívó elutasítja a megosztást,
     * MÉG A MÁSOLÁS MEGKEZDÉSE ELŐTT. */
    fun extensionForMime(mimeType: String?): String? =
        mimeType?.lowercase()?.trim()?.let { MIME_TO_EXTENSION[it] }

    /**
     * Csak a BASENAME-et tartja meg a provider `DISPLAY_NAME`-jéből: levágja az
     * utolsó `/` ill. `\` előtti mindent (tehát bármennyi `../`-t is — nem marad
     * elérésiút-elválasztó, amin "feljebb" lehetne lépni), eltávolítja a megmaradt
     * `".."` előfordulásokat és a vezérlőkaraktereket, max. [MAX_NAME_LENGTH]
     * hosszúra vágja, és üres/érvénytelen bemenet esetén egy generált nevet ad.
     *
     * FONTOS: ez az érték KIZÁRÓLAG metaadatként (a felhasználónak mutatott "szép"
     * fájlnévként) megy tovább a JS-rétegnek — a cache-ben ténylegesen létrehozott
     * fájl neve ettől függetlenül mindig [generateCacheFileName].
     */
    fun sanitizeDisplayName(rawName: String?): String {
        if (rawName.isNullOrBlank()) {
            return FALLBACK_BASENAME
        }
        val basename = rawName.substringAfterLast('/').substringAfterLast('\\')
        val withoutDotDot = basename.replace("..", "")
        val withoutControlChars = withoutDotDot.filter { ch -> ch.code >= 0x20 && ch.code != 0x7f }
        val trimmed = withoutControlChars.trim()
        val truncated = if (trimmed.length > MAX_NAME_LENGTH) trimmed.substring(0, MAX_NAME_LENGTH) else trimmed
        return truncated.ifBlank { FALLBACK_BASENAME }
    }

    /** A cache-ben ténylegesen létrehozott fájl neve: MINDIG `<uuid>.<ext>`, soha nem
     * a megosztó app/felhasználó által adott név — ez önmagában is kizár minden
     * fájlnév-alapú traversalt/ütközést, függetlenül a [sanitizeDisplayName]-től. */
    fun generateCacheFileName(extension: String): String = "${UUID.randomUUID()}.$extension"
}
