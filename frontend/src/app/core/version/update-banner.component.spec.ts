import { describe, it, expect, vi } from 'vitest';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { PlatformService } from '../platform/platform.service';
import { VersionCheckService } from './version-check.service';
import { UpdateBannerComponent } from './update-banner.component';

// NOTE: project convention (lásd mobile-setup.page.spec.ts) — nincs TestBed/ComponentFixture
// ebben a kódbázisban; a DI-t igénylő mezőket `runInInjectionContext`-tel oldjuk fel, a
// template-logikát pedig a mögöttes signalokon/gettereken keresztül teszteljük.

function createComponent(opts: { isNative?: boolean; visible?: boolean; latestServerVersion?: string | null } = {}) {
  const platform = { getApiBaseUrl: vi.fn(() => (opts.isNative ? 'https://family-os.local' : '')) } as unknown as PlatformService;
  const versionCheck = {
    visible: signal(opts.visible ?? false),
    latestServerVersion: signal(opts.latestServerVersion ?? null),
    dismiss: vi.fn(),
  } as unknown as VersionCheckService;

  const injector = Injector.create({
    providers: [
      { provide: PlatformService, useValue: platform },
      { provide: VersionCheckService, useValue: versionCheck },
    ],
  });
  const component = runInInjectionContext(injector, () => new UpdateBannerComponent());
  return { component, platform, versionCheck };
}

describe('UpdateBannerComponent — M8.3 verzió-banner', () => {
  it('a letöltési link a natív base-URL alatti /downloads/ útvonalra mutat', () => {
    const { component } = createComponent({ isNative: true });
    expect(component.downloadUrl).toBe('https://family-os.local/downloads/');
  });

  it('weben (üres base-URL) a letöltési link relatív /downloads/-re mutat', () => {
    const { component } = createComponent({ isNative: false });
    expect(component.downloadUrl).toBe('/downloads/');
  });
});
