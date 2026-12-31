import { describe, it, expect } from 'vitest';
import { base64ToBlob, blobToBase64, computeSha256Hex } from './binary-codec';

describe('binary-codec', () => {
  describe('blobToBase64 + base64ToBlob — kör-út', () => {
    it('egy kis szöveges blob base64-re majd vissza blob-bá alakítása visszaadja az eredeti tartalmat', async () => {
      const original = new Blob(['hello family-os'], { type: 'text/plain' });
      const base64 = await blobToBase64(original);
      expect(atob(base64)).toBe('hello family-os');
      const roundTripped = base64ToBlob(base64, 'text/plain');
      expect(roundTripped.size).toBe('hello family-os'.length);
      expect(roundTripped.type).toBe('text/plain');
    });

    it('nagyobb (chunk-határt átlépő) tartalmat is helyesen kódol', async () => {
      const bytes = new Uint8Array(0x8000 + 10).fill(65); // 'A' * (32780)
      const original = new Blob([bytes], { type: 'application/octet-stream' });
      const base64 = await blobToBase64(original);
      const roundTripped = base64ToBlob(base64, 'application/octet-stream');
      expect(roundTripped.size).toBe(bytes.length);
    });
  });

  describe('computeSha256Hex', () => {
    it('ismert tartalomra ismert SHA-256 hexet ad (64 karakter, kisbetűs hex)', async () => {
      const blob = new Blob(['family-os'], { type: 'text/plain' });
      const hash = await computeSha256Hex(blob);
      expect(hash).toMatch(/^[0-9a-f]{64}$/);
    });

    it('azonos tartalomra determinisztikus (ugyanaz a hash)', async () => {
      const a = await computeSha256Hex(new Blob(['same content']));
      const b = await computeSha256Hex(new Blob(['same content']));
      expect(a).toBe(b);
    });

    it('eltérő tartalomra eltérő hash', async () => {
      const a = await computeSha256Hex(new Blob(['content A']));
      const b = await computeSha256Hex(new Blob(['content B']));
      expect(a).not.toBe(b);
    });
  });
});
