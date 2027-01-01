/**
 * Android-port M4.4 (08-android-port-terv-full.md) — kis, függőségmentes bináris
 * kódoló/dekódoló segédfüggvények. Két natív service használja (M4.2 share-target
 * fájlbeolvasás, M4.4 offline feltöltési sor) — ide emelve ki a duplikáció elkerülésére.
 * Tisztán függvények, Capacitor/Angular-függőség nélkül → egyszerűen tesztelhető.
 */

/** Blob/File → ArrayBuffer `FileReader`-rel. Szándékosan NEM `Blob.prototype.arrayBuffer()`
 * — a projekt vitest/jsdom-környezetében az nincs implementálva a jsdom-Blobon (a
 * `Response(blob).arrayBuffer()` kerülőút pedig hibásan a Blob `toString()`-jét olvasná
 * jsdom alatt) —, a `FileReader` viszont szabványos Web API, amit mind a böngésző, mind a
 * Capacitor WebView, mind a jsdom-teszt támogat. */
function blobToArrayBuffer(blob: Blob): Promise<ArrayBuffer> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as ArrayBuffer);
    reader.onerror = () => reject(reader.error ?? new Error('FileReader-hiba'));
    reader.readAsArrayBuffer(blob);
  });
}

/** Blob/File tartalmának SHA-256 hash-e hex stringként (kisbetűs, 64 karakter). A
 * hosszú-távú duplikáció-védelem a szerveren a `Document.Sha256` unique indexen áll
 * (A5) — ezt a klienst csak diagnosztikára/napló-metaadatként tartjuk a sorban álló
 * feltöltéseknél, NEM helyettesíti a szerver-oldali ellenőrzést. */
export async function computeSha256Hex(blob: Blob): Promise<string> {
  const buffer = await blobToArrayBuffer(blob);
  // Másolat az aktuális realm-be: jsdom/Node 20 alatt a Blob-ból származó ArrayBuffer idegen
  // realm-ből jön, és a WebCrypto "2nd argument is not instance of ArrayBuffer" hibával
  // elutasítja (CI, Node 20); Node 24 elnézőbb volt, ezért helyben nem látszott.
  const bytes = Uint8Array.from(new Uint8Array(buffer));
  const digest = await crypto.subtle.digest('SHA-256', bytes);
  return Array.from(new Uint8Array(digest))
    .map(b => b.toString(16).padStart(2, '0'))
    .join('');
}

/** Blob → base64 string (a Capacitor Filesystem/Preferences natív rétegei base64-et
 * várnak/adnak vissza bináris tartalomra). Darabolva konvertál, hogy nagyobb fájloknál
 * ne fusson a `String.fromCharCode(...bytes)` hívás argumentum-limitbe. */
export async function blobToBase64(blob: Blob): Promise<string> {
  const buffer = await blobToArrayBuffer(blob);
  const bytes = new Uint8Array(buffer);
  const chunkSize = 0x8000;
  let binary = '';
  for (let i = 0; i < bytes.length; i += chunkSize) {
    binary += String.fromCharCode(...bytes.subarray(i, i + chunkSize));
  }
  return btoa(binary);
}

/** base64 string → Blob, a megadott MIME-típussal. */
export function base64ToBlob(base64: string, mimeType: string): Blob {
  const binary = atob(base64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }
  return new Blob([bytes], { type: mimeType });
}
