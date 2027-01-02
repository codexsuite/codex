# Backups and restore

Codex can back up the whole installation on a schedule, to an S3 bucket or to a folder. The first half of this page is about setting that up. The second half brings Codex back on a new server.

## What a backup holds

| In the backup | Not in the backup |
|---|---|
| The database: every book, user and setting | Your compose files and environment variables, the database password among them |
| Every stored file that the database names: images and their renditions, permission letters, exports and proofs | Files in the blob folder that no row names |
| The key folder (`CODEX_DATA_PROTECTION_DIR`), which holds the key that encrypts users' AI keys | Logs and print caches |

Keep your own copy of the compose files and environment somewhere off the server. Keep the passphrase off the server too. Nobody can open a backup without it.

## Who can read a backup

Anyone with the destination and the passphrase can read every book, every file and every saved AI key. That includes any Codex admin, because an admin chooses where backups go and sets the passphrase. The app itself gives admins no access to other people's books ([auth.md](auth.md#the-access-rule)); a backup does.

Treat the destination like the database: private, and open only to people who may read the data. Put it on another disk, and better on another machine or account.

## Before you set it up

**Set the key folder.** `CODEX_DATA_PROTECTION_DIR` must name the same folder on the web app and the worker. Codex encrypts the saved passphrase and S3 secret key with a key kept there. Without the setting, the Backups page is off. `src/docker-compose.yml` sets it. An installation that never saved an AI key may not have it.

**Run a worker.** Backups run in the worker (`CODEX_ROLE=worker`), or in a single process with `CODEX_ROLE=all`. The web app only asks for a run. With no worker, nothing is backed up, and the page says "Waiting for the worker" a few minutes after you press **Back up now**.

**Connect straight to Postgres.** `CODEX_DB_CONNECTION` should not go through PgBouncer or another pooler. PgBouncer refuses the backup lock's connection unless it runs in session mode with `options` in `ignore_startup_parameters`, and behind a transaction pooler the lock doesn't hold. `pg_dump` takes `Host`, `Port`, `Database`, `Username`, `Password` and the SSL and GSS settings from the string. Pool and timeout settings are fine. Most other settings, and several hosts, make the run fail with a message that names the setting.

**Check the file names, on a server that already has data.**

```sh
docker compose -f src/docker-compose.yml exec postgres psql -U postgres -d codex \
  -c "SELECT storage_key FROM asset WHERE storage_key LIKE '%.tmp';"
```

It should find no rows. A row here makes every backup fail with "Copying the files failed (ArgumentException)." New uploads can't create one. To put it right, give the file in the blob folder a name that doesn't end in `.tmp`, rename the `<name>.content-type` file beside it to match, and set the new `storage_key` in that row.

## Set up on the page

Sign in as an admin and choose **Backups** in the menu under your initials (`/settings/backups`).

1. Under **Where backups go**, choose **S3 bucket** or **Folder** and fill in the fields (see below).
2. Press **Test connection**. The test runs in the web app and backups run in the worker, so a pass here doesn't prove that the worker can reach the destination.
3. Under **When**, leave **Back up on a schedule** on. **Schedule (cron, UTC)** is `0 2 * * *` (02:00 UTC) to start with, and runs must be at least an hour apart. **Keep the last** says how many backups to keep, 1 to 365.
4. Under **Passphrase**, type a passphrase of 12 to 256 characters twice. Write it down somewhere safe.
5. Press **Save**, then **Back up now**. The run appears under **Recent backups**. Check that it says **Done**.

Codex sends no message when a backup fails. Look at the page now and then.

The **Files** column counts the files that run uploaded. A file goes up once, so `0 new` is normal. `n missing` means the database names a file that is not in the blob folder. The run still succeeds without it.

If you change the passphrase, every file is uploaded again under the new one. The older copies stay in the destination, and the database backups made before still need the old passphrase. Keep every passphrase you have used. Codex removes nothing from the destination except old database backups.

