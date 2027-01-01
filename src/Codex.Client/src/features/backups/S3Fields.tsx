import type { BackupRegion } from '@codex/core/api/backups';
import { field } from '../auth/styles';
import { isAddressMissing, type BackupDraft } from './backupDraft';
import { columns, Field, hintId } from './Field';
import { backupsTestIds as ids } from './testIds';

const control = `${field} w-full min-w-0`;

export function S3Fields({
  draft,
  regions,
  secretSaved,
  onChange,
}: {
  draft: BackupDraft;
  regions: BackupRegion[];
  secretSaved: boolean;
  onChange: (change: Partial<BackupDraft>) => void;
}) {
  const other = draft.service === 'other';
  const unlisted =
    draft.amazonRegion !== '' && !regions.some((region) => region.code === draft.amazonRegion);
  const addressMissing = isAddressMissing(draft);
  const plainHttp = /^\s*http:/i.test(draft.endpointUrl);

  return (
    <div className={columns}>
      <Field
        id="backups-service"
        label="Service"
        hint={
          other
            ? undefined
            : 'For a service other than Amazon, choose Another S3 service and enter its address.'
        }
      >
        <select
          id="backups-service"
          data-testid={ids.service}
          aria-describedby={other ? undefined : hintId('backups-service')}
          value={draft.service}
          onChange={(e) => onChange({ service: e.target.value as BackupDraft['service'] })}
          className={control}
        >
          <option value="amazon">Amazon S3</option>
          <option value="other">Another S3 service</option>
        </select>
      </Field>
      {other ? (
        <>
          <Field
            id="backups-endpoint-url"
            label="Address"
            hint={
              addressMissing ? (
                <span className="text-danger">
                  Enter the service&apos;s address, such as https://s3.example.com.
                </span>
              ) : plainHttp ? (
                <span data-testid={ids.endpointWarning} className="text-warn">
                  Keys and backups&apos; names are sent unencrypted over http.
                </span>
              ) : undefined
            }
          >
            <input
              id="backups-endpoint-url"
              data-testid={ids.endpointUrl}
              aria-describedby={
                addressMissing || plainHttp ? hintId('backups-endpoint-url') : undefined
              }
              aria-invalid={addressMissing}
              placeholder="https://s3.example.com"
              autoComplete="off"
              value={draft.endpointUrl}
              onChange={(e) => onChange({ endpointUrl: e.target.value })}
              className={control}
            />
          </Field>
          <Field id="backups-signing-region" label="Signing region">
            <input
              id="backups-signing-region"
              data-testid={ids.signingRegion}
              autoComplete="off"
              value={draft.signingRegion}
              onChange={(e) => onChange({ signingRegion: e.target.value })}
              className={control}
            />
          </Field>
          <label className="flex items-center gap-2 self-center">
            <input
              type="checkbox"
              data-testid={ids.pathStyle}
              checked={draft.forcePathStyle}
              onChange={(e) => onChange({ forcePathStyle: e.target.checked })}
            />
            Use path-style addresses
          </label>
        </>
      ) : (
        <Field id="backups-region" label="Region">
          <select
            id="backups-region"
            data-testid={ids.region}
            value={draft.amazonRegion}
            onChange={(e) => onChange({ amazonRegion: e.target.value })}
            className={control}
          >
            <option value="">Choose a region</option>
            {unlisted && <option value={draft.amazonRegion}>{draft.amazonRegion}</option>}
            {regions.map((region) => (
              <option key={region.code} value={region.code}>
                {region.name} · {region.code}
              </option>
            ))}
          </select>
        </Field>
      )}
      <Field id="backups-bucket" label="Bucket">
        <input
          id="backups-bucket"
          data-testid={ids.bucket}
          autoComplete="off"
          value={draft.bucket}
          onChange={(e) => onChange({ bucket: e.target.value })}
          className={control}
        />
      </Field>
      <Field id="backups-prefix" label="Prefix" hint="A folder inside the bucket. Optional.">
        <input
          id="backups-prefix"
          data-testid={ids.prefix}
          aria-describedby={hintId('backups-prefix')}
          autoComplete="off"
          value={draft.prefix}
          onChange={(e) => onChange({ prefix: e.target.value })}
          className={control}
        />
      </Field>
      <Field
        id="backups-access-key-id"
        label="Access key ID"
        hint="Leave both keys empty to use the worker's own AWS credentials."
      >
        <input
          id="backups-access-key-id"
          data-testid={ids.accessKeyId}
          aria-describedby={hintId('backups-access-key-id')}
          autoComplete="off"
          value={draft.accessKeyId}
          onChange={(e) => onChange({ accessKeyId: e.target.value })}
          className={control}
        />
      </Field>
      <Field id="backups-secret-key" label="Secret key">
        <input
          id="backups-secret-key"
          data-testid={ids.secretKey}
          type="password"
          autoComplete="new-password"
          placeholder={secretSaved ? 'Saved. Type a new one to replace it' : undefined}
          value={draft.secretKey}
          onChange={(e) => onChange({ secretKey: e.target.value })}
          className={control}
        />
      </Field>
    </div>
  );
}
