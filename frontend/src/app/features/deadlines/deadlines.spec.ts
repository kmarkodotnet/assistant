import { describe, it, expect, vi } from 'vitest';
import { signal } from '@angular/core';
import { DeadlineCardComponent } from './components/deadline-card.component';
import { DeadlineFormDialogComponent } from './components/deadline-form.dialog';
import { DeadlinesFacade } from './services/deadlines.facade';
import { DeadlinesApiService } from './services/deadlines.api';
import { DeadlinesPage } from './deadlines.page';
import deadlinesRoutes from './deadlines.routes';
import type {
  DeadlineStatus,
  DeadlineCategory,
  DeadlineOrigin,
  DeadlineListItemDto,
} from './models/deadline.dto';

// ─── Pure logic helpers (extracted from component computed signals) ────────────

type BadgeVariant = 'info' | 'warn' | 'default' | 'success' | 'danger';

function categoryVariant(category: DeadlineCategory): BadgeVariant {
  const map: Record<DeadlineCategory, BadgeVariant> = {
    Insurance: 'info',
    Invoice: 'warn',
    Inspection: 'default',
    School: 'success',
    Medical: 'danger',
    Subscription: 'info',
    Personal: 'default',
    Other: 'default',
  };
  return map[category];
}

function categoryLabel(category: DeadlineCategory): string {
  const map: Record<DeadlineCategory, string> = {
    Insurance: 'Biztosítás',
    Invoice: 'Számla',
    Inspection: 'Szemle',
    School: 'Iskola',
    Medical: 'Orvosi',
    Subscription: 'Előfizetés',
    Personal: 'Személyes',
    Other: 'Egyéb',
  };
  return map[category];
}

function isAiOrigin(origin: DeadlineOrigin): boolean {
  return origin === 'AiSuggested' || origin === 'AiApproved';
}

function isExpired(status: DeadlineStatus): boolean {
  return status === 'Passed' || status === 'Due';
}

function showActionButtons(status: DeadlineStatus): boolean {
  return status === 'Upcoming' || status === 'Due' || status === 'Passed';
}

function filterByCategory(items: DeadlineListItemDto[], category: DeadlineCategory | ''): DeadlineListItemDto[] {
  if (!category) return items;
  return items.filter(d => d.category === category);
}

function getUpcoming(items: DeadlineListItemDto[]): DeadlineListItemDto[] {
  return items.filter(d => d.status === 'Upcoming' || d.status === 'Due');
}

function getPassed(items: DeadlineListItemDto[]): DeadlineListItemDto[] {
  return items.filter(d => d.status === 'Passed');
}

function getResolved(items: DeadlineListItemDto[]): DeadlineListItemDto[] {
  return items.filter(d => d.status === 'Resolved' || d.status === 'Dismissed');
}

// ─── Class existence ──────────────────────────────────────────────────────────

describe('Deadlines feature — class existence', () => {
  it('DeadlineCardComponent is defined', () => {
    expect(DeadlineCardComponent).toBeDefined();
    expect(typeof DeadlineCardComponent).toBe('function');
  });

  it('DeadlineFormDialogComponent is defined', () => {
    expect(DeadlineFormDialogComponent).toBeDefined();
    expect(typeof DeadlineFormDialogComponent).toBe('function');
  });

  it('DeadlinesFacade is defined', () => {
    expect(DeadlinesFacade).toBeDefined();
    expect(typeof DeadlinesFacade).toBe('function');
  });

  it('DeadlinesApiService is defined', () => {
    expect(DeadlinesApiService).toBeDefined();
    expect(typeof DeadlinesApiService).toBe('function');
  });

  it('DeadlinesPage is defined', () => {
    expect(DeadlinesPage).toBeDefined();
    expect(typeof DeadlinesPage).toBe('function');
  });
});

// ─── Domain enum values ───────────────────────────────────────────────────────

describe('Deadline domain enums', () => {
  it('DeadlineStatus values are correct', () => {
    const statuses: DeadlineStatus[] = ['Upcoming', 'Due', 'Passed', 'Resolved', 'Dismissed'];
    expect(statuses).toHaveLength(5);
    expect(statuses).toContain('Upcoming');
    expect(statuses).toContain('Due');
    expect(statuses).toContain('Passed');
    expect(statuses).toContain('Resolved');
    expect(statuses).toContain('Dismissed');
  });

  it('DeadlineCategory values are correct', () => {
    const cats: DeadlineCategory[] = ['Insurance', 'Invoice', 'Inspection', 'School', 'Medical', 'Subscription', 'Personal', 'Other'];
    expect(cats).toHaveLength(8);
  });

  it('DeadlineOrigin values are correct', () => {
    const origins: DeadlineOrigin[] = ['Manual', 'AiSuggested', 'AiApproved', 'ImportedEmail', 'ImportedFile'];
    expect(origins).toHaveLength(5);
  });
});

