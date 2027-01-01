import { expect, test } from '@playwright/experimental-ct-react';
import type { Page } from 'playwright';
import library from '../../../../Codex.TestSupport/Fixtures/library.json' with { type: 'json' };
import sample from '../../../../Codex.TestSupport/Fixtures/backups.json' with { type: 'json' };
import type { Backups } from '@codex/core/api/backups';
import { AppRoutes } from '../../AppRoutes';
import { stubShellApi } from '../../test-support/shellStubs';
import { backupsTestIds as ids } from './testIds';

// Taller than the page, so the Save row sits at its own place and is not stuck over a panel.
test.use({ viewport: { width: 1440, height: 1500 } });

const all = sample as Backups;
const setUp: Backups = {
  ...all,
  state: 'ok',
  detail: 'Last backup 7h ago. Next one 2027-01-02 02:00 UTC.',
  canSave: true,
  canRun: true,
  runs: all.runs.filter((run) => run.result !== 'queued'),
};
const notSetUp: Backups = {
  ...setUp,
  state: 'not_set_up',
  detail: 'Nothing is backed up yet. Choose a destination and a passphrase, then save.',
  canRun: false,
  settings: null,
  runs: [],
};

async function stub(page: Page, view: Backups) {
  await stubShellApi(page, library);
  await page.route('**/api/admin/backups', (route) => route.fulfill({ json: view }));
}

async function shoot(page: Page, name: string) {
  await page.evaluate(() => document.fonts.ready);
  await expect(page).toHaveScreenshot(`${name}.png`);
}

test('BackupsPage_WhenSetUp_ShouldMatchScreenshot', async ({ mount, page }) => {
  await stub(page, setUp);
  await mount(<AppRoutes />, { hooksConfig: { route: '/settings/backups' } });
  await expect(page.getByTestId(ids.runs)).toBeVisible();

  await shoot(page, 'backups-set-up-light');
  await page.emulateMedia({ colorScheme: 'dark' });
  await shoot(page, 'backups-set-up-dark');
});

test('BackupsPage_WhenNotSetUpWithAFolder_ShouldMatchScreenshot', async ({ mount, page }) => {
  await stub(page, notSetUp);
  await mount(<AppRoutes />, { hooksConfig: { route: '/settings/backups' } });
  await page.getByTestId(ids.provider('folder')).click();
  await expect(page.getByTestId(ids.folderPath)).toBeVisible();

  await shoot(page, 'backups-not-set-up-light');
  await page.emulateMedia({ colorScheme: 'dark' });
  await shoot(page, 'backups-not-set-up-dark');
});

test('BackupsPage_At360_ShouldMatchScreenshot', async ({ mount, page }) => {
  await page.setViewportSize({ width: 360, height: 2000 });
  await stub(page, setUp);
  await mount(<AppRoutes />, { hooksConfig: { route: '/settings/backups' } });
  await expect(page.getByTestId(ids.runs)).toBeVisible();

  await shoot(page, 'backups-360-light');
});
