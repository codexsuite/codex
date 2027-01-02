import { expect, test } from '@playwright/experimental-ct-react';
import type { Page, Request, Route } from 'playwright';
import currentUser from '../../../../Codex.TestSupport/Fixtures/current-user.json' with { type: 'json' };
import library from '../../../../Codex.TestSupport/Fixtures/library.json' with { type: 'json' };
import sample from '../../../../Codex.TestSupport/Fixtures/backups.json' with { type: 'json' };
import type { Backups, BackupState } from '@codex/core/api/backups';
import { AppRoutes } from '../../AppRoutes';
import { shellTestIds } from '../../shell/shellTestIds';
import { stubShellApi } from '../../test-support/shellStubs';
import { authTestIds } from '../auth/testIds';
import { backupsTestIds as ids } from './testIds';

const all = sample as Backups;
const healthy: Backups = {
  ...all,
  state: 'ok',
  detail: 'Last backup 7h ago. Next one 2027-01-02 02:00 UTC.',
  canSave: true,
  canRun: true,
  runs: all.runs.filter((run) => run.result !== 'queued'),
};
const notSetUp: Backups = {
  ...healthy,
  state: 'not_set_up',
  detail: 'Nothing is backed up yet. Choose a destination and a passphrase, then save.',
  canRun: false,
  settings: null,
  runs: [],
};
const runningView: Backups = {
  ...healthy,
  state: 'running',
  detail: 'Started just now.',
  canRun: false,
};
const savedS3 = healthy.settings!.destination.s3!;

interface Stubs {
  reads: number;
  saves: unknown[];
}

async function open(
  page: Page,
  mount: (route: string) => Promise<unknown>,
  read: (reads: number) => Backups | 'fail' = () => healthy,
) {
  const stubs: Stubs = { reads: 0, saves: [] };
  await stubShellApi(page, library);
  await page.route('**/api/admin/backups', async (route) => {
    if (route.request().method() === 'PUT') {
      stubs.saves.push(route.request().postDataJSON() as unknown);
      await route.fulfill({ json: healthy });
      return;
    }
    const view = read(++stubs.reads);
    await (view === 'fail'
      ? route.fulfill({ status: 500, json: { error: 'Broken.', code: 'internal_error' } })
      : route.fulfill({ json: view }));
  });
  await mount('/settings/backups');
  return stubs;
}

const refusal = (status: number, error: string) => (route: Route) =>
  route.fulfill({ status, json: { error, code: status === 409 ? 'conflict' : 'validation' } });

const states: [BackupState, string, boolean][] = [
  ['ok', 'Healthy', true],
  ['running', 'Backing up', false],
  ['queued', 'Starting', false],
  ['waiting', 'Waiting for the worker', false],
  ['failing', 'Last backup failed', true],
  // A run that stopped half-way: failing, and the store still refuses a new one.
  ['failing', 'Last backup failed', false],
  ['overdue', 'Overdue', true],
  ['never_run', 'No backups yet', true],
  ['not_set_up', 'Not set up', false],
  ['locked', 'Secrets needed', false],
  ['needs_key_folder', 'Key folder needed', false],
];

for (const [state, pill, canRun] of states) {
  test(`Status_When_${state}_CanRun_${canRun}_ShouldSayItAndOfferARunOnlyThen`, async ({
    mount,
    page,
  }) => {
    const detail = `The server's sentence for ${state}.`;
    await open(
      page,
      (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
      () => ({ ...healthy, state, detail, canRun }),
    );

    await expect(page.getByTestId(ids.pill)).toHaveText(pill);
    await expect(page.getByTestId(ids.detail)).toHaveText(detail);
    await expect(page.getByTestId(ids.runNow)).toBeEnabled({ enabled: canRun });
  });
}

test('Form_WhenItCannotBeSaved_ShouldBeOff', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    () => ({ ...notSetUp, state: 'needs_key_folder', canSave: false }),
  );

  await expect(page.getByTestId(ids.bucket)).toBeDisabled();
  await expect(page.getByTestId(ids.test)).toBeDisabled();
  await expect(page.getByTestId(ids.cron)).toBeDisabled();
  await expect(page.getByTestId(ids.passphrase)).toBeDisabled();
  await expect(page.getByTestId(ids.save)).toBeDisabled();
});