### S3 bucket

The bucket must exist. For Amazon S3, choose the region. For another S3-compatible server, choose **Another S3 service** and give its **Address**, its **Signing region** (often `us-east-1`) and, for most servers, **Use path-style addresses**. Leave both keys empty to use the worker's own AWS credentials.

The key needs `s3:PutObject`, `s3:GetObject`, `s3:DeleteObject`, `s3:ListBucket` and `s3:AbortMultipartUpload`. This Amazon S3 policy limits it to the prefix `codex/` in the bucket `example-backups`. With no prefix, use `*` in both places where it says `codex/*`.

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": ["s3:PutObject", "s3:GetObject", "s3:DeleteObject", "s3:AbortMultipartUpload"],
      "Resource": "arn:aws:s3:::example-backups/codex/*"
    },
    {
      "Effect": "Allow",
      "Action": "s3:ListBucket",
      "Resource": "arn:aws:s3:::example-backups",
      "Condition": { "StringLike": { "s3:prefix": "codex/*" } }
    }
  ]
}
```

Add a lifecycle rule to the bucket that removes unfinished multipart uploads. A worker that is killed during an upload can't clean up after itself.

### Folder

The folder must be mounted at the same path in the web app and the worker, must exist, and must be writable by the user the images run as (uid 1654). Use a folder inside the share, not the mount point itself. If the share isn't mounted, that folder is missing and the run fails instead of filling the local disk.

With a share mounted at `/mnt/share` on the host:

```sh
sudo mkdir -p /mnt/share/codex-backups
sudo chown 1654:1654 /mnt/share/codex-backups
```

Put the mount in a compose file of your own, here `compose.backups.yml` in the repository root:

```yaml
services:
  codex:
    volumes:
      - /mnt/share:/backups
  worker:
    volumes:
      - /mnt/share:/backups
