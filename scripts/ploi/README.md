# Deploying Turbo with Ploi

These scripts run Turbo on a Ploi-managed Ubuntu server:

| File | Purpose |
| --- | --- |
| `update.sh` | Called by Ploi's deploy script, and with `--listen` a daemon that does what the admin panel's Updates page asks for. Brings the server, the panel and the site to their newest version, as one. |
| `deploy.sh` | The server's part of that, which also works by itself on what is checked out. Publishes a release, checks plugins and the database against it, warns players, backs up and migrates the database, switches releases and restarts the daemon. Goes back if the new one doesn't come up. |
| `restart.sh` | Restarts the daemon with the countdown players are warned by. `--now` skips it. |
| `start.sh` | The Ploi daemon command. Runs the current release with the `.env` settings applied. |
| `setup.sh` | Run by hand, once: fills in what a new hotel starts with and hands out the link its owner makes their account on. |
| `lib.sh` | Shared helpers. Loads `.env` and maps it onto Turbo's configuration keys. |
| `turbo.env.example` | Every setting, with defaults. Paste it into the site's Environment tab. |
| `nginx-websocket.conf` | nginx block that proxies `wss://` to the WebSocket server. |
| `nginx-gamedata.conf` | nginx block that serves `/gamedata/` from Turbo's web host on another site. |
| `nginx-imager.conf` | nginx block that serves `/imager/` from the imager's daemon on another site. |

## Layout on the server

```
/home/ploi/<site>/                 git checkout (update.sh pulls here)
/home/ploi/<site>/.env             settings (Ploi > Site > Environment)
/home/ploi/<site>/.deploy/
    releases/<timestamp>-<sha>/    one publish per deploy (last TURBO_KEEP_RELEASES kept)
    current -> releases/...        what the daemon runs
    backups/                       the database before each deploy (last TURBO_KEEP_BACKUPS kept)
    updates/                       where the scripts and the server leave each other word
    panel/, site/                  the repositories of the panel and the site
    www/panel/current -> ...       the built panel, which nginx serves
    www/site/current -> ...        the built site, likewise
    state/                         which version of each is live, and which one failed
    undo                           how to go back, while a deploy is changing the database
    shared/plugins/                plugin folder, kept across releases
    shared/packs/                  the files of installed content packs (Turbo:Packs:Directory), kept across releases
    shared/assets/                 asset bundles (Turbo:Assets:Directory), kept across releases
    shared/assets/.before-updates/ the same as it was at each backup, as hard links
    shared/camera/                 camera photos, room thumbnails, starter room pictures, kept across releases
    shared/client-releases/        the client's code and the live build of it (Turbo:ClientUpdate:Directory)
    shared/client-releases/imager/ the imagers built with it, which their daemon runs
    turbo.pid                      written by start.sh, used by deploy.sh to restart
```

## One-time setup

1. **Install what the scripts need** (SSH in):

   ```bash
   sudo apt install -y git jq curl xz-utils
   ```

   The first deploy gets the .NET SDK and Node.js 24 for itself, into `~/.dotnet` and `~/.node`, and later ones a newer
   version when the hotel needs it.

2. **Create a database** (Ploi > Server > Databases) with a user for it.

3. **Create the site** with the domain the client will connect to (for example `ws.example.com`). Install this repository on it.

