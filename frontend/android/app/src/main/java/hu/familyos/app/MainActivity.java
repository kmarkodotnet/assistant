package hu.familyos.app;

import android.content.Intent;
import android.os.Bundle;
import com.getcapacitor.BridgeActivity;

public class MainActivity extends BridgeActivity {
    // M3.3 (08-android-port-terv-full.md): a family-os mDNS-felderítő (NsdManager)
    // egyedi Capacitor-plugin, csak a natív rétegben él, npm-be nem publikált. A Capacitor
    // konvenció szerint a registerPlugin()-t onCreate()-ben, a super.onCreate() ELŐTT kell
    // hívni.
    @Override
    public void onCreate(Bundle savedInstanceState) {
        registerPlugin(NetworkDiscoveryPlugin.class);
        // M2.2 (08-android-port-terv-full.md): natív Google-bejelentkezés Credential
        // Manager-rel, a NetworkDiscoveryPlugin mintájára.
        registerPlugin(GoogleAuthPlugin.class);
        // M4.2 (08-android-port-terv-full.md): share-target (SEND/SEND_MULTIPLE) fogadó —
        // lásd ShareIntentPlugin.kt.
        registerPlugin(ShareIntentPlugin.class);
        super.onCreate(savedInstanceState);
        // Az első indításkor kapott intent (pl. ha az app share-targetként indult) is
        // SEND/SEND_MULTIPLE lehet — a super.onCreate() UTÁN dolgozzuk fel, hogy a Bridge
        // már készen álljon.
        ShareIntentPlugin.handleIntent(getApplicationContext(), getIntent());
    }

    // singleTask launchMode (lásd AndroidManifest.xml) miatt egy már futó Activity is
    // kaphat új SEND/SEND_MULTIPLE intentet (a felhasználó megosztott valamit, miközben az
    // app már nyitva volt) — ezt onNewIntent() kapja el, NEM onCreate().
    @Override
    public void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        ShareIntentPlugin.handleIntent(getApplicationContext(), intent);
    }
}
