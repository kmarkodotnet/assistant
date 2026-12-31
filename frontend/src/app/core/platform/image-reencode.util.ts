/**
 * Android-port M4.1 (08-android-port-terv-full.md, M4-b döntés) — kliens oldali
 * canvas-alapú JPEG-újrakódolás. Csak akkor fut, ha a Camera plugin MÁR NEM JPEG-et adott
 * vissza (a kamera-forrás a gyakorlatban szinte mindig JPEG-et ad — lásd
 * `camera-capture.service.ts` — ez egy védekező, "best effort" ág HEIC/egyéb esetre).
 *
 * MEGJEGYZÉS: a Chromium-alapú Android WebView HEIC-dekódolása NEM garantált — ha a
 * `createImageBitmap` elbukik egy valódi HEIC blobon, ez a függvény dob, és a hívó fél
 * (`camera-capture.service.ts`) az EREDETI blobot adja tovább (a backend MIME-whitelist-je
 * HEIC-et is enged, A5/A6 — tehát ez nem adatvesztés, csak a JPEG-konzisztencia elmarad
 * ebben a ritka esetben).
 */
export async function reencodeAsJpeg(blob: Blob, quality: number): Promise<Blob> {
  const bitmap = await createImageBitmap(blob);
  try {
    const canvas = document.createElement('canvas');
    canvas.width = bitmap.width;
    canvas.height = bitmap.height;
    const ctx = canvas.getContext('2d');
    if (!ctx) {
      throw new Error('canvas-2d-context-unavailable');
    }
    ctx.drawImage(bitmap, 0, 0);
    return await new Promise<Blob>((resolve, reject) => {
      canvas.toBlob(
        result => (result ? resolve(result) : reject(new Error('canvas-toBlob-failed'))),
        'image/jpeg',
        quality
      );
    });
  } finally {
    bitmap.close?.();
  }
}
