# Deployment

- [Introduction](#introduction)
- [What a Hotel Runs](#what-a-hotel-runs)
- [Deploying With Ploi](#deploying-with-ploi)
    - [Settings in the Environment](#settings-in-the-environment)
    - [Migrations on Deploy](#migrations-on-deploy)
    - [Artwork on Deploy](#artwork-on-deploy)
    - [Going Back](#going-back)
- [Restarts](#restarts)
- [Plugins in Production](#plugins-in-production)
- [Checklist](#checklist)

## Introduction

A live hotel is the same server you run locally, published as a release and run by a supervisor
that starts it again when it stops. The repository ships scripts for two ways of doing that:

- **A Linux server of your own**: one command asks what the hotel should be, installs everything on an empty
  Ubuntu or Debian server, web server and database included, and deploys what is new by itself. [Your Own Linux Server](linux-server.md)
  is its guide. Its server, panel and site are updated as one, also from the admin panel.
- **A server managed by [Ploi](https://ploi.io)**, below. Where another guide on this site talks about
  production and nginx, it assumes this one.

Nothing in Turbo depends on either: any host that can run .NET 11 and restart a process will do.

## What a Hotel Runs

| Part | From | Guide |
| --- | --- | --- |
| The server | this repository (`Turbo.Main`) | this page |
| The database | MySQL 8 or MariaDB 10.6+ | [Database](database.md) |
| The admin panel | `turbo-admin`, built with the server, on a site of its own | [Admin Panel](admin-panel.md) |
| The public site | `turbo-web`, likewise | [Public Site](public-site.md) |
| The client's files | the server's web host, served under `/gamedata/` | [Gamedata](gamedata.md) |
| The client | nitro-next, built to static files | [Client Development](https://github.com/nitrodevco/nitro-next/blob/main/docs/development.md) |

## Deploying With Ploi

[`scripts/ploi/README.md`](../scripts/ploi/README.md) is the step-by-step setup. In short:

1. Install `git`, `jq`, `curl` and `xz-utils`, and create a database.
2. Create the site for the domain the client connects to, and install this repository on it.
3. Paste `scripts/ploi/turbo.env.example` into the site's **Environment** tab and fill in the
   database.
4. Make the deploy script `bash scripts/ploi/update.sh`, without a `git pull`.
5. After the first deploy, set the new hotel up, once: run
   `bash /home/ploi/<site>/scripts/ploi/setup.sh`. It fills in what a hotel starts with
   ([A new hotel's rows](database.md#a-new-hotels-rows)) and prints the link you make your account on.
6. Add two daemons as `ploi`: `bash /home/ploi/<site>/scripts/ploi/start.sh`, which is the hotel, and
   `bash /home/ploi/<site>/scripts/ploi/update.sh --listen`, which updates it when the panel asks or by itself.
7. Put the WebSocket behind nginx with a certificate (`nginx-websocket.conf`), so the client
   connects to `wss://`.
8. Make a Ploi site without a repository for the [panel](admin-panel.md#2-the-panel-site) and one for the
   [public site](public-site.md#setting-it-up-in-production-ploi), which serve what was built with the server.

Each deploy that has something new:

1. gets the newest version, and builds the panel and the site, and a new release of the server into `.deploy/releases/`,
   beside what is live;
2. tries the installed plugins on it, and sees whether its migrations delete data. If a plugin would not load any more,
   or data would go, the deploy ends there and says so: `bash scripts/ploi/update.sh --anyway` goes on, and so does
   **Update anyway** in the panel;
3. warns players with the restart countdown, for `Turbo:Updates:CountdownMinutes` (5), and not at all when nobody is
   online. **Call it off** in the panel or `:shutdown cancel` ends the deploy; `--now` skips the countdown;
4. backs up the database into `.deploy/backups/` once the hotel has closed, which keeps the last three, and keeps the
   [artwork](#artwork-on-deploy) as it is then;
5. migrates the database, switches the server, the panel and the site to the new version at once, and waits for the
   daemon to start it;
6. puts the version before, the database and the artwork back if the new one doesn't come up.

A version that is only new to the panel or the site restarts nothing.

Plugins, [content packs](packs.md#on-the-server), asset bundles, camera pictures and the
[client's releases](client-releases.md) live in `.deploy/shared/` and are kept across releases.

The admin panel's [Updates page](admin-panel.md#updating-the-hotel) does all of this too, or has new versions go live by
themselves. [*Updates*](../scripts/ploi/README.md#updates) in the scripts' guide has the settings, and the steps for a
hotel whose panel and site still deploy themselves.

> [!NOTE]
> A deploy you start in Ploi runs for as long as the build, the countdown and the backup take together. One that is cut
> off leaves the hotel as it was. An update started from the panel runs in the daemon, for as long as it needs.

### Settings in the Environment

`lib.sh` maps the `.env` file's short names onto Turbo's settings (`TURBO_DB_MIGRATE`,
`TURBO_WEBAPI_URL`, `TURBO_ADMIN_ENABLED`, ...). Any other setting can be set with the
prefixed form the server reads, `TURBO__` and the full path with `__` for each `:`:

```shell
TURBO__Turbo__Rooms__MaxPlayersLimit=75
TURBO__Logging__LogLevel__Turbo=Debug
```

`serverOptions` (the game's listeners) is read by SuperSocket's own host, which ignores the prefix:
`serverOptions__WebSocketServer__listeners__0__port=9001`.

### Migrations on Deploy

`deploy.sh` runs the new release's `Turbo.Main migrate` while the hotel is closed, right after the backup. MySQL
cannot roll back a schema change, so if a migration fails, the backup is restored and the release before starts again.
Plugins migrate their own tables as they load, which the backup covers too. Leave `TURBO_DB_MIGRATE` on `Auto` if you
run plugins that have tables. [Database](database.md) explains each refusal.

### Artwork on Deploy

A new version may move the hotel's own artwork (`.deploy/shared/assets`) to other folders as it starts, where the version
before it wouldn't find it. So each deploy keeps the folder as it was with the backup, in `.before-updates` inside it, for
as long as the backup. These are hard links: they take next to no room, but artwork you delete or replace frees its room
only three deploys later. On a disk without hard links the deploy says so and goes on, and then the artwork doesn't go
back.

What is on your [asset host](asset-bundles.md#publishing) is not touched by a deploy, nor by going back.

### Going Back

A deploy that fails goes back by itself. To go back from one that went well:

1. Switch automatic updates off, on the panel's **Updates** page or with `sudo turbo auto off`. Otherwise the hotel
   updates again within minutes.
2. Stop the server: `sudo turbo stop`, or stop the daemon in Ploi.
3. As the hotel's user (`sudo -u turbo -H bash` on a server of your own), in the server's folder (`/srv/turbo/server`, or
   `/home/ploi/<site>`), look which release and which backup it is. A backup is named after the release that came after it:

   ```shell
   ls .deploy/releases .deploy/backups
   ```

4. Fill those in, and run:

   ```shell
   bash -ec '
     . scripts/ploi/lib.sh; turbo_load_env; turbo_find_dotnet; turbo_export_app_env
     turbo_run "$PWD/.deploy/releases/<newest release>" restore "$PWD/.deploy/backups/<backup>"
     turbo_put_back_assets "$PWD/.deploy/backups/<backup>"
     turbo_point .deploy/current "$PWD/.deploy/releases/<release before it>"
   '
   ```

5. On a server of your own, the panel and the site go back the same way, each to the build from before:
   `ln -sfn <build> /srv/turbo/www/panel/current`, and `site`.
6. Start the server again.

The backup is from right before that deploy, so **what players did since is lost**, and so is artwork that was synced or
uploaded since. `restore` puts back every table as the backup has it, and deletes the tables that came later.
`turbo_put_back_assets` does the same for the artwork, which a newer version may have put in other folders.

Without the restore, the release before only starts if the newer one brought no migration: a server refuses a database
from a newer version.

## Restarts

Turbo expects its supervisor to start it again whenever it exits. The admin panel's **Restart**
stops the server, which exits with `Turbo:Operations:RestartExitCode` (75); `:shutdown` exits with 0.
Ploi runs daemons under Supervisor with auto-restart, which starts it again either way.

Restarting the daemon in Ploi, or the service with `systemctl`, warns nobody. To restart with the countdown, run
`sudo turbo restart` on a server of your own, or `bash scripts/ploi/restart.sh` on Ploi.

## Plugins in Production

A live hotel loads plugins from `Turbo:Plugin:PluginFolderPath` (`.deploy/shared/plugins/` with
Ploi). A plugin gets there one of three ways:

- copied into the folder, then **Rescan** on the admin panel's Plugins page;
- uploaded as a package on the Plugins page, when `Turbo:Plugin:UploadEnabled` is on;
- linked to a GitHub repository, whose releases the panel offers as updates.

Hot reload on file changes is a Development feature; a live hotel reloads a plugin when staff ask.

> [!WARNING]
> A plugin runs with the server's own access to its database, files and players. Read a plugin,
> or know its author, before you install it.

## Checklist

- An owner, made with the link `scripts/ploi/setup.sh` prints ([The first admin](admin-panel.md#4-the-first-admin)).
- The WebSocket served as `wss://` behind your web server.
- If the sites are behind Cloudflare, nginx told the visitors' real addresses:
  [Behind Cloudflare](cloudflare.md).
- Backups of the database somewhere other than this server. Each deploy makes one, but only keeps the last three, and
  on the same disk.
