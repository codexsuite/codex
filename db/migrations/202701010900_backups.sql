-- Instance backups: the settings an admin saved (at most one row) and the log of runs. Nothing here is ever deleted.

-- s3_secret_key and passphrase are protected with the key ring in CODEX_DATA_PROTECTION_DIR, never stored in the clear.
-- The columns of the provider that isn't chosen are null. The restore guide switches the schedule off with `enabled`.
CREATE TABLE backup_settings (
    id                    smallint PRIMARY KEY DEFAULT 1 CHECK (id = 1),
    enabled               boolean NOT NULL,
    provider              text NOT NULL CHECK (provider IN ('s3', 'folder')),
    s3_region             text,
    s3_endpoint_url       text,
    s3_bucket             text,
    s3_prefix             text,
    s3_force_path_style   boolean,
    s3_access_key_id      text,
    s3_secret_key         text,
    folder_path           text,
    cron                  text NOT NULL,
    keep_count            integer NOT NULL,
    passphrase            text NOT NULL,
    passphrase_generation integer NOT NULL CHECK (passphrase_generation >= 1),
    passphrase_set_at     timestamptz NOT NULL,
    updated_at            timestamptz NOT NULL
);

-- The run log of the ShipLean.Backups package (its docs/run-store.md). state and trigger_kind hold the package's enum
-- names, which the indexes and BackupRunStore's statements depend on. requested_by is a user's id as text, without a
-- foreign key, and null for a scheduled run.
CREATE TABLE backup_run (
    id                    uuid PRIMARY KEY,
    trigger_kind          text NOT NULL,
    state                 text NOT NULL,
    scheduled_for         timestamptz,
    started_at            timestamptz NOT NULL,
    finished_at           timestamptz,
    requested_by          text,
    passphrase_generation integer NOT NULL,
    database_object_key   text,
    database_bytes        bigint,
    files_copied          integer,
    files_bytes           bigint,
    files_missing         integer,
    error                 text,
    pruned_at             timestamptz,
    host                  text NOT NULL,
    destination_id        text
);
CREATE UNIQUE INDEX backup_run_one_running ON backup_run (state) WHERE state = 'Running';
CREATE UNIQUE INDEX backup_run_one_queued ON backup_run (state) WHERE state = 'Queued';
CREATE UNIQUE INDEX backup_run_occurrence ON backup_run (scheduled_for) WHERE scheduled_for IS NOT NULL;
