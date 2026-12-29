package hu.familyos.app

import android.app.Activity
import androidx.credentials.ClearCredentialStateRequest
import androidx.credentials.CredentialManager
import androidx.credentials.CustomCredential
import androidx.credentials.GetCredentialRequest
import androidx.credentials.exceptions.ClearCredentialException
import androidx.credentials.exceptions.GetCredentialCancellationException
import androidx.credentials.exceptions.GetCredentialException
import androidx.credentials.exceptions.GetCredentialUnsupportedException
import androidx.credentials.exceptions.NoCredentialException
import com.getcapacitor.JSObject
import com.getcapacitor.Plugin
import com.getcapacitor.PluginCall
import com.getcapacitor.PluginMethod
import com.getcapacitor.annotation.CapacitorPlugin
import com.google.android.libraries.identity.googleid.GetGoogleIdOption
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential
import com.google.android.libraries.identity.googleid.GoogleIdTokenParsingException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch

/**
 * Android-port M2.2 (08-android-port-terv-full.md, M2 kártya) — natív Google-bejelentkezés
 * az AndroidX Credential Manager API-val (`GetGoogleIdOption`), a `NetworkDiscoveryPlugin.kt`
 * mintájára regisztrálva a `MainActivity`-ben.
 *
 * FONTOS (A4 kötöttség, 08-android-port-terv-full.md §1/§2): a `signIn()` hívó oldala
 * (JS: `NativeGoogleAuthService` / `login.page.ts`) a backend `GET /api/v1/auth/config`
 * végpontjáról FUTÁSIDŐBEN lekért WEB client ID-t adja át `serverClientId`-ként — ez a
 * plugin SOHA nem éget be client ID-t, és nem is tud róla, melyik az "Android-kliens" a
 * Google Console-ban (az csak a csomagnév+aláírókulcs igazoláshoz kell a Console oldalán,
 * lásd docs/android/K2-google-console.md). Ha a hívó rossz (nem web) client ID-t adna át,
 * a backend `GoogleTokenValidator`-a `InvalidJwtException`-nel, azaz 401-gyel bukik — ez
 * NEM ennek a pluginnak vagy a backendnek a hibája, hanem a Google Console-konfiguráció
 * ellenőrzendő (lásd a JS-oldali hibaüzenetet).
 *
 * Gradle/Android SDK build-lépés ezen a fejlesztői gépen NEM futott (nincs ANDROID_HOME) —
 * a fordítás/tesztelés emulátoron/fizikai eszközön igazolandó (lásd zárójelentés).
 */
@CapacitorPlugin(name = "GoogleAuth")
class GoogleAuthPlugin : Plugin() {

    // A Credential Manager suspend API-ját (getCredential/clearCredentialState) egy saját,
    // a plugin életciklusához kötött scope-ból hívjuk — a UI-visszahívásokhoz Main
    // dispatcher kell (a getCredential maga már a megfelelő háttérszálra vált a gépházban).
    private val pluginScope = CoroutineScope(Dispatchers.Main)

    override fun handleOnDestroy() {
        pluginScope.cancel()
    }

    /**
     * Megnyitja a Credential Manager fiókválasztóját a `GetGoogleIdOption`-nel
     * (`setServerClientId` = a hívó által átadott web client ID,
     * `setFilterByAuthorizedAccounts(false)`, hogy első bejelentkezéskor is minden
     * Google-fiók felajánlásra kerüljön, ne csak a korábban ezzel az app-pal már
     * használt). Sikeres kiválasztás esetén `{ idToken }`-nel resolve-ol. Hiba esetén
     * strukturált kóddal bukik (lásd a `google-auth.plugin.ts` TS-oldali doc-kommentjét):
     * `cancelled` / `no_credentials` / `unsupported` / `unknown`.
     */
    @PluginMethod
    fun signIn(call: PluginCall) {
        val serverClientId = call.getString("serverClientId")
        if (serverClientId.isNullOrBlank()) {
            call.reject("serverClientId is required", "unknown")
            return
        }

        val signInActivity: Activity? = activity
        if (signInActivity == null) {
            call.reject("No activity available for Credential Manager", "unsupported")
            return
        }

        val googleIdOption = GetGoogleIdOption.Builder()
            .setServerClientId(serverClientId)
            .setFilterByAuthorizedAccounts(false)
            .build()

        val request = GetCredentialRequest.Builder()
            .addCredentialOption(googleIdOption)
            .build()

        val credentialManager = CredentialManager.create(context)

        pluginScope.launch {
            try {
                val response = credentialManager.getCredential(signInActivity, request)
                val credential = response.credential

                if (credential is CustomCredential &&
                    credential.type == GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL
                ) {
                    val googleIdTokenCredential = GoogleIdTokenCredential.createFrom(credential.data)
                    val result = JSObject()
                    result.put("idToken", googleIdTokenCredential.idToken)
                    call.resolve(result)
                } else {
                    call.reject("Unexpected credential type returned by Credential Manager", "unknown")
                }
            } catch (e: GoogleIdTokenParsingException) {
                call.reject("Failed to parse the Google ID token credential", "unknown", e)
            } catch (e: GetCredentialCancellationException) {
                // A felhasználó bezárta a fiókválasztót — szándékos, csendes ág a JS oldalon
                // (lásd login.page.ts `handleNativeSignInError`).
                call.reject("User cancelled the sign-in flow", "cancelled", e)
            } catch (e: NoCredentialException) {
                // Nincs Google-fiók az eszközön, vagy a felhasználó elutasította a kérést.
                call.reject("No Google account available on this device", "no_credentials", e)
            } catch (e: GetCredentialUnsupportedException) {
                // A Credential Manager nem támogatott ezen az eszközön/API-szinten (pl.
                // hiányzó Google Play szolgáltatások).
                call.reject("Credential Manager is not supported on this device", "unsupported", e)
            } catch (e: GetCredentialException) {
                // Minden más GetCredentialException-altípus (pl. provider-konfigurációs
                // hiba) — nem bontjuk tovább, a JS oldal generikus hibaként kezeli.
                call.reject("Credential Manager sign-in failed: ${e.message}", "unknown", e)
            }
        }
    }

    /**
     * Törli a Credential Manager állapotát (`ClearCredentialStateRequest`) — a logout
     * hívja (M2.4, `AuthService.logout()`), hogy a következő bejelentkezéskor a
     * fiókválasztó újra felajánlja a fiókokat (ne auto-válasszon egyet csendben). A hívás
     * hiba esetén is `resolve()`-ol — ez egy másodlagos állapottörlés, a JS-oldali hívó
     * (`NativeGoogleAuthService.signOut()`) amúgy is best-effortként kezeli, a session
     * tényleges megszüntetése a szerver-oldali `/auth/logout` + a cookie-jar ürítésének
     * felelőssége, nem ezé a metódusé.
     */
    @PluginMethod
    fun signOut(call: PluginCall) {
        val credentialManager = CredentialManager.create(context)
        pluginScope.launch {
            try {
                credentialManager.clearCredentialState(ClearCredentialStateRequest())
            } catch (e: ClearCredentialException) {
                // Best-effort — lásd a metódus doc-komment. Nem propagáljuk hibaként.
            }
            call.resolve()
        }
    }
}