test('Save_WhenTheFirstOne_ShouldNeedAMatchingPassphrase', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    () => notSetUp,
  );

  await page.getByTestId(ids.bucket).fill('example-backups');
  await expect(page.getByTestId(ids.save)).toBeDisabled();
  await page.getByTestId(ids.passphrase).fill('a long passphrase');
  await page.getByTestId(ids.passphraseAgain).fill('a long');
  await expect(page.getByTestId(ids.passphraseAgain)).toHaveAccessibleDescription(
    "The two passphrases don't match.",
  );
  await expect(page.getByTestId(ids.save)).toBeDisabled();
  await page.getByTestId(ids.passphraseAgain).fill('a long passphrase');
  await expect(page.getByTestId(ids.passphraseMismatch)).toHaveCount(0);
  await expect(page.getByTestId(ids.save)).toBeEnabled();
});

test('Save_WhenAmazonS3_ShouldSendTheDraftAndClearTheSecrets', async ({ mount, page }) => {
  const stubs = await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  await expect(page.getByTestId(ids.save)).toBeDisabled();
  await page.getByTestId(ids.prefix).fill('books/');
  await page.getByTestId(ids.secretKey).fill('made-up-secret');
  await page.getByTestId(ids.keep).fill('30');
  await page.getByTestId(ids.enabled).uncheck();
  await page.getByTestId(ids.passphrase).fill('ends in a space ');
  await page.getByTestId(ids.passphraseAgain).fill('ends in a space ');
  await page.getByTestId(ids.save).click();

  await expect(page.getByTestId(ids.secretKey)).toHaveValue('');
  await expect(page.getByTestId(ids.passphrase)).toHaveValue('');
  await expect(page.getByTestId(ids.passphraseAgain)).toHaveValue('');
  // The page now shows the answer, not what was typed.
  await expect(page.getByTestId(ids.prefix)).toHaveValue('codex/');
  expect(stubs.saves).toEqual([
    {
      enabled: false,
      destination: {
        provider: 's3',
        s3: {
          region: 'eu-west-1',
          endpointUrl: null,
          bucket: 'example-backups',
          prefix: 'books/',
          forcePathStyle: false,
          accessKeyId: 'AKIAEXAMPLE',
          secretKey: 'made-up-secret',
        },
        folder: null,
      },
      cron: '0 2 * * *',
      keep: 30,
      passphrase: 'ends in a space ',
    },
  ]);
});

test('Save_WhenAnotherS3Service_ShouldSendItsAddressAndPathStyle', async ({ mount, page }) => {
  const stubs = await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  await page.getByTestId(ids.service).selectOption('other');
  await expect(page.getByTestId(ids.pathStyle)).toBeChecked();
  await page.getByTestId(ids.endpointUrl).fill('http://s3.example.com');
  await expect(page.getByTestId(ids.endpointUrl)).toHaveAccessibleDescription(
    "Keys and backups' names are sent unencrypted over http.",
  );
  await page.getByTestId(ids.signingRegion).fill('local');
  await page.getByTestId(ids.accessKeyId).fill('');
  await page.getByTestId(ids.save).click();

  await expect
    .poll(() => stubs.saves)
    .toEqual([
      {
        enabled: true,
        destination: {
          provider: 's3',
          s3: {
            region: 'local',
            endpointUrl: 'http://s3.example.com',
            bucket: 'example-backups',
            prefix: 'codex/',
            forcePathStyle: true,
            accessKeyId: null,
            secretKey: '',
          },
          folder: null,
        },
        cron: '0 2 * * *',
        keep: 14,
        passphrase: null,
      },
    ]);
});

