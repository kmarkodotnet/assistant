import { describe, it, expect } from 'vitest';
import { isUpdateAvailable } from './version-compare.util';

describe('isUpdateAvailable — M8.3 verzió-összevetés', () => {
  it('újabb szerver-verziónál true-t ad', () => {
    expect(isUpdateAvailable('1.2.0', '1.3.0')).toBe(true);
    expect(isUpdateAvailable('1.4.2', '1.4.3')).toBe(true);
    expect(isUpdateAvailable('1.9.9', '2.0.0')).toBe(true);
  });

  it('egyező verziónál false-t ad', () => {
    expect(isUpdateAvailable('1.2.0', '1.2.0')).toBe(false);
  });

  it('RÉGEBBI szerver-verziónál nincs banner (review N1: az eltérés önmagában nem "új verzió")', () => {
    expect(isUpdateAvailable('1.3.0', '1.2.0')).toBe(false);
    expect(isUpdateAvailable('1.0.0', '0.1.0')).toBe(false);
  });

  it('előkiadás/build-utótag levágva összevethető (1.0.0-rc.2 == 1.0.0; 1.0.1+abc > 1.0.0)', () => {
    expect(isUpdateAvailable('1.0.0', '1.0.0-rc.2')).toBe(false);
    expect(isUpdateAvailable('1.0.0', '1.0.1+abc123')).toBe(true);
  });

  it('whitespace és vezető "v" normalizálás után egyezőnek számít', () => {
    expect(isUpdateAvailable('1.2.0', '  v1.2.0 ')).toBe(false);
    expect(isUpdateAvailable('v1.2.0', '1.2.0')).toBe(false);
  });

  it('nem szemver alaknál visszaesés a normalizált egyenlőtlenségre', () => {
    expect(isUpdateAvailable('1.2.0', 'build-2027-01-01')).toBe(true);
    expect(isUpdateAvailable('build-2027-01-01', 'build-2027-01-01')).toBe(false);
  });

  it('null/undefined/üres szerver-verziónál nincs banner (false)', () => {
    expect(isUpdateAvailable('1.2.0', null)).toBe(false);
    expect(isUpdateAvailable('1.2.0', undefined)).toBe(false);
    expect(isUpdateAvailable('1.2.0', '   ')).toBe(false);
  });
});
