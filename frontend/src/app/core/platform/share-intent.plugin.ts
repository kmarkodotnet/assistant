import { registerPlugin } from '@capacitor/core';

/**
 * Android-port M4.2 (08-android-port-terv-full.md) — TypeScript-oldali szerződés a
 * `ShareIntentPlugin.kt` egyedi (npm-be nem publikált) Capacitor-pluginhoz, a
 * `NetworkDiscoveryPlugin.kt`/`network-discovery.plugin.ts` páros mintájára. A plugint
 * az Android-projekt `MainActivity`-je regisztrálja (`registerPlugin(...)` az
 * `onCreate()`-ben); ez a fájl csak a JS↔natív hívás típusos burkolata.
 *
 * A `@capacitor/app` `appUrlOpen` eseménye NEM elég `ACTION_SEND`/`SEND_MULTIPLE`
 * megosztás-fogadáshoz (csak deep-link URL-eket ad át) — ezért egy kis natív Kotlin
 * plugin fogja be a `MainActivity.onCreate`/`onNewIntent` bejövő intentjeit, a tartalmat
 * (`content://` URI-k) az app cache-mappájába másolja, és a JS-oldal innen kérdezi le.
 *
 * Weben ez a plugin NINCS implementálva — a hívó oldal (`ShareIntentService`)
 * `PlatformService.isNative()` mögé zárja, nulla web-regresszió.
 */
export interface PendingShareFile {
  /** Abszolút natív fájl-elérési út az app cache-mappájában (a plugin már lemásolta ide
   * a `content://` forrásból) — a `ShareIntentService` ezt olvassa be `@capacitor/filesystem`-mel. */
  path: string;
  mimeType: string;
  name: string;
  size: number;
}

export interface ShareIntentPlugin {
  /** A még fel nem dolgozott, megosztásból érkezett fájlok (app-indítás óta, vagy a
   * legutóbbi `clear()` óta felgyűlt intentek). NEM üríti ki — `clear()`-t a sikeres
   * átvétel után kell hívni. */
  getPendingShares(): Promise<{ files: PendingShareFile[] }>;
  /** Kiüríti a natív oldali várólistát (a JS-oldal már átvette/beolvasta a fájlokat). */
  clear(): Promise<void>;
}

export const ShareIntent = registerPlugin<ShareIntentPlugin>('ShareIntent');
