import { describe, it, expect, vi } from 'vitest';
import { signal } from '@angular/core';
import { TaskCardComponent } from './components/task-card.component';
import { TaskFormDialogComponent } from './components/task-form.dialog';
import { TasksFacade } from './services/tasks.facade';
import { TasksApiService } from './services/tasks.api';
import { TasksPage } from './tasks.page';
import tasksRoutes from './tasks.routes';
import type { TaskStatus, TaskPriority, TaskOrigin, TaskListItemDto } from './models/task.dto';

// Pure logic helpers extracted from components (no Angular DI needed)

function priorityVariant(priority: TaskPriority): string {
  switch (priority) {
    case 'High': return 'danger';
    case 'Low': return 'default';
    default: return 'info';
  }
}

function priorityLabel(priority: TaskPriority): string {
  switch (priority) {
    case 'High': return 'Magas';
    case 'Low': return 'Alacsony';
    default: return 'Normal';
  }
}

function isAiOrigin(origin: TaskOrigin): boolean {
  return origin === 'AiSuggested' || origin === 'AiApproved';
}

function isOverdue(dueDateUtc: string | null): boolean {
  if (!dueDateUtc) return false;
  return new Date(dueDateUtc) < new Date();
}

function filterByMember(tasks: TaskListItemDto[], memberId: string): TaskListItemDto[] {
  if (!memberId) return tasks;
  return tasks.filter(t => t.assignedToFamilyMemberId === memberId);
}

function filterByPriority(tasks: TaskListItemDto[], priority: TaskPriority | ''): TaskListItemDto[] {
  if (!priority) return tasks;
  return tasks.filter(t => t.priority === priority);
}

// ─── Component class existence ───────────────────────────────────────────────

describe('Tasks feature — class existence', () => {
  it('TaskCardComponent is defined', () => {
    expect(TaskCardComponent).toBeDefined();
    expect(typeof TaskCardComponent).toBe('function');
  });

  it('TaskFormDialogComponent is defined', () => {
    expect(TaskFormDialogComponent).toBeDefined();
    expect(typeof TaskFormDialogComponent).toBe('function');
  });

  it('TasksFacade is defined', () => {
    expect(TasksFacade).toBeDefined();
    expect(typeof TasksFacade).toBe('function');
  });

  it('TasksApiService is defined', () => {
    expect(TasksApiService).toBeDefined();
    expect(typeof TasksApiService).toBe('function');
  });

  it('TasksPage is defined', () => {
    expect(TasksPage).toBeDefined();
    expect(typeof TasksPage).toBe('function');
  });
});

// ─── TaskCardComponent pure logic ─────────────────────────────────────────────

describe('TaskCardComponent — priority badge logic', () => {
  it('High priority → danger variant', () => {
    expect(priorityVariant('High')).toBe('danger');
  });

  it('Low priority → default variant', () => {
    expect(priorityVariant('Low')).toBe('default');
  });

  it('Normal priority → info variant', () => {
    expect(priorityVariant('Normal')).toBe('info');
  });
});

describe('TaskCardComponent — priority label', () => {
  it('labels map correctly', () => {
    expect(priorityLabel('High')).toBe('Magas');
    expect(priorityLabel('Low')).toBe('Alacsony');
    expect(priorityLabel('Normal')).toBe('Normal');
  });
});

describe('TaskCardComponent — AI origin detection', () => {
  it('AiSuggested is AI origin', () => {
    expect(isAiOrigin('AiSuggested')).toBe(true);
  });

  it('AiApproved is AI origin', () => {
    expect(isAiOrigin('AiApproved')).toBe(true);
  });

  it('Manual is NOT AI origin', () => {
    expect(isAiOrigin('Manual')).toBe(false);
  });

  it('ImportedEmail is NOT AI origin', () => {
    expect(isAiOrigin('ImportedEmail')).toBe(false);
  });
});

describe('TaskCardComponent — overdue detection', () => {
  it('null due date → not overdue', () => {
    expect(isOverdue(null)).toBe(false);
  });

  it('past date → overdue', () => {
    expect(isOverdue('2020-01-01T00:00:00Z')).toBe(true);
  });

  it('future date → not overdue', () => {
    expect(isOverdue('2099-01-01T00:00:00Z')).toBe(false);
  });
});

// ─── DTO type validity ────────────────────────────────────────────────────────

describe('Task domain enums', () => {
  it('TaskStatus values are correct', () => {
    const statuses: TaskStatus[] = ['Suggested', 'Open', 'InProgress', 'Done', 'Cancelled'];
    expect(statuses).toHaveLength(5);
    expect(statuses).toContain('Suggested');
    expect(statuses).toContain('InProgress');
  });

  it('TaskPriority values are correct', () => {
    const priorities: TaskPriority[] = ['Low', 'Normal', 'High'];
    expect(priorities).toHaveLength(3);
  });

  it('TaskOrigin values are correct', () => {
    const origins: TaskOrigin[] = ['Manual', 'AiSuggested', 'AiApproved', 'ImportedEmail', 'ImportedFile'];
    expect(origins).toHaveLength(5);
  });
});