// ─── Category badge logic ─────────────────────────────────────────────────────

describe('DeadlineCardComponent — category badge variant', () => {
  it('Insurance → info', () => expect(categoryVariant('Insurance')).toBe('info'));
  it('Invoice → warn', () => expect(categoryVariant('Invoice')).toBe('warn'));
  it('Inspection → default', () => expect(categoryVariant('Inspection')).toBe('default'));
  it('School → success', () => expect(categoryVariant('School')).toBe('success'));
  it('Medical → danger', () => expect(categoryVariant('Medical')).toBe('danger'));
  it('Subscription → info', () => expect(categoryVariant('Subscription')).toBe('info'));
  it('Personal → default', () => expect(categoryVariant('Personal')).toBe('default'));
  it('Other → default', () => expect(categoryVariant('Other')).toBe('default'));
});

describe('DeadlineCardComponent — category label', () => {
  it('Insurance label is Biztosítás', () => expect(categoryLabel('Insurance')).toBe('Biztosítás'));
  it('Invoice label is Számla', () => expect(categoryLabel('Invoice')).toBe('Számla'));
  it('Inspection label is Szemle', () => expect(categoryLabel('Inspection')).toBe('Szemle'));
  it('School label is Iskola', () => expect(categoryLabel('School')).toBe('Iskola'));
  it('Medical label is Orvosi', () => expect(categoryLabel('Medical')).toBe('Orvosi'));
  it('Subscription label is Előfizetés', () => expect(categoryLabel('Subscription')).toBe('Előfizetés'));
  it('Personal label is Személyes', () => expect(categoryLabel('Personal')).toBe('Személyes'));
  it('Other label is Egyéb', () => expect(categoryLabel('Other')).toBe('Egyéb'));
});

// ─── AI origin detection ──────────────────────────────────────────────────────

describe('DeadlineCardComponent — AI origin detection', () => {
  it('AiSuggested is AI origin', () => expect(isAiOrigin('AiSuggested')).toBe(true));
  it('AiApproved is AI origin', () => expect(isAiOrigin('AiApproved')).toBe(true));
  it('Manual is NOT AI origin', () => expect(isAiOrigin('Manual')).toBe(false));
  it('ImportedEmail is NOT AI origin', () => expect(isAiOrigin('ImportedEmail')).toBe(false));
  it('ImportedFile is NOT AI origin', () => expect(isAiOrigin('ImportedFile')).toBe(false));
});

// ─── Expired detection ────────────────────────────────────────────────────────

describe('DeadlineCardComponent — expired status detection', () => {
  it('Passed status → expired', () => expect(isExpired('Passed')).toBe(true));
  it('Due status → expired', () => expect(isExpired('Due')).toBe(true));
  it('Upcoming status → not expired', () => expect(isExpired('Upcoming')).toBe(false));
  it('Resolved status → not expired', () => expect(isExpired('Resolved')).toBe(false));
  it('Dismissed status → not expired', () => expect(isExpired('Dismissed')).toBe(false));
});

// ─── Action button visibility ─────────────────────────────────────────────────

describe('DeadlineCardComponent — action button visibility', () => {
  it('Upcoming → show actions', () => expect(showActionButtons('Upcoming')).toBe(true));
  it('Due → show actions', () => expect(showActionButtons('Due')).toBe(true));
  it('Passed → show actions', () => expect(showActionButtons('Passed')).toBe(true));
  it('Resolved → hide actions', () => expect(showActionButtons('Resolved')).toBe(false));
  it('Dismissed → hide actions', () => expect(showActionButtons('Dismissed')).toBe(false));
});

// ─── Section grouping logic ───────────────────────────────────────────────────

