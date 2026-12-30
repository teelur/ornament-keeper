# Launch and run the site

Everything on the server runs in Docker, backups included. The server needs only
`compose.yml`, `compose.prod.yml` and `.env`. Run these commands on the server, in
the folder with those files, unless a step says otherwise.

## 1. Prepare

- **Server:** Ubuntu or Debian, with 2 GB of memory or more. Building the app and
  converting large photos both need it.
- **Domain:** an A record that points to the server's address. If you add an AAAA
  record, it must point to the server too. Without IPv6 set up in Docker, all IPv6
  visitors would share one sign-in limit, so leave that record out.
- **Backup storage:** a Cloudflare account with R2 turned on. It is free up to
  10 GB, and the server should be at a different company. See
  [Create the backup bucket](#create-the-backup-bucket).
- **Firewall:** allow incoming TCP 22, 80 and 443, and UDP 443. Nothing else.
- **SSH:** sign in with a key, and turn off password sign-in.
- **Docker:** install it from [Docker's own packages](https://docs.docker.com/engine/install/).

### Create the backup bucket

In the Cloudflare dashboard:

1. Open **R2**, and turn it on if you have not. Create a bucket, for example
   `ornament-keeper-backup`. Leave public access off.
2. In the R2 overview, choose **Manage** next to **API Tokens**, then create an
   account API token.
3. Give it **Object Read & Write**, for that one bucket only.
4. Copy the **Access Key ID** and **Secret Access Key** into `AWS_ACCESS_KEY_ID`
   and `AWS_SECRET_ACCESS_KEY` in step 2. The secret is shown only once.

`RESTIC_REPOSITORY` is
`s3:https://ACCOUNT_ID.r2.cloudflarestorage.com/BUCKET_NAME`, with the account ID
from the R2 overview. A bucket in the EU jurisdiction has `.eu` before
`.r2.cloudflarestorage.com`.

The free allowance is for **Standard** storage, so keep that as the bucket's
storage class. R2 charges for what goes over it.

## 2. Start the site

```bash
git clone https://github.com/teelur/ornament-keeper.git && cd ornament-keeper
```

```bash
cp deploy/env.example .env && chmod 600 .env
```

Fill in every value in `.env`. Keep a copy of `RESTIC_PASSWORD` in a password
manager: without it, the backups cannot be opened.

```bash
docker compose up -d
```

To deploy with [Komodo](https://komo.do) instead, make a Stack from this repo
with both `compose.yml` and `compose.prod.yml` as its file paths, and put the
values of `deploy/env.example` in its environment. Komodo writes them to `.env`,
so keep `COMPOSE_FILE` among them for the commands below. Komodo names the Compose
project after the Stack unless `project_name` is set, and the data belongs to the
project: see [Moving from the cron setup](#moving-from-the-cron-setup) if the
site already has data.

Open the domain. The certificate can take a minute the first time. If it does not
arrive, `docker compose logs proxy` says why.

## 3. Check backups

The `backup` service sets up the storage by itself, and backs up every night at
03:30 UTC. Set `BACKUP_TIME` and `TZ` in `.env` to change that. If the server was
down at that time, it backs up when it starts. Make the first backup now:

```bash
docker compose exec backup backup now
```

Admins find **Backups** on the **Users** page. It shows the last good backup, how
much storage is used and why one failed, and has a **Back up now** button, which
the service picks up within a minute. The storage keys are out of the app's reach.

The site stays up during a backup. Each backup is checked for every photo its copy
of the database refers to, and made again if one was replaced or removed while it
was being copied. The first backup takes longest, since it uploads every photo.

Backups are kept for 7 days, 5 weeks and 12 months. Set `BACKUP_PING_URL` to
hear about a missed one. Without it, a failing backup goes unnoticed.
`docker compose logs backup` says more about a failure.

## 4. Rehearse a restore

For a routine check, choose **Test restore** on the **Backups** page. It loads the
latest backup into a temporary database, checks that every photo it refers to is in
the backup, and reads back all the stored data. The site is not changed. The
command line version is `docker compose exec backup backup test`.

The steps below go further, and bring up a whole second copy of the site.

This restores the latest backup into a second copy, next to the real site. Do it
once before launch, and again after a big change. It asks you to type
`rehearsal`.

```bash
docker compose -p rehearsal run --rm restore
```

```bash
APP_PORT=8090 docker compose -p rehearsal up -d app
```

Keep `app` at the end of that command. Without it, the copy also starts its own
backup service, which would save the copy into the real backup storage.

Compare the count with the real site, by running this with and without
`-p rehearsal`:

```bash
docker compose -p rehearsal exec db psql -U ornament_keeper -c 'select count(*), count("PhotoId") as photos from "Ornaments"'
```

Then remove the copy. Check that the command says `rehearsal`, because `-v`
deletes its data:

```bash
docker compose -p rehearsal down -v
```

## 5. Load Mom's note

First create an admin account for yourself. It asks for a password.

```bash
docker compose exec app dotnet OrnamentKeeper.Api.dll create-admin <username>
```

Sign in, open **Security**, and turn on two-step sign-in, which admins need. Keep
the recovery codes somewhere other than your phone. Then open **Users**, and add
an account for her. Ignore the link for now:
you can load her list first, and make a new link when it is ready.

Turn the note into a CSV file with this first line. Only `name` is required, and
other columns can be left out. Put anything unclear in `notes`.

```
name,year,series,number in series,special edition,edition name,item number,notes
Frosty Friends 2026,2026,Frosty Friends,47,,,5QXR8002,
Frosty Friends Repaint,2026,Frosty Friends,47,yes,Repaint,,
```

Save it as `import/list.csv`. Git ignores that folder, which matters because the
repo is public. Check the list, which saves nothing:

```bash
docker compose exec -T app dotnet OrnamentKeeper.Api.dll import-ornaments <username> < import/list.csv
```

Compare the totals with the note, and look for one series spelled two ways. When
it is right, save it. This needs an empty collection, so it cannot load twice.

```bash
docker compose exec -T app dotnet OrnamentKeeper.Api.dll import-ornaments <username> --save < import/list.csv
```

Last, choose **New link** next to her account, and send it to her. She picks her
own password, and lands in her collection.

## Update the site

Back up first:

```bash
docker compose exec backup backup now
```

Then, unless Komodo deploys the site:

```bash
git pull && docker compose pull && docker compose up -d
```

The proxy's settings are inside `compose.prod.yml`, and Docker Compose does not
notice when only they change. After such a change, also run:

```bash
docker compose up -d --force-recreate proxy
```

## Recover from a disaster

On a new server, do steps 1 and 2 with the same `.env`. Then restore, before
creating any account. A site with no accounts does not back up over your history.
Turn off any automatic deploys until you are done.

```bash
docker compose stop app backup
```

```bash
docker compose run --rm restore
```

```bash
docker compose up -d
```

Check that everything is there.

To pick an older backup, list them, then pass the ID:

```bash
docker compose run --rm restore list
```

```bash
docker compose run --rm restore <snapshot>
```

## Moving from the cron setup

Only for a server that ran backups with `deploy/backup.sh`. Follow these steps
instead of [Update the site](#update-the-site), which needs the `backup` service
that the server does not have yet. The backups already made carry over.

1. Wait until a release has published the `ornament-keeper-backup` image. Turn off
   any automatic deploys until then.
2. Back up one last time with the old script, **before** `git pull`, which removes
   it:

   ```bash
   deploy/backup.sh
   ```

3. Remove the two `backup.sh` lines with `crontab -e`.
4. Set `TZ` in `.env`, or nightly backups run on UTC.
5. If you are also moving to Komodo, run `docker compose ls`, and set the Stack's
   `project_name` to the project that runs the site. Under another name, the site
   starts empty. Then deploy the Stack, as in [Start the site](#2-start-the-site).
   Otherwise, run:

   ```bash
   git pull && docker compose pull && docker compose up -d
   ```

6. Check that the new service can reach the backup storage:

   ```bash
   docker compose exec backup backup now
   ```
