import { test, expect } from '@playwright/test';
import { mockAuth, mockJson } from '../helpers/mock-api';
import { childUser } from '../fixtures/users';

const note1 = {
  id: 'bbbbbbbb-0000-0000-0000-000000000001',
  title: 'Óvodai beszámoló',
  relatedFamilyMemberId: null,
  createdByUserAccountId: childUser.userAccountId,
  isPrivate: false,
  createdUtc: '2026-06-20T10:00:00Z',
  updatedUtc: '2026-06-20T10:00:00Z',
};

test.describe('Jegyzetek — Child szerepkör @security', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth(page, childUser);
    await mockJson(page, '**/api/v1/notes?**', [note1]);
  });

  test('QA-H1-04 Child szerepkör nem lát szerkesztő gombokat', async ({ page }) => {
    await page.goto('/notes');

    // Read-only: the note itself is visible…
    await expect(page.getByRole('heading', { name: note1.title })).toBeVisible();

    // …but no create/edit/delete affordance renders for Child (isAdult() gate in notes.page.ts).
    await expect(page.getByRole('button', { name: '+ Új feljegyzés' })).not.toBeVisible();
    await expect(page.getByRole('button', { name: 'Szerk.' })).not.toBeVisible();
    await expect(page.getByRole('button', { name: 'Törl.' })).not.toBeVisible();
  });
});
