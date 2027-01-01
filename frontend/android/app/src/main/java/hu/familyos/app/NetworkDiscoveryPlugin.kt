package hu.familyos.app

import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Handler
import android.os.Looper
import com.getcapacitor.JSObject
import com.getcapacitor.Plugin
import com.getcapacitor.PluginCall
import com.getcapacitor.PluginMethod
import com.getcapacitor.annotation.CapacitorPlugin

/**
 * Android-port M3.3 (08-android-port-terv-full.md, "Első-indítás varázsló") — natív mDNS
 * (NSD/Bonjour/Avahi) felderítés a family-os szerverhez.
 *
 * A backend/compose oldal (M3.2) egy `_familyos._tcp` szolgáltatást publikál avahi-n
 * keresztül a `family-os.local` néven (docker/avahi/family-os.service). Ez a plugin az
 * Android [NsdManager]-t burkolja be, hogy a webes/Angular réteg (`network-discovery.plugin.ts`)
 * egyetlen `discover()` hívással megkapja a talált szerver IP-jét és portját.
 *
 * FONTOS (M3-b döntés): a natív kliens a feloldott IP-CÍMRE csatlakozik (NEM a
 * `family-os.local` névre) — a szerver-cert SAN-ja ezért tartalmazza az IP-t is
 * (lásd init-tls-ca.sh). Az NsdManager onnantól, hogy megtalálja a szolgáltatást,
 * fel is oldja azt IP:port párra ([NsdServiceInfo.host]) — nincs szükség külön
 * DNS-feloldásra.
 *
 * Gradle/Android SDK build-lépés ezen a fejlesztői gépen NEM futott (nincs ANDROID_HOME) —
 * a fordítás/tesztelés emulátoron/fizikai eszközön igazolandó (lásd zárójelentés).
 */
@CapacitorPlugin(name = "NetworkDiscovery")
class NetworkDiscoveryPlugin : Plugin() {

    private var nsdManager: NsdManager? = null
    private var discoveryListener: NsdManager.DiscoveryListener? = null
    private var timeoutHandler: Handler? = null
    private var pendingCall: PluginCall? = null
    // KÖZEPES #17 (code review 2027-01-01): a `resolved`-et az NsdManager saját
    // callback-szála írja/olvassa (onServiceFound/onServiceResolved), a `discover()`/
    // timeout-Handler pedig a main szálon — @Volatile nélkül egy szál nem feltétlenül
    // látná azonnal a másik írását.
    @Volatile
    private var resolved = false

    companion object {
        private const val SERVICE_TYPE = "_familyos._tcp."
        private const val DEFAULT_TIMEOUT_MS = 8000L
    }

    /**
     * Elindítja az mDNS-felderítést a `_familyos._tcp` szolgáltatásra, és a talált ÉS
     * feloldott ELSŐ szolgáltatáspéldány IP-jével/portjával tér vissza. Ha a megadott
     * időn belül (opcionális `timeoutMs` paraméter, alapérték 8000ms) nem talál semmit —
     * pl. AP-izoláció/mesh miatt mDNS nem jut át —, `reject`-tel bukik `"timeout"` hibakóddal,
     * amit a JS-oldal a fallback-lánc (kézi IP → QR) következő lépéseként kezel.
     */
    @PluginMethod
    fun discover(call: PluginCall) {
        stopInternal()
        // KÖZEPES #17 (code review 2027-01-01): egy korábbi, még le nem zárt `pendingCall`-t
        // (pl. ha a hívó `discover()`-t hív újra, mielőtt az előző timeout/resolve
        // lezárult volna) EXPLICIT elutasítunk, mielőtt felülírnánk — különben az a
        // JS-promise sosem settle-elne ("elhagyott JS-promise").
        pendingCall?.reject("superseded by a newer discover() call", "superseded")
        resolved = false
        pendingCall = call

        val manager = context.getSystemService(android.content.Context.NSD_SERVICE) as? NsdManager
        if (manager == null) {
            call.reject("NsdManager not available on this device", "unavailable")
            return
        }
        nsdManager = manager

        val listener = object : NsdManager.DiscoveryListener {
            override fun onDiscoveryStarted(serviceType: String) {
                // no-op — a timeout-handler kezeli, ha semmi nem érkezik.
            }

            override fun onServiceFound(serviceInfo: NsdServiceInfo) {
                if (resolved) return
                manager.resolveService(serviceInfo, object : NsdManager.ResolveListener {
                    override fun onResolveFailed(info: NsdServiceInfo, errorCode: Int) {
                        // Egy találat feloldása bukhat (pl. párhuzamos resolve-limit) — a
                        // discovery megy tovább, esetleg jön másik onServiceFound.
                    }

                    override fun onServiceResolved(info: NsdServiceInfo) {
                        if (resolved) return
                        resolved = true
                        val host = info.host?.hostAddress
                        if (host == null) {
                            finishWithError("resolve returned no host address", "resolve_failed")
                            return
                        }
                        val result = JSObject()
                        result.put("host", host)
                        result.put("port", info.port)
                        result.put("serviceName", info.serviceName)
                        finishWithResult(result)
                    }
                })
            }

            override fun onServiceLost(serviceInfo: NsdServiceInfo) {
                // no-op
            }

            override fun onDiscoveryStopped(serviceType: String) {
                // no-op
            }

            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                finishWithError("startDiscovery failed with code $errorCode", "start_failed")
            }

            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {
                // no-op — a stop hibája nem befolyásolja a call eredményét.
            }
        }
        discoveryListener = listener

        val timeoutMs = if (call.hasOption("timeoutMs")) {
            call.getLong("timeoutMs", DEFAULT_TIMEOUT_MS) ?: DEFAULT_TIMEOUT_MS
        } else {
            DEFAULT_TIMEOUT_MS
        }

        val handler = Handler(Looper.getMainLooper())
        timeoutHandler = handler
        handler.postDelayed({
            if (!resolved) {
                finishWithError("no _familyos._tcp service found within ${timeoutMs}ms", "timeout")
            }
        }, timeoutMs)

        manager.discoverServices(SERVICE_TYPE, NsdManager.PROTOCOL_DNS_SD, listener)
    }

    /** A wizard komponens hívja, ha a felhasználó elhagyja a keresés-képernyőt — leállítja a
     * még futó discovery-t, hogy ne szivárogjon a listener. */
    @PluginMethod
    fun stopDiscovery(call: PluginCall) {
        stopInternal()
        call.resolve()
    }

    private fun finishWithResult(result: JSObject) {
        timeoutHandler?.removeCallbacksAndMessages(null)
        pendingCall?.resolve(result)
        pendingCall = null
        stopInternal()
    }

    private fun finishWithError(message: String, code: String) {
        timeoutHandler?.removeCallbacksAndMessages(null)
        pendingCall?.reject(message, code)
        pendingCall = null
        stopInternal()
    }

    private fun stopInternal() {
        timeoutHandler?.removeCallbacksAndMessages(null)
        timeoutHandler = null
        val listener = discoveryListener
        if (listener != null) {
            try {
                nsdManager?.stopServiceDiscovery(listener)
            } catch (_: IllegalArgumentException) {
                // A discovery már leállt / sosem indult el érvényesen — biztonságosan eldobható.
            }
        }
        discoveryListener = null
    }
}