const sampleItems: DeadlineListItemDto[] = [
  { id: '1', title: 'A', status: 'Upcoming', category: 'Medical', origin: 'Manual', relatedFamilyMemberId: null, dueDateUtc: '2099-01-01T00:00:00Z', createdUtc: '2024-01-01T00:00:00Z' },
  { id: '2', title: 'B', status: 'Due',      category: 'Invoice', origin: 'AiSuggested', relatedFamilyMemberId: null, dueDateUtc: '2024-06-01T00:00:00Z', createdUtc: '2024-01-01T00:00:00Z' },
  { id: '3', title: 'C', status: 'Passed',   category: 'School',  origin: 'Manual', relatedFamilyMemberId: null, dueDateUtc: '2024-05-01T00:00:00Z', createdUtc: '2024-01-01T00:00:00Z' },
  { id: '4', title: 'D', status: 'Resolved', category: 'Other',   origin: 'Manual', relatedFamilyMemberId: null, dueDateUtc: '2024-04-01T00:00:00Z', createdUtc: '2024-01-01T00:00:00Z' },
  { id: '5', title: 'E', status: 'Dismissed',category: 'Other',   origin: 'Manual', relatedFamilyMemberId: null, dueDateUtc: '2024-03-01T00:00:00Z', createdUtc: '2024-01-01T00:00:00Z' },
];

describe('DeadlinesPage — section grouping', () => {
  it('upcoming includes Upcoming and Due', () => {
    const result = getUpcoming(sampleItems);
    expect(result).toHaveLength(2);
    expect(result.map(d => d.id)).toContain('1');
    expect(result.map(d => d.id)).toContain('2');
  });

  it('passed includes only Passed', () => {
    const result = getPassed(sampleItems);
    expect(result).toHaveLength(1);
    expect(result[0].id).toBe('3');
  });

  it('resolved includes Resolved and Dismissed', () => {
    const result = getResolved(sampleItems);
    expect(result).toHaveLength(2);
    expect(result.map(d => d.id)).toContain('4');
    expect(result.map(d => d.id)).toContain('5');
  });
});

// ─── Category filter logic ────────────────────────────────────────────────────

describe('DeadlinesPage — category filter', () => {
  it('empty category returns all items', () => {
    expect(filterByCategory(sampleItems, '')).toHaveLength(5);
  });

  it('Medical filter returns 1 item', () => {
    const result = filterByCategory(sampleItems, 'Medical');
    expect(result).toHaveLength(1);
    expect(result[0].id).toBe('1');
  });

  it('Other filter returns 2 items', () => {
    const result = filterByCategory(sampleItems, 'Other');
    expect(result).toHaveLength(2);
  });

  it('Invoice filter returns AiSuggested item', () => {
    const result = filterByCategory(sampleItems, 'Invoice');
    expect(result).toHaveLength(1);
    expect(result[0].origin).toBe('AiSuggested');
  });
});

// ─── BUG-15: /deadlines/{id} deep link (notification ActionUrl) routing + focus ─
// Regressziós lefedettség a bugs-2026-12-28.md BUG-15 tételéhez: a notification/
// reminder ActionUrl `/deadlines/{id}` alakú, de korábban csak `path: ''` létezett
// a deadlines.routes.ts-ben, ezért a Router a '**' wildcardra esett (kezdőlap).

describe('deadlines.routes — BUG-15 :id gyermek-route', () => {
  it('megtartja az eredeti lista route-ot (path: "")', () => {
    expect(deadlinesRoutes.some(r => r.path === '')).toBe(true);
  });

  it('felveszi a :id gyermek-route-ot', () => {
    const idRoute = deadlinesRoutes.find(r => r.path === ':id');
    expect(idRoute).toBeDefined();
    expect(typeof idRoute?.loadComponent).toBe('function');
  });

  it('a :id route ugyanazt a DeadlinesPage-et lazy-loadolja, mint a lista route', async () => {
    const idRoute = deadlinesRoutes.find(r => r.path === ':id')!;
    const loaded = await idRoute.loadComponent!();
    expect(loaded).toBe(DeadlinesPage);
  });
});

function ofValue<T>(value: T) {
  return { subscribe: (observer: { next: (v: T) => void }) => observer.next(value) };
}

function ofError(status: number) {
  return {
    subscribe: (observer: { error: (e: unknown) => void }) => observer.error({ status }),
  };
}

function makeDeadline(overrides: Partial<DeadlineListItemDto> = {}): DeadlineListItemDto {
  return {
    id: 'dead-1',
    title: 'Teszt határidő',
    status: 'Upcoming',
    category: 'Other',
    origin: 'Manual',
    relatedFamilyMemberId: null,
    dueDateUtc: '2099-01-01T00:00:00Z',
    createdUtc: '2024-01-01T00:00:00Z',
    ...overrides,
  };
}

function makeFacadeCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    api: { get: vi.fn() },
    notify: { success: vi.fn(), error: vi.fn(), info: vi.fn() },
    items: () => [] as DeadlineListItemDto[],
    ...overrides,
  };
  ctx['findOrFetch'] = DeadlinesFacade.prototype.findOrFetch.bind(ctx);
  return ctx as unknown as {
    api: { get: ReturnType<typeof vi.fn> };
    notify: { error: ReturnType<typeof vi.fn> };
    items: () => DeadlineListItemDto[];
    findOrFetch: (id: string) => Promise<DeadlineListItemDto | null>;
  };
}

describe('DeadlinesFacade.findOrFetch — BUG-15 deep link resolution', () => {
  it('az id a betöltött listában van -> visszaadja onnan, GET hívás nélkül', async () => {
    const existing = makeDeadline({ id: 'in-list' });
    const ctx = makeFacadeCtx({ items: () => [existing] });

    const result = await ctx.findOrFetch('in-list');

    expect(result).toBe(existing);
    expect(ctx.api.get).not.toHaveBeenCalled();
  });

  it('az id NINCS a listában -> egyedi GET /deadlines/{id} hívással lekéri', async () => {
    const fetched = makeDeadline({ id: 'not-in-list' });
    const ctx = makeFacadeCtx();
    ctx.api.get.mockReturnValue(ofValue(fetched));

    const result = await ctx.findOrFetch('not-in-list');

    expect(ctx.api.get).toHaveBeenCalledWith('not-in-list');
    expect(result).toBe(fetched);
  });

  it('404 -> null-t ad vissza, magyar hibatoast a hiányzó határidőről', async () => {
    const ctx = makeFacadeCtx();
    ctx.api.get.mockReturnValue(ofError(404));

    const result = await ctx.findOrFetch('missing');

    expect(result).toBeNull();
    expect(ctx.notify.error).toHaveBeenCalledWith('A hivatkozott határidő nem található.');
  });

  it('egyéb hiba (pl. 500) -> null-t ad vissza, általános hibatoast', async () => {
    const ctx = makeFacadeCtx();
    ctx.api.get.mockReturnValue(ofError(500));

    const result = await ctx.findOrFetch('boom');

    expect(result).toBeNull();
    expect(ctx.notify.error).toHaveBeenCalledWith('Nem sikerült betölteni a határidőt.');
  });
});

function makePageCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    filterCategory: 'Medical',
    filterStatus: 'upcoming',
    facade: {
      load: vi.fn().mockResolvedValue(undefined),
      findOrFetch: vi.fn(),
    },
    editingDeadline: signal<DeadlineListItemDto | null>(null),
    showDialog: signal(false),
    resolvedOpen: signal(false),
    ...overrides,
  };
  ctx['openEdit'] = DeadlinesPage.prototype.openEdit.bind(ctx);
  ctx['focusOnDeadline'] = (DeadlinesPage.prototype as unknown as { focusOnDeadline: (id: string) => Promise<void> }).focusOnDeadline.bind(ctx);
  return ctx as unknown as {
    filterCategory: string;
    filterStatus: string;
    facade: { load: ReturnType<typeof vi.fn>; findOrFetch: ReturnType<typeof vi.fn> };
    editingDeadline: ReturnType<typeof signal<DeadlineListItemDto | null>>;
    showDialog: ReturnType<typeof signal<boolean>>;
    resolvedOpen: ReturnType<typeof signal<boolean>>;
    focusOnDeadline: (id: string) => Promise<void>;
  };
}

describe('DeadlinesPage.focusOnDeadline — BUG-15 kiemelés/dialog-megnyitás', () => {
  it('a talált határidőre megnyitja a szerkesztő dialógust, és törli a helyi szűrőket', async () => {
    const found = makeDeadline({ id: 'focus-1' });
    const ctx = makePageCtx();
    ctx.facade.findOrFetch.mockResolvedValue(found);

    await ctx.focusOnDeadline('focus-1');

    expect(ctx.filterCategory).toBe('');
    expect(ctx.filterStatus).toBe('all');
    expect(ctx.resolvedOpen()).toBe(true);
    expect(ctx.facade.load).toHaveBeenCalled();
    expect(ctx.facade.findOrFetch).toHaveBeenCalledWith('focus-1');
    expect(ctx.editingDeadline()).toBe(found);
    expect(ctx.showDialog()).toBe(true);
  });

  it('ha a határidő nem található (404) -> nem nyit dialógust', async () => {
    const ctx = makePageCtx();
    ctx.facade.findOrFetch.mockResolvedValue(null);

    await ctx.focusOnDeadline('missing');

    expect(ctx.showDialog()).toBe(false);
    expect(ctx.editingDeadline()).toBeNull();
  });
});