4. **Environment tab.** Paste `scripts/ploi/turbo.env.example` and fill in the `TURBO_DB_*` settings. Turn on the [admin panel](#admin-panel) and the [public site](#public-site) if you want them: those are built with the server.

5. **Deploy script** (Site > Deployment). Replace it with:

   ```bash
   cd {SITE_DIRECTORY}
   bash scripts/ploi/update.sh
   ```

   Leave Ploi's `git pull` out: `update.sh` pulls by itself. Deploy once now. The first deploy builds, migrates and says Turbo is not running yet.

   Then set the new hotel up, once, before the daemon exists. SSH in as `ploi`:

   ```bash
   bash /home/ploi/<site>/scripts/ploi/setup.sh
   ```

   It asks what the hotel starts with (Enter for everything) and prints the link you make your account on, which owns the hotel. Open it once the daemon of the next step runs: [The first admin](../../docs/admin-panel.md#4-the-first-admin).

6. **Daemons** (Server > Daemons), two of them, each with the user `ploi` and `1` process:
   - the hotel: `bash /home/ploi/<site>/scripts/ploi/start.sh`
   - its updates: `bash /home/ploi/<site>/scripts/ploi/update.sh --listen` ([Updates](#updates))

   Ploi runs daemons under Supervisor with auto-restart. `deploy.sh` depends on that: it asks the server to warn players and stop, and Supervisor starts the new release. While a deploy changes the database, `start.sh` waits for it; and when one was cut off half-way, by a power cut for instance, `start.sh` goes back before it starts. The admin panel's **Restart** depends on it too: the server stops itself and exits with `Turbo:Operations:RestartExitCode` (75), and Supervisor starts it again. A shutdown (`:shutdown`) exits with 0, which `autorestart=true` restarts as well. The first daemon's log in Ploi shows Turbo's console output, the second's what an update does.

7. **WebSocket over TLS.** Issue a certificate in the site's SSL tab. Then, in Site > Manage > Edit NGINX configuration, replace the `location / { ... }` block with the one in `nginx-websocket.conf`. The client then connects to `wss://ws.example.com/`, so set the socket URL (`socket.url`) in the Nitro client's `nitro-config.json` to that address.

   Without nginx, set `TURBO_WS_HOST=0.0.0.0`, open `TURBO_WS_PORT` in Ploi's firewall and connect with `ws://<server-ip>:<port>/`. That is plain text. Browsers block it on pages served over `https://`.

## IP and port settings

All of these are set in `.env`. Restart the hotel's daemon after changing them: `bash scripts/ploi/restart.sh` warns players first. A deploy only restarts the hotel when there is a new version.

| Setting | Configuration key | Default |
| --- | --- | --- |
| `TURBO_WS_HOST` / `TURBO_WS_PORT` | `serverOptions:WebSocketServer:listeners:0` | `0.0.0.0:9001` from appsettings, `127.0.0.1:9001` in the example |
| `TURBO_TCP_HOST` / `TURBO_TCP_PORT` | `serverOptions:TcpServer:listeners:0` | `127.0.0.1:30000` |
| `TURBO_TCP_ENABLED` | `Turbo:Networking:TcpEnabled` | `true` by default, `false` in the example (WebSocket only) |
| `TURBO_SILO_ADDRESS`, `TURBO_SILO_PORT`, `TURBO_GATEWAY_PORT` | `Turbo:Orleans` | `127.0.0.1`, `11111`, `30001` |
| `TURBO_DB_*` or `TURBO_DB_CONNECTION_STRING` | `Turbo:Database:ConnectionString` | from appsettings |

Orleans listens on every interface for its silo and gateway ports. Leave them closed in the firewall.

To override any other setting from `.env`, use the environment-variable form Program.cs reads: prefix the key with `TURBO__` and replace `:` with `__`, for example `TURBO__Turbo__Rooms__MaxPlayersLimit=75`. `serverOptions` is the exception. SuperSocket reads it through its own host, which ignores the prefix, so its keys go unprefixed (`serverOptions__WebSocketServer__listeners__0__port=9001`). An `appsettings.Production.json` in the repository root is also published with each release.

The shipped `appsettings.json` logs Turbo's own categories at `Information`; `TURBO__Logging__LogLevel__Turbo=Debug` in `.env` turns on the debug lines while you look into something (a local `appsettings.Development.json` from the bootstrap script has `Debug` already).

## Updates

The server, the panel and the site are one version: the server's repository says which commits of the other two it goes with. `update.sh` brings all three there and puts them live together, or not at all. It runs when you press **Deploy** in Ploi, and the daemon runs it when staff press **Update now** on the panel's [Updates page](../../docs/admin-panel.md#updating-the-hotel). With **Automatic updates** on there, a new version goes live by itself: the daemon looks every five minutes, so nothing has to tell it about a push. Leave **Quick deploy** in Ploi off.

Players are warned with a countdown, the database is backed up, and a version that doesn't come up is taken back ([each deploy's steps](../../docs/deployment.md#deploying-with-ploi)). One that fails isn't tried again by itself until there is something newer.

| Setting in `.env` | What it is | Default |
| --- | --- | --- |
| `TURBO_UPDATE_BRANCH` | The server's branch. `stable` only moves to versions whose checks have all passed; in a repository without it, as a fork may be, it means `main` | the branch that is checked out, `stable` in the example |
| `TURBO_UPDATE_PARTS` | Which of `panel` and `site` to build, such as `"panel"`; empty for neither | those that are on (`TURBO_ADMIN_ENABLED`, `TURBO_WEB_ENABLED`) |
| `TURBO_PANEL_REPO`, `TURBO_SITE_REPO` | A fork of your own, which is followed by its branch instead | where the server's repository gets them |
| `TURBO_PANEL_BRANCH`, `TURBO_SITE_BRANCH` | The branch to follow there | `main` |
| `TURBO_UPDATE_COUNTDOWN_MINUTES` | How long players are warned | `5` |

A change of these counts from the next round. The panel can only ask for the newest version; what that is, is here. But on Ploi the hotel runs as the same user as its updater, so unlike on a server the installer set up, nothing keeps one that was broken into from changing it.

On any other Linux server with a supervisor, the same two commands do the same.

### A hotel from before the updater

If the panel and the site are Ploi sites that deploy themselves, and the server's deploy script has a `git pull`:

1. Deploy the server's site once more as it is. That brings `update.sh`.
2. Install what it needs: `sudo apt install -y git jq curl xz-utils`.
3. Add the daemon `bash /home/ploi/<site>/scripts/ploi/update.sh --listen`. It builds the panel and the site that go with your server, without a restart. Its log says when each is live.
4. In the NGINX configuration of the panel's site, change `root` to `/home/ploi/<site>/.deploy/www/panel/current`, and in the public site's to `/home/ploi/<site>/.deploy/www/site/current`. `<site>` is the server's here.
5. Put `TURBO_UPDATE_BRANCH=stable` in the server's **Environment** tab, unless you follow a branch of your own, and change its deploy script to the one in step 5 above. Take the deploy scripts of the other two sites out, and turn **Quick deploy** off on all three.
6. Give yourself `admin.server.update` on the panel's **Permissions** page, which its **Updates** page needs.

## Admin panel

The admin panel is built with the server ([Updates](#updates)), and a second Ploi site on its own subdomain serves it.
On this site, it needs only `TURBO_ADMIN_ENABLED=true` and
`TURBO_ADMIN_PANEL_URL=https://<panel subdomain>` in the Environment tab.
[`docs/admin-panel.md`](../../docs/admin-panel.md) covers the whole setup, from the panel site to
the first admin's passkey.

## Public site

The public site, where people sign in with Discord and play, is built with the server too, and a third Ploi site on the
hotel's public domain serves it. On this site, it needs `TURBO_WEB_ENABLED=true`,
`TURBO_WEB_SITE_URL`, `TURBO_WEB_CLIENT_URL` and the Discord application's
`TURBO_DISCORD_CLIENT_ID` and `TURBO_DISCORD_CLIENT_SECRET`.
[`docs/public-site.md`](../../docs/public-site.md) covers the whole setup.

## Gamedata

The files the client loads (furnidata, texts, product and figure data) are served under
`/gamedata/` on a site you already have, such as the public site. On this site, it needs
`TURBO_GAMEDATA_ENABLED=true` and `TURBO_GAMEDATA_PUBLIC_URL=https://<that site>/gamedata`; on that site,
the `location /gamedata/` block from `nginx-gamedata.conf`.
[`docs/gamedata.md`](../../docs/gamedata.md#setting-it-up-in-production-ploi) covers the whole
setup.

## The imager

Draws avatars, badges, pets and furniture as pictures. The hotel builds it with its client, and a daemon of its own
runs it ([`docs/client-releases.md`](../../docs/client-releases.md#the-imager)).

1. **Daemon** (Server > Daemons):
   - Command: `node /home/ploi/<site>/scripts/imager/serve.mjs`
   - User: `ploi`
   - Processes: `1`

   It needs Node.js 24, as building the client does. Ploi's daemons have a short `PATH`: give Node.js by its whole path when it isn't
   in `/usr/bin`. A `TURBO_CLIENT_RELEASES_PATH` in this site's `.env` is not read here: add that folder's `imager` to the
   command, as `... serve.mjs /that/folder/imager`.
2. **nginx**: the `location /imager/` block from `nginx-imager.conf`, on the client's site.
3. **Panel**: on the Client page turn the **Imager** on, and give it the address
   `https://<the client's site>/imager`.

Deploys don't touch the daemon: it takes up each new build by itself.

## Behind Cloudflare

If the hotel's sites are proxied by Cloudflare, [`docs/cloudflare.md`](../../docs/cloudflare.md)
covers giving nginx the visitors' real addresses and refusing every connection that doesn't come
from Cloudflare, for each site on the server.

## Migrations

`deploy.sh` runs the new release's own `Turbo.Main migrate` against the configured database, once the hotel is closed and the database backed up. It needs the .NET runtime only, not the `ef` tool. MySQL does not roll back schema changes, so if a migration fails, the backup is restored and the old release starts again; the output names the migration.

It is the same code the server runs when it starts (see [docs/database.md](../../docs/database.md)): one lock per database, a refusal if the database was made by a newer version, and a refusal to drop a table or a column from a database that has data unless `TURBO_DB_ALLOW_DESTRUCTIVE_MIGRATIONS=true`. `deploy.sh` sees that before the hotel closes, names what would be dropped and ends there; `--anyway` goes on.

Because the deploy has migrated already, the server finds nothing to do for its own tables when it starts. `TURBO_DB_MIGRATE=Check` would make the server refuse to start on a database that is behind instead of migrating it, but it also stops a plugin from loading while its own tables are behind, and `migrate` does only the emulator's tables. So leave it on `Auto` (the default) if you run plugins that have tables.

Plugins are not part of `migrate`. Each plugin applies its own migrations when it loads, with the same lock and the same refusals; a plugin that cannot be migrated is not loaded, the server carries on without it, and the log says why.

## Rollback

A deploy that fails goes back by itself, database and artwork included. To go back from one that went well, follow
[Going Back](../../docs/deployment.md#going-back).

Without restoring the backup, only go back to a release whose code works with the current schema. A release from before 2026-12-24 is not one, once a newer one has run: it still has migrations that wrote rows, which the newer release took out of the database's history, so it would apply them again, and one of them (`SeedHabboClubOffers`) names columns that are gone and stops it.