test('Save_WhenAFolder_ShouldSendOnlyItsPath', async ({ mount, page }) => {
  const stubs = await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  await page.getByTestId(ids.provider('folder')).click();
  await page.getByTestId(ids.folderPath).fill('/mnt/share/codex-backups');
  // Switching keeps what was typed on the other side.
  await page.getByTestId(ids.provider('s3')).click();
  await expect(page.getByTestId(ids.bucket)).toHaveValue('example-backups');
  await page.getByTestId(ids.provider('folder')).click();
  await expect(page.getByTestId(ids.folderPath)).toHaveValue('/mnt/share/codex-backups');
  await page.getByTestId(ids.save).click();

  await expect
    .poll(() => stubs.saves)
    .toEqual([
      {
        enabled: true,
        destination: { provider: 'folder', s3: null, folder: { path: '/mnt/share/codex-backups' } },
        cron: '0 2 * * *',
        keep: 14,
        passphrase: null,
      },
    ]);
});

test('Service_WhenSwitchedAndBack_ShouldKeepWhatWasTyped', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  await page.getByTestId(ids.service).selectOption('other');
  await page.getByTestId(ids.endpointUrl).fill('https://s3.example.com');
  await expect(page.getByTestId(ids.endpointWarning)).toHaveCount(0);
  await page.getByTestId(ids.service).selectOption('amazon');
  await expect(page.getByTestId(ids.region)).toHaveValue('eu-west-1');
  await page.getByTestId(ids.service).selectOption('other');
  await expect(page.getByTestId(ids.endpointUrl)).toHaveValue('https://s3.example.com');
});

test('Save_WhenRefused_ShouldShowTheSentenceKeepTheDraftAndFocusIt', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  await page.route('**/api/admin/backups', (route) =>
    route.request().method() === 'PUT'
      ? refusal(400, 'Give the bucket a name.')(route)
      : route.fallback(),
  );

  await page.getByTestId(ids.bucket).fill('nope');
  await page.getByTestId(ids.passphrase).fill('made-up');
  await page.getByTestId(ids.passphraseAgain).fill('made-up');
  await page.getByTestId(ids.save).click();

  await expect(page.getByTestId(ids.saveError)).toHaveText('Give the bucket a name.');
  await expect(page.getByTestId(ids.saveError)).toBeFocused();
  await expect(page.getByTestId(ids.bucket)).toHaveValue('nope');
  await expect(page.getByTestId(ids.passphrase)).toHaveValue('made-up');
});

test('Poll_WhileRunning_ShouldNotTouchAHalfTypedField', async ({ mount, page }) => {
  const later: Backups = {
    ...runningView,
    detail: 'Started 1m ago.',
    settings: {
      ...healthy.settings!,
      destination: {
        provider: 's3',
        s3: { ...savedS3, bucket: 'changed-elsewhere' },
        folder: null,
      },
    },
  };
  let moved = false;
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    () => (moved ? later : runningView),
  );

  await page.getByTestId(ids.bucket).fill('half-ty');
  moved = true;

  await expect(page.getByTestId(ids.detail)).toHaveText('Started 1m ago.', { timeout: 8000 });
  await expect(page.getByTestId(ids.bucket)).toHaveValue('half-ty');
});

test('Poll_WhenTheRunEnds_ShouldShowItAndStop', async ({ mount, page }) => {
  await page.clock.install();
  const stubs = await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    (reads) => (reads === 1 ? runningView : healthy),
  );

  await expect(page.getByTestId(ids.pill)).toHaveText('Backing up');
  await page.clock.runFor(3100);
  await expect(page.getByTestId(ids.pill)).toHaveText('Healthy');
  await page.clock.runFor(10_000);
  expect(stubs.reads).toBe(2);
});

