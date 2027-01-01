import { useRef, useState } from 'react';
import {
  testBackupDestination,
  type BackupProvider,
  type BackupRegion,
  type BackupTest,
} from '@codex/core/api/backups';
import { ApiRequestError } from '@codex/core/api/client';
import { button } from '../auth/styles';
import { destinationOf, isAddressMissing, type BackupDraft } from './backupDraft';
import { panel } from './Field';
import { FolderFields } from './FolderFields';
import { S3Fields } from './S3Fields';
import { backupsTestIds as ids } from './testIds';
import { useFocusWhenDone } from './useFocusWhenDone';

const providers: { value: BackupProvider; words: string }[] = [
  { value: 's3', words: 'S3 bucket' },
  { value: 'folder', words: 'Folder' },
];

// Where backups go, and Test connection for what is typed now, saved or not.
export function DestinationForm({
  draft,
  version,
  regions,
  secretSaved,
  onChange,
}: {
  draft: BackupDraft;
  /** Goes up with each change of the destination. */
  version: number;
  regions: BackupRegion[];
  secretSaved: boolean;
  onChange: (change: Partial<BackupDraft>) => void;
}) {
  // The answer is kept with the version it was asked about, so it goes as soon as the destination differs. Never with
  // the destination itself, which holds the typed secret.
  const [tested, setTested] = useState<(BackupTest & { version: number }) | null>(null);
  const [testing, setTesting] = useState<number | null>(null);
  const latest = useRef(0);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const resultRef = useRef<HTMLSpanElement>(null);
  const focusWhenDone = useFocusWhenDone();

  async function test() {
    const asked = version;
    latest.current = asked;
    const done = focusWhenDone();
    setTesting(asked);
    setTested(null);
    let answer: BackupTest;
    try {
      answer = await testBackupDestination(destinationOf(draft));
    } catch (e) {
      const message =
        e instanceof ApiRequestError ? e.message : 'Could not test the destination. Try again.';
      answer = { ok: false, message };
    }
    // A newer test is on its way: this answer is for a destination that is gone.
    if (latest.current !== asked) {
      done(null);
      return;
    }
    setTested({ ...answer, version: asked });
    setTesting(null);
    done(() => (buttonRef.current?.matches(':disabled') ? resultRef.current : buttonRef.current));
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
          ref={buttonRef}
          type="button"
          data-testid={ids.test}
          className={`${button} disabled:opacity-50`}
          disabled={testing === version || isAddressMissing(draft)}
          onClick={() => void test()}
        >
          Test connection
        </button>
        <span role="status" className="min-w-0 [overflow-wrap:anywhere]">
          {tested !== null && tested.version === version && (
            <span
              ref={resultRef}
              tabIndex={-1}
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
