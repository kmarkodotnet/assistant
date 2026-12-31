import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { reencodeAsJpeg } from './image-reencode.util';

// NOTE: a jsdom-tesztkörnyezet NEM implementálja a HTMLCanvasElement.getContext()-et
// (lásd jsdom "canvas" csomag-követelménye) — ezért egy minimális hamis <canvas>-t
// adunk vissza `document.createElement` mockolásával, hogy a `reencodeAsJpeg` logikáját
// (drawImage hívás, toBlob minőség-paraméter, bitmap.close()) valódi canvas-rendelés
// nélkül lehessen ellenőrizni.

describe('reencodeAsJpeg', () => {
  let drawImageMock: ReturnType<typeof vi.fn>;
  let toBlobMock: ReturnType<typeof vi.fn>;
  let closeMock: ReturnType<typeof vi.fn>;
  let createElementSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    drawImageMock = vi.fn();
    toBlobMock = vi.fn();
    closeMock = vi.fn();

    const fakeCanvas = {
      width: 0,
      height: 0,
      getContext: vi.fn(() => ({ drawImage: drawImageMock })),
      toBlob: toBlobMock,
    } as unknown as HTMLCanvasElement;

    const realCreateElement = document.createElement.bind(document);
    createElementSpy = vi.spyOn(document, 'createElement').mockImplementation((tag: string) => {
      if (tag === 'canvas') return fakeCanvas;
      return realCreateElement(tag);
    });

    vi.stubGlobal(
      'createImageBitmap',
      vi.fn(async () => ({ width: 640, height: 480, close: closeMock }))
    );
  });

  afterEach(() => {
    createElementSpy.mockRestore();
    vi.unstubAllGlobals();
  });

  it('a bitmap méretére állítja a canvas-t és kirajzolja (0,0)-ra', async () => {
    toBlobMock.mockImplementation((cb: (b: Blob | null) => void) => cb(new Blob(['jpeg'], { type: 'image/jpeg' })));
    const source = new Blob(['source-bytes']);

    await reencodeAsJpeg(source, 0.85);

    expect(drawImageMock).toHaveBeenCalledWith(expect.objectContaining({ width: 640, height: 480 }), 0, 0);
  });

  it('a toBlob-ot "image/jpeg"-vel és a megadott minőséggel hívja, és a visszaadott blobot adja vissza', async () => {
    const resultBlob = new Blob(['jpeg-out'], { type: 'image/jpeg' });
    toBlobMock.mockImplementation((cb: (b: Blob | null) => void) => cb(resultBlob));
    const source = new Blob(['source-bytes']);

    const result = await reencodeAsJpeg(source, 0.85);

    expect(toBlobMock).toHaveBeenCalledWith(expect.any(Function), 'image/jpeg', 0.85);
    expect(result).toBe(resultBlob);
  });

  it('a bitmapot a végén lezárja (close()) sikeres újrakódolás után is', async () => {
    toBlobMock.mockImplementation((cb: (b: Blob | null) => void) => cb(new Blob(['x'], { type: 'image/jpeg' })));
    await reencodeAsJpeg(new Blob(['x']), 0.85);
    expect(closeMock).toHaveBeenCalled();
  });

  it('ha a toBlob null-lal tér vissza, elutasítja a Promise-t', async () => {
    toBlobMock.mockImplementation((cb: (b: Blob | null) => void) => cb(null));
    await expect(reencodeAsJpeg(new Blob(['x']), 0.85)).rejects.toThrow();
  });
});