test('RunNow_WhenAccepted_ShouldShowTheQueuedRun', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  const queued: Backups = { ...all, state: 'queued', detail: 'Asked for just now.', canRun: false };
  await page.route('**/api/admin/backups/run', (route) =>
    route.fulfill({ status: 202, json: queued }),
  );

  await page.getByTestId(ids.runNow).click();

  await expect(page.getByTestId(ids.pill)).toHaveText('Starting');
  await expect(page.getByTestId(ids.runNow)).toBeDisabled();
  await expect(page.getByTestId(ids.run(all.runs[0].id))).toContainText('Waiting');
});

test('RunNow_WhenAlreadyRunning_ShouldShowTheSentenceAndReadAgain', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    (reads) => (reads === 1 ? healthy : runningView),
  );
  await page.route('**/api/admin/backups/run', refusal(409, 'A backup is already running.'));

  await page.getByTestId(ids.runNow).click();

  await expect(page.getByTestId(ids.runError)).toHaveText('A backup is already running.');
  await expect(page.getByTestId(ids.pill)).toHaveText('Backing up');
});

test('Read_WhenItFailsWithChanges_ShouldKeepTheForm', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    (reads) => (reads === 1 ? healthy : 'fail'),
  );
  await page.route('**/api/admin/backups/run', refusal(409, 'A backup is already running.'));

  await page.getByTestId(ids.bucket).fill('typed');
  await page.getByTestId(ids.runNow).click();

  await expect(page.getByTestId(ids.loadError)).toBeVisible();
  await expect(page.getByTestId(ids.bucket)).toHaveValue('typed');
});

test('Leaving_WithUnsavedChanges_ShouldAskTheBrowserTo', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  const asks = () =>
    page.evaluate(() => {
      const event = new Event('beforeunload', { cancelable: true });
      window.dispatchEvent(event);
      return event.defaultPrevented;
    });

  await expect(page.getByTestId(ids.bucket)).toHaveValue('example-backups');
  expect(await asks()).toBe(false);
  await page.getByTestId(ids.bucket).fill('typed');
  await expect.poll(asks).toBe(true);
});

test('TestConnection_ShouldSendTheDraftAndDropItsResultWhenTheDestinationChanges', async ({
  mount,
  page,
}) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  const tests: unknown[] = [];
  await page.route('**/api/admin/backups/test', (route) => {
    tests.push(route.request().postDataJSON() as unknown);
    return route.fulfill({ json: { ok: false, message: "The folder doesn't exist." } });
  });

  await page.getByTestId(ids.provider('folder')).click();
  await page.getByTestId(ids.folderPath).fill('/mnt/nowhere');
  await page.getByTestId(ids.test).click();

  await expect(page.getByTestId(ids.testResult)).toHaveText("The folder doesn't exist.");
  expect(tests).toEqual([{ provider: 'folder', s3: null, folder: { path: '/mnt/nowhere' } }]);
  await page.getByTestId(ids.keep).fill('3');
  await expect(page.getByTestId(ids.testResult)).toBeVisible();
  await page.getByTestId(ids.folderPath).fill('/mnt/elsewhere');
  await expect(page.getByTestId(ids.testResult)).toHaveCount(0);
});

test('Schedule_WhenAnOlderAnswerComesLate_ShouldShowOnlyTheNewerText', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  const held: { route: Route; request: Request }[] = [];
  const answer = (route: Route, cron: string, text: string) =>
    route.fulfill({ json: { cron, error: null, text, next: [] } });
  await page.route('**/api/admin/backups/schedule', async (route) => {
    const { cron } = route.request().postDataJSON() as { cron: string };
    if (cron === '0 3 * * *') held.push({ route, request: route.request() });
    else await answer(route, cron, 'At 04:00');
  });

  // The page may give the first request up, which ends it before it is answered, so the ends are noted from the start.
  const ended = new Set<Request>();
  page.on('requestfinished', (request) => ended.add(request));
  page.on('requestfailed', (request) => ended.add(request));

  await expect(page.getByTestId(ids.cronHint)).toHaveText('At 02:00. Next: 2027-01-02 02:00 UTC.');
  await page.getByTestId(ids.cron).fill('0 3 * * *');
  await expect.poll(() => held.length).toBe(1);
  await page.getByTestId(ids.cron).fill('0 4 * * *');
  await expect(page.getByTestId(ids.cronHint)).toHaveText('At 04:00.');

  await answer(held[0].route, '0 3 * * *', 'At 03:00');
  await expect.poll(() => ended.has(held[0].request)).toBe(true);
  await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => done(null))));

  await expect(page.getByTestId(ids.cronHint)).toHaveText('At 04:00.');
});

