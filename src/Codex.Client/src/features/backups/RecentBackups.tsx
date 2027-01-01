import { Fragment } from 'react';
import type { BackupResult, BackupRun } from '@codex/core/api/backups';
import { panel } from './Field';
import { backupsTestIds as ids } from './testIds';

const results: Record<BackupResult, string> = {
  queued: 'Waiting',
  running: 'Running',
  done: 'Done',
  failed: 'Failed',
};

const headings = ['Started', 'Result', 'Took', 'Size', 'Files', 'Passphrase'];

const startedBy = (run: BackupRun) => (run.scheduled ? 'Scheduled' : (run.by ?? 'An admin'));

// The last twenty runs, newest first. The table scrolls sideways inside its panel on a narrow screen.
export function RecentBackups({ runs }: { runs: BackupRun[] }) {
  const cell = 'px-3 py-2 align-top';
  return (
    <section className={panel}>
      <h3 className="m-0 text-md font-semibold">Recent backups</h3>
      <p className="m-0 text-xs text-muted">
        A file is uploaded once, so most runs upload only the database and the new files.
      </p>
      {runs.length === 0 ? (
        <p data-testid={ids.noRuns} className="m-0 text-muted">
          No backups yet.
        </p>
      ) : (
        <div
          role="region"
          aria-label="Recent backups"
          tabIndex={0}
          data-testid={ids.runs}
          className="overflow-x-auto rounded border border-border"
        >
          <table className="w-full min-w-[600px] border-collapse text-left text-sm">
            <thead>
              <tr className="bg-surface-2 text-muted">
                {headings.map((heading) => (
                  <th key={heading} className="px-3 py-1.5 font-semibold">
                    {heading}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {runs.map((run) => (
                <Fragment key={run.id}>
                  <tr
                    data-testid={ids.run(run.id)}
                    className={`border-t border-border ${run.deleted ? 'text-muted' : ''}`}
                  >
                    <td className={cell}>
                      {run.startedLabel}
                      <span className="block text-xs text-muted">{startedBy(run)}</span>
                    </td>
                    <td className={`${cell} ${run.result === 'failed' ? 'text-danger' : ''}`}>
                      {results[run.result]}
                      {run.deleted && ', deleted since'}
                    </td>
                    <td className={cell}>{run.took}</td>
                    <td className={cell}>{run.size}</td>
                    <td className={cell}>{run.files}</td>
                    <td className={cell}>{run.passphraseNumber}</td>
                  </tr>
                  {run.message !== null && (
                    <tr>
                      <td
                        colSpan={headings.length}
                        data-testid={ids.runMessage(run.id)}
                        className="px-3 pb-2 text-muted"
                      >
                        {run.message}
                      </td>
                    </tr>
                  )}
                </Fragment>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
