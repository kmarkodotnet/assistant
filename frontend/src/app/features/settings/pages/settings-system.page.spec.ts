import { describe, it, expect, vi } from 'vitest';
import { signal } from '@angular/core';
import { SettingsSystemPage } from './settings-system.page';

// NOTE: this project's vitest setup does not bootstrap Angular's TestBed (see
// notifications.page.spec.ts) — component logic is tested by invoking the real
// prototype methods against a hand-built fake `this`.

function ofValue<T>(value: T) {
  return { subscribe: (observer: { next: (v: T) => void }) => observer.next(value) };
}

function makeFakeCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    http: { patch: vi.fn(), get: vi.fn() },
    notify: { success: vi.fn(), error: vi.fn(), info: vi.fn() },
    saving: signal(false),
    auditRetentionDays: signal<number | null>(30),
    smtpHost: signal(''),
    smtpPort: signal<number | null>(null),
    smtpFrom: signal(''),
    ...overrides,
  };
  ctx['save'] = SettingsSystemPage.prototype.save.bind(ctx);
  return ctx as unknown as {
    http: { patch: ReturnType<typeof vi.fn>; get: ReturnType<typeof vi.fn> };
    notify: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn> };
    saving: ReturnType<typeof signal<boolean>>;
    auditRetentionDays: ReturnType<typeof signal<number | null>>;
    smtpHost: ReturnType<typeof signal<string>>;
    smtpPort: ReturnType<typeof signal<number | null>>;
    smtpFrom: ReturnType<typeof signal<string>>;
    save: () => Promise<void>;
  };
}

describe('SettingsSystemPage.save — honest no-op response (code-review-teendok C-A10)', () => {
  it('applied:false shows an info notice mentioning the restart note, not a success toast', async () => {
    const ctx = makeFakeCtx();
    ctx.http.patch.mockReturnValue(
      ofValue({ applied: false, note: 'restart szükséges — a beállítás env-változóból él' }),
    );

    await ctx.save();

    expect(ctx.notify.info).toHaveBeenCalledTimes(1);
    expect(ctx.notify.info.mock.calls[0][0]).toContain('restart szükséges');
    expect(ctx.notify.success).not.toHaveBeenCalled();
  });

  it('applied:true (future backend) shows a plain success toast instead', async () => {
    const ctx = makeFakeCtx();
    ctx.http.patch.mockReturnValue(ofValue({ applied: true, note: '' }));

    await ctx.save();

    expect(ctx.notify.success).toHaveBeenCalledTimes(1);
    expect(ctx.notify.info).not.toHaveBeenCalled();
  });

  it('a failed request still reports an error, not the info notice', async () => {
    const ctx = makeFakeCtx();
    ctx.http.patch.mockReturnValue({
      subscribe: (observer: { error: () => void }) => observer.error(),
    });

    await ctx.save();

    expect(ctx.notify.error).toHaveBeenCalledTimes(1);
    expect(ctx.notify.info).not.toHaveBeenCalled();
    expect(ctx.notify.success).not.toHaveBeenCalled();
  });

  it('resets saving to false in every case', async () => {
    const ctx = makeFakeCtx();
    ctx.http.patch.mockReturnValue(ofValue({ applied: false, note: 'x' }));

    await ctx.save();

    expect(ctx.saving()).toBe(false);
  });
});