test('Schedule_WhenBad_ShouldShowTheServersError', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  await page.route('**/api/admin/backups/schedule', (route) =>
    route.fulfill({
      json: { cron: 'x', error: 'A schedule has five fields.', text: null, next: [] },
    }),
  );

  await page.getByTestId(ids.cron).fill('x');

  await expect(page.getByTestId(ids.cronHint)).toHaveText('A schedule has five fields.');
});

test('Runs_ShouldSayWhatHappenedToEach', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    () => all,
  );
  const [waiting, failed, done, missing, deleted] = all.runs.map((run) =>
    page.getByTestId(ids.run(run.id)),
  );

  await expect(waiting).toContainText('Waiting');
  await expect(waiting).toContainText('Ana Kowalczyk');
  await expect(failed).toContainText('Failed');
  await expect(failed).toContainText('An admin');
  await expect(page.getByTestId(ids.runMessage(all.runs[1].id))).toHaveText(
    'The destination refused the upload.',
  );
  await expect(done).toContainText('Scheduled');
  await expect(done).toContainText('48 MB');
  await expect(done).toContainText('12 new');
  await expect(missing).toContainText('0 new, 1 missing');
  await expect(deleted).toContainText('Done, deleted since');
});

test('Runs_WhenNoneYet_ShouldSaySo', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    () => notSetUp,
  );

  await expect(page.getByTestId(ids.noRuns)).toHaveText('No backups yet.');
  await expect(page.getByTestId(ids.runs)).toHaveCount(0);
});

test('Fields_ShouldEachHaveALabelAndTheirHint', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  const names: [string, string][] = [
    [ids.service, 'Service'],
    [ids.region, 'Region'],
    [ids.bucket, 'Bucket'],
    [ids.prefix, 'Prefix'],
    [ids.accessKeyId, 'Access key ID'],
    [ids.secretKey, 'Secret key'],
    [ids.enabled, 'Back up on a schedule'],
    [ids.cron, 'Schedule (cron, UTC)'],
    [ids.keep, 'Keep the last'],
    [ids.passphrase, 'New passphrase'],
    [ids.passphraseAgain, 'Type it again'],
  ];
  for (const [id, name] of names) {
    await expect(page.getByTestId(id)).toHaveAccessibleName(name);
  }
  await expect(page.getByTestId(ids.keep)).toHaveAccessibleDescription(
    'Older backups are deleted after each new one. 1 to 365.',
  );
  await expect(page.getByTestId(ids.prefix)).toHaveAccessibleDescription(
    'A folder inside the bucket. Optional.',
  );
});

test('Page_At360_ShouldScrollOnlyTheTableSideways', async ({ mount, page }) => {
  await page.setViewportSize({ width: 360, height: 800 });
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  const table = page.getByTestId(ids.runs);
  await expect(table).toBeVisible();
  // The table is wider than its panel, so the measure below can see an overflow.
  expect(await table.evaluate((el) => el.scrollWidth > el.clientWidth)).toBe(true);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(360);
});

test('Page_WhenAnAdmin_ShouldHaveTheMenuItem', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  await page.getByTestId(shellTestIds.avatar).click();

  await expect(page.getByTestId(authTestIds.userMenuBackups)).toHaveText('Backups');
});

