import { field } from '../auth/styles';
import type { BackupDraft } from './backupDraft';
import { Field, hintId } from './Field';
import { backupsTestIds as ids } from './testIds';

export function FolderFields({
  draft,
  onChange,
}: {
  draft: BackupDraft;
  onChange: (change: Partial<BackupDraft>) => void;
}) {
  return (
    <Field
      id="backups-folder-path"
      label="Folder on the server"
      hint="The full path, mounted in both the web app and the worker. It must exist. Use a folder on another disk: a backup on this one is lost with it."
    >
      <input
        id="backups-folder-path"
        data-testid={ids.folderPath}
        aria-describedby={hintId('backups-folder-path')}
        autoComplete="off"
        value={draft.folderPath}
        onChange={(e) => onChange({ folderPath: e.target.value })}
        className={`${field} w-full min-w-0`}
      />
    </Field>
  );
}
