import type {
  Backups,
  BackupDestinationRequest,
  BackupProvider,
  SaveBackupsRequest,
} from '@codex/core/api/backups';

// What the form holds. Every field of both providers and both kinds of S3 service is kept, so switching between them
// loses nothing that was typed. Secrets are only ever what was typed here: the server never sends one.
export interface BackupDraft {
  provider: BackupProvider;
  service: 'amazon' | 'other';
  amazonRegion: string;
  endpointUrl: string;
  signingRegion: string;
  forcePathStyle: boolean;
  bucket: string;
  prefix: string;
  accessKeyId: string;
  secretKey: string;
  folderPath: string;
  enabled: boolean;
  cron: string;
  keep: string;
  passphrase: string;
  passphraseAgain: string;
}

const defaultKeep = 14;

export function draftFrom({ settings, schedule }: Backups): BackupDraft {
  const s3 = settings?.destination.s3 ?? null;
  const other = s3 !== null && s3.endpointUrl !== null;
  return {
    provider: settings?.destination.provider ?? 's3',
    service: other ? 'other' : 'amazon',
    amazonRegion: s3 !== null && !other ? s3.region : '',
    endpointUrl: s3?.endpointUrl ?? '',
    signingRegion: other ? s3.region : '',
    forcePathStyle: other ? s3.forcePathStyle : true,
    bucket: s3?.bucket ?? '',
    prefix: s3?.prefix ?? '',
    accessKeyId: s3?.accessKeyId ?? '',
    secretKey: '',
    folderPath: settings?.destination.folder?.path ?? '',
    enabled: settings?.enabled ?? true,
    cron: schedule.cron,
    keep: String(settings?.keep ?? defaultKeep),
    passphrase: '',
    passphraseAgain: '',
  };
}

export function destinationOf(draft: BackupDraft): BackupDestinationRequest {
  if (draft.provider === 'folder') {
    return { provider: 'folder', s3: null, folder: { path: draft.folderPath } };
  }
  const other = draft.service === 'other';
  const noKey = draft.accessKeyId === '';
  return {
    provider: 's3',
    s3: {
      region: other ? draft.signingRegion : draft.amazonRegion,
      endpointUrl: other ? draft.endpointUrl : null,
      bucket: draft.bucket,
      prefix: draft.prefix,
      forcePathStyle: other && draft.forcePathStyle,
      accessKeyId: noKey ? null : draft.accessKeyId,
      // "" clears the saved secret, null keeps it. A secret typed with no ID is sent, so the server can refuse it.
      secretKey: draft.secretKey !== '' ? draft.secretKey : noKey ? '' : null,
    },
    folder: null,
  };
}

/** Another S3 service with no address. The server reads a blank one as Amazon S3, so it is neither saved nor tested. */
export function isAddressMissing(draft: BackupDraft): boolean {
  return draft.provider === 's3' && draft.service === 'other' && draft.endpointUrl.trim() === '';
}

export function requestOf(draft: BackupDraft): SaveBackupsRequest {
  return {
    enabled: draft.enabled,
    destination: destinationOf(draft),
    cron: draft.cron,
    // Anything but a whole number is sent as 0, which the server refuses in its own words.
    keep: /^\d{1,6}$/.test(draft.keep) ? Number(draft.keep) : 0,
    passphrase: draft.passphrase === '' ? null : draft.passphrase,
  };
}

/** Whether saving the draft would send something else than saving what it started from. */
export function isChanged(start: BackupDraft, draft: BackupDraft): boolean {
  return JSON.stringify(requestOf(start)) !== JSON.stringify(requestOf(draft));
}

export function canSubmit(start: BackupDraft, draft: BackupDraft, isSetUp: boolean): boolean {
  return (
    isChanged(start, draft) &&
    !isAddressMissing(draft) &&
    draft.passphrase === draft.passphraseAgain &&
    (isSetUp || draft.passphrase !== '')
  );
}