test('Page_WhenNotAnAdmin_ShouldSayOnlyAdminsAndHaveNoMenuItem', async ({ mount, page }) => {
  await stubShellApi(page, library);
  await page.route('**/api/auth/me', (route) =>
    route.fulfill({ json: { ...currentUser, isAdmin: false } }),
  );
  await mount(<AppRoutes />, { hooksConfig: { route: '/settings/backups' } });

  await expect(page.getByTestId(shellTestIds.notFound)).toContainText(
    'Only admins can manage backups',
  );
  await page.getByTestId(shellTestIds.avatar).click();
  await expect(page.getByTestId(authTestIds.userMenuName)).toBeVisible();
  await expect(page.getByTestId(authTestIds.userMenuBackups)).toHaveCount(0);
});

test('Address_WhenBlankForAnotherService_ShouldTurnSaveAndTestOff', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));

  await page.getByTestId(ids.service).selectOption('other');
  await page.getByTestId(ids.endpointUrl).fill('   ');

  await expect(page.getByTestId(ids.endpointUrl)).toHaveAccessibleDescription(
    "Enter the service's address, such as https://s3.example.com.",
  );
  await expect(page.getByTestId(ids.save)).toBeDisabled();
  await expect(page.getByTestId(ids.test)).toBeDisabled();
  await page.getByTestId(ids.endpointUrl).fill('https://s3.example.com');
  await expect(page.getByTestId(ids.save)).toBeEnabled();
  await expect(page.getByTestId(ids.test)).toBeEnabled();
});

test('Focus_At360By640_ShouldNeverBeUnderTheSaveRow', async ({ mount, page }) => {
  await page.setViewportSize({ width: 360, height: 640 });
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  await expect(page.getByTestId(ids.bucket)).toBeVisible();
  const covered = () =>
    page.evaluate((saveId) => {
      const row = document.querySelector(`[data-testid="${saveId}"]`)!.parentElement!;
      const focused = document.activeElement!;
      return focused.getBoundingClientRect().bottom > row.getBoundingClientRect().top + 0.5
        ? focused.getAttribute('data-testid')
        : null;
    }, ids.save);

  await page.getByTestId(ids.provider('s3')).focus();
  const under: string[] = [];
  let seen = 0;
  for (; seen < 20; seen++) {
    await page.keyboard.press('Tab');
    const id = await page.evaluate(() => document.activeElement?.getAttribute('data-testid'));
    const hidden = await covered();
    if (hidden !== null) under.push(hidden);
    if (id === ids.passphraseAgain) break;
  }

  expect(seen).toBeGreaterThan(8);
  expect(seen).toBeLessThan(20);
  expect(under).toEqual([]);
});

/** Holds a request until `release`, so the test can act while it is on its way. */
function held() {
  let release = () => {};
  const wait = new Promise<void>((resolve) => (release = resolve));
  return { wait, release: () => release() };
}

for (const movedAway of [false, true]) {
  test(`Save_WhenDone_MovedAway_${movedAway}_ShouldSayItAndTakeFocusOnlyIfNotMoved`, async ({
    mount,
    page,
  }) => {
    await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
    const answer = held();
    await page.route('**/api/admin/backups', async (route) => {
      if (route.request().method() !== 'PUT') return route.fallback();
      await answer.wait;
      await route.fulfill({ json: healthy });
    });
    const done = page.getByTestId(ids.saveDone);
    await expect(done).toHaveRole('status');

    await page.getByTestId(ids.prefix).fill('books/');
    await page.getByTestId(ids.save).click();
    await expect(page.getByTestId(ids.bucket)).toBeDisabled();
    const avatar = page.getByTestId(shellTestIds.avatar);
    if (movedAway) await avatar.focus();
    answer.release();

    await expect(done).toHaveText('Settings saved.');
    await expect(movedAway ? avatar : done).toBeFocused();
    await page.getByTestId(ids.prefix).fill('other/');
    await expect(done).toHaveText('');
  });
}

