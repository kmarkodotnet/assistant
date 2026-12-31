import { describe, it, expect, vi, beforeEach } from 'vitest';

// NOTE: ugyanaz a minta, mint a `native-setup.service.spec.ts`-ben — ez a projekt nem
// bootstrapolja a TestBed-et, a `@capacitor/camera`-t és az `image-reencode.util`-ot
// mockoljuk, a service-t közvetlenül `new`-oljuk (nincs saját `inject()`-je).

const { getPhotoMock, reencodeAsJpegMock } = vi.hoisted(() => ({
  getPhotoMock: vi.fn(),
  reencodeAsJpegMock: vi.fn(),
}));

vi.mock('@capacitor/camera', () => ({
  Camera: { getPhoto: getPhotoMock },
  CameraResultType: { Uri: 'uri' },
  CameraSource: { Camera: 'camera' },
}));

vi.mock('./image-reencode.util', () => ({
  reencodeAsJpeg: reencodeAsJpegMock,
}));

// Importok a mockok UTÁN (vitest hoisting).
import { CameraCaptureService, CAMERA_MAX_LONG_EDGE_PX, CAMERA_JPEG_QUALITY } from './camera-capture.service';

describe('CameraCaptureService', () => {
  let service: CameraCaptureService;
  let fetchMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    getPhotoMock.mockReset();
    reencodeAsJpegMock.mockReset();
    service = new CameraCaptureService();
    fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
  });

  describe('termék-paraméterek (M4-b döntés — NE módosítsd validáció nélkül)', () => {
    it('a hosszabb él max 3000 px', () => {
      expect(CAMERA_MAX_LONG_EDGE_PX).toBe(3000);
    });

    it('JPEG minőség 85', () => {
      expect(CAMERA_JPEG_QUALITY).toBe(85);
    });
  });

  describe('capturePhoto', () => {
    it('pontosan a dokumentált paraméterekkel hívja a Camera.getPhoto()-t', async () => {
      getPhotoMock.mockResolvedValue({ webPath: 'capacitor://foto.jpg', format: 'jpeg' });
      const jpegBlob = new Blob(['jpeg-bytes'], { type: 'image/jpeg' });
      fetchMock.mockResolvedValue({ blob: () => Promise.resolve(jpegBlob) });

      await service.capturePhoto();

      expect(getPhotoMock).toHaveBeenCalledWith(
        expect.objectContaining({
          resultType: 'uri',
          source: 'camera',
          quality: 85,
          width: 3000,
          height: 3000,
          correctOrientation: true,
        })
      );
    });

    it('JPEG-formátumú fotónál NEM hívja az újrakódolást, és a megfelelő fájlnevet/típust adja', async () => {
      getPhotoMock.mockResolvedValue({ webPath: 'capacitor://foto.jpg', format: 'jpeg' });
      const jpegBlob = new Blob(['jpeg-bytes'], { type: 'image/jpeg' });
      fetchMock.mockResolvedValue({ blob: () => Promise.resolve(jpegBlob) });

      const file = await service.capturePhoto();

      expect(reencodeAsJpegMock).not.toHaveBeenCalled();
      expect(file).not.toBeNull();
      expect(file!.type).toBe('image/jpeg');
      expect(file!.name).toMatch(/^foto-\d{8}-\d{6}\.jpg$/);
    });

    it('nem-JPEG formátumnál (pl. HEIC) megpróbálja a canvas-alapú újrakódolást', async () => {
      getPhotoMock.mockResolvedValue({ webPath: 'capacitor://foto.heic', format: 'heic' });
      const heicBlob = new Blob(['heic-bytes'], { type: 'image/heic' });
      const reencoded = new Blob(['jpeg-bytes'], { type: 'image/jpeg' });
      fetchMock.mockResolvedValue({ blob: () => Promise.resolve(heicBlob) });
      reencodeAsJpegMock.mockResolvedValue(reencoded);

      const file = await service.capturePhoto();

      expect(reencodeAsJpegMock).toHaveBeenCalledWith(heicBlob, 0.85);
      expect(file!.type).toBe('image/jpeg');
    });

    it('ha az újrakódolás elbukik (HEIC-dekódolás nem támogatott), az EREDETI blobot adja tovább hiba helyett', async () => {
      getPhotoMock.mockResolvedValue({ webPath: 'capacitor://foto.heic', format: 'heic' });
      const heicBlob = new Blob(['heic-bytes'], { type: 'image/heic' });
      fetchMock.mockResolvedValue({ blob: () => Promise.resolve(heicBlob) });
      reencodeAsJpegMock.mockRejectedValue(new Error('decode-failed'));

      const file = await service.capturePhoto();

      expect(file).not.toBeNull();
      // A File konstruktor a megadott 'image/jpeg' típust állítja be a fájlnévhez —
      // a tartalom a fallback-ágon az eredeti (nem újrakódolt) blob marad.
      expect(file!.size).toBe(heicBlob.size);
    });

    it('null webPath esetén null-lal tér vissza (nincs mit feltölteni)', async () => {
      getPhotoMock.mockResolvedValue({ webPath: undefined, format: 'jpeg' });
      const file = await service.capturePhoto();
      expect(file).toBeNull();
      expect(fetchMock).not.toHaveBeenCalled();
    });

    it('a Camera plugin reject-jét (pl. a felhasználó megszakította) továbbdobja a hívónak', async () => {
      getPhotoMock.mockRejectedValue(Object.assign(new Error('cancelled'), { code: 'cancelled' }));
      await expect(service.capturePhoto()).rejects.toThrow('cancelled');
    });
  });

  describe('buildFileName', () => {
    it('foto-YYYYMMDD-HHmmss.jpg alakot ad, nullákkal kitöltve', () => {
      const fixed = new Date(2026, 0, 5, 7, 3, 9); // 2026-01-05 07:03:09 (helyi idő)
      expect(service.buildFileName(fixed)).toBe('foto-20260105-070309.jpg');
    });
  });
});