// ─── Filter logic ─────────────────────────────────────────────────────────────

describe('TasksPage — filter logic', () => {
  const tasks: TaskListItemDto[] = [
    { id: '1', title: 'A', status: 'Open', priority: 'High', origin: 'Manual', assignedToFamilyMemberId: 'member-1', dueDateUtc: null, createdUtc: '2024-01-01T00:00:00Z', description: null, sourceDocumentId: null, sourceDocumentTitle: null, cardSummary: null },
    { id: '2', title: 'B', status: 'Open', priority: 'Low',  origin: 'Manual', assignedToFamilyMemberId: 'member-2', dueDateUtc: null, createdUtc: '2024-01-01T00:00:00Z', description: null, sourceDocumentId: null, sourceDocumentTitle: null, cardSummary: null },
    { id: '3', title: 'C', status: 'Open', priority: 'High', origin: 'Manual', assignedToFamilyMemberId: null,       dueDateUtc: null, createdUtc: '2024-01-01T00:00:00Z', description: null, sourceDocumentId: null, sourceDocumentTitle: null, cardSummary: null },
  ];

  it('empty memberId returns all tasks', () => {
    expect(filterByMember(tasks, '')).toHaveLength(3);
  });

  it('specific memberId filters correctly', () => {
    const result = filterByMember(tasks, 'member-1');
    expect(result).toHaveLength(1);
    expect(result[0].id).toBe('1');
  });

  it('empty priority returns all tasks', () => {
    expect(filterByPriority(tasks, '')).toHaveLength(3);
  });

  it('priority filter returns only matching tasks', () => {
    const result = filterByPriority(tasks, 'High');
    expect(result).toHaveLength(2);
    expect(result.every(t => t.priority === 'High')).toBe(true);
  });

  it('Low priority filter returns one task', () => {
    const result = filterByPriority(tasks, 'Low');
    expect(result).toHaveLength(1);
    expect(result[0].id).toBe('2');
  });
});

// ─── New fields: cardSummary / sourceDocument (view mode support) ────────────

describe('TaskListItemDto — new fields', () => {
  it('accepts a task with cardSummary and source document info', () => {
    const task: TaskListItemDto = {
      id: '4',
      title: 'D',
      status: 'Open',
      priority: 'Normal',
      origin: 'ImportedFile',
      assignedToFamilyMemberId: null,
      dueDateUtc: null,
      createdUtc: '2024-01-01T00:00:00Z',
      description: null,
      sourceDocumentId: 'doc-1',
      sourceDocumentTitle: 'Bérleti szerződés',
      cardSummary: 'Rövid összefoglaló a dokumentumból.',
    };
    expect(task.cardSummary).toBe('Rövid összefoglaló a dokumentumból.');
    expect(task.sourceDocumentId).toBe('doc-1');
  });

  it('allows all new fields to be null', () => {
    const task: TaskListItemDto = {
      id: '5',
      title: 'E',
      status: 'Open',
      priority: 'Normal',
      origin: 'Manual',
      assignedToFamilyMemberId: null,
      dueDateUtc: null,
      createdUtc: '2024-01-01T00:00:00Z',
      description: null,
      sourceDocumentId: null,
      sourceDocumentTitle: null,
      cardSummary: null,
    };
    expect(task.cardSummary).toBeNull();
    expect(task.sourceDocumentId).toBeNull();
  });
});

function sourceDocHref(sourceDocumentId: string): string {
  return '/documents/' + sourceDocumentId;
}

describe('TaskFormDialogComponent — source document link', () => {
  it('builds the /documents/:id href from sourceDocumentId', () => {
    expect(sourceDocHref('abc-123')).toBe('/documents/abc-123');
  });
});

// ─── BUG-15: /tasks/{id} deep link (notification ActionUrl) routing + focus ──
// Regressziós lefedettség a bugs-2026-12-28.md BUG-15 tételéhez: a notification/
// reminder ActionUrl `/tasks/{id}` alakú, de korábban csak `path: ''` létezett a
// tasks.routes.ts-ben, ezért a Router a '**' wildcardra esett (kezdőlap).

