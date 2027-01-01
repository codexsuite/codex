import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { runBackup, type Backups, type BackupState } from '@codex/core/api/backups';
import { ApiRequestError } from '@codex/core/api/client';
import { backupsKey } from '../../api/backupsQueries';
import { button } from '../auth/styles';
import { panel } from './Field';
import { backupsTestIds as ids } from './testIds';

const tones = {
  ok: 'bg-surface-2 text-ok',
  bad: 'bg-surface-2 text-danger',
  run: 'bg-accent-soft text-accent',
  off: 'bg-surface-2 text-muted',
  warn: 'bg-surface-2 text-warn',
};

const pills: Record<BackupState, { words: string; tone: keyof typeof tones }> = {
  ok: { words: 'Healthy', tone: 'ok' },
  running: { words: 'Backing up', tone: 'run' },
  queued: { words: 'Starting', tone: 'run' },
  waiting: { words: 'Waiting for the worker', tone: 'warn' },
  failing: { words: 'Last backup failed', tone: 'bad' },
  overdue: { words: 'Overdue', tone: 'warn' },
  never_run: { words: 'No backups yet', tone: 'off' },
  not_set_up: { words: 'Not set up', tone: 'off' },
  locked: { words: 'Secrets needed', tone: 'bad' },
  needs_key_folder: { words: 'Key folder needed', tone: 'bad' },
};

// The top card: whether backups work, in the server's words, and Back up now.
export function StatusCard({ view }: { view: Backups }) {
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [asking, setAsking] = useState(false);
  const pill = pills[view.state];

  async function backUpNow() {
    setAsking(true);
    setError(null);
    try {
      const answer = await runBackup();
      // A read still on its way was asked before the run and would hide it.
      await queryClient.cancelQueries({ queryKey: backupsKey, exact: true });
      queryClient.setQueryData(backupsKey, answer);
    } catch (e) {
      setError(e instanceof ApiRequestError ? e.message : 'Could not start a backup. Try again.');
      await queryClient.invalidateQueries({ queryKey: backupsKey, exact: true });
    }
    setAsking(false);
  }

  return (
    <section className={panel}>
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="m-0 text-lg font-semibold">Backups</h2>
        <span role="status">
          <span
            data-testid={ids.pill}
            className={`rounded-full px-2 py-0.5 text-sm font-medium ${tones[pill.tone]}`}
          >
            {pill.words}
          </span>
        </span>
        <span className="flex-1" />
        {view.state === 'not_set_up' && (
          <span className="text-sm text-muted">Save the settings first</span>
        )}
        <button
          type="button"
          data-testid={ids.runNow}
          className={`${button} disabled:opacity-50`}
          disabled={!view.canRun || asking}
          onClick={() => void backUpNow()}
        >
          Back up now
        </button>
      </div>
      <p data-testid={ids.detail} className="m-0 text-muted [overflow-wrap:anywhere]">
        {view.detail}
      </p>
      {error !== null && (
        <p role="alert" data-testid={ids.runError} className="m-0 text-sm text-danger">
          {error}
        </p>
      )}
      <p className="m-0 rounded bg-surface-2 px-3 py-2">
        Each backup holds the whole installation: every book, user and file, and the saved AI keys.
        Anyone with the destination and the passphrase can read all of it.
      </p>
    </section>
  );
}
