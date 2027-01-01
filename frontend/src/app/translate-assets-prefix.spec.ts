import { describe, it, expect } from 'vitest';
import { translateAssetsPrefix } from './app.config';

describe('translateAssetsPrefix — abszolút same-origin i18n URL (CapacitorHttp natív réteg miatt)', () => {
  it('weben a kiszolgáló originjére épül', () => {
    expect(translateAssetsPrefix('https://family-os.lan/')).toBe('https://family-os.lan/assets/i18n/');
    expect(translateAssetsPrefix('https://family-os.lan/documents/upload')).toBe('https://family-os.lan/assets/i18n/');
  });

  it('natívon a WebView localhost originjére épül (nem relatív)', () => {
    expect(translateAssetsPrefix('https://localhost/')).toBe('https://localhost/assets/i18n/');
  });
});
