import { describe, it, expect } from 'vitest';
import { isNetworkError } from './network-error.util';

describe('isNetworkError', () => {
  it('true when status is 0 (transport-level failure)', () => {
    expect(isNetworkError({ status: 0, code: 'error', message: 'Nincs hálózat.' })).toBe(true);
  });

  it('false for a regular HTTP error status', () => {
    expect(isNetworkError({ status: 404, code: 'http_404', message: 'Nem található.' })).toBe(false);
    expect(isNetworkError({ status: 422, code: 'http_422', message: 'Érvénytelen.' })).toBe(false);
  });

  it('false for undefined/null/non-AppError input', () => {
    expect(isNetworkError(undefined)).toBe(false);
    expect(isNetworkError(null)).toBe(false);
    expect(isNetworkError({})).toBe(false);
    expect(isNetworkError('error')).toBe(false);
  });
});
