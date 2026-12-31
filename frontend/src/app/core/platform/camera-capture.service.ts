import { Injectable } from '@angular/core';
import { Camera, CameraResultType, CameraSource } from '@capacitor/camera';
import { reencodeAsJpeg } from './image-reencode.util';

/**
 * ⚠️ TERMÉK-PARAMÉTER (08-android-port-terv-full.md, M4.1 / "M4-b" döntés feloldása) —
 * a hosszabb él max 3000 px, JPEG minőség 85. KONZERVATÍVABB, mint a v1.0-terv eredeti
 * 2500px-je, mert az agresszív átméretezés rontja az OCR-pontosságot (F8 munka
 * tapasztalata). Ezt a két konstanst KIZÁRÓLAG egy dokumentált A/B-próba alapján szabad
 * módosítani (lásd `docs/android/README.md` "M4 — Kamera-feltöltés" szakasza: 3000px vs
 * eredeti néhány valós számlán, OCR-pontosság összevetve) — NE változtasd csendben.
 */
export const CAMERA_MAX_LONG_EDGE_PX = 3000;
export const CAMERA_JPEG_QUALITY = 85;

/**
 * Android-port M4.1 — natív "Fotózás" gomb a dokumentum-feltöltő oldalon. A hívó fél
 * (`document-upload.page.ts`) ezt `PlatformService.isNative()` mögé zárja — weben a
 * `@capacitor/camera` natív implementációja nincs jelen, csak a JS-interfész (nulla
 * web-regresszió, a plugin importja önmagában nem hív natív kódot).
 *
 * A kész `File` a MEGLÉVŐ upload-úton megy tovább (`DocumentsFacade.uploadFiles` →
 * `POST /api/v1/documents`, Idempotency-Key) — ez a service csak a fotót készíti elő.
 */
@Injectable({ providedIn: 'root' })
export class CameraCaptureService {
  /**
   * Megnyitja a natív kamerát; siker esetén a kész, előkészített fotóval tér vissza
   * `File`-ként (`foto-YYYYMMDD-HHmmss.jpg`, `image/jpeg`). Ha a felhasználó megszakítja
   * a fotózást, a Capacitor Camera plugin `reject`-tel bukik — a hívó fél ezt csendben
   * kezelje (ugyanúgy, mint a `GoogleAuthPlugin` "cancelled" ágát).
   *
   * A `width`/`height` bounding-box paraméter natívon méretezi át a fotót úgy, hogy az
   * arány megmaradjon és a HOSSZABB él kerüljön a megadott érték alá/fölé — ez elkerüli a
   * kliens oldali canvas-alapú újrakódolást a normál (JPEG) esetben, ami a WebView
   * HEIC-dekódolási korlátai miatt megbízhatatlan lenne.
   */
  async capturePhoto(): Promise<File | null> {
    const photo = await Camera.getPhoto({
      resultType: CameraResultType.Uri,
      source: CameraSource.Camera,
      quality: CAMERA_JPEG_QUALITY,
      width: CAMERA_MAX_LONG_EDGE_PX,
      height: CAMERA_MAX_LONG_EDGE_PX,
      correctOrientation: true,
    });
    if (!photo.webPath) {
      return null;
    }
    const jpegBlob = await this.toJpegBlob(photo.webPath, photo.format);
    return new File([jpegBlob], this.buildFileName(), { type: 'image/jpeg' });
  }

  /** `foto-YYYYMMDD-HHmmss.jpg` (M4.1 fájlnév-döntés). Kitéve tesztelésre fix `now`-val. */
  buildFileName(now = new Date()): string {
    const pad = (n: number) => n.toString().padStart(2, '0');
    const stamp =
      `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-` +
      `${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
    return `foto-${stamp}.jpg`;
  }

  /** HEIC/bármi → JPEG (M4-b): ha a plugin már JPEG-et adott (a kamera-forrás esetén ez a
   * gyakorlat), egyszerűen letöltjük a blobot; egyéb formátumnál canvas-alapú
   * újrakódolással konvertálunk. Ha az újrakódolás elbukik (pl. HEIC-dekódolás nem
   * támogatott a WebView-ban), az eredeti blobot adjuk tovább — a backend MIME-whitelist-je
   * ezt is engedi (A5/A6), tehát ez nem hiba, csak a JPEG-konzisztencia marad el. */
  private async toJpegBlob(webPath: string, format: string | undefined): Promise<Blob> {
    const response = await fetch(webPath);
    const blob = await response.blob();
    if (format === 'jpeg' || format === 'jpg' || blob.type === 'image/jpeg') {
      return blob;
    }
    try {
      return await reencodeAsJpeg(blob, CAMERA_JPEG_QUALITY / 100);
    } catch {
      return blob;
    }
  }
}
