import { registerPlugin } from '@capacitor/core';

/**
 * Android-port M3.3 (08-android-port-terv-full.md) — TypeScript-oldali szerződés a
 * `NetworkDiscoveryPlugin.kt` egyedi (npm-be nem publikált) Capacitor-pluginhoz. A
 * plugint az Android-projekt `MainActivity`-je regisztrálja (`registerPlugin(...)` az
 * `onCreate()`-ben); ez a fájl csak a JS↔natív hívás típusos burkolata.
 *
 * Weben ez a plugin NINCS implementálva (nincs webes NSD-egyenérték) — a hívó oldal
 * (`NativeSetupService`) `PlatformService.isNative()` mögé zárja, így web-build-en
 * ehhez a fájlhoz soha nem érkezik hívás, csak importálódik (nulla web-regresszió).
 */
export interface NetworkDiscoveryResult {
  /** A feloldott szolgáltatás IP-címe (a natív kliens EZT az IP-t hívja, lásd M3-b). */
  host: string;
  port: number;
  serviceName: string;
}

export interface NetworkDiscoveryOptions {
  /** Max várakozás ms-ben, mielőtt a plugin "timeout" hibával bukik. Alapérték: 8000. */
  timeoutMs?: number;
}

export interface NetworkDiscoveryPlugin {
  /** Elindítja az mDNS-keresést a `_familyos._tcp` szolgáltatásra; az első feloldott
   * találattal resolve-ol, vagy `timeoutMs` letelte után reject-tel bukik. */
  discover(options?: NetworkDiscoveryOptions): Promise<NetworkDiscoveryResult>;
  /** Egy folyamatban lévő keresés leállítása (pl. ha a felhasználó elnavigál). */
  stopDiscovery(): Promise<void>;
}

export const NetworkDiscovery = registerPlugin<NetworkDiscoveryPlugin>('NetworkDiscovery');
