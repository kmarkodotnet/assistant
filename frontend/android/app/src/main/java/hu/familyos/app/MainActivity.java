package hu.familyos.app;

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
        super.onCreate(savedInstanceState);
    }
}
