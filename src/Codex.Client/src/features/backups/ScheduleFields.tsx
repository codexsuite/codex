import type { BackupSchedule } from '@codex/core/api/backups';
import { useSchedulePreview } from '../../api/backupsQueries';
import { field } from '../auth/styles';
import type { BackupDraft } from './backupDraft';
import { columns, Field, hintId, panel } from './Field';
import { backupsTestIds as ids } from './testIds';

const control = `${field} w-full min-w-0`;

function words({ error, text, next }: BackupSchedule) {
  if (error !== null) return <span className="text-danger">{error}</span>;
  return `${text}.${next.length > 0 ? ` Next: ${next.join(', ')}.` : ''}`;
}

// When backups run and how many are kept. The schedule's words are the server's.
export function ScheduleFields({
  draft,
  saved,
  onChange,
}: {
  draft: BackupDraft;
  saved: BackupSchedule;
  onChange: (change: Partial<BackupDraft>) => void;
}) {
  const { preview, failed } = useSchedulePreview(draft.cron, saved);

  return (
    <section className={panel}>
      <h3 className="m-0 text-md font-semibold">When</h3>
      <label className="flex items-center gap-2">
        <input
          type="checkbox"
          data-testid={ids.enabled}
          checked={draft.enabled}
          onChange={(e) => onChange({ enabled: e.target.checked })}
        />
        Back up on a schedule
      </label>
      <div className={columns}>
        <Field
          id="backups-cron"
          label="Schedule (cron, UTC)"
          hint={
            <span data-testid={ids.cronHint}>
              {preview !== undefined ? (
                words(preview)
              ) : failed ? (
                <span className="text-danger">The schedule couldn&apos;t be checked.</span>
              ) : (
                '…'
              )}
            </span>
          }
        >
          <input
            id="backups-cron"
            data-testid={ids.cron}
            aria-describedby={hintId('backups-cron')}
            autoComplete="off"
            value={draft.cron}
            onChange={(e) => onChange({ cron: e.target.value })}
            className={`${control} font-mono`}
          />
        </Field>
        <Field
          id="backups-keep"
          label="Keep the last"
          hint="Older backups are deleted after each new one. 1 to 365."
        >
          <input
            id="backups-keep"
            data-testid={ids.keep}
            aria-describedby={hintId('backups-keep')}
            type="number"
            min={1}
            max={365}
            value={draft.keep}
            onChange={(e) => onChange({ keep: e.target.value })}
            className={control}
          />
        </Field>
      </div>
    </section>
  );
}
