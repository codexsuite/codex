import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { saveBackups, type Backups } from '@codex/core/api/backups';
import { ApiRequestError } from '@codex/core/api/client';
import { libraryLink } from '@codex/core/shell/links';
import { useMe } from '../../api/authQueries';
import { backupsKey, useBackups } from '../../api/backupsQueries';
import { ErrorState } from '../../shell/ErrorState';
import { shellTestIds } from '../../shell/shellTestIds';
import { AuthPageBar } from '../auth/AuthPageBar';
import { primaryButton } from '../auth/styles';
import { canSubmit, draftFrom, isChanged, requestOf, type BackupDraft } from './backupDraft';
import { DestinationForm } from './DestinationForm';
import { PassphraseFields } from './PassphraseFields';
import { RecentBackups } from './RecentBackups';
import { ScheduleFields } from './ScheduleFields';
import { StatusCard } from './StatusCard';
import { backupsTestIds as ids } from './testIds';

// One form and one Save. The draft is filled from the first read and from a save's answer only, so reading the page
// again (while a run is going) never touches what is being typed.
function SettingsForm({ view }: { view: Backups }) {
  const queryClient = useQueryClient();
  const [start, setStart] = useState(() => draftFrom(view));
  const [draft, setDraft] = useState(start);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<{ message: string } | null>(null);
  const errorRef = useRef<HTMLParagraphElement>(null);

  const change = (changed: Partial<BackupDraft>) => setDraft((now) => ({ ...now, ...changed }));
  const submittable = canSubmit(start, draft, view.settings !== null);
  const unsaved = isChanged(start, draft) || draft.passphraseAgain !== '';

  useEffect(() => {
    errorRef.current?.focus();
  }, [error]);

  useEffect(() => {
    if (!unsaved) return undefined;
    const ask = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', ask);
    return () => window.removeEventListener('beforeunload', ask);
  }, [unsaved]);

  async function save(event: FormEvent) {
    event.preventDefault();
    if (!submittable) return;
    setSaving(true);
    setError(null);
    try {
      const answer = await saveBackups(requestOf(draft));
      await queryClient.cancelQueries({ queryKey: backupsKey, exact: true });
      queryClient.setQueryData(backupsKey, answer);
      setStart(draftFrom(answer));
      setDraft(draftFrom(answer));
    } catch (e) {
      setError({
        message: e instanceof ApiRequestError ? e.message : 'Could not save. Try again.',
      });
    }
    setSaving(false);
  }

  return (
    <form data-testid={ids.form} onSubmit={(event) => void save(event)} noValidate>
      <fieldset
        disabled={!view.canSave || saving}
        className="m-0 flex min-w-0 flex-col gap-4 border-0 p-0"
      >
        <DestinationForm
          draft={draft}
          regions={view.regions}
          secretSaved={
            view.state !== 'locked' && view.settings?.destination.s3?.hasSecretKey === true
          }
          onChange={change}
        />
        <ScheduleFields draft={draft} saved={view.schedule} onChange={change} />
        <PassphraseFields draft={draft} settings={view.settings} onChange={change} />
        <div className="sticky bottom-0 flex flex-wrap items-center gap-2 bg-bg py-2">
          {view.settings !== null && (
            <span data-testid={ids.saved} className="text-muted">
              Saved {view.settings.savedLabel}
            </span>
          )}
          {error !== null && (
            <p
              ref={errorRef}
              tabIndex={-1}
              role="alert"
              data-testid={ids.saveError}
              className="m-0 min-w-0 text-sm text-danger [overflow-wrap:anywhere]"
            >
              {error.message}
            </p>
          )}
          <span className="flex-1" />
          <button
            type="submit"
            data-testid={ids.save}
            className={`${primaryButton} disabled:opacity-50`}
            disabled={!submittable}
          >
            Save
          </button>
        </div>
      </fieldset>
    </form>
  );
}

// /settings/backups, admins only (the server answers 403 to anyone else): whether backups work, where they go, when
// they run, the passphrase, and the last twenty runs.
export function BackupsPage() {
  const me = useMe();
  const backups = useBackups(me.data?.isAdmin === true);
  const view = backups.data;

  if (me.data !== undefined && !me.data.isAdmin) {
    return (
      <div className="flex min-h-screen flex-col">
        <AuthPageBar title="Backups" />
        <ErrorState
          testId={shellTestIds.notFound}
          title="Only admins can manage backups"
          action={<Link to={libraryLink()}>Back to Library</Link>}
        />
      </div>
    );
  }

  return (
    <div data-testid={ids.page} className="flex min-h-screen flex-col">
      <AuthPageBar title="Backups" />
      <div className="mx-auto flex w-[min(1000px,100%)] min-w-0 flex-col gap-4 p-4">
        {backups.isError && (
          <p role="alert" data-testid={ids.loadError} className="m-0 text-sm text-danger">
            {view === undefined
              ? 'Could not load backups. Reload the page to try again.'
              : 'Could not refresh. What you see may be out of date.'}
          </p>
        )}
        {view !== undefined && (
          <>
            <StatusCard view={view} />
            <SettingsForm view={view} />
            <RecentBackups runs={view.runs} />
          </>
        )}
      </div>
    </div>
  );
}