for (const movedAway of [false, true]) {
  test(`TestConnection_WhenAnswered_MovedAway_${movedAway}_ShouldReturnFocusOnlyIfNotMoved`, async ({
    mount,
    page,
  }) => {
    await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
    const answer = held();
    await page.route('**/api/admin/backups/test', async (route) => {
      await answer.wait;
      await route.fulfill({ json: { ok: true, message: 'It works.' } });
    });

    await page.getByTestId(ids.test).click();
    await expect(page.getByTestId(ids.test)).toBeDisabled();
    if (movedAway) await page.getByTestId(ids.keep).focus();
    answer.release();

    await expect(page.getByTestId(ids.testResult)).toHaveText('It works.');
    await expect(page.getByTestId(movedAway ? ids.keep : ids.test)).toBeFocused();
  });
}

const runAnswers: [string, Backups, number, string][] = [
  ['Accepted', { ...healthy, state: 'queued', canRun: false }, 202, ids.detail],
  ['RefusedAndOff', runningView, 409, ids.runError],
  ['RefusedAndOn', healthy, 409, ids.runNow],
];

for (const [name, after, status, focused] of runAnswers) {
  test(`RunNow_When${name}_ShouldPutFocusOnTheButtonOrItsMessage`, async ({ mount, page }) => {
    await open(
      page,
      (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
      (reads) => (reads === 1 ? healthy : after),
    );
    await page.route('**/api/admin/backups/run', (route) =>
      status === 202
        ? route.fulfill({ status, json: after })
        : refusal(status, 'A backup is already running.')(route),
    );

    await page.getByTestId(ids.runNow).click();

    await expect(page.getByTestId(focused)).toBeFocused();
  });
}

test('RunNow_WhenRefusedAndTheStateThenChanges_ShouldDropTheSentence', async ({ mount, page }) => {
  await page.clock.install();
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    (reads) => (reads === 2 ? runningView : healthy),
  );
  await page.route('**/api/admin/backups/run', refusal(409, 'A backup is already running.'));

  await page.getByTestId(ids.runNow).click();
  await expect(page.getByTestId(ids.pill)).toHaveText('Backing up');
  await expect(page.getByTestId(ids.runError)).toBeVisible();
  await page.clock.runFor(3100);

  await expect(page.getByTestId(ids.pill)).toHaveText('Healthy');
  await expect(page.getByTestId(ids.runError)).toHaveCount(0);
});

test('Save_ShouldLeaveNoTypedSecretInComponentState', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  await page.route('**/api/admin/backups/test', (route) =>
    route.fulfill({ json: { ok: true, message: 'It works.' } }),
  );
  // Whether any state of the tree on screen holds the text. React has no public way to ask.
  const holds = (text: string) =>
    page.evaluate((wanted) => {
      type Fiber = {
        child: Fiber | null;
        sibling: Fiber | null;
        memoizedState: unknown;
        stateNode: { current: Fiber };
      };
      type Hook = { memoizedState: unknown; next: Hook | null };
      const host = [document, ...document.querySelectorAll('*')]
        .flatMap((node) => Object.entries(node))
        .find(([key]) => key.startsWith('__reactContainer$'))![1] as Fiber;
      const fibers = [host.stateNode.current];
      while (fibers.length > 0) {
        const fiber = fibers.pop()!;
        for (let hook = fiber.memoizedState as Hook | null; hook?.next !== undefined;) {
          let json = '';
          try {
            json = JSON.stringify(hook.memoizedState) ?? '';
          } catch {
            // A ref to a DOM node loops back on itself.
          }
          if (json.includes(wanted)) return true;
          hook = hook.next;
        }
        if (fiber.child) fibers.push(fiber.child);
        if (fiber.sibling) fibers.push(fiber.sibling);
      }
      return false;
    }, text);

  await page.getByTestId(ids.secretKey).fill('made-up-secret');
  await page.getByTestId(ids.test).click();
  await expect(page.getByTestId(ids.testResult)).toBeVisible();
  // It is there while typed, so the search can find it.
  expect(await holds('made-up-secret')).toBe(true);
  await page.getByTestId(ids.save).click();
  await expect(page.getByTestId(ids.saveDone)).toHaveText('Settings saved.');

  expect(await holds('made-up-secret')).toBe(false);
});

