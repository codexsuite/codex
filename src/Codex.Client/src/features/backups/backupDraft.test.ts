import { describe, expect, it } from 'vitest';
import type { Backups } from '@codex/core/api/backups';
import sample from '../../../../Codex.TestSupport/Fixtures/backups.json' with { type: 'json' };
import { canSubmit, destinationOf, draftFrom, isChanged, requestOf } from './backupDraft';

const view = sample as Backups;
const unsaved: Backups = { ...view, settings: null };

describe('draftFrom', () => {
  it('starts from the defaults before anything is saved', () => {
    const draft = draftFrom(unsaved);

    expect(draft).toMatchObject({ provider: 's3', service: 'amazon', enabled: true, keep: '14' });
    expect(draft.cron).toBe(view.schedule.cron);
    expect(draft.forcePathStyle).toBe(true);
  });

  it('reads a saved address as another S3 service', () => {
    const s3 = { ...view.settings!.destination.s3!, endpointUrl: 'https://s3.example.com' };
    const draft = draftFrom({
      ...view,
      settings: {
        ...view.settings!,
        destination: { provider: 's3', s3: { ...s3, forcePathStyle: false }, folder: null },
      },
    });

    expect(draft).toMatchObject({
      service: 'other',
      signingRegion: 'eu-west-1',
      amazonRegion: '',
      forcePathStyle: false,
    });
  });
});

describe('destinationOf', () => {
  it('keeps the saved secret when none is typed', () => {
    expect(destinationOf(draftFrom(view)).s3?.secretKey).toBeNull();
  });

  it('clears the secret when the access key ID is emptied', () => {
    const request = destinationOf({ ...draftFrom(view), accessKeyId: '' });

    expect(request.s3).toMatchObject({ accessKeyId: null, secretKey: '' });
  });

  it('sends a secret typed with no access key ID, for the server to refuse', () => {
    const request = destinationOf({ ...draftFrom(view), accessKeyId: '', secretKey: 'typed' });

    expect(request.s3).toMatchObject({ accessKeyId: null, secretKey: 'typed' });
  });

  it('sends no address and no path style to Amazon S3', () => {
    const draft = { ...draftFrom(view), endpointUrl: 'https://s3.example.com' };

    expect(destinationOf(draft).s3).toMatchObject({ endpointUrl: null, forcePathStyle: false });
  });
});

describe('requestOf', () => {
  it('sends a passphrase as typed, and none as null', () => {
    const draft = draftFrom(view);

    expect(requestOf(draft).passphrase).toBeNull();
    expect(requestOf({ ...draft, passphrase: 'ends in a space ' }).passphrase).toBe(
      'ends in a space ',
    );
  });

  it.each([
    ['30', 30],
    ['', 0],
    ['1.5', 0],
  ])('sends keep "%s" as %i', (typed, sent) => {
    expect(requestOf({ ...draftFrom(view), keep: typed }).keep).toBe(sent);
  });
});

describe('canSubmit', () => {
  const start = draftFrom(view);

  it('is off until something changed', () => {
    expect(canSubmit(start, start, true)).toBe(false);
    expect(canSubmit(start, { ...start, bucket: 'other' }, true)).toBe(true);
  });

  it('ignores what was typed for the provider that is not chosen', () => {
    expect(isChanged(start, { ...start, folderPath: '/mnt/x' })).toBe(false);
  });

  it('needs an address for another S3 service', () => {
    const other = { ...start, service: 'other' as const, endpointUrl: '  ' };

    expect(canSubmit(start, other, true)).toBe(false);
    expect(canSubmit(start, { ...other, endpointUrl: 'https://s3.example.com' }, true)).toBe(true);
    // A folder has no address.
    expect(canSubmit(start, { ...other, provider: 'folder', folderPath: '/mnt/x' }, true)).toBe(
      true,
    );
  });

  it('needs the two passphrases to match', () => {
    const typed = { ...start, passphrase: 'one', passphraseAgain: 'two' };

    expect(canSubmit(start, typed, true)).toBe(false);
    expect(canSubmit(start, { ...typed, passphraseAgain: 'one' }, true)).toBe(true);
  });

  it('needs a passphrase for the first save', () => {
    expect(canSubmit(start, { ...start, bucket: 'other' }, false)).toBe(false);
  });
});
