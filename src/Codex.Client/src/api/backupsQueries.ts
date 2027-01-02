import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import {
  getBackups,
  previewBackupSchedule,
  type Backups,
  type BackupSchedule,
} from '@codex/core/api/backups';

export const backupsKey = ['backups'] as const;

const inProgress = (view: Backups) =>
  view.state === 'queued' ||
  view.state === 'waiting' ||
  // A run that stopped half-way: the worker marks it failed within minutes, and only then is a new one allowed.
  (view.state === 'failing' && !view.canRun) ||
  view.state === 'running' ||
  view.runs.some((run) => run.result === 'queued' || run.result === 'running');

/** `GET /api/admin/backups`: the whole page. It is read again every 3 s while a run is queued, running or stopped. */
export function useBackups(enabled: boolean) {
  return useQuery({
    queryKey: backupsKey,
    queryFn: ({ signal }) => getBackups(signal),
    enabled,
    // The form is filled from the first answer, so a visit must not start from the last visit's copy.
    gcTime: 0,
    refetchInterval: (query) =>
      query.state.data !== undefined && inProgress(query.state.data) ? 3000 : false,
  });
}

const typingPauseMs = 300;

/**
 * The words for a schedule as typed: `saved` for the saved text, else `POST …/schedule` once typing stops. `preview` is
 * undefined until the answer for the current text is in, and `failed` says none is coming; an answer for older text
 * belongs to another key and is never shown.
 */
export function useSchedulePreview(
  cron: string,
  saved: BackupSchedule,
): { preview: BackupSchedule | undefined; failed: boolean } {
  const [settled, setSettled] = useState(cron);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(cron), typingPauseMs);
    return () => clearTimeout(timer);
  }, [cron]);

  const preview = useQuery({
    queryKey: [...backupsKey, 'schedule', settled],
    queryFn: ({ signal }) => previewBackupSchedule(settled, signal),
    enabled: settled !== saved.cron,
  });

  if (cron === saved.cron) return { preview: saved, failed: false };
  if (cron !== settled) return { preview: undefined, failed: false };
  return { preview: preview.data, failed: preview.isError };
}
