import { describe, it, expect } from 'vitest';
import { signal } from '@angular/core';
import { AuditLogPage } from './audit-log.page';

// NOTE: this project's vitest setup does not bootstrap TestBed (see
// notifications.page.spec.ts) — the mobile card-view (<640px, M6.3 /
// 08-android-port-terv-full.md) added alongside the unchanged desktop table
// reuses the SAME component state (`result`, `expandedRows`, `entityLink`) as
// the table, so exercising that shared logic also covers what the card view
// renders, without needing to render the template itself.

describe('AuditLogPage — class existence', () => {
  it('is defined', () => {
    expect(AuditLogPage).toBeDefined();
    expect(typeof AuditLogPage).toBe('function');
  });

  it('exposes toggleRow and entityLink used by both the table and the mobile card view', () => {
    expect(typeof AuditLogPage.prototype.toggleRow).toBe('function');
    expect(typeof AuditLogPage.prototype.entityLink).toBe('function');
  });
});

describe('AuditLogPage.entityLink — routes shared by the table and the <640px card view', () => {
  function makeCtx() {
    return { entityLink: AuditLogPage.prototype.entityLink } as Pick<AuditLogPage, 'entityLink'>;
  }

  it('Document entity → /documents/:id', () => {
    const ctx = makeCtx();
    expect(ctx.entityLink('Document', 'doc-1')).toEqual(['/documents', 'doc-1']);
  });

  it('FamilyMember entity → /family (no per-item route)', () => {
    const ctx = makeCtx();
    expect(ctx.entityLink('FamilyMember', 'fm-1')).toEqual(['/family']);
  });

  it('unknown entity type → null (renders as plain text, not a link, in both views)', () => {
    const ctx = makeCtx();
    expect(ctx.entityLink('SomethingElse', 'x-1')).toBeNull();
  });

  it('missing entityId → null', () => {
    const ctx = makeCtx();
    expect(ctx.entityLink('Document', null)).toBeNull();
  });
});

describe('AuditLogPage.toggleRow — details expand/collapse (shared by table + mobile card)', () => {
  function makeCtx() {
    const ctx = { expandedRows: signal(new Set<string>()) };
    (ctx as unknown as { toggleRow: (id: string) => void }).toggleRow =
      AuditLogPage.prototype.toggleRow.bind(ctx);
    return ctx as unknown as { expandedRows: ReturnType<typeof signal<Set<string>>>; toggleRow: (id: string) => void };
  }

  it('first call expands the row', () => {
    const ctx = makeCtx();
    ctx.toggleRow('a1');
    expect(ctx.expandedRows().has('a1')).toBe(true);
  });

  it('second call on the same id collapses it again', () => {
    const ctx = makeCtx();
    ctx.toggleRow('a1');
    ctx.toggleRow('a1');
    expect(ctx.expandedRows().has('a1')).toBe(false);
  });

  it('does not affect other expanded rows', () => {
    const ctx = makeCtx();
    ctx.toggleRow('a1');
    ctx.toggleRow('a2');
    expect(ctx.expandedRows().has('a1')).toBe(true);
    expect(ctx.expandedRows().has('a2')).toBe(true);
  });
});