```

Start Codex with both files, and use both in every later `docker compose` command:

```sh
export COMPOSE_FILE=src/docker-compose.yml:compose.backups.yml
docker compose up -d
```

On the page, the folder is then `/backups/codex-backups`.

## Temporary files and `pg_dump`

Two optional settings on the worker:

| Variable | What it does | Default |
|---|---|---|
| `CODEX_BACKUP_TEMP` | An existing folder for the temporary files of a run and of `restore-blobs`, writable by uid 1654. | The system temp folder (`/tmp` in the container) |
| `CODEX_BACKUP_PG_DUMP` | Path to `pg_dump`. It must be at least as new as the Postgres server. | `pg_dump` on `PATH` (version 18 in the worker image) |

A run needs free space there for two copies of the database dump and key folder (one of them unencrypted, readable by the app's user only), or for one copy of the largest file, whichever is bigger. Twice the size of the database plus the size of the largest file is enough.

## Restore

These steps bring a backup back with the compose project in `src/docker-compose.yml`, on a server with no Codex data. Run everything from the repository root.

### What you need

- The passphrase of the backup you restore.
- Every passphrase that file copies in the destination were made with, including ones newer than that backup's. The folders `g1`, `g2` and so on under `attachments/` show which: `g2` is passphrase 2.
- Read access to the bucket or folder. For an S3 destination, also the AWS CLI, set up with credentials and a region.
- The Codex repository at the version that made the backup, or a newer one.
- Your compose files and environment variables.
- A new, empty place for later backups (step 9).

### 1. Create the containers without starting them

```sh
export COMPOSE_FILE=src/docker-compose.yml
docker compose build
docker compose up --no-start
docker compose up -d --wait postgres
```

Set your environment variables, such as `POSTGRES_PASSWORD`, before this. If you have compose files of your own, add them to `COMPOSE_FILE`.

Do not start `codex` yet. Postgres creates an empty `codex` database on first start, and the web app would fill it with tables that the restore then collides with. If it did start, stop it and the worker, and make the database empty again:

```sh
docker compose stop codex worker
docker compose exec postgres dropdb -U postgres --force codex
docker compose exec postgres createdb -U postgres codex
```

### 2. Download the whole destination

Keep the folders as they are. They tell `restore-blobs` which copy of a file is which.

From S3, with your bucket and prefix. `--endpoint-url` is the address of an S3-compatible server; for Amazon S3, leave it out.

```sh
aws s3 sync s3://example-backups/codex/ backup/ --endpoint-url https://s3.example.com
```

From a folder destination:

```sh
mkdir -p backup
sudo cp -r /mnt/share/codex-backups/. backup/
sudo chown -R "$(id -u):$(id -g)" backup
```

Then let the containers read the downloaded files, which are encrypted:

```sh
chmod -R a+rX backup
```

You should now have `backup/database/` and, if any files were stored, `backup/attachments/`. If `database/` is missing, you are looking at the wrong prefix or folder, or there is no backup.

### 3. Pick the backup

```sh
ls backup/database
```

A name looks like `codex-20270105T020000Z-1a2b3c4d-g1.tar.slbk`. The time is UTC, so the last name is the newest. `g1` means passphrase 1, the number the Backups page showed: use the passphrase that was current then. A backup whose file copy failed is listed too. Its database is good, but some files may be missing from the destination.

### 4. Decrypt it

The commands read the passphrase from the environment variable `CODEX_BACKUP_PASSPHRASE`, or from one line of standard input. Like all restore settings, it is an environment variable only; `appsettings.json` is not read. Set it without typing it into your shell history:

```sh
IFS= read -rs CODEX_BACKUP_PASSPHRASE && export CODEX_BACKUP_PASSPHRASE
```

Decrypt and unpack, with your file name:

```sh
mkdir -p restore
docker compose run --rm --no-deps --user "$(id -u):$(id -g)" -v "$PWD:/work" -e CODEX_BACKUP_PASSPHRASE worker \
  decrypt-backup --in /work/backup/database/codex-20270105T020000Z-1a2b3c4d-g1.tar.slbk --out /work/restore/backup.tar
tar -xf restore/backup.tar -C restore
```

You get `restore/database.dump` and `restore/folders/codex-keys/`. `tar` may warn about an unknown extended header keyword `BACKUP.contentType`; that is expected. The command never overwrites a file. A wrong passphrase and a damaged file give the same error: check the `g` number, or download the file again. Delete a damaged file before you run `aws s3 sync` again, which can skip a damaged file of the same size.

### 5. Restore the database

The compose file's `postgres:18` service has `pg_restore`.

```sh
docker compose exec -T postgres pg_restore -U postgres --no-owner --no-privileges --exit-on-error -d codex < restore/database.dump
```

If it stops half-way, it leaves some tables behind, and a second try collides with them. Empty the database with the `dropdb` and `createdb` commands of step 1, then run it again.

### 6. Switch the schedule off and drop waiting runs

Do this before the app starts. Otherwise the worker makes up a missed backup within seconds, into the old place. It also runs a backup that was waiting in the queue, even with the schedule off.

```sh
docker compose exec postgres psql -U postgres -d codex \
  -c "UPDATE backup_settings SET enabled = false;" \
  -c "UPDATE backup_run SET state = 'Failed', finished_at = now(), error = 'Left behind by a restore.' WHERE state = 'Queued';"
```

### 7. Restore the key folder and the files

Put the key folder back into the `codex-keys` volume, owned by the app's user:

```sh
docker compose run --rm --no-deps --user 0 --entrypoint sh -v "$PWD/restore:/restore:ro" worker \
  -c 'cp -r /restore/folders/codex-keys/. /data/keys/ && chown -R 1654:1654 /data/keys'
