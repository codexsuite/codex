import type { BackupSettings } from '@codex/core/api/backups';
import { field } from '../auth/styles';
import type { BackupDraft } from './backupDraft';
import { columns, Field, hintId, panel } from './Field';
import { backupsTestIds as ids } from './testIds';

const control = `${field} w-full min-w-0`;

export function PassphraseFields({
  draft,
  settings,
  onChange,
}: {
  draft: BackupDraft;
  settings: BackupSettings | null;
  onChange: (change: Partial<BackupDraft>) => void;
}) {
  const mismatch = draft.passphraseAgain !== '' && draft.passphraseAgain !== draft.passphrase;

  return (
    <section className={panel}>
      <h3 className="m-0 text-md font-semibold">Passphrase</h3>
      <p data-testid={ids.passphraseSaved} className="m-0 text-muted">
        {settings === null
          ? 'Every backup is encrypted with it.'
          : `Passphrase ${settings.passphraseNumber}, set ${settings.passphraseSetLabel}. Backups made with an older passphrase still need that one.`}
      </p>
      <div className={columns}>
        <Field id="backups-passphrase" label="New passphrase">
          <input
            id="backups-passphrase"
            data-testid={ids.passphrase}
            type="password"
            autoComplete="new-password"
            value={draft.passphrase}
            onChange={(e) => onChange({ passphrase: e.target.value })}
            className={control}
          />
        </Field>
        <Field
          id="backups-passphrase-again"
          label="Type it again"
          hint={
            mismatch ? (
              <span data-testid={ids.passphraseMismatch} className="text-danger">
                The two passphrases don&apos;t match.
              </span>
            ) : undefined
          }
        >
          <input
            id="backups-passphrase-again"
            data-testid={ids.passphraseAgain}
            type="password"
            autoComplete="new-password"
            aria-invalid={mismatch}
            aria-describedby={mismatch ? hintId('backups-passphrase-again') : undefined}
            value={draft.passphraseAgain}
            onChange={(e) => onChange({ passphraseAgain: e.target.value })}
            className={control}
          />
        </Field>
      </div>
      <p className="m-0 rounded bg-surface-2 px-3 py-2 text-warn">
        Without the passphrase nobody can open a backup. Keep it somewhere other than this server.
      </p>
    </section>
  );
}