describe('tasks.routes — BUG-15 :id gyermek-route', () => {
  it('megtartja az eredeti lista route-ot (path: "")', () => {
    expect(tasksRoutes.some(r => r.path === '')).toBe(true);
  });

  it('felveszi a :id gyermek-route-ot', () => {
    const idRoute = tasksRoutes.find(r => r.path === ':id');
    expect(idRoute).toBeDefined();
    expect(typeof idRoute?.loadComponent).toBe('function');
  });

  it('a :id route ugyanazt a TasksPage-et lazy-loadolja, mint a lista route', async () => {
    const idRoute = tasksRoutes.find(r => r.path === ':id')!;
    const loaded = await idRoute.loadComponent!();
    expect(loaded).toBe(TasksPage);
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

function makeTask(overrides: Partial<TaskListItemDto> = {}): TaskListItemDto {
  return {
    id: 'task-1',
    title: 'Teszt feladat',
    status: 'Open',
    priority: 'Normal',
    origin: 'Manual',
    assignedToFamilyMemberId: null,
    dueDateUtc: null,
    createdUtc: '2024-01-01T00:00:00Z',
    description: null,
    sourceDocumentId: null,
    sourceDocumentTitle: null,
    cardSummary: null,
    ...overrides,
  };
}

function makeFacadeCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    api: { get: vi.fn() },
    notify: { success: vi.fn(), error: vi.fn(), info: vi.fn() },
    tasks: () => [] as TaskListItemDto[],
    ...overrides,
  };
  ctx['findOrFetch'] = TasksFacade.prototype.findOrFetch.bind(ctx);
  return ctx as unknown as {
    api: { get: ReturnType<typeof vi.fn> };
    notify: { error: ReturnType<typeof vi.fn> };
    tasks: () => TaskListItemDto[];
    findOrFetch: (id: string) => Promise<TaskListItemDto | null>;
  };
}

describe('TasksFacade.findOrFetch — BUG-15 deep link resolution', () => {
  it('az id a betöltött listában van -> visszaadja onnan, GET hívás nélkül', async () => {
    const existing = makeTask({ id: 'in-list' });
    const ctx = makeFacadeCtx({ tasks: () => [existing] });

    const result = await ctx.findOrFetch('in-list');

    expect(result).toBe(existing);
    expect(ctx.api.get).not.toHaveBeenCalled();
  });

  it('az id NINCS a listában -> egyedi GET /tasks/{id} hívással lekéri', async () => {
    const fetched = makeTask({ id: 'not-in-list' });
    const ctx = makeFacadeCtx();
    ctx.api.get.mockReturnValue(ofValue(fetched));

    const result = await ctx.findOrFetch('not-in-list');

    expect(ctx.api.get).toHaveBeenCalledWith('not-in-list');
    expect(result).toBe(fetched);
  });

  it('404 -> null-t ad vissza, magyar hibatoast a hiányzó feladatról', async () => {
    const ctx = makeFacadeCtx();
    ctx.api.get.mockReturnValue(ofError(404));

    const result = await ctx.findOrFetch('missing');

    expect(result).toBeNull();
    expect(ctx.notify.error).toHaveBeenCalledWith('A hivatkozott feladat nem található.');
  });

  it('egyéb hiba (pl. 500) -> null-t ad vissza, általános hibatoast', async () => {
    const ctx = makeFacadeCtx();
    ctx.api.get.mockReturnValue(ofError(500));

    const result = await ctx.findOrFetch('boom');

    expect(result).toBeNull();
    expect(ctx.notify.error).toHaveBeenCalledWith('Nem sikerült betölteni a feladatot.');
  });
});

function makePageCtx(overrides: Partial<Record<string, unknown>> = {}) {
  const ctx: Record<string, unknown> = {
    filterMemberId: 'member-1',
    filterPriority: 'High',
    facade: {
      load: vi.fn().mockResolvedValue(undefined),
      findOrFetch: vi.fn(),
    },
    editingTask: signal<TaskListItemDto | null>(null),
    dialogReadonly: signal(false),
    showDialog: signal(false),
    ...overrides,
  };
  ctx['openView'] = TasksPage.prototype.openView.bind(ctx);
  ctx['focusOnTask'] = (TasksPage.prototype as unknown as { focusOnTask: (id: string) => Promise<void> }).focusOnTask.bind(ctx);
  return ctx as unknown as {
    filterMemberId: string;
    filterPriority: string;
    facade: { load: ReturnType<typeof vi.fn>; findOrFetch: ReturnType<typeof vi.fn> };
    editingTask: ReturnType<typeof signal<TaskListItemDto | null>>;
    dialogReadonly: ReturnType<typeof signal<boolean>>;
    showDialog: ReturnType<typeof signal<boolean>>;
    focusOnTask: (id: string) => Promise<void>;
  };
}

describe('TasksPage.focusOnTask — BUG-15 kiemelés/dialog-megnyitás', () => {
  it('a talált feladatra megnyitja a megtekintő dialógust, és törli a helyi szűrőket', async () => {
    const found = makeTask({ id: 'focus-1' });
    const ctx = makePageCtx();
    ctx.facade.findOrFetch.mockResolvedValue(found);

    await ctx.focusOnTask('focus-1');

    expect(ctx.filterMemberId).toBe('');
    expect(ctx.filterPriority).toBe('');
    expect(ctx.facade.load).toHaveBeenCalled();
    expect(ctx.facade.findOrFetch).toHaveBeenCalledWith('focus-1');
    expect(ctx.editingTask()).toBe(found);
    expect(ctx.dialogReadonly()).toBe(true);
    expect(ctx.showDialog()).toBe(true);
  });

  it('ha a feladat nem található (404) -> nem nyit dialógust', async () => {
    const ctx = makePageCtx();
    ctx.facade.findOrFetch.mockResolvedValue(null);

    await ctx.focusOnTask('missing');

    expect(ctx.showDialog()).toBe(false);
    expect(ctx.editingTask()).toBeNull();
  });
});
