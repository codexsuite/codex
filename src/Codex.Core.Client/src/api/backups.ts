import { api } from './client';

// Instance backups, for admins only. Every sentence and label is worded by the server, and no secret is ever in an
// answer. C#: Codex.Contracts.Backups.

export type BackupState =
  | 'needs_key_folder'
  | 'not_set_up'
  | 'locked'
  | 'queued'
  | 'waiting'
  | 'running'
  | 'failing'
  | 'overdue'
  | 'never_run'
  | 'ok';

export type BackupProvider = 's3' | 'folder';

export type BackupResult = 'queued' | 'running' | 'done' | 'failed';

export interface BackupS3 {
  region: string;
  endpointUrl: string | null;
  bucket: string;
  prefix: string;
  forcePathStyle: boolean;
  accessKeyId: string | null;
  hasSecretKey: boolean;
}

export interface BackupFolder {
  path: string;
}

/** Only the chosen provider's block is set. */
export interface BackupDestination {
  provider: BackupProvider;
  s3: BackupS3 | null;
  folder: BackupFolder | null;
}

export interface BackupSettings {
  enabled: boolean;
  destination: BackupDestination;
  keep: number;
  passphraseNumber: number;
  passphraseSetLabel: string;
  savedLabel: string;
}

/** A bad schedule has an `error`, no `text` and no `next`. */
export interface BackupSchedule {
  cron: string;
  error: string | null;
  text: string | null;
  next: string[];
}

export interface BackupRegion {
  code: string;
  name: string;
}

export interface BackupRun {
  id: string;
  startedAt: string;
  startedLabel: string;
  scheduled: boolean;
  by: string | null;
  result: BackupResult;
  took: string | null;
  size: string | null;
  files: string | null;
  passphraseNumber: number;
  deleted: boolean;
  message: string | null;
}

export interface Backups {
  state: BackupState;
  detail: string;
  canSave: boolean;
  canRun: boolean;
  settings: BackupSettings | null;
  schedule: BackupSchedule;
  regions: BackupRegion[];
  runs: BackupRun[];
}

/** A null `secretKey` keeps the saved one, "" clears it, and no access key ID always clears it. */
export interface BackupS3Request {
  region: string;
  endpointUrl: string | null;
  bucket: string;
  prefix: string;
  forcePathStyle: boolean;
  accessKeyId: string | null;
  secretKey: string | null;
}

export interface BackupDestinationRequest {
  provider: BackupProvider;
  s3: BackupS3Request | null;
  folder: BackupFolder | null;
}

/** A null `passphrase` keeps the saved one. */
export interface SaveBackupsRequest {
  enabled: boolean;
  destination: BackupDestinationRequest;
  cron: string;
  keep: number;
  passphrase: string | null;
}

export interface BackupTest {
  ok: boolean;
  message: string;
}

export const getBackups = (signal?: AbortSignal) =>
  api.get<Backups>('/api/admin/backups', { signal });
export const saveBackups = (request: SaveBackupsRequest) =>
  api.put<Backups>('/api/admin/backups', request);
export const testBackupDestination = (destination: BackupDestinationRequest) =>
  api.post<BackupTest>('/api/admin/backups/test', destination);
export const previewBackupSchedule = (cron: string, signal?: AbortSignal) =>
  api.post<BackupSchedule>('/api/admin/backups/schedule', { cron }, { signal });
export const runBackup = () => api.post<Backups>('/api/admin/backups/run');
