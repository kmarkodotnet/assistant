import { describe, it, expect, vi } from 'vitest';
import { Injector, runInInjectionContext } from '@angular/core';
import { Router } from '@angular/router';
import { PlatformService } from './platform.service';
import { nativeOnlyGuard } from './native-only.guard';

describe('nativeOnlyGuard — "Szerver címe" képernyő weben nem érhető el', () => {
  function run(isNative: boolean) {
    const fakePlatform = { isNative: vi.fn().mockReturnValue(isNative) } as unknown as PlatformService;
    const createUrlTreeSpy = vi.fn().mockReturnValue('URL_TREE');
    const fakeRouter = { createUrlTree: createUrlTreeSpy } as unknown as Router;

    const injector = Injector.create({
      providers: [
        { provide: PlatformService, useValue: fakePlatform },
        { provide: Router, useValue: fakeRouter },
      ],
    });

    const result = runInInjectionContext(injector, () =>
      nativeOnlyGuard({} as never, { url: '/setup/server' } as never)
    );
    return { result, createUrlTreeSpy };
  }

  it('natívon true-t ad', () => {
    const { result, createUrlTreeSpy } = run(true);
    expect(result).toBe(true);
    expect(createUrlTreeSpy).not.toHaveBeenCalled();
  });

  it('weben a gyökérre irányító UrlTree-t ad', () => {
    const { result, createUrlTreeSpy } = run(false);
    expect(result).toBe('URL_TREE');
    expect(createUrlTreeSpy).toHaveBeenCalledWith(['/']);
  });
});
