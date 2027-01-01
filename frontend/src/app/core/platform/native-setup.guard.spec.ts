import { describe, it, expect, vi } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { Router } from '@angular/router';
import { NativeSetupService } from './native-setup.service';
import { nativeSetupGuard } from './native-setup.guard';

// NOTE: no TestBed (project convention). `Router.createUrlTree` is a pure-ish method that
// works against a bare `new Router()`-like stub is not practical (Router has many DI deps),
// so a minimal fake with the one method the guard calls is used instead — consistent with
// how other specs in this codebase fake out collaborators (settings-system.page.spec.ts).

describe('nativeSetupGuard — M3.3', () => {
  function run(isConfigured: boolean) {
    const fakeSetup = { isConfigured: vi.fn().mockReturnValue(isConfigured) } as unknown as NativeSetupService;
    const createUrlTreeSpy = vi.fn().mockReturnValue('URL_TREE');
    const fakeRouter = { createUrlTree: createUrlTreeSpy } as unknown as Router;

    const injector = Injector.create({
      providers: [
        { provide: NativeSetupService, useValue: fakeSetup },
        { provide: Router, useValue: fakeRouter },
      ],
    });

    const result = runInInjectionContext(injector, () =>
      nativeSetupGuard({} as never, { url: '/' } as never)
    );
    return { result, createUrlTreeSpy };
  }

  it('true-t ad, ha a szerver base-URL már konfigurált (weben mindig, natívon ha ismert)', () => {
    const { result, createUrlTreeSpy } = run(true);
    expect(result).toBe(true);
    expect(createUrlTreeSpy).not.toHaveBeenCalled();
  });

  it('a /setup/server-re irányító UrlTree-t ad, ha még nincs konfigurálva a base-URL', () => {
    const { result, createUrlTreeSpy } = run(false);
    expect(result).toBe('URL_TREE');
    expect(createUrlTreeSpy).toHaveBeenCalledWith(['/setup/server']);
  });
});
