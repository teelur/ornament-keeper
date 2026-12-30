# Launch and run the site

Everything on the server runs in Docker. Run these commands on the server, in
the folder with the code, unless a step says otherwise.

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

Open the domain. The certificate can take a minute the first time. If it does not
arrive, `docker compose logs proxy` says why.

## 3. Set up backups

Once, to prepare the storage:

```bash
docker compose run --rm backup init
```

Then make the first backup:

```bash
deploy/backup.sh
```

To run it every night, and whenever an admin asks in the app, open the schedule
with `crontab -e` and add these lines, with the real path. The user needs
permission to run Docker.

```
30 3 * * * /path/to/ornament-keeper/deploy/backup.sh > /path/to/ornament-keeper/backup/last-run.log 2>&1
* * * * * /path/to/ornament-keeper/deploy/backup.sh --if-requested >> /path/to/ornament-keeper/backup/requests.log 2>&1
```

Admins find **Backups** on the **Users** page. It shows the last good backup, how
much storage is used and why one failed, and has a **Back up now** button. The
button only leaves a request, which the second line picks up within a minute. The
storage keys stay on the server, out of the app's reach. Restoring is still done
on the server.

The site pauses for a moment during a backup. The first one takes longest, since it
uploads every photo.

Backups are kept for 7 days, 5 weeks and 12 months. Set `BACKUP_PING_URL` to
hear about a missed one. Without it, a failing backup goes unnoticed.

## 4. Rehearse a restore

This restores the latest backup into a second copy, next to the real site. Do it
once before launch, and again after a big change.

```bash
COMPOSE_PROJECT_NAME=rehearsal APP_PORT=8090 deploy/restore.sh
```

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

```bash
deploy/backup.sh && git pull && docker compose pull && docker compose up -d && docker compose restart proxy
```

## Recover from a disaster

On a new server, do steps 1 and 2 with the same `.env`. Then restore, before
anything else. A backup made now would be of the empty site, and become the latest.

```bash
deploy/restore.sh
```

Check that everything is there. Then do step 3 without `init`, so that the new
server makes backups every night too.

To pick an older backup, list them and pass the ID to `deploy/restore.sh`:

```bash
docker compose run --rm backup snapshots
```