```

Then put the files back into the `codex-blobs` volume. Skip this if there is no `backup/attachments/` folder.

```sh
docker compose run --rm --no-deps -v "$PWD/backup:/backup:ro" -e CODEX_BACKUP_PASSPHRASE worker restore-blobs --in /backup
```

It ends with lines such as these:

```
Database backups left alone: 14. decrypt-backup gives a database back.
Restored 120, skipped 0 (already in the store; not checked for being older), failed 0.
```

If the passphrase changed at some point, the folder holds copies made with each one. Set `CODEX_BACKUP_PASSPHRASE` again and run the same command once for each passphrase, in any order. Each run counts the copies of the other passphrases as failed and exits with an error.

A run may also print lines like this one:

```
/backup/attachments/g1/<file>.slbk: not restored, because the newer copy attachments/g2/<file>.slbk failed.
```

That file is not back yet. The command won't put an older copy while it can't open a newer one. Run it with the newer passphrase, here passphrase 2. If that passphrase is lost, move `attachments/g2/` out of `backup/` and run again with the older one. You then get the older copies, and files that only `g2` holds stay missing.

When every passphrase you have has had its run, run the command once more. Files that are back are skipped. You are done when this run prints no `not restored, because the newer copy` line, and the only failures in it name copies made with other passphrases (the `g` folder in the path).

After any other failure, fix what is printed and run the same command again. `--overwrite` replaces files that are already in the volume, newer ones included. Without it, they are skipped.

### 8. Start the web app, then the worker, and check

The web app applies any newer database migrations, so it goes first.

```sh
docker compose up -d --wait codex
docker compose up -d worker
```

Sign in, open a book with a picture, and look at **Backups**: the schedule is off. If you use AI, press **Test** on a connection under Settings, AI. If the page says it can't read the saved passphrase, the key folder did not come back. Run the key folder command of step 7 again, then restart both services:

```sh
docker compose restart codex worker
```

Type the passphrase and the secret key again and save only if the key folder is really gone, that is, `restore/folders/codex-keys/` is not there and you can't get it from the backup. Users' AI keys are then lost too, and each user has to enter theirs again.

The run that made your backup was still going when the database was copied, so **Recent backups** shows it as **Failed**.

### 9. Move backups to a new place

Do this after every restore, also of the newest backup. The old place already holds file copies under the same names, so Codex would not upload yours again, even where they differ.

**Back up now** stays off for a minute or two after the start, until the worker has marked the interrupted run as failed.

1. On the Backups page, set a new, empty prefix, bucket or folder. It must not be inside the old one: deleting the old place would delete the new backups too. After `codex/`, use a prefix such as `second-codex/`, not `codex/new/`, and not `codex-2/` either, which a delete of `codex` without the slash also takes. If the old backups have no prefix, use another bucket. If the S3 key's policy is limited to a prefix, allow the new one first. A new folder must exist and belong to uid 1654 before you save it (see [Folder](#folder)).
2. Switch **Back up on a schedule** on, press **Save**, then **Back up now**.
3. Wait until that run says **Done**. Don't go by the status line at the top, which can be about a backup in the old place. Check the **Files** column for `missing`.
4. Keep the old place until you are sure that you have every book and file back. Then delete it by hand: Codex no longer prunes it, and it still holds deleted files and the backup you restored from.

Last, remove the unencrypted copy of your data and the downloaded files, and forget the passphrase:

```sh
unset CODEX_BACKUP_PASSPHRASE
rm -r restore backup
```

## Known limits

- An S3 server that stops answering can hold a run until the worker restarts.
- A restored server that still points at the old destination can leave files out of its backups without an error (step 9).
- **Test connection** runs in the web app and backups run in the worker.
- An image rendition that is rendered again while a backup runs can be missing from that backup. Codex can render it again from the original.
- A stored file whose name ends in `.tmp` makes every run fail. [Before you set it up](#before-you-set-it-up) says how to find and rename it.
- Don't upgrade Codex while a backup is running. A table that a migration rewrites at that moment can come out empty in the copy.