test('TestConnection_WhenTheDraftChangesMeanwhile_ShouldTestAtOnceAndDropTheOldAnswer', async ({
  mount,
  page,
}) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  const first = held();
  const ended: string[] = [];
  await page.route('**/api/admin/backups/test', async (route) => {
    const old = (route.request().postData() ?? '').includes('/mnt/first');
    if (old) await first.wait;
    await route.fulfill({ json: { ok: true, message: old ? 'Old answer.' : 'New answer.' } });
  });
  page.on('requestfinished', (request) => ended.push(request.postData() ?? ''));

  await page.getByTestId(ids.provider('folder')).click();
  await page.getByTestId(ids.folderPath).fill('/mnt/first');
  await page.getByTestId(ids.test).click();
  await page.getByTestId(ids.folderPath).fill('/mnt/second');
  await expect(page.getByTestId(ids.test)).toBeEnabled();
  await page.getByTestId(ids.test).click();
  await expect(page.getByTestId(ids.testResult)).toHaveText('New answer.');
  first.release();
  await expect.poll(() => ended.some((body) => body.includes('/mnt/first'))).toBe(true);
  await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => done(null))));

  await expect(page.getByTestId(ids.testResult)).toHaveText('New answer.');
});

test('Schedule_WhenItCannotBeChecked_ShouldSaySo', async ({ mount, page }) => {
  await open(page, (route) => mount(<AppRoutes />, { hooksConfig: { route } }));
  await page.route('**/api/admin/backups/schedule', (route) =>
    route.fulfill({ status: 500, json: { error: 'Broken.', code: 'internal_error' } }),
  );

  await page.getByTestId(ids.cron).fill('0 3 * * *');

  await expect(page.getByTestId(ids.cronHint)).toHaveText("The schedule couldn't be checked.");
});

test('Poll_WhenARunStoppedHalfWay_ShouldBringBackUpNowBack', async ({ mount, page }) => {
  await page.clock.install();
  const stubs = await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    (reads) => ({ ...healthy, state: 'failing', canRun: reads > 1 }),
  );

  await expect(page.getByTestId(ids.runNow)).toBeDisabled();
  await page.clock.runFor(3100);
  await expect(page.getByTestId(ids.runNow)).toBeEnabled();
  await page.clock.runFor(10_000);
  expect(stubs.reads).toBe(2);
});

test('SaveError_WhenNothingElseIsInTheRow_ShouldLineUpWithTheCards', async ({ mount, page }) => {
  await open(
    page,
    (route) => mount(<AppRoutes />, { hooksConfig: { route } }),
    () => notSetUp,
  );
  await page.route('**/api/admin/backups', (route) =>
    route.request().method() === 'PUT'
      ? refusal(400, 'The bucket could not be reached.')(route)
      : route.fallback(),
  );

  await page.getByTestId(ids.bucket).fill('example-backups');
  await page.getByTestId(ids.passphrase).fill('a long passphrase');
  await page.getByTestId(ids.passphraseAgain).fill('a long passphrase');
  await page.getByTestId(ids.save).click();
  await expect(page.getByTestId(ids.saveError)).toBeVisible();

  const left = async (id: string) => (await page.getByTestId(id).boundingBox())!.x;
  expect(await left(ids.saveError)).toBe(await left(ids.form));
  await expect(page.getByTestId(ids.saveDone)).toBeAttached();
});
