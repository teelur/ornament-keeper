# Ornament Keeper

A website for keeping track of a Hallmark ornament collection.

- [Feature spec](docs/SPEC.md)
- [Build plan](docs/BUILD_PLAN.md)
- [Launch and run the site](docs/LAUNCH.md)

## Run it

Needs Docker.

```bash
cp .env.example .env
docker compose up -d
```

To build the app from this source instead of using the published image:

```bash
docker compose -f compose.yml -f compose.build.yml up --build -d
```

Then open http://localhost:8080. Safari may refuse to sign in without HTTPS, so on a
Mac use Chrome or Firefox here, or the phone testing below.

## Accounts

There is no public sign-up. With the app running, create an admin account for
yourself. It asks for a password with at least 12 characters. A few unrelated
words work well.

```bash
docker compose exec app dotnet OrnamentKeeper.Api.dll create-admin <username>
```

Then sign in and open **Users** to add or remove people. Each person chooses
their own password through a one-time link that you send them, and a forgotten
password works the same way. If you forget your own password, reset it from the command line:

```bash
docker compose exec app dotnet OrnamentKeeper.Api.dll reset-password <username>
```

Five wrong passwords or codes in a row lock an account for 15 minutes. Resetting
the password unlocks it and signs it out everywhere within a minute.
One address also gets 30 tries at signing in every 5 minutes, across all
accounts.

### Two-step sign-in

Anyone can turn it on under **Security**. Signing in then also needs a code from
an authenticator app, or one of the recovery codes shown when it was turned on.
Admins must turn it on before they can use **Users** and **Backups**.

A password link does not skip the code. For someone who lost both their app and
their recovery codes, an admin can turn it off on the **Users** page. If that
was you, use the command line:

```bash
docker compose exec app dotnet OrnamentKeeper.Api.dll turn-off-2fa <username>
```

## Try it on a phone

This opens the app to every device on your Wi-Fi, without HTTPS. Use it only on
a network you trust, with a test account whose password you use nowhere else.

```bash
docker compose -f compose.yml -f compose.phone.yml up -d
```

Find your Mac's address, then open `http://<address>:8081` on the phone:

```bash
ipconfig getifaddr en0
```

When you are done, close it to the network again:

```bash
docker compose up -d
```

## Develop

Needs Docker, the .NET 11 SDK, Node 24, and Yarn (run `corepack enable` once).
Run each of these in its own terminal, starting from the root of the repo:

```bash
docker compose -f compose.yml -f compose.dev.yml up db
```

```bash
dotnet watch --project server/OrnamentKeeper.Api
```

```bash
cd client && yarn install && yarn dev
```

Then open http://localhost:5173. The API expects the password from `.env.example`.

To create an account for development:

```bash
dotnet run --project server/OrnamentKeeper.Api -- create-admin <username>
```

API requests that change something must send an `X-Ornament-Keeper` header with
any value. It stops other websites from making requests as a signed-in user.

## Test

The API tests start their own PostgreSQL, so Docker must be running.

```bash
dotnet test server/OrnamentKeeper.slnx
```

```bash
cd client && yarn test
```

Backup and restore, against a throwaway copy of the site:

```bash
deploy/backup-image/test.sh
```

## Change the database

After changing the data model, add a migration. The app applies it when it starts.

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project server/OrnamentKeeper.Api --output-dir Data/Migrations
```

## Release

Publishing a GitHub release builds the image for `linux/amd64` and `linux/arm64`
and pushes it to Docker Hub as `<username>/ornament-keeper`. Release tag `v1.2.3`
is tagged `1.2.3`, `1.2`, and `1`. A prerelease such as `v1.3.0-rc1` gets only its
full version tag, so it does not move `1.3` or `1`.

The backup service's image is pushed the same way, as
`<username>/ornament-keeper-backup`.

One-time setup in the GitHub repository:

- Settings → Secrets and variables → Actions → Secrets: add `DOCKERHUB_USERNAME`, your Docker Hub username.
- Settings → Secrets and variables → Actions → Secrets: add `DOCKERHUB_TOKEN`, a Docker Hub
  access token with Read & Write scope.
