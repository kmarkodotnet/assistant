import { describe, it, expect, vi, beforeEach } from 'vitest';

// NOTE: this project's vitest setup does not bootstrap TestBed (see notifications.page.spec.ts).
// `qrcode` is mocked so the test never runs the real QR-matrix algorithm — only the call
// arguments (the encoded server URL) and the component's resulting signal state matter for
// M3.4 (08-android-port-terv-full.md).

const { toDataURLMock } = vi.hoisted(() => ({ toDataURLMock: vi.fn() }));

vi.mock('qrcode', () => ({
  default: { toDataURL: toDataURLMock },
}));

// Imported AFTER the mock, per vitest hoisting rules.
import { MobileSetupPage } from './mobile-setup.page';

describe('MobileSetupPage — M3.4 QR-onboarding', () => {
  beforeEach(() => {
    toDataURLMock.mockReset();
  });

  it('a jelenlegi origin URL-t kódolja QR-be, és a data-URL-t a qrDataUrl signalba teszi', async () => {
    toDataURLMock.mockResolvedValue('data:image/png;base64,FAKE');
    const page = new MobileSetupPage();

    await page.generateQr();

    expect(toDataURLMock).toHaveBeenCalledWith(page.serverUrl, { errorCorrectionLevel: 'M' });
    expect(page.qrDataUrl()).toBe('data:image/png;base64,FAKE');
    expect(page.qrError()).toBe(false);
  });

  it('QR-generálási hiba esetén qrError=true, qrDataUrl=null (a lap hibaüzenetet mutat, nem törik el)', async () => {
    toDataURLMock.mockRejectedValue(new Error('encode failed'));
    const page = new MobileSetupPage();

    await page.generateQr();

    expect(page.qrDataUrl()).toBeNull();
    expect(page.qrError()).toBe(true);
  });

  it('a CA- és APK-letöltési linkek a szerver origin alatti /downloads/ útvonalra mutatnak', () => {
    const page = new MobileSetupPage();
    expect(page.caDownloadUrl).toBe(`${page.serverUrl}/downloads/family-os-ca.crt`);
    expect(page.apkDownloadUrl).toBe(`${page.serverUrl}/downloads/family-os.apk`);
  });
});
