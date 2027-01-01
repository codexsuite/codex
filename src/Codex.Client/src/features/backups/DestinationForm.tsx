import { useState } from 'react';
import {
  testBackupDestination,
  type BackupProvider,
  type BackupRegion,
  type BackupTest,
} from '@codex/core/api/backups';
import { ApiRequestError } from '@codex/core/api/client';
import { button } from '../auth/styles';
import { destinationOf, type BackupDraft } from './backupDraft';
import { panel } from './Field';
import { FolderFields } from './FolderFields';
import { S3Fields } from './S3Fields';
import { backupsTestIds as ids } from './testIds';

const providers: { value: BackupProvider; words: string }[] = [
  { value: 's3', words: 'S3 bucket' },
  { value: 'folder', words: 'Folder' },
];

// Where backups go, and Test connection for what is typed now, saved or not.
export function DestinationForm({
  draft,
  regions,
  secretSaved,
  onChange,
}: {
  draft: BackupDraft;
  regions: BackupRegion[];
  secretSaved: boolean;
  onChange: (change: Partial<BackupDraft>) => void;
}) {
  const destination = destinationOf(draft);
  const current = JSON.stringify(destination);
  // The answer is kept with what it was asked about, so it goes as soon as the destination differs.
  const [tested, setTested] = useState<(BackupTest & { asked: string }) | null>(null);
  const [testing, setTesting] = useState(false);

  async function test() {
    setTesting(true);
    setTested(null);
    try {
      setTested({ ...(await testBackupDestination(destination)), asked: current });
    } catch (e) {
      const message =
        e instanceof ApiRequestError ? e.message : 'Could not test the destination. Try again.';
      setTested({ ok: false, message, asked: current });
    }
    setTesting(false);
  }

  return (
    <section className={panel}>
      <h3 className="m-0 text-md font-semibold">Where backups go</h3>
      <div
        role="group"
        aria-label="Destination"
        className="flex self-start overflow-hidden rounded border border-border"
      >
        {providers.map((provider) => (
          <button
            key={provider.value}
            type="button"
            data-testid={ids.provider(provider.value)}
            aria-pressed={draft.provider === provider.value}
            onClick={() => onChange({ provider: provider.value })}
            className={`border-0 px-3 py-1.5 text-sm ${
              draft.provider === provider.value
                ? 'bg-accent-soft font-semibold text-accent'
                : 'bg-transparent text-muted'
            }`}
          >
            {provider.words}
          </button>
        ))}
      </div>
      {draft.provider === 's3' ? (
        <S3Fields draft={draft} regions={regions} secretSaved={secretSaved} onChange={onChange} />
      ) : (
        <FolderFields draft={draft} onChange={onChange} />
      )}
      <div className="flex flex-wrap items-center gap-2">
        <button
          type="button"
          data-testid={ids.test}
          className={`${button} disabled:opacity-50`}
          disabled={testing}
          onClick={() => void test()}
        >
          Test connection
        </button>
        <span role="status" className="min-w-0 [overflow-wrap:anywhere]">
          {tested !== null && tested.asked === current && (
            <span
              data-testid={ids.testResult}
              data-ok={tested.ok}
              className={tested.ok ? 'text-ok' : 'text-danger'}
            >
              {tested.message}
            </span>
          )}
        </span>
        <span className="text-xs text-muted">
          The test runs in the web app. Backups run in the worker.
        </span>
      </div>
    </section>
  );
}
