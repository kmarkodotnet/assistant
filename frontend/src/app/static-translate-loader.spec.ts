import { describe, it, expect } from 'vitest';
import { firstValueFrom } from 'rxjs';
import { StaticTranslateLoader } from './app.config';

describe('StaticTranslateLoader — beágyazott fordítás (nincs HTTP, natívon is működik)', () => {
  it('hu nyelvre a beágyazott szótárat adja, benne a login kulcsokkal', async () => {
    const t = await firstValueFrom(new StaticTranslateLoader().getTranslation('hu')) as { login?: Record<string, string> };
    expect(t.login?.['googleNative']).toBeTruthy();
    expect(t.login?.['subtitle']).toBeTruthy();
  });

  it('ismeretlen nyelvre üres szótárat ad (nem dob, nem kér hálózatot)', async () => {
    const t = await firstValueFrom(new StaticTranslateLoader().getTranslation('xx'));
    expect(t).toEqual({});
  });
});
