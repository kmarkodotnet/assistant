/**
 * REQ-FAM-02/03 — felhasználó-meghívás, szerepkör-kezelés, családtag↔fiók
 * kapcsolat (docs/requirements/family-os-mvp.md 5.1).
 */
import { test, expect } from '@playwright/test';
import { apiPost, apiGet, apiDelete } from '../helpers/api';

test.describe('REQ-FAM-02 — Felhasználó-meghívás és szerepkör-kezelés', () => {
  test('REQ-FAM-02 POST /users/invite felveszi az e-mailt, 202 Accepted', async ({ request }) => {
    const member = await apiPost(request, '/family-members', {
      displayName: `E2E meghívott ${Date.now()}`,
      relation: 'Other',
    });
    expect(member.status()).toBe(201);
    const memberBody = await member.json();

    try {
      const invite = await apiPost(request, '/users/invite', {
        email: `e2e-meghivott-${Date.now()}@test.local`,
        familyMemberId: memberBody.id,
        role: 'Adult',
      });
      expect(invite.status()).toBe(202);
    } finally {
      await apiDelete(request, `/family-members/${memberBody.id}`).catch(() => {});
    }
  });

  test('REQ-FAM-02 nemlétező familyMemberId-re a meghívás 404-et ad', async ({ request }) => {
    const resp = await apiPost(request, '/users/invite', {
      email: `e2e-ervenytelen-${Date.now()}@test.local`,
      familyMemberId: crypto.randomUUID(),
      role: 'Adult',
    });
    expect(resp.status()).toBe(404);
  });

  test('REQ-FAM-02 ismételt meghívás ugyanarra az e-mailre 409 Conflict', async ({ request }) => {
    const member = await apiPost(request, '/family-members', {
      displayName: `E2E dupla meghívott ${Date.now()}`,
      relation: 'Other',
    });
    const memberBody = await member.json();
    const email = `e2e-dupla-${Date.now()}@test.local`;

    try {
      const first = await apiPost(request, '/users/invite', { email, familyMemberId: memberBody.id, role: 'Adult' });
      expect(first.status()).toBe(202);

      const second = await apiPost(request, '/users/invite', { email, familyMemberId: memberBody.id, role: 'Adult' });
      expect(second.status()).toBe(409);
    } finally {
      await apiDelete(request, `/family-members/${memberBody.id}`).catch(() => {});
    }
  });

  test.fixme(
    'REQ-FAM-02 az utolsó Admin lefokozása/törlése elutasítva (SZÁNDÉKOSAN NEM FUTTATOTT)',
    async () => {
      // Statikus kódellenőrzéssel (nem élő E2E-futtatással) megerősítve:
      // PatchUserAccountCommandHandler.cs és DeleteUserAccountCommandHandler.cs sehol nem
      // ellenőrzi, hogy a célzott fiók az utolsó Admin-e — egy éles PATCH {role:"Adult"} vagy
      // DELETE a jelenlegi (egyetlen) bootstrap-admin fiókra VALÓSZÍNŰLEG sikerrel lefutna, és
      // mivel a test-login bootstrap-szabály csak ÚJ fiók létrehozásakor érvényesül
      // (AuthModule.cs — az "else" ág), nem meglévő fiók visszaállításakor, ez
      // VISSZAFORDÍTHATATLANUL ellehetetlenítené az Admin-hozzáférést a megosztott QA-stack
      // hátralévő részére (minden további full_tests/ futás ugyanazt a pgdata volume-ot
      // használja, nincs izolált rollback). Lásd docs/qa/bugs-2026-12-28.md BUG-10 — a
      // megerősítést file:line hivatkozásokkal ott dokumentáltuk. Ez a teszt csak jelzi a
      // lefedettségi szándékot (fixme = ismert, szándékosan ki nem próbált hiányosság),
      // de nem futtatja a destruktív lépést.
    }
  );
});

test.describe('REQ-FAM-03 — Családtag ↔ felhasználói fiók kapcsolat', () => {
  test('REQ-FAM-03 login nélküli családtaghoz is rendelhető feladat (HasUserAccount=false eset)', async ({ request }) => {
    const member = await apiPost(request, '/family-members', {
      displayName: `E2E login nélküli családtag ${Date.now()}`,
      relation: 'Child',
    });
    expect(member.status()).toBe(201);
    const memberBody = await member.json();
    expect(memberBody.hasUserAccount).toBeFalsy();

    try {
      const task = await apiPost(request, '/tasks', {
        title: `E2E feladat login nélküli családtaghoz ${Date.now()}`,
        assignedToFamilyMemberId: memberBody.id,
      });
      expect(task.status()).toBe(201);
      const taskBody = await task.json();
      expect(taskBody.assignedToFamilyMemberId).toBe(memberBody.id);
      await apiDelete(request, `/tasks/${taskBody.id}`).catch(() => {});
    } finally {
      await apiDelete(request, `/family-members/${memberBody.id}`).catch(() => {});
    }
  });

  // Megjegyzés: a `hasUserAccount` mezőt a VALÓDI Google-login
  // (LoginGoogleCommandHandler.cs:106, `familyMember.MarkHasUserAccount(true)`) helyesen
  // állítja be — ezt a fenti teszt negatív ága fedi (login nélküli családtag →
  // hasUserAccount=false). A dev-only test-login (AuthModule.cs) viszont NEM hívja meg
  // ugyanezt létrehozáskor, ezért az e2e-admin/e2e-adult/e2e-child teszt-fiókokon
  // `hasUserAccount` tévesen false marad a GET /family-members válaszban — ez a QA
  // test-login eszköz hiányossága, nem a valódi bejelentkezési útvonalé, ezért szándékosan
  // nem írunk rá külön, a valós terméket érintő bug-riportot.
});
