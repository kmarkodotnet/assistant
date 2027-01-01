import { describe, it, expect } from 'vitest';
import { isUpdateAvailable } from './version-compare.util';

describe('isUpdateAvailable — M8.3 verzió-összevetés', () => {
  it('eltérő verziónál true-t ad', () => {
    expect(isUpdateAvailable('1.2.0', '1.3.0')).toBe(true);
  });

  it('egyező verziónál false-t ad', () => {
    expect(isUpdateAvailable('1.2.0', '1.2.0')).toBe(false);
  });

  it('whitespace és vezető "v" normalizálás után egyezőnek számít', () => {
    expect(isUpdateAvailable('1.2.0', '  v1.2.0 ')).toBe(false);
    expect(isUpdateAvailable('v1.2.0', '1.2.0')).toBe(false);
  });

  it('null szerver-verziónál nincs banner (false)', () => {
    expect(isUpdateAvailable('1.2.0', null)).toBe(false);
  });

  it('undefined szerver-verziónál nincs banner (false)', () => {
    expect(isUpdateAvailable('1.2.0', undefined)).toBe(false);
  });

  it('üres string szerver-verziónál nincs banner (false)', () => {
    expect(isUpdateAvailable('1.2.0', '   ')).toBe(false);
  });

  it('a backend "version+commit" alakból már levágott, tiszta verziót várja (a hívó felelőssége) — itt csak a tiszta eltérést nézi', () => {
    expect(isUpdateAvailable('1.4.2', '1.4.3')).toBe(true);
  });
});
