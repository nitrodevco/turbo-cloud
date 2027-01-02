# Admin panel

- [Introduction](#introduction)
- [Finding your way](#finding-your-way)
    - [Lists and tables](#lists-and-tables)
- [Setting it up locally](#setting-it-up-locally)
- [Setting it up in production (Ploi)](#setting-it-up-in-production-ploi)
    - [1. The Turbo site](#1-the-turbo-site)
    - [2. The panel site](#2-the-panel-site)
    - [3. Behind Cloudflare](#3-behind-cloudflare)
    - [4. The first admin](#4-the-first-admin)
- [Signing in](#signing-in)
- [Calling the admin API](#calling-the-admin-api)
- [Adding staff](#adding-staff)
- [Lost passkeys](#lost-passkeys)
- [Hotel controls](#hotel-controls)
    - [Restarting the server](#restarting-the-server)
- [Performance](#performance)
- [Client health and Usage](#client-health-and-usage)
- [Rooms](#rooms)
    - [Editing and moderating a room](#editing-and-moderating-a-room)
    - [Importing and exporting rooms](#importing-and-exporting-rooms)
- [Players](#players)
    - [Acting on a player](#acting-on-a-player)
- [Catalog](#catalog)
    - [Catalog pictures](#catalog-pictures)
    - [Page builders](#page-builders)
    - [Creating players](#creating-players)
    - [Login tickets](#login-tickets)
    - [System accounts](#system-accounts)
    - [Discord accounts](#discord-accounts)
- [Command log](#command-log)
- [Reports](#reports)
- [Approvals](#approvals)
- [Word filter](#word-filter)
- [Chat log](#chat-log)
- [Messages](#messages)
- [Currency log](#currency-log)
- [Room visits](#room-visits)
- [Sanctions log](#sanctions-log)
- [Permission editor](#permission-editor)
    - [Viewing as a group](#viewing-as-a-group)
- [Who can make links for whom](#who-can-make-links-for-whom)
- [Permissions](#permissions)
    - [How a route says who may call it](#how-a-route-says-who-may-call-it)
- [Content](#content)
    - [Chat styles](#chat-styles)
- [Media library](#media-library)
- [Hotel view](#hotel-view)
- [Import](#import)
    - [Clothing dropped in by itself](#clothing-dropped-in-by-itself)
- [Packs](#packs)
- [Plugins](#plugins)
- [Server settings](#server-settings)
- [Updating the hotel](#updating-the-hotel)
- [The client](#the-client)
- [Database backups](#database-backups)
- [Commands](#commands)
- [Configuration](#configuration)
- [Live updates](#live-updates)
- [Songs](#songs)
- [Vouchers](#vouchers)
- [Recycler](#recycler)
- [Things to know](#things-to-know)
- [Troubleshooting](#troubleshooting)

## Introduction

The admin panel lets staff run the hotel from a browser. It has a live dashboard, a room finder,
a permission editor, a console for operator commands, and staff passkeys, and works as well on a
phone as on a desktop. Staff sign in with a **passkey only**:
there are no passwords.

It comes in two parts:

| Part | Where | What it is |
| --- | --- | --- |
| Admin API | `Turbo.Admin`, in this repository | An HTTP API inside the Turbo server, beside the Orleans silo: its routes are under `/api/admin` on the hotel's web host (`Turbo:WebApi`), which also serves the public API and the gamedata. It calls grains, the command runner and the session gateway directly. |
| Panel | the `turbo-admin` repository, a submodule at `turbo-admin/` here | A React app (static files) that talks to the API. |

```
browser ──https──▶ admin.example.com (nginx)
                      ├─ /        → turbo-admin's built files
                      └─ /api/admin/* → Turbo's web host (127.0.0.1:8090), the admin API
                                       └─ grains, command runner, database
```

The panel and its API share one address, so the browser makes no cross-origin requests, and
passkeys are bound to the panel's domain.

`turbo-admin/` is a **git submodule**: the panel's own repository
([nitrodevco/turbo-admin](https://github.com/nitrodevco/turbo-admin)), with its own history. This
repository records only which panel commit goes with it.

- Clone both at once with `git clone --recurse-submodules`, or after a plain clone run
  `git submodule update --init`.
- Commit and push panel changes from inside `turbo-admin/`, then commit the new `turbo-admin`
  pointer here, so this repository points at that panel commit. Push the panel first: a pointer to
  a commit that isn't on GitHub can't be fetched. When the server needs nothing for the change, leave the
  pointer: the workflow [`pins.yml`](../.github/workflows/pins.yml) moves it, and the site's, to the newest commit of
  `main` that passed its checks.
- `git pull` here doesn't move the panel. Run `git submodule update` after pulling to check out
  the panel commit this repository points at.

A hotel's deploy gets the panel from its own repository, at the commit this one points at
([Updating the hotel](#updating-the-hotel)).

## Finding your way

The sidebar (from a laptop up) groups the panel's places in sections. Pages alike share one place
and show as tabs along its header:

| Section | Place | Its tabs |
| --- | --- | --- |
|  | **Overview** | Overview, Performance, Client health, Usage |
| Community | **Players** | |
| Community | **Moderation** | Reports, Word filter |
| Community | **Logs** | Chat log, Messages, Room visits, Currency, Sanctions, Command log, Permission log |
| Community | **Rooms** | Rooms, Navigator, Public rooms, Room models, Room polls |
| Community | **Groups** | Groups, Badge parts |
| Economy | **Catalog** | Editor, Images, Audit (furni not sold, furni sold twice), Backups, Discounts, Vouchers, Currencies, Recycler, Songs |
| Economy | **Rewards** | Achievements, Badges, Quests, Daily tasks, Reward tracks, Gift calendars ([campaign-calendar.md](campaign-calendar.md)), Online rewards |
| Appearance | **Hotel view**, **Notices**, **Themes** (all of a theme in one place: [plugin-data.md](plugin-data.md), "In the panel"), **Chat bubbles** | Hotel view: [its own](#hotel-view); Themes: Theme studio, Themes (with the template patches), Images, Texts; Texts: By window, By shown text |
| Gamedata | **Import & packs** | Import (any file for the hotel, or a whole pack: [Import](#import)), Packs ([Packs](#packs)) |
| Gamedata | **Sync & publish**, **Library**, **Texts & variables** | Sync & publish: From Habbo, Publish (with the sources), Gamedata, Checks (with the broken assets), History: see [asset-bundles.md](asset-bundles.md); Library: Furniture, Clothing, Effects, Pets, Hand items, Badges, Media |
| Staff | **Access** | Groups, Players, Who has a node, Nodes, Staff passkeys |
| Staff | **Approvals** | |
| Server | **Settings**, **Client**, **Updates**, **Database**, **Plugins**, **Console** | Plugins: Plugins, Schedule, AI |

You only see the places and tabs you may open. The hotel's state (open, maintenance, shutting
down) and who is online sit at the top of the sidebar; click it for the hotel controls.

The sidebar, the tabs, the search and the shortcuts all come from one list,
`turbo-admin/src/layout/nav.tsx`. A new page is added to it, in exactly one place, and its header
takes the place's name and tabs from `usePlace()`, which leaves out the tabs the viewer may not
open (`tests/nav.test.mjs` checks the list). A page whose parts all need the same permission may
keep tabs of its own (Library, Sync & publish). The address a place's tabs share (`/rewards`,
`/logs`) opens the first of them you may open.

When a place or a tab of the panel moves or is removed, its old address gets no redirect: the
route is simply taken out of the panel (`src/App.tsx`), and the sidebar and the command palette
lead to where it is now. A tab's address that no longer exists opens its page's first tab; any
other falls to the overview. Do not add a `Navigate` route for a link that moved.

**Sync & publish** is everything between Habbo and players, in two steps shown over every one of
its tabs. Taking something in from Habbo (or uploading a bundle or a picture) puts it on this
server only; players' clients load bundles and pictures from a publish target, so they get it once
it is **published**. Each step says what waits, and with one target **Publish** starts from there.
While a target lacks files, their number (the most any target lacks) shows by Sync & publish in the
menu, in amber, on every page.

On a phone or a tablet a bar along the bottom holds the most used places and **More**, a sheet
with the search, the hotel's state (tap it for the hotel controls), every place as a tile, and
your account, the theme and signing out. Questions before something can't be undone open as a
sheet from the bottom too. Pull a sheet down, or tap above it, to close it; More and the hotel
controls also keep their ✕ at the top however far down you scroll them.

`Ctrl K` (or `/`) searches everything, and `g` then a letter goes to a page; `?` lists the keys.

### Lists and tables

Every list that comes a page at a time shows its pages the same way, at the right of the bar over
it: which rows these are of how many (`1–50 of 1,234`) and the first, previous, next and last page
buttons; on a phone, the page's number of how many between previous and next. A list of one page
shows only its count.

A column whose header shows a faint pair of arrows sorts the list: click it to sort by it, and
again to turn it round. The column the list is sorted by is in the accent colour with an arrow its
way (up ascending, down descending), the server's own order included when you have picked none.
Times and counts sort newest or largest first on the first click, words A to Z. On a phone, where
the headers are hidden, a **Sorted by** bar over the rows does the same. A list the server pages
is sorted by the server, and the order is in the address with its page, so it is kept when you
share or reload it; a list the panel has whole is sorted in the browser.

Not every column sorts. The logs that grow with everything players do (the chat log, messages,
the currency log, room visits) sort only by what their database indexes keep in order, mostly
when, as anything else would sort the whole log for each page. Lists in an order of their own
(reward tracks and notices, which you arrange; a report's chat; the login and usage funnels) and
the tables you edit in place keep that order.

## Setting it up locally

1. **Turn on the API.** In `appsettings.Development.json`:

   ```json
   "Turbo": {
       "Admin": {
           "Enabled": true
       }
   }
   ```

   Turbo's web host listens on `http://127.0.0.1:8090` (`Turbo:WebApi:Url`) and serves the admin
   API under `/api/admin`. `PanelUrl` defaults to `http://localhost:5173`,
   where the panel's dev server runs.

2. **Give yourself access.** `Turbo.Main setup` printed the link the hotel's owner makes their account on
   ([Set up the hotel](installation.md#3-set-up-the-hotel)). Lost it, or your passkey? Get another:

   ```bash
   dotnet run --project Turbo.Main -- setup --data none --owner
   ```

   Then start Turbo. An admin who is not the owner gets a link from its console instead:

   ```
   perm user <name> set admin.panel
   adminsetup <name>
   ```

3. **Start the panel.** In `turbo-admin`:

   ```bash
   yarn install
   yarn dev
   ```

   The dev server proxies `/api` to `127.0.0.1:8090`; the deployed site passes on `/api/admin`
   only.

4. **Open the link.** It points at `http://localhost:5173/setup#token=...`. The owner's asks for the name to
   play under; an admin's has theirs already. Create your passkey; you are signed in. Passkeys work on
   `localhost` without HTTPS.

## Setting it up in production (Ploi)

The panel has a Ploi site of its own on a subdomain, for example `admin.example.com`, next to the
Turbo site that runs the server (see [`scripts/ploi/README.md`](../scripts/ploi/README.md)). That one builds the panel
too, so the two are always of the same version.

### 1. The Turbo site

In the Turbo site's **Environment** tab, add:

```
TURBO_ADMIN_ENABLED=true
TURBO_ADMIN_PANEL_URL=https://admin.example.com
```

Then deploy, and restart the hotel if it was running: `bash scripts/ploi/restart.sh`. The deploy builds the panel into
`.deploy/www/panel`, and Turbo serves the API under `/api/admin` on its web host, `127.0.0.1:8090`.

- `TURBO_ADMIN_PANEL_URL` must be the panel's exact address. Passkeys are bound to its domain,
  setup links point to it, and the API accepts browser requests only from it.
- Leave the web host on loopback (`TURBO_WEBAPI_URL`, default `http://127.0.0.1:8090`), and
  don't open port 8090 in the firewall. The same host serves the public API and the gamedata,
  so which domain reaches what is decided by nginx: only the panel's site passes `/api/admin/`
  on, and the public site passes `/api/public/` and `/api/plugins/` and never all of `/api/`.

### 2. The panel site

1. **Create the site** in Ploi for `admin.example.com`, with the same system user as the Turbo site. Don't install a
   repository on it.
2. **Issue a certificate** in the site's SSL tab. Passkeys require HTTPS.
3. **nginx** (Site > Manage > Edit NGINX configuration): keep Ploi's server block, SSL lines and
   includes. Replace its `root` line and `location /` block with the contents of
   `turbo-admin/scripts/ploi/nginx.conf`, and set:
   - `root` to where the Turbo site builds the panel, for example
     `/home/ploi/ws.example.com/.deploy/www/panel/current`;
   - the `/api/admin/` `proxy_pass` to Turbo's web host. Use `http://127.0.0.1:8090` when Turbo
     runs on the same server; otherwise use its private address, and set `TURBO_WEBAPI_URL` to
     listen there.
   - and leave its `client_max_body_size` and `proxy_request_buffering off` as they are. Turbo caps each
     request itself; a lower nginx limit refuses uploads and large saves first (a catalog picture,
     a hotel view pulled from Habbo), and the panel says "That is too large to send" or, before
     it knew, "The server answered 413.".

   **Delete Ploi's own `location / { ... }` block**, and its `location ~ \.php$` block if there is
   one. The site must have exactly one `location /`, the one from `nginx.conf`, which sends
   every path that isn't a file (`/login`, `/rooms/12`) to the panel. With Ploi's block left in,
   either nginx refuses the config for a duplicate `location /` and keeps running the old one, or
   Ploi's `try_files ... /index.php` or `=404` wins. Either way, opening `/login` directly gives a
   404.

   After saving, check on the server that the config took:

   ```bash
   sudo nginx -t        # must report ok; if not, nginx is still running the old config
   ```

A panel on another server than Turbo can't be built by it. Install the `turbo-admin` repository on its site there, with
`git pull origin {BRANCH}` and `bash scripts/ploi/deploy.sh` as the deploy script and `root` at the site's `dist` folder.
Set `TURBO_UPDATE_PARTS` on the Turbo site to what it still builds ([Updates](../scripts/ploi/README.md#updates)), and
deploy the server first when something needs both.

### 3. Behind Cloudflare

If the panel's DNS record is proxied (orange cloud), follow [cloudflare.md](cloudflare.md). It
covers:

- **the visitor's real address.** Without it, nginx sees Cloudflare's address, and every staff
  member shares one sign-in rate limit;
- **refusing anyone who isn't Cloudflare.** The panel then can't be reached at the server's own
  address, around Cloudflare;
- **SSL/TLS mode Full (strict),** and keeping Cloudflare from caching the panel's pages.

Those settings go in `/etc/nginx/ploi/admin.example.com/server/cloudflare.conf` and
`/etc/nginx/conf.d/cloudflare.conf`, not in the site's NGINX configuration in Ploi, so leave the
real-IP lines in `nginx.conf` commented out.

### 4. The first admin

Whoever opens the owner's link makes the account that owns the hotel: the `admin` group, and
`permissions.superuser`, so you can make other admins ([Permission editor](#permission-editor)). SSH in as
the `ploi` user:

```bash
bash /home/ploi/<site>/scripts/ploi/setup.sh --data none
```

It prints the link as long as nobody owns the hotel (with `--owner`, also when somebody does):

```
Make your account, which owns the hotel, with this link (it works once, until 2026-10-08 12:00 UTC):
  https://admin.example.com/setup#token=…
```

Open it on the device you sign in with, once Turbo and the panel run. Choose the name you play under and
create your passkey. If your players sign in with Discord, fill in your Discord user ID there too: the
[public site](public-site.md)'s Discord sign-in is then you, with nothing to sign up for. Whoever has that
Discord account signs in as you, so take the ID from Discord with **Copy User ID**. The page ends with a
button into the panel and, when `Turbo:Admin:ClientLoginUrl` has the client's address, one into the hotel.

- **Signed up on the site already?** Type that player's name and say it is you: they become the owner, and
  keep their Discord account.
- **Nobody becomes the owner by signing up**, first or not.

To rescue an admin who has lost their passkey, or to add one who is not an owner, the setup link can also
be made while Turbo runs. Either:

- **In the hotel**, if your account already holds `admin.panel`: type `:adminsetup` and click the
  link in the pop-up it opens.
- **At the server console.** A Ploi daemon has no terminal, but Supervisor can attach one. SSH in
  as a user with sudo, then:

  ```bash
  sudo supervisorctl status                 # find the Turbo daemon's program name
  sudo supervisorctl fg <program name>      # attach to its console
  ```

  Type:

  ```
  perm user <name> set admin.panel
  adminsetup <name>
  ```

  Copy the link from the output. Press Ctrl+C to detach; Turbo keeps running.

Open the link on the device you want to sign in with, and create your passkey.

## Signing in

Open the panel and press **Sign in with passkey**. Your device lists the panel passkeys it holds;
pick yours and confirm with your fingerprint, face or PIN. There is no name or password to enter.

A session lasts 12 hours. Signing out or losing `admin.panel` ends it; a server restart does not
(sessions are kept in `admin_sessions`).

## Calling the admin API

Every route but sign-in takes the session a passkey sign-in gives: `POST /api/admin/auth/passkey`
answers `{ sessionToken, expiresAtUtc, player }`, and each call sends
`Authorization: Bearer <sessionToken>`. A call without it, or with an expired one, is a 401. The
session is the staff member's, so a call may do what they hold and no more, and it ends as a
panel session does (12 hours, signing out, losing `admin.panel`).

A passkey needs a browser, so a script borrows the panel's session: sign in to the panel, then
take the token from the browser's local storage (`turbo-admin-session`, its `state.session.token`)
and send it:

```bash
curl -H "Authorization: Bearer $TOKEN" http://127.0.0.1:8090/api/admin/plugins/schedule
curl -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json"   -d '{"path":"RareValues:RepriceRate","value":"0.5"}' http://127.0.0.1:8090/api/admin/settings
```

A browser lets only a page at `PanelUrl` call it (CORS); curl and other scripts are not asked.

On a hotel of your own for plugin work with nobody admin yet, run `Turbo.Main setup --data none`: its link
puts you in the `admin` group and makes your passkey ([The first admin](#4-the-first-admin)).

## Adding staff

1. Give them access: `perm user <name> set admin.panel` at the server console, or
   `:perm user <name> set admin.panel` in the hotel or the panel's **Console** (yours to give when
   you hold the node and outrank them; a superuser always).
2. Make their setup link: under **Access**, on the **Staff passkeys** tab, enter their name. In the hotel, an admin
   can use `:adminsetup <name>` instead.
3. Send them the link privately. It works **once**, for **24 hours**. Whoever opens it first
   creates the passkey that signs in as them.

Staff should add a **second passkey** (a phone, or a second device) on the **Account** page. Adding
one asks them to confirm with a passkey they already have. With two, losing one device doesn't
lock them out.

## Lost passkeys

There is no "forgot password". When someone loses their only passkey:

1. An admin with `admin.passkeys.reset` makes them a new link on **Access → Staff passkeys**. The page
   says it's a **reset**.
2. They open it and create a new passkey. **All their old passkeys are removed**, so a lost or
   stolen device can no longer sign in.

If the person has a passkey left, they don't need a reset: they sign in with the one they have
and remove the lost one on the Account page.

## Hotel controls

The **hotel controls** act on the whole hotel. They open from the hotel's state at the top of
the sidebar, or the pill in a phone's header, on any page; the dashboard also shows them beside
the busiest rooms. Each is a tile that says how it stands (maintenance starting at 12:30, the
welcome message off); pick one and its form opens under the tiles. While a countdown runs, its
control opens first. A control only appears if you hold the node behind it:

| Control | Node | What it does |
| --- | --- | --- |
| Hotel alert | `command.hotelalert` | A pop-up for everyone online. |
| Maintenance | `command.maintenance` | Counts down (now, 5, 10 or 30 minutes), then sends home everyone without the bypass and keeps them out. **End maintenance** appears while it is scheduled or on. |
| Shutdown | `command.shutdown` | Counts down, sends everyone home and stops the server. It does not start again by itself. **Call it off** appears while one is scheduled. |
| Restart | `admin.server.restart` | Counts down (now, 1, 5 or 10 minutes) as a shutdown does, sends everyone home, saves and ends the process with the restart exit code for its host to start it again. **Call it off** appears while one is scheduled. Also on the Settings page while settings wait on a restart. |
| Welcome message | `admin.welcome.manage` | The message every player is shown when they log in, as the message of the day. Saving it empty turns it off. |

Like the player and room actions, each of the first three is the hotel's own command
(`hotelalert`, `maintenance`, `shutdown`) run as you, so the same permissions, confirmations and
command log apply. If the command asks to be confirmed, the card shows a **Confirm** button. The
reason you type is shown to players and is flattened to one line.

### Restarting the server

**Restart** is not a command: the panel calls `POST /api/admin/server/restart` (`{ "minutes": 5,
"message": "..." }`; `DELETE` calls it off, `GET` says whether one is under way and whether you
may). Players are warned as for a shutdown (the closing notice at each reminder, the reason as a
broadcast), then sent home with `hotel.restarting` (a hotel text; "The hotel is restarting.
Please come back in a minute." by default). The host stops, so the grains write what they hold,
and the process exits with `Turbo:Operations:RestartExitCode` (75 by default) instead of the 0 a
shutdown ends with. Every request, refused ones included, is in the command log as `restart
<minutes> [reason]` or `restart cancel` from the `panel`, whoever makes it.

**The host has to start it again.** Ploi's daemon (Supervisor, `autorestart=true`) restarts the
process whatever it exits with, so a restart comes back within seconds and so does a shutdown.
To keep a shutdown down, set the program's `autorestart=unexpected` and `exitcodes=0`; systemd
does the same with `Restart=on-failure` (or `RestartForceExitStatus=75`). A crash exits with 1, so
both start a crashed server again. What restarts the server from outside (`sudo turbo restart`, a deploy)
asks it to count down first too, with `Turbo:Updates:CountdownMinutes`; **Call it off** works for those as well
([Updating the hotel](#updating-the-hotel)). Run without a
supervisor (`dotnet Turbo.Main.dll` in a terminal), a restart stops the server like a shutdown
and nothing brings it back. A restart does not overrule a shutdown that is counting down or under
way; a shutdown replaces a restart.

**A countdown notice** can be shown too, on top of Habbo's own closing alerts (which are never
changed): the client's countdown notice under the purse, counting down to the end. It is off until
the hotel turns it on, for each kind on its own, on the Settings page under
`Turbo:Operations:RestartNotice`, `ShutdownNotice` and `MaintenanceNotice` (all apply at once):
`Enabled`, `PostAtMinutes` (when it goes up, the largest first, and again at each smaller one for
a player who closed it; empty, as the countdown starts), `DefaultLink` (a web address, opened in
the browser, or a client link such as `habbopages/...`), `Dismissible`, `Image` and `Color`. A
restart from the panel may name a link of its own (`"link"` in the request); `:shutdown` and
`:maintenance` use the default. Its text is the hotel text `hotel.countdown_notice.restart`
(`.shutdown`, `.maintenance`), where `{minutes}`, `{time}` (the end, `HH:mm` UTC) and `{reason}`
are filled in as it goes up; without one it reads "Hotel restart in", "Hotel closing in" or
"Maintenance break in". Calling the countdown off takes the notice down, and so does its end. Only
clients that speak `notices.live` (`docs/client-capabilities.md`) are sent it.

The welcome message is kept in the `hotel_settings` table (the `AddHotelSettings` migration) and
read from memory at each login, so a change applies from the next login on; players already
online are not shown it. It keeps its line breaks, and can be up to 4000 characters.

## Performance

Everyone who can sign in gets a **Performance** tab under **Overview**: how this server has been running over the
last hour, six hours or day. It has charts (each with a table view) of:

| Chart | What it is |
| --- | --- |
| CPU | The process's share of every core. |
| Memory | What the process holds, and the .NET heap within it. |
| Players online, Rooms loaded | Open sessions, and rooms running. |
| Room entry time | Median and p95 of entering a room, from asking to being in it, on the server. |
| Room updates reaching players | p95 of a room's update reaching a player's session. |
| Thread pool queue | Work waiting for a thread. A queue that stays up means the server is behind. |
| Garbage collection pauses | Share of the time the process was paused to collect garbage. |

Below them, **Room operations** lists every timed operation (each entry and loading step, chat
commands, update delivery) with how often it ran and its median, p95 and longest time.

The figures are taken inside the server every `PerformanceSampleSeconds` and kept in memory for
`PerformanceHistoryHours`. Nothing is written to the database, and a restart starts them again.
The timings are the hotel's own room and command measurements, which normally only run when
OpenTelemetry export is on; the page listens to them in the process, so they run whenever the
admin API is on. A day at 10 seconds is 8,640 samples, which the server merges into at most
`PerformanceMaxPoints` points per chart. With more than one silo, the page shows the silo that
serves the admin API.

## Client health and Usage

Staff with `admin.telemetry.view` get two more tabs under **Overview**. Both read what the
players' clients report about themselves with Habbo's own messages, and nothing else:

| Message | What the client sends | When |
| --- | --- | --- |
| `PerformanceLog` | seconds since it started, user agent, memory, garbage collections, the average time between frames, slow frames | every `performancetest.interval` seconds, at most `performancetest.reportlimit` times |
| `LatencyPingReport` | the average ping, the average without spikes, the pings counted | after each latency test |
| `LagWarningReport` | how many of its own chat lines came back late | when chat lag was noticed |
| `EventLog` | category, type, action, an extra string and number | at the points Habbo's client logs them; `ClientPerformance` / `fps` carries the frame rate in a room |

The server also times the login steps it sees itself, named as Habbo names them
(`client.init.socket.ok`, `client.init.handshake.start`, `client.init.handshake.ok`,
`client.init.auth.ok`, `client.init.room.enter`), from the socket opening, and a refused ticket
(unknown, banned, or the hotel closed to the player) as `client.init.auth.fail`. Habbo's client
tells its own steps only to its web page, so the funnel is the server's.

Habbo's own external variables never send a performance report or a room's frame rate
(`performancetest.interval` and `tracking.framerate.reportInterval.seconds` are `2147483647`), so
the frame rate and memory charts stay empty, and say so, until the hotel sets them: for example
`performancetest.interval=300` with `performancetest.reportlimit=10` (a report every five minutes for
the first fifty), and `tracking.framerate.reportInterval.seconds=300` with
`tracking.framerate.maximumEvents=5` (the client's defaults). Latency (`latencytest.interval=20000`)
and chat lag (`lagWarningLog.enabled=1`) are on in Habbo's own. Each empty chart or table on the pages names the variable
it waits for. `admin.telemetry.view` reaches the `admin` group through its `*`, as every `admin.*`
view node does; give it to anyone else under Access.

- **Client health**: frame rate, memory and latency (median and p95) per day; a table per browser,
  system and kind of device (read from the user agent); the rooms with the most chat lag, with
  their frame rate and latency; and the login funnel: how many logins reached each step and how
  long it took. Filter by dates, browser, system, device or room; a room or a player opens their own
  reports.
- **Usage**: events per day, the most logged events and their categories, and a simple funnel: how
  many players logged each of up to six chosen events and every one before it.

Reports are queued and written in batches, so a client report never waits on the database: one over
the player's limit per minute (`MaxReportsPerPlayerPerMinute`, `MaxEventsPerPlayerPerMinute`) or
past a full queue (`QueueCapacity`) is dropped. Raw rows are kept `RawRetentionDays` (30); every
hour each finished day (UTC) is rolled up into `client_telemetry_daily`, kept `RollupRetentionDays`
(365), before its raw rows can expire. No address is stored; the player id is kept on raw rows only,
for the drill-down. The old `performance_logs` table, which nothing writes and which has an address
column, is left in place: dropping it needs `AllowDestructiveMigrations` for one start. A range of several days weights each day's percentiles by its reports.
Everything is under `Turbo:ClientTelemetry`; `Enabled` turns it off without a restart.

## Rooms

Staff with `admin.rooms.view` get a **Rooms** page for finding and inspecting rooms. Staff who
hold the room permissions below can also edit and moderate them there.

- **Search** every room, **invisible ones included**, by part of its name, by the start of its
  owner's name, or by id. The search ignores case. Results come 25 to a page, most recently
  active first, with each room's access mode and its live population if it's loaded.
- **The room page** shows:
  - its settings: door mode, whether it has a password (never the password itself), maximum
    players, trading, pets, walk-through, who can mute, kick and ban, chat flood protection,
    category, tags, staff pick, model, and when it was created and last active;
  - **who is in it right now**, updated live as people come and go;
  - who holds rights, and active bans with their end dates.
- The dashboard's busiest rooms link to their room pages.

Looking at a room never loads it. Settings, rights and bans are read from the database, and
who's inside comes from the room directory, which tracks every loaded room. A room that isn't
loaded has nobody in it.

### Editing and moderating a room

The panel asks for the permissions the hotel asks for, so staff can do from the browser exactly
what they could do standing in the room, and the room applies its own rules (who outranks whom,
group rooms' rights, the settings' limits). Buttons only appear for what you may do.

| Action | Needs | Room must be loaded |
| --- | --- | --- |
| **Settings** (a tab on the room page): name, description, category, tags, door and password, maximum players, trading, pets, walk-through, walls, who can mute, kick and ban, chat flood protection, idle players | Owning the room, or `room.control.any` | No |
| A Public tab category as the room's category (in Settings) | Settings' permission, and `admin.content.view`, `content.manage` and `navigator.public.manage` | No |
| Remove one player's rights, or everyone's | Owning the room, or `room.control.any` | No |
| Kick, mute (up to an hour) or ban (an hour, a day or for good) a player; lift a ban | Owning the room, or `room.moderate.any` (staff with it act on anyone who lacks it) | Kick and mute: yes. Ban and lift: no |
| Staff pick (in Settings, under the category) | Settings' permission, and `navigator.staff_pick` | No |
| Mute the whole room; lift it | `command.roommute` to mute, `command.roomunmute` to lift it (either shows the switch) | Yes |
| Kick everyone (its owner and room moderators stay) | `command.roomkickall` | Yes |
| Unload (sends everyone out) | `command.unloadroom` | Yes |
| Room alert (a pop-up for everyone inside, up to 500 characters) | `command.roomalert` | Yes |
| **Give to another player** (by name, in the danger zone) | `admin.rooms.transfer` | No |
| Take a furniture item back to its owner's inventory (the **Furniture** tab) | Owning the room, or `room.furni.pickup_any` | No (the room loads its furniture to do it) |

The settings are saved through the room itself, the same way the owner's settings dialog saves
them: values are kept within the hotel's limits, the navigator is updated, and everyone inside
sees the change at once. Staff may put a room in any category, staff-only ones included. A
password door keeps its password when you leave the password box empty; the panel never shows it.

The category list (`GET /api/admin/rooms/categories`) comes grouped by the navigator tab each
category is on, the tab named as the hotel's texts name it (`navigator.toplevelview.hotel_view`,
"All Rooms", for the room categories; `navigator.toplevelview.official_view`, "Public", for the
Public tab's). The Public tab's are listed only to staff who may change that tab, and the staff
picks block is not among them: the **Staff pick** switch puts a room there. Picking a Public tab
category lists the room in it, first, and takes it out of its room category; picking a room
category takes it off the Public tab again. A room in several Public tab categories shows the
first in the tab's order, and only that listing moves. The save sends `publicCategoryId` (0 for
none) and `staffPick`; one that would change either without its permission is refused, and
nothing of it is saved. The staff pick and the listing are set once the room has taken the rest.

Actions on the people inside a room need it loaded, and the panel refuses them for a room that
isn't. Editing the settings, rights or bans of an unloaded room loads it lightly (its details,
rights and bans, not its furniture), as visiting its settings in the hotel would.

Every action is written to Turbo's log as `Admin panel: <name> ...`, with who did it.

**Giving a room to another player** goes through the room, loaded or not, as a plugin's does
(`IRoomOwnershipService`): the room row, the new owner's rights row (an owner needs none) and a
loaded room change together. Everyone inside sees the new owner's name at once, the new owner
standing in it is told they own it and the former owner that they control nothing there (Habbo's
client only ever sets its owner flag, `RoomPermissionsHandler.onYouAreOwner`, so their owner
menus stay until they enter again; the room refuses what those menus ask). The navigator's
listings move with it. Other players' rights are kept. Two settings decide the rest:
`Turbo:Rooms:TransferGivesFormerOwnerRights` (off: the former owner keeps nothing there) and
`Turbo:Rooms:TransferGroupHomeRooms` (off: a group's home room keeps its owner, and the panel says
so; on: it stays the group's home room, whose rights are the group's). Furni, pets and bots in the
room keep their owners. Every request, given or not, is in the [command log](#command-log) as
`room owner <room id> <player id>`.

A room's **Furniture** tab lists every item standing in it (`GET /api/admin/rooms/<id>/furniture`, read
from the database, so looking never loads the room): found by classname, name, owner or id, each
opened to its owner, definition (linked to the library), server logic, position and data. Taking
one out goes through the room grain (`StaffPickupItemAsync`) as a moderator picking it up in the
room would: those inside see it go and it reaches its owner's inventory, the staff member named
as the movement's actor.

A room's **Visitors** tab links to every visit in the [Room visits](#room-visits) log. Deleting
rooms isn't in the panel yet.

### Importing and exporting rooms

A room moves between hotels in a [content pack](packs.md#rooms), whose `content/rooms/` folder holds
the room as a JSON file. One hotel makes the pack and another installs it on its [Import](#import) page.

**Export.** Staff with `admin.rooms.export` and `admin.content.view` get an **Export** button on a
room's page. It opens **Make a pack** with the room ticked, to add other rooms or other content
before the zip is downloaded. The hotel's own furni and clothing in the room go into the pack too, so
a room that has any needs their node as well ([Who may install what](packs.md#who-may-install-what)). The room's file has the whole room in it: plan, look
and settings, every furni with its state and wired, bots and pets. It is read from the database once
the room's waiting writes are made, so an empty room is not loaded for it; in a room somebody is in, a
change of the last seconds may be missing. Each pack made is in the [command log](#command-log) as
`make <key> <version>`.

The wired comes along whoever may read it in the room, so the node is worth as much as reading any
room's wired. These are never in the file:

- the room's password, the owner's name when the room hides it, and the rights, bans and word filter;
- what reward boxes give, Web API add-on keys, what is in chests and presents, highscore entries,
  and what variables hold for players. The furni themselves are in it;
- the playlist of a video display, and furni this hotel has no definition of. The file says so.

**Import.** Staff with `admin.rooms.view` and `admin.rooms.import` drop such a file on the
[Import](#import) page, and it is built here as a new room. The furni, bots and pets in it are made
out of nothing, so the node is worth as much as giving furni out.

1. Get a file: stand in a room on Habbo and run the QX script **Room Copy**, or take one out of the
   `content/rooms/` folder of a pack a Turbo hotel exported. The script saves `habbo-room-<id>-<name>-<time>.json` in
   `Documents/QX Scripter/Rooms`. Each wired box's settings are asked for in turn, about a third of
   a second each. What Habbo tells depends on who you are in the room: anyone gets the plan, the
   look, the furni, the labels they see, post-its, bots and pets; someone with wired rights the
   boxes' settings, contracts and variable values too; the owner also the settings page, the
   moodlight presets and their own bots' chat lines. Without the right to read wired the script
   stops at the first box Habbo does not open, and every box still comes along where it stands,
   unset. The file says what it could not read, and its card shows it.
2. Drop it on the page. Its card shows what would be built (`POST /api/admin/rooms/copies/preview`,
   up to 32 MB) and makes nothing: how many furni, wired boxes, bots and pets, each furni this hotel
   has no definition for, and everything that is left out or comes out different.
3. Name the owner (you, unless you say otherwise), the room and its navigator category, and press
   **Install** (`POST /api/admin/rooms/copies`).
   The category may be a Public tab category (`publicCategoryId`, with `categoryId` 0) for staff
   who may change that tab: the room is built in no room category and listed there first.
   The owner's room limit and the name rules are the ones they would meet making the room
   themselves. Each build makes another room, and each is in the [command log](#command-log) as
   `room copy <owner id> <name> as <room id>`, a refused one without the `as`.

A **pack** brings rooms too ([Content packs](packs.md#rooms)). Installing one needs
`admin.rooms.import` and `admin.content.view`. Its plan makes nothing and says,
for each room, whether it would be built, waits (with each furni this hotel has no definition for), or is
refused and why. On it, name the player the rooms are built for, or leave the hotel's owner, and say
whether a room that waits is built without what the hotel lacks. A pack's room is built once:
installing the pack again builds no second one.

**Backgrounds and billboards.** A room background (`ads_background`, Arcturus' `ads_bg`) and the
`ads_mpu_*` billboards name their picture by its full address, most often on Habbo's host. The build
downloads each into the hotel's own image library, as
`c_images/ads_bg/<its name>-<a hash of its content>.png`, and the furni show it from the hotel's
address for that library:

- **Players see them once the assets are [published](asset-bundles.md#publishing)**, like any picture
  staff upload. Until then the furni show nothing.
- **The hotel's address** is `<public URL>/c_images/` of a publish target. A hotel with no target
  uses `image.library.url` when that is not Habbo's, or else the host its catalog pictures, icons or
  badges come from. Only an https address counts, as the client asks for these pictures over https
  whatever the address says. With none, the pictures keep the address they came with and the page
  says so.
- **A picture that can't be downloaded** (gone, not a PNG, GIF, JPEG or WebP, over
  `Turbo:Assets:UploadMaxMegabytes`, or too slow) keeps its address too. The room is built all the
  same, the page says how many after the build, and the server's log names each.
- The address is written in the furni, so it does not follow when the hotel's pictures move to
  another host. Rooms imported before this keep the addresses they have.

`IRoomCopyService` (`Turbo.Rooms/Copies`) writes the file an export saves, and drafts the room from
a file for both the preview and the build, so the preview says what the build does. Furni are found
by class name. The room, its furni, bots and pets are written in one transaction, recorded as
`room.copy` movements ([Movements](movements.md#the-room)); if it fails, the new room is deleted
again.

| In the file | Built as |
| --- | --- |
| Floor plan, door, wall height and thickness, floor, wall and landscape paint | The same. A plan this hotel has as a model uses that model; any other becomes the room's own |
| Tags, trading, maximum players, pets, who can mute, kick and ban, chat flood, idle players, wired permissions and time zone | The same, held to this hotel's limits |
| The navigator category, by name (`room.categoryName`) | This hotel's category of that name, when the owner may use it; otherwise none. The number a file from Habbo has as `room.category` is Habbo's and is not read |
| A door with a password | A doorbell: the password is not sent to anyone |
| Floor and wall furni, with their place and state; post-its, moodlight presets, rotating labels | The same, owned by the room's owner |
| `model.wallScale`: what the wall furni's `l=` offsets count in, 32 or 64 (the scale the room's floor plan came with: FloorHeightMap's first boolean is 32). Habbo sends some rooms at 32 and others at 64; a file without it counts in 64, and an export writes this hotel's `Turbo:Rooms:DefaultRoomScale` | Each wall furni's offset and height recounted at this hotel's scale, so it hangs where it did: at 32 they are doubled for 64. A match box's remembered wall furni the same. Any other scale is refused |
| Room backgrounds and billboards, with their picture, offsets and link | The same, the picture copied to `c_images/ads_bg` and shown from there (*Backgrounds and billboards* above) |
| Wired boxes: settings, picked furni, snapshots, delays, variables and the values kept on furni | The same, with the picks and variables pointing at the new furni. Teleporters and room linkers whose two halves are both in the room are linked |
| Bots, with their look, motto, dance and chat lines; pets, with their look, level and stats | The same, owned by the room's owner |
| Wired chests, highscore boards, music discs, limited editions, group furni | The furni alone, without contents, scores, song, number or group |
| Reward boxes, Web API add-ons | Unset: only staff may say what a box gives, and the keys are this hotel's |
| Credit furni, presents, rented furni, furni wired made for a while | Left out |

The rights list, the bans, the group and the variables' values on players are not built: they
name players of the hotel the room came from.

## Players

Staff with `admin.players.view` get a **Players** page, for finding and looking at players, and
acting on them with the matching command permissions.

- **Search** every player by part of their name (case ignored), by id, or by part of the
  Discord username they sign in to the [public site](public-site.md) with. Results come 25 to a page, most recently logged in first; players who have never logged in come last. **Online
  only** shows just the players connected right now. The page also says how many are online.
- **A player's page** (`/players/<id>`) is laid out as a room's page is. Its header, on every
  tab, has their head and name, their id and when they joined, and a button to their permissions
  (for staff who may open them). Its tabs:
  - **Overview**: the answer to the last action on them; four figures at a glance (online or when
    last seen, with a link to the room they are in; respect; their rooms, with a link to the Rooms
    page searched by owner id; and sanctions, red or amber while one holds); their balances, a tile
    each, with one row under them to give or take an amount of any of them; and a tile each for
    the Command log, Chat log, Messages, Currency log, Room visits and [Sanctions](#sanctions-log)
    logs narrowed to them, for staff who may open each. Beside these are the **Player controls**;
    on a phone they come first.
  - **Inventory**: how much furniture they have in their inventory and placed in rooms, their
    badges, pets and bots; their furniture by kind and their badges (worn ones first), each with
    a filter, an **Add** button, and on each badge a button to take it.
  - **Account**: their profile (what holds on them now, the room they are in or when they last
    logged in, motto, when they joined, gender, figure) beside their
    [login ticket](#login-tickets), for staff who may issue one, their
    [Discord account](#discord-accounts), when they have one, and whether they are a
    [system account](#system-accounts).
- People in a room link to their player pages.

Looking at a player starts nothing for them: who is online comes from the open sessions, and only
an online player is asked which room they're in. Everything else is read from the database.

### Acting on a player

A player's **Player controls**, like a room's controls, have a row each for muting and trade
locking them (saying what holds, and opening a sheet for how long or to lift it) and for safety
locking their account (on until it is lifted), an alert, and a danger zone with banning (or lifting
the ban) and disconnecting. Balances are given and taken on
the overview, and furniture and badges added on the inventory. Each action is the hotel's own operator command, run as
you, exactly as if you typed it in the hotel: it needs that command's permission, the command's
own guards apply (you can't ban or silence someone who outranks you), the player gets the same
notice, and it's written to the command log under your name. Only what you may do is shown.

| Action | Command | Needs |
| --- | --- | --- |
| Moderator warning, or a pop-up | `:warn`, `:alert` | `command.warn`, `command.alert` |
| Ban from the hotel (1 hour, 1 day, 7 days, for good, with a reason), lift a ban | `:ban`, `:unban` | `command.ban`, `command.unban` |
| Mute everywhere (10 min to 7 days), unmute | `:silence`, `:unsilence` | `command.silence` |
| Trade lock (1 day to for good), unlock | `:tradelock`, `:untradelock` | `command.tradelock` |
| Safety lock their account (no buying, gifting, selling or trading), lift it | `:safetylock`, `:unsafetylock` | `command.safetylock` |
| Give or take credits, duckets, diamonds, ... | `:give` | `command.give` |
| Put furniture in their inventory (by class name, a count) | `:giveitem` | `command.giveitem` |
| Send furniture as a gift: one present from the hotel, with a note on its tag and a badge inside if wanted | `:gift` | `command.gift` |
| Give a badge, take a badge | `:givebadge`, `:takebadge` | `command.givebadge`, `command.takebadge` |
| Disconnect (online players only) | `:disconnect` | `command.disconnect` |

A mute and a trade lock are denials of `chat.speak` and `trade` on the player, not sanctions, so
the page reads them from the player's own permission rows: the one that holds now, and until
when. The safety lock is Habbo's own ([commands.md](commands.md)), kept on the player
(`players.safety_locked`), and has no end but being lifted.

The command's answer is shown at the top of the page, as a room action's is. A command that asks to be confirmed gets a
**Confirm** button. Messages need the player online, as in the hotel. A player whose name starts
with `@` or has a space can't be acted on from the panel, because the commands would misread it.
Use the console for them.

## Catalog

Staff with `admin.catalog.view` get a **Catalog** page. Its header's tabs are **Editor**,
**Images**, **Audit** (switching between **Not sold**, the missing furni, and **Sold twice**, the
duplicates) and **Backups**, then **Vouchers**, **Songs**, **Recycler** and
**Discounts**, which are pages of their own. The editor is in three columns:

- **The page tree** on the left, as the client's navigator shows it: tabs as section rows, a guide
  line per level, the front page, hidden pages and pages in the Builders Club catalog marked, and
  each page's offer count. **Open every page** and **close every page** sit by the search, which
  lists every page whose title or link key matches, with where it sits.
- **The page** in the middle, drawn roughly as the client draws it: the header with its banner,
  icon, title and line, then what its layout shows (the offer grid and the big preview, the
  featured items, or its words and pictures). It follows the fields as they are typed.
- **The editor** on the right: the page, the offer picked, or the front page's featured items.

With no page open, the middle shows the catalog at a glance: its tabs, whether it has a front page
(with a button that makes one), how many furni it doesn't sell and how many it sells twice.

Staff who also hold `catalog.manage` can change it:

- **Drag a page** by its row to move it: up and down among the others, sideways to put it under
  the page above or take it back out. From the keyboard, Space on its grip picks it up.
- **Drag an offer's tile** to put it elsewhere on its page (the client shows them in that order),
  or onto a page in the tree to move it there.
- **Click a picture or a text** in the page to jump to its field.
- **Ctrl+S** saves what is open; **Duplicate** copies an offer beside it.

A move the server refuses springs back, with a note saying why.

**Pages.** A page has:

- a title, a link key (the name the client opens it by) and an icon, picked from the client's
  `icon_<n>.png`;
- where it is shown: the normal catalog, both, Builders Club only, or hidden;
- a layout, picked from every layout the client draws, each described with the pictures and
  words it takes;
- **Safe from imports**, off unless set: an import of Habbo's catalogue leaves the page as it is
  (*Importing Habbo's catalogue* below), and the tree marks it with a shield;
- the layout's pictures and words, each named for where it shows ("Header banner", "Teaser
  image", "Description"...).

Values a page keeps at places its layout doesn't show are listed apart, to clear. **Add a page
under it** (or the + on a tree row) makes a hidden page, so it can be set up before anyone sees
it. Only an empty page can be deleted: move or delete its pages and offers first. The root can't
be moved or deleted.

**Link keys.** The client's own buttons open pages by fixed link keys, so the page that should
open needs that key. The link key field lists them with what opens each, and still takes a key of
your own for links:

| Link key | Opened by |
| --- | --- |
| `hc_membership` | The club shop: the toolbar, the club centre, quests and featured items. Buying a membership is bought from it. |
| `club_gifts` | The club gifts: the club centre and the gift notice. |
| `credits` | Buying credits: the me menu and credit links. |
| `ducket_info`, `loyalty_info` | The purse's duckets and loyalty points. |
| `avatar_effects` | The me menu's effects. |
| `new_additions` | Opened when the catalogue opens, for a player who hasn't seen everything on it: an offer on the page, or on a page under it, that wasn't there when they last opened it, moved or added. Not while the page is hidden. The client's variable `catalog.new.additions.page.open.disabled` turns it off. |
| `limited_sold` | Shows the sold limited items (any page whose name contains it). |
| `pet_accessories` | A pet's infostand. |
| `trax_songs` | The jukebox playlist editor. |
| `guild_custom_furni` | A group's details. |
| `gift_shop` | An opened present. |
| `room_bundles`, `room_bundles_mobile` | Featured items. |
| `mobile_subscriptions` | Featured items (it opens `hc_membership`). |
| `habbo_club_desktop`, `horse_styles`, `horse_shoe`, `ecotron_transform`, `quest_shell`, `quest_snowflakes`, `val_quests`, `set_easter` | Named by the client for those pages. |

**Offers.** Clicking a tile opens the offer; the + tile adds one.

- **What it gives:** one thing, or a bundle of several. Each is one of:
  - a floor or wall item, picked by the start of its class name or its id, and how many (a wall
    item can carry its pattern or poster id);
  - a badge, by its code;
  - an effect, by its number;
  - a pet, by its type (or an item whose class name is `pet<type>`): the buyer picks the breed
    and names it, and the name key should be `a0 pet<type>`, which the pet page reads;
  - a bot, with the figure it wears, named by an item's class name if one is picked, else the
    hotel's default bot name;
  - a membership, which is sold on its own (see below).

  An item must exist and be of its kind, or the save is refused; otherwise every purchase would
  fail. An offer gives up to 100 things (Habbo's room bundles give a badge and thirty-odd
  furni) and one pet at most. A badge, a pet, a bot and a membership are given once per purchase,
  so they come one at a time and such an offer can't be bought in bulk; a badge the buyer already
  has isn't sold to them again.
- **Name key:** the product data the client names it by. Leave it empty to use the first item's
  class name, as the hotel's own offers do; a pet with no item gets `a0 pet<type>`, a bot with no
  item `bot`.
- **Price:** credits, and an amount of an activity-point currency (duckets, diamonds, ...).
- **Rules:** who may buy it (anyone, club, VIP), whether it can be gifted or bought in bulk, and
  whether it is shown.
- **Page:** it can be moved to any page, from its field or by dragging its tile onto the tree.

**Featured items.** A `frontpage4` or `frontpage_featured` page shows the featured items: up to
four, the first big and the rest beside it. Each has a promo image (a path under the client's
`image.library.url`), a title, what clicking it opens (a page by its link key, an offer, or a
product code), and an optional end time; once it has passed the item is no longer sent (the client
shows no countdown, as in Habbo). They're edited on the page's **Featured** tab, dragged into order, and go
live on publish. Other pages are sent none, and the client keeps the ones it was last sent.

What other things depend on is protected:

- An offer that sells a **limited series** keeps its one item (its price can change), stays in the
  normal catalog, and can't be deleted. Hide it instead. What is left of the series is never
  touched by the editor.
- A **club gift** offer can't be deleted either; hide it. Builders Club furni already placed
  from an offer stays where it is when the offer goes: it stands on its furni alone.

**Publishing.** Edits are saved straight away but players don't see them yet. **Publish** reloads
both catalogs (the same as `:refresh catalog`) and tells every client online the catalog changed:
it drops what it has and shows "the catalog has been updated". The bar along the top of the
editor shows how many edits are waiting and the last of them. A `:refresh catalog` also puts them
live, and a restart loads the catalog fresh.

**Undo, redo and discard.** Every edit since the last publish can be undone and done again:
**Undo** and **Redo** in the bar (or Ctrl+Z and Ctrl+Shift+Z outside a text field), or **History**,
which lists the steps and undoes or redoes back to any of them. An undo puts the rows back exactly,
ids and order included. A page build, a bulk add or an import is one step, however many
edits it made. **Discard** undoes every step since the last publish, so the saved catalog is the
one players have; the steps can still be redone. An undo is refused, with why, when a row it would
put back was changed since, or when it would take away an offer that now sells a limited series.
Limited series themselves are not undone: the raffle sells from them at once. The history is
kept in memory: a publish or a restart starts it afresh, and the 500 newest steps are kept.

**Backups.** The **Backups** view keeps copies of the catalog to go back to. **Back up now** saves
every page, offer, product and featured item as they are saved at that moment, published or not,
under a name (or the time it was taken). **Roll back** puts the catalog back as a backup has it,
ids and order included. It is one step in the history: it can be undone, and players get it when
you publish. Before it changes anything, the catalog it replaces is backed up as *Before rolling
back to …*, so you can still go back after a publish or a restart. A rollback is refused, with
why, when the catalog is already as the backup has it, when it would take away an offer that sells
a limited series, or when the backup sells furniture or
uses a currency the hotel no longer has. Limited series themselves are not in a backup. The
reception's countdowns to pages (`catalog_page_expiries`) are kept with the pages: deleting a page
takes its countdown, and undoing that, a reset or a rollback brings it back (a backup taken before
they were kept leaves today's as they are). Backups are
kept in the database (`catalog_backups`) until deleted. **Download** saves a backup's file, to keep
a copy off the server: `catalog-backup-<id>-<taken>.json`. Anyone who can see the catalog can
download one.

The file is JSON with the pages as a tree and nothing left out: every column of every row, ids
included, under its column's name in camel case (`sort_order` is `sortOrder`), and an enum by
its name.

```json
{
  "version": 2,
  "pages": [
    {
      "id": 1, "localization": "root", "name": null, "icon": 0, "layout": "default_3x3",
      "imageData": [], "textData": [], "sortOrder": 0, "display": "Regular",
      "folderOnly": false, "minRank": 1, "requiredNode": null, "safeFromImports": false,
      "expiry": { "id": 3, "expiresAt": "2026-12-31T00:00:00Z", "image": "xmas" },
      "offers": [
        {
          "id": 10, "localizationId": "chair", "costCredits": 3, "costCurrency": 0,
          "currencyTypeId": null, "canGift": true, "canBundle": true, "clubLevel": 0,
          "clubGiftDaysRequired": null, "visible": true, "sortOrder": 0,
          "products": [
            { "id": 20, "productType": "Floor", "definitionId": 100, "extraParam": null,
              "quantity": 1, "subscriptionType": null, "subscriptionDays": 0 }
          ]
        }
      ],
      "children": []
    }
  ],
  "frontPageItems": [
    { "id": 1, "position": 1, "title": "New", "image": "promo.png", "type": "Page",
      "value": "chairs", "expiresAt": null }
  ]
}
```

A page's `children` are the pages under it, its `offers` the offers on it, an offer's `products`
its products, and `expiry` the reception's countdown to the page: where a row is says what it is
under, so a page has no `parentId`, an offer no `pageId` and a product no `offerId`. Every row
also has its `createdAt`. A product names its furniture by this hotel's
definition id, so a file restores into the hotel it was taken from, or one with the same furniture.

**Restore from a file** puts the catalog back as a file from your computer has it, as a rollback
does: one step you can undo, live when you publish, with the catalog it replaces backed up first as
*Before restoring …*. The file is a backup's downloaded file, gzipped (`.json.gz`) or not; one
downloaded before the layout above (each table's rows under the table's name) is still read. A
column a row leaves out takes what a new row has, and with `frontPageItems` left out the featured
items stay as they are. Besides what refuses a rollback, a restore is refused, with why, when the
file is not JSON or not a backup, when a row can't be read (no `id`, the same id twice, a value
that is not its column's type), or when it would leave the catalog not holding together: no root
page, a page under itself or under a page that is not there, an offer on a missing page, a product
of a missing offer, or two countdowns to one page. The file may be at most
`CatalogRestoreMaxMegabytes`.

**Reset the catalog**, at the foot of the view, empties it to start again or to import a catalog
into: every page but the root (which every page is made under), and every offer, product and
featured item. The catalog is backed up first, as *Before resetting the catalog*, before anything
is taken away. Like a rollback it is one step you can undo, and it goes live when you publish. A
catalog that sells limited series is reset only with **Remove limited series too** ticked: then
every series goes as well, with its raffle entries and the record of what it sold, and an undo
brings the catalog back without them. Furni players already won or bought stays theirs, with its
serial. A refused reset changes nothing and keeps no backup. Ids are not reused: club gift claims
keep naming the offers they came from, so a new offer never takes an old one's id.

**Missing furni.** The floor and wall items the catalog doesn't sell: in no offer (**Not sold**), or
only in hidden offers or on pages players can't reach (**Only hidden**). Patterns, posters, songs
and pets are left out, since their builders sell them. The list narrows by name, furni line and
furnidata category. Pick tiles (or **Pick these** for the page shown, **Pick all** for every match),
choose a page and a price, and **Add**: one offer each, one step to undo. **Sort into sub pages**
puts them on pages under it instead, each made with them or the one of that title there already:
- **By kind**: the first word of the class name, its colour left off and a first word that is its
  furni line's name passed over, so `pillow*3` and `rare_fan*1` go on Pillow and Fan; kinds of fewer
  than 3 share Other.
- **By colour**: a colour word in the public name (Pink Marquee), or else the colour the furnidata
  part colours mostly tint it (plasto's are named only Chair); colours of fewer than 3 share Other
  colours. Close names are one (aquamarine, turquoise and cyan are Aqua; silver and graphite are
  Grey); azure, teal and emerald stay apart. Suits a line whose every piece comes in every colour,
  like Pura.
- **Kind, then colour**: a page for each kind, and under a kind a page for each colour 3 of it
  share, the rest on Other colours. Suits plasto's chairs and tables, or the colourable rares; a
  kind of one of each colour, like the marquees, stays one page.

A sort that gives fewer than two pages of their own is passed over, so furni all of one kind, like
a Christmas line's `xmas14_` ones, stay on the page itself. A page made is shown and iconed as the
chosen page and, when that is a shop grid (`default_3x3`, `default_3x3_color_grouping`,
`default_3x3_extrainfo`), takes its layout, header, teaser and texts; under a tab, a front page or
an info page, whose pictures and texts mean something else, it is a plain `default_3x3`. A page of
that title there already is left as it is. The bar lists the pages first. **Add furni** on an open
page does the same for that page.

**Duplicates.** Furni sold alone by more than one offer (club gifts and bundles aren't counted),
each with where its offers are, what they cost, and whether players see them. Open an offer in the
editor, delete it, **keep only this** one, or **keep one of each**: the first players see.

**Pages by the same name**, below, are the names more than one page has (two imports made apart
leave a page of Habbo's twice, one for each catalogue), each page with where it is, which
catalogue shows it and what it holds. **Merge into this** opens the merge on them.

**Sorting a page into sub pages.** **Sort into sub pages**, under **More** on an open page, moves
its offers onto pages under it the way the audit's add sorts new furni: by kind, by colour, or kind
then colour, with the same rules. An offer selling one floor or wall item is sorted by it; any
other (a bundle, a pet, a badge, a membership) stays on the page. Offers move as they are, prices,
limited series and all, onto pages made with them or the one of that title there already. A page
made takes the page's layout, header, teaser and texts, as it shows those offers already. The
dialog lists the pages first; a sort that parts nothing is refused. One step to undo.

**Merging pages.** **Merge with another page**, under **More** on an open page, makes any two pages
one, as one step to undo. Pick the other page, **Keep the page** (its place, title and layout stay)
and, **where two sell the same** thing (the same products), whose offer stays. The others' copies
are deleted, unless a club gift or a limited series keeps one, and an offer that stays from the
other page takes the deleted one's place. Their other offers go to the end of the page kept, the
pages under them go under it, and they are deleted. The page kept is shown in each catalogue one
of them was, but a tab, which the Builders Club never shows. A page can't be merged into one under
it. Before merging, the dialog lists what moves and each thing sold twice, with the price that
stays and those that go. `GET /api/admin/catalog/audit/duplicate-pages`,
`POST /api/admin/catalog/pages/{id}/merge/preview` (changes nothing) and
`POST /api/admin/catalog/pages/{id}/merge` (`{ pageIds, priorityPageId }`; the page kept when null).

**Front page.** **Make a front page** adds a `frontpage4` tab named `front_page`, first among the
tabs, set up as Habbo's: the shop banner header, icon 213 and the voucher box's line, and opens its
featured items. Its first text and second image (the teaser) are sent but the layout draws neither. **Feature** on an offer puts it among the
featured items (four at most); give it a promo image there.

Behind these: `GET /api/admin/catalog/history`, `POST /api/admin/catalog/undo`, `/redo` and `/discard`;
`GET` and `POST /api/admin/catalog/backups` (a `name`), `GET /api/admin/catalog/backups/{id}/file`, `POST /api/admin/catalog/backups/{id}/rollback`,
`POST /api/admin/catalog/backups/restore` (a form with the `file`) and
`DELETE /api/admin/catalog/backups/{id}`; `POST /api/admin/catalog/reset` (`removeLimited`);
`GET /api/admin/catalog/audit/unoffered` (`scope` = `missing` or `hidden`, `q`, `line`, `category`,
`page`, `size`), `GET /api/admin/catalog/audit/unoffered/ids` (the same less `page` and `size`: every
id that matches) and `GET /api/admin/catalog/audit/duplicates`; `POST /api/admin/catalog/pages/{id}/furni`
(definition ids, one price and `sortBy`: `kind`, `colour` or `kindColour`), `POST /api/admin/catalog/pages/{id}/furni/preview` (the pages
they would go on; changes nothing), `POST /api/admin/catalog/pages/{id}/resort` (`sortBy`) and its
`/preview`, and `POST /api/admin/catalog/offers/delete`; and `POST /api/admin/catalog/frontpage`.
Reading needs `admin.catalog.view`; changing needs `catalog.manage` as well.

**Hidden means hidden.** A hidden offer isn't on its page and can't be bought or raffled, even by
a client that still knows its id. A hidden *page* only leaves the navigator: its offers stay on
sale. That's on purpose, because the club window sells the memberships and a hotel often keeps
them on a page of their own out of the navigator.

**Habbo Club memberships.** An offer can give days of Habbo Club or Builders Club instead of an
item. Players buy Habbo Club from the club window: the page with the link key `hc_membership`,
which the client's club buttons open, with the `club_buy` layout, which draws the window. The
window lists every shown membership offer in the normal catalog, wherever it sits, by length.
Renewals and the club centre sell them too. A page with the `club_buy` layout under another link
key is never opened by those buttons. So, to sell memberships:

1. Have a shown page with the link key `hc_membership` and the `club_buy` layout. If there are
   memberships but no such page, the Catalog page says so, with a button that adds one.
2. Add a membership offer for each length. On a `club_buy` page, **New offer** starts as a
   membership.
   - **Days:** 31 is a month. The client sells it by its days, whatever its name key says.
   - **Name key:** left empty, it is named by its length (`habbo_club_3_months`). Typing a length name
     key (`habbo_club_3_months`,
     `habbo_club_45_days`) sets the days to match. When the two disagree, the editor says so, with
     a button to set the days, and the offer list marks it "name says ...".
   - **Price:** credits and an activity-point currency.
3. Publish.

A membership can't ask for club (non-members couldn't buy it), is bought one at a time, and only
lives in the normal catalog. **Can be gifted** puts the client's gift button on it: whoever opens
the present gets the membership. It starts off.

**Builders Club memberships and upgrades.** These are sold from pages of their own, not from the
club window:

- On a `builders_club_loyalty` page, **New offer** starts as 31 days of Builders Club.
- On a `builders_club_addons` page it starts as a **Furni limit** upgrade: how many more furni a
  member may borrow, for good. Only members can buy one; anyone can be given one.
- A `builders_club_frontpage` page lists no offers in the client: its button opens the web shop.

The client shows these offers by their name keys alone, so a key starts with `builders_club` or
`loyalty_bc`. Left empty, it is named by what it gives (`builders_club_1_month`,
`builders_club_addon_250furnis`); typing such a key sets what it gives to match.

**Club gifts.** Any furni offer in the normal catalog can be a club gift: members claim it for free.
Each member earns one gift per month of club used up, and each gift can ask for a number of club
days used up before it can be picked. Gifts are listed on the page with the link key `club_gifts`
(which the client opens) and the `club_gifts` layout, which lists every shown gift wherever it
sits; there is a warning and a button when there is none.
A gift's name key is how members claim it, so no two gifts can share one. A gift can't be deleted,
since members may have claimed it; hide it, or turn **Club gift** off first.

**Limited series.** A saved offer of one floor or wall item in the normal catalog can be made
limited:

- **How many:** the size of the series.
- **Raffle window:** how long the opening raffle gathers buyers before it draws. 0 sells first
  come, first served.
- **On sale from / until:** a later start shows as the next limited item.
- **On sale:** a switch to stop selling it.

The editor never counts what is left; the hotel does. A new total moves what is left by as much,
and can't drop below what is sold. **No longer limited** takes a series off an offer while none of
it is sold or raffled. After that, switch it off, or **Remove with its sales**: the series goes with
its raffle entries and the record of who won which serial, for good (an undo does not bring it
back). It stops selling at once, and a raffle gathering buyers then draws no winner: everyone in it
hears they lost, and nobody is charged. Furni players already have stays theirs, with its serial;
nothing on it names the series. A club gift can't be limited. Saving tells an open raffle to
read the series again, so switching it off stops it at once. Players see the new numbers when you
publish.

**Currencies.** An offer's second price names a row of `currency_types`, and the hotel charges
that row's activity-point type. A new hotel starts with `credits`, `duckets` (activity point type 0)
and `diamonds` (type 5), the three the client always draws in the purse (from
`scripts/sql/fresh-start/currencies.sql`); staff rename, disable or add others
on the Currencies tab. Duckets are row 4 but type 0: a row's number is not its type. The editor
only offers activity-point currencies that are enabled.

Page icons and images, furniture icons, badges and promo images load from the addresses in the
client's external variables (**Gamedata > Texts & variables**, its **Variables** tab, see
`docs/gamedata.md`): `catalog.icons.url`, `asset.urls.catalog`, `asset.urls.icons.furni`,
`badge.asset.url` and `image.library.url`, resolved as the client resolves them. An address that
names no host is under the client's page, `ClientLoginUrl`; without that set, such an address
shows no picture. A furniture icon address may name `%revision%` (Habbo's own furni host files
icons under it, `hof_furni/%revision%/...`): it is each furniture's revision in the furnidata the
hotel serves, its base class's for a colour the furnidata doesn't list, and no picture for a furni
it doesn't know. A change to the variables reaches the editor at once. The layout picker describes
every layout the Flash client has a template for (as nitro-next mirrors them); codes in
`CatalogLayouts`, or used by a page, that it doesn't describe are listed under "Other", and any
code can be typed.

A `recolorable_furniture` page (Builders Club) has no buy button: builders place its furni from
the Builders Club in the colour they pick from its palette, which the server applies on placing
(the palettes are `Turbo:Rooms:RecolorablePaletteToFurni` and `RecolorablePalettes`). Its preview draws the picked offer's palette, warns while the page isn't
in the Builders Club catalog, and names the offers whose furni takes no colour.
`GET /api/admin/catalog/recolorable-palettes?names=a,b` (`admin.catalog.view`) answers each named furni
that is recolorable (by its logic or its `*_recolorable` class) with its colours as `RRGGBB`.

### Importing Habbo's catalogue

The [Import](#import) page takes Habbo's catalogues in from what its client was sent: a
JSON capture of either catalogue or both (`normalIndex` and `normalPages`, `bcIndex` and
`bcPages`), as QX's *Catalog Capture* script writes it. A capture may be up to 256 MB
(`AdminCatalogImport.CAPTURE_MAX_BYTES`); the route lifts the web host's usual request limit for
it alone.

A capture is planned first. The plan lists, for each catalogue, the pages to add, bring in line and
remove, the offers to add, change, move and remove, the currencies to add, Habbo's featured items,
and what is left out and why. Nothing changes until **Import** is pressed, and then the whole import
is one step to undo. Both catalogues of one capture are one step.

A page the capture has **replaces** the one here:

- **Pages.** A page is matched by its link name (`pageName`), and made where Habbo has it when
  there is none. One that is here already takes Habbo's title, icon, layout, images, texts and
  place. A page shown in both of Habbo's catalogues is shown in both here; what it is and sells is
  the normal catalogue's capture's to say, the Builders Club having no prices.
- **Offers.** Only the offers Habbo lists on the page stay on it. An offer Habbo sells on another
  page now is moved there, with its id, and brought in line, not made again: the import takes it
  from a page that no longer sells it, the one most like it first (same furni at the same price,
  then same furni). Every other offer the page had is deleted, hidden ones too.
- **Hidden offers.** An offer the capture marks as hidden (`"visible": false` on the offer) is taken
  in hidden, and an offer hidden here that it matches stays hidden. Offers are read from the pages
  alone, never from the ids the index lists (`offerIds`): this hotel's index and furnidata get their
  own offer ids, of the offers shown, when the catalog is published.
- **What an import never deletes.** A limited series, a club gift and a membership the capture does
  not list are the hotel's own, and stay on their page.
- **Memberships** are taken in with Habbo's prices, name keys and whether each can be gifted. A
  membership of the same length already on the page becomes Habbo's.
  - **Habbo Club**: Habbo's page `hc_membership` lists no offers, as its window asks for them apart.
    *Catalog Capture* asks for them too and writes them on that page, each with its days
    (`"productType": "h"`, `"subscriptionDays": 31`). It takes only those the window shows. Habbo
    sends others that are not for sale, at 10,000 credits. A capture made before the script did this
    has none, so make a new one.
  - The club window here lists every membership in the normal catalog, whatever page it is on. When
    one of the same length is already on another page, the plan says so: hide or delete the one you
    don't want.
  - **Builders Club** memberships and furni limit upgrades: Habbo lists nothing under them, so what
    one gives is read from its name key.
- **A page the capture never opened.** The capture's index names it but the capture has no page
  for it, so what Habbo shows and sells there is not known: the page here keeps its layout, images,
  texts and offers, and the plan names it in a warning.
- **A page that is safe from imports** (`safeFromImports`, a switch in the page's settings) stays as
  it is: its title, icon, layout, images, texts, offers, place, and which catalogs show it. It is for
  a page the hotel made itself, or one of Habbo's it changed. The plan lists it as *safe*.
  - What the capture has for a page of its name in a catalog that shows it is not taken in. In a
    catalog that does not show it, Habbo's page of that name is made as a page of its own.
  - **Remove unknown pages** never deletes it, nor the pages above it.
  - The pages under it are not covered: the capture's go under it, and each is changed or removed as
    any other unless it is safe too.
  - Only an import keeps to it. An edit by hand, a rollback, a restore and a reset change the page as
    any other.
- **Pages the capture does not have** stay as they are, unless **Remove unknown pages** is on
  (`removeUnknownPages`). Then they are deleted with their offers, hidden pages too, after what the
  capture sells elsewhere has moved off them. A page both catalogues show only leaves the one
  imported. A page that sells something an import never deletes stays, and so does a page that leads
  to one staying, as a normal heading over Builders Club pages does when the capture has only the
  normal catalogue.

**Currencies.** An offer's second price is in activity points of a type (`costCurrencyType`), and a
seasonal type is often one this hotel has no currency for. Such an offer costs its credits only, and
the plan warns of it, unless **Add missing currencies** is on (`addMissingCurrencies`):

- The plan lists each currency to add, its type, its name and how many offers are priced in it. Only
  one that an offer taken in is priced in is added.
- It is named as this hotel's client names it. That is the text whose key is in the variable
  `activitypoint.name.<type>`, which for a seasonal one is built from `seasonalcurrency.id.<type>`:
  with `letter` there, type 104 is the text `letter.currency.name`, *Letters*, added as `letters`. A
  hotel whose variables are behind Habbo's gets the name its own players see, so take Habbo's
  `seasonalcurrency.*` variables in first (**Gamedata > Texts & variables**).
- With no such text the name is the seasonal id, and with neither `points_<type>`. A name that is
  taken gets its type after it (`snowflakes_103`).
- It needs `admin.content.view` and `content.manage` too, as adding one on the Currencies tab does.
- A currency is not part of the catalog: it is in use at once, published or not, and stays when the
  import is undone or refused. Rename or delete it on the Currencies tab.
- One that is there but turned off is not missing. It stays off, and the plan says so.

An import that deletes anything first takes a backup, *Before importing a catalogue capture*, listed
as automatic on the **Backups** tab: an import published at once can't be undone, but it can be
rolled back.

**Featured items.** Habbo's front page (the first page of its normal catalogue that is sent
featured items) replaces this hotel's featured items, up to four, in Habbo's order:

- Each item ends when Habbo's does: a capture records that time (`expiresAtUtc`).
- An item that opens a page keeps opening it.
- An item that opens one of Habbo's offers opens the offer here that the import matched or made.
  When the offer is not taken in, the item opens the page Habbo sells it on.
- An item that has ended, or that opens nothing this catalogue or the capture has, is left out,
  with the reason in the plan.

When none of Habbo's featured items can be taken in, this hotel's stay as they are. An import
from the Builders Club alone leaves them as they are too.

### A catalogue from a pack

Pages, their pictures and the front page's featured items also move between hotels in a
[content pack](packs.md#catalog-pages). It is installed on the [Packs](#packs) page, behind a plan
that lists what each page becomes, and **Make a pack** there writes one from the hotel's pages.

What a pack saves are edits like any other: a step of the editor's history for each page, live
once the catalog is published. Installing a newer version of the pack puts its version over a page
staff changed since, unless they untick it on the plan, which shows both. A page no pack gave is never
touched without a tick.

### Catalog pictures

The **Images** tab has two sections, **Pictures** and **Icons**; the **Import** button in the page's
header leads to the [Import](#import) page, which keeps what is dropped on it as one or the other. Pictures are the headers and teasers the pages show, as the files
in `c_images/catalogue` (`docs/asset-bundles.md`), however they got there, each with the pages that
show it. The folder is the client's image library's, so the front page's promos and the pictures of
wallpapers for sale are there too, each with what it is used for; **Not used** narrows it to those
nothing shows. Staff with `catalog.manage` bring in a GIF or
PNG (at most 4 MB), kept in the folder as `<name>.gif`, the file
the client asks for; replace one (**Replace** opens the Import page with its name); or delete one. What
they bring in is also recorded in `asset_bundles`, so a
publish sends it, and players see it once the assets are published. In a page's settings each
picture is picked by typing, among the same list, drawn beside their names, or uploaded from there.
`GET /api/admin/catalog/images?q=&show=all|unused&page=&size=`
and `GET /api/admin/catalog/images/{name}/file` need `admin.catalog.view`; `DELETE /api/admin/catalog/images/{name}` needs `catalog.manage`.

Icons are the pictures beside the pages' names, the files `icon_<n>.png` in the same folder, each by the
number a page stores for it and with the pages that show it; staff with
`catalog.manage` bring in a PNG of that name, replace one, or delete one no page shows.
`GET /api/admin/catalog/icons?q=&show=all|unused&page=&size=` (the media library's images,
[media-library.md](media-library.md)) and `GET /api/admin/catalog/icons/{number}/file` need
`admin.catalog.view`; `DELETE /api/admin/catalog/icons/{number}` (409 with the pages while one shows it)
needs `catalog.manage`. Both kinds are kept by `POST /api/admin/import/files` ([Import](#import)).

An import's plan names the headers and teasers its pages show that the hotel has no file of: the
client shows nothing there until they are taken in. **Fetch from Habbo** takes just those in, as
an asset job on the Assets page (409 while another runs), recorded as Habbo's as a sync records
them; a picture staff uploaded is left alone. Players see them once the assets are published.
`POST /api/admin/catalog/images/habbo` (`{ names }`, as the pages give them) needs `catalog.manage`.

### Page builders

A page builder fills a page with the offers a kind of page sells, named the way its layout reads
them. **Build**, beside Publish, opens it: onto the page open in the editor, or onto **a new
page** - titled, with an icon, under any page and shown where you pick - made with the builder's
layout (the pet builder's page gets `pets2`, its pets their own pages under it). Page and offers
are one step to undo. Sending `newPageTitle` (and `newPageIcon`) with the build does the same: the
page in the address is then the one the new page goes under, and the answer's `pageId` is the new
page. `POST /api/admin/catalog/pages/{id}/build/preview` (`admin.catalog.view`) returns the plan and
changes nothing; `POST /api/admin/catalog/pages/{id}/build` (`catalog.manage`) works the plan out again
on the server and makes only the items whose keys are sent, each through the same checks as an
edit by hand. An item that is refused is listed with why, and the rest go on. Each new offer gets
the price, club level, gift and shown flags sent, and is bought in bulk where it can be.

- **Trophies** (`trophies`): every floor item with the `trophy` logic. A family's `*1`, `*2` and
  `*3` are named `a0 <base>_g`, `_s` and `_b` when the product data has that code (else the same
  without `a0 `), which the trophies window groups as one trophy in gold, silver and bronze. Any
  other trophy is an offer of its own.
- **Pets** (`pets`, under the page): every pet type with a palette a buyer can choose gets a page
  of its own (titled by `pet.type.<n>`, else its product name without "and starter food"), with
  one offer named `a0 pet<n>`; the pet window reads the type from those digits. The pages are
  hidden unless a display is sent.
- **Colours** (`default_3x3_color_grouping`): a family, `<base>*1` on, in number order.
- **Furni line** (`default_3x3`): a furni line, or the class names that start with a prefix (3
  characters at least). `GET /api/admin/catalog/builders/furni-lines` lists the lines.
- **Pet customisation** (`petcustomization`): shampoos, parts and saddles, by the pet type their
  custom parameters start with, optionally one type.
- **Effects** (`pixeleffects`): every effect with a name in the product data (`avatar_effect<n>`)
  or the texts (`fx_<n>`) that a player may own; the inventory's reserved ids and effects the
  hotel has no library of are left out.
- **Sold out limited** (`sold_ltd_items`): limited offers on other pages with nothing left of
  their series, moved onto the page.
- **Spaces** (`spaces_new`): every room paper pattern the product data names
  (`floor_single_<p>`, `wallpaper_single_<p>`, `landscape_single_<p>`), floors, then wallpapers,
  then landscapes, each by pattern (`1.2` before `1.10`). Each is an offer of the one `floor`,
  `wallpaper` or `landscape` item with the pattern as its extra parameter, named by its code
  (see `docs/room-decorations.md`). The page shows its room preview only once it sells all
  three, so the plan warns when a group is empty or its item is missing.
- **Posters** (`default_3x3`): every `poster <id>` code, by id, as the `poster` item with the id
  as its extra parameter.
- **Badge displays** (`badge_display`): floor items with the `badge_display` logic, or, until
  the furni library's logic fix has given it to them, those named `badge_display...`; named
  `a0 <name>` when the product data has it.

- **Song discs** (`soundmachine`): a disk of every official song (every song, with a warning,
  while none is marked official), by name: the song disk item (category 8, `song_disk` preferred)
  with the song's id as its extra parameter (see `docs/sound.md`). The page shows the product
  data name of the offer's name key, not the song's, so a song whose code Habbo's product data
  has is named `SONG <code>`; any other is named `song_disk`.

The furni line and colours builders leave out room papers, posters and song discs, with a
warning: one item is every pattern, poster or song, and an offer of it without one is refused at
purchase.

An item is marked as already offered when an offer anywhere sells the same item on its own, the
same pattern, poster or song, the same pet type or the same effect. **Set layout** also gives the page the builder's layout (not for
pets, whose pages carry it). A preview lists up to `CatalogBuilderItemLimit` items and says when
there are more. Nothing goes live until you publish.

### Creating players

Staff with `admin.players.create` get a **New player** button on the Players page. A new player
needs:

- **A name:** 3 to 15 letters, digits and `- = ? ! @ : . , _`, with no spaces and not starting
  with `@` (commands read `@` as a group of players). It can't be anyone else's name, whatever the
  capitals.
- **A motto** of up to `Turbo:Players:MottoMaxLength` characters (38), and a **gender**.
- **A figure.** Leave it empty for the gender's default look.

A player row is all a login needs: their wallet, settings and permissions are made the first time
they're used, and the default group is everyone's. Their page opens straight after, so you can
give them a login ticket.

### Login tickets

A login ticket is what the client logs in with (the SSO ticket). Staff with `admin.tickets.issue`
get a **Login ticket** card on the **Account** tab of a player's page:

- **Works for:** 15 minutes, 1 hour, 1 day or 7 days, or **never** runs out.
- **Can be used more than once:** off, the first login uses it up. On, it logs in every time
  until it runs out or is taken away.
- **Issue:** the ticket is shown once, hidden behind dots until **Show** is pressed, with a copy
  button that copies it either way. If `ClientLoginUrl` is set, a ready login link is shown too,
  its ticket hidden the same way. Nothing shows the ticket again; the card only says whether there
  is one and until when.
- **One per player:** a new ticket replaces the old one, which stops working at once.
- **Take it away:** the ticket stops working at once.

A ticket logs in *as* the player, so it is the account. You can issue one for yourself, or for a
player whose every permission you hold, the same rule as passkey setup links. A reusable ticket
that never runs out is a standing login; the card warns you, so keep it like a password.

Tickets are 32 random bytes and aren't tied to an address. The server stores only a SHA-256 hash
of each ticket it issues (`sha256:…` in `security_tickets.ticket`), so a copy of the table logs
nobody in; that is also why the card can't show the ticket again. Tickets written by something
else (a CMS) are stored as written and work as before: without an end time, a plain one is used up by its first
login and a reusable ("locked") one never is. A plain ticket can only ever log in once, even if two
logins race with it.

### System accounts

An account the hotel or a plugin acts as (a host, a bot that owns rooms) is a **system account**:
staff with `admin.players.system` mark it with the switch on its page's **Account** tab
(`PUT /api/admin/players/{id}/system-account`), for a player whose every permission they hold, and
every change is in the [command log](#command-log) as `player system <id> on|off`. Staff without
the node see on that tab that an account is one. A system account is left out of what players are
shown of other players: the online count (the hotel view's concurrent users goal),
the friend search, and the badge and achievement leaderboards. It is still a player otherwise: it
can own rooms, stand in them and be a friend of those it already is. Plugins ask
`IPlayerDirectoryGrain.GetSystemAccountIdsAsync` for the list.

### Discord accounts

Players who signed up on the [public site](public-site.md), and admins who linked theirs while being set
up ([The first admin](#4-the-first-admin)), have a **Discord** card on their page's **Account** tab:
the Discord account they sign in with, since when, and how many site sign-ins they have now. Its
username is known once they have signed in with it.
Staff with `admin.accounts.manage` can, for themselves or for a player whose every permission
they hold:

- **Sign out of the site everywhere:** ends their site sign-ins. Their Discord link stays, and so
  do their game sessions.
- **Unlink Discord:** removes the link and ends their site sign-ins. Signing in with that Discord
  account again then makes a new player. To keep someone out, ban them; the site then won't
  open the hotel for them.

These players are ordinary players otherwise. Creating players and login tickets work the same
for them.

## Command log

Staff with `admin.commandlog.view` get a **Command log** page: every logged command, newest first,
with when, who ran it, where (the room, or where it came from), what they typed after the command,
and how it went. It sorts by when and by command ([Lists and tables](#lists-and-tables)). A
player's page links to their own commands.

Narrow it to one player (exact name or id), one command (`ban`, `:ban` and `Ban` all work), one
outcome (done, not allowed, failed, ...), or where it came from:

| Where from | Means |
| --- | --- |
| In game | An operator command typed in the hotel (`:ban` and the like) |
| Room chat | A room command typed in a room's chat |
| Admin panel | An action from the panel, or a line run in its console |
| Server console | Typed at the server's own console |

What gets logged is the hotel's rule, not the panel's: a command is logged when whoever ran it
holds `command.log`, and a command aimed at a group (`@room`, `@online`) always is. Room chat
commands are written in batches, so they can take a few seconds to appear; the page asks again
every 30 seconds.

The log is indexed by player and by command (migration `IndexCommandLogs`). The
server migrates itself when it starts ([database.md](database.md)), which adds them; the
page works without them, just more slowly on a large log.

## Reports

Staff with `moderation.tool`, the node the client's mod tool needs, get **Moderation**, whose
**Reports** tab lists the
calls for help players send, newest first, the open ones by default (**Closed** and **All** show
the rest); they sort by when they were sent and by state, open before picked before closed. Each shows its topic, where it was sent from (the help window, the messenger, a photo
or a group forum), who it is about, who sent it, and whether a moderator holds it. Narrow it to a
player (exact name or id) to see the reports they sent or that are about them. The list and a
report's page are fetched again the moment one changes, in the panel or in the hotel ([Live
updates](#live-updates)). The bell lists the week's reports still open, each going to its page,
until a moderator closes them.

A report's page shows what the sender wrote, the chat they sent with it with the reported player's
lines marked, the room (with a link to its chat log), and both players' histories: how many
reports were about the reported player and how many of those were closed with a sanction, and how
many the sender has sent and how many were closed as abusive or useless. The other open reports
about the same player are listed under it.

Picking a report, letting it go and closing it are the mod tool's own, done as you: moderators in
the hotel see the change at once, and the sender is told how it was closed. Close it as
**Resolved**, **Useless** or **Abusive**, or **Resolve with** the next sanction of the hotel's
ladder (`Turbo:Operations:CfhDefaultSanctions`, the mod tool's "close with default sanction"),
which the page names before you give it. A sanction is refused for staff, or when you may not give
it, and the report is closed without one. Tick **Close the other open reports about** the player
to close them in one go; the sanction is given once. Closing picks the report for you first; a
report another moderator holds stays theirs, and if one of a batch is theirs none is closed.

## Approvals

Staff with `admin.approvals.view` get **Approvals**: the actions plugins, AI agents and MCP tools
asked to do that wait for a person's yes (`docs/approvals.md`), pending ones first by default, with
how many are pending by its name in the menu. Narrow it by state, kind or plugin. A request's page
shows what it will do, who asked and for whom, its arguments as text, the node deciding it needs,
when it expires, and once decided who decided, their note and what carrying it out answered.

**Approve** and **Deny**, each with an optional note, are offered on a pending request whose node
you hold and that you did not ask for (or that was not asked for you). Approving carries it out at
once and shows its answer; it runs once however many press approve. Every decision, refused ones
too, is in the command log. The list, the request open and the count update live.

## Word filter

The **Word filter** tab under Moderation lists the hotel's filter (`filter_words`): the words kept
out of everything players type that others see, each shown as `Turbo:Operations:WordFilterReplacement`.
A word is matched whole and ignoring case among the letters and digits of a line, so "heck" filters
"HECK!" but not "heckle". Anyone with `moderation.tool` sees the list and can **Try a line** to see
what players would be shown.

Staff with `moderation.filter.manage` as well add words, several at once with spaces, commas or new
lines between them, and take them off. Words are kept in lower case; one already on the list is
skipped, and one with anything but letters and digits in it is refused, as it could never match.
The hotel filters by the new list at once (it is `:refresh filter`), and each change is in the
command log as `wordfilter`. A room owner's own list and a player's own list are theirs, in the
client.

## Chat log

Staff with `admin.chatlog.view` get a **Chat log** page: what players said in rooms, newest first,
with when, who said it and in which room. Whispers are in it too, marked, with who they were to.
A player's page and a room's page each link to their own chat.

Narrow it to one player (exact name or id: what they said and what was whispered to them), one
room (by id), or words in the line (case is ignored). Any line's **Show in context** button shows
what was said in its room just before and after it, with the line marked.

The page goes a page at a time (`ChatlogPageSize`) and sorts by when, newest or oldest first. The
chat log grows with every line said, and counting all of it for each page would read all of it, so
the server counts at most 10,000 lines: past that the count reads `10,000+` and the pages stop at
the 10,000th line. Sort it oldest first, or narrow it, to reach further back.

What is logged is the hotel's rule: lines players type into a room's chat, when
`Turbo:Rooms:ChatlogEnabled` is on (the default), cut to 100 characters. Bots, pets, wired messages
and room notices are not chat and are not logged. Rooms write chat in batches, so a line can take
a few seconds to appear; the newest page asks again every 30 seconds.

## Messages

Staff with `admin.messages.view` get a **Messages** tab under Logs: what friends sent each other
in the messenger, newest first, with who sent it to whom and when. A Habbicon sent instead of text
shows as one, and a message still waiting for its friend to log in is marked **waiting**. A
player's page links to their own messages.

Narrow it to one player (exact name or id: what they sent and what was sent to them), add
**With** for the conversation between two, or words in the message (case is ignored). Any
message's **Conversation** button opens the conversation it is in. Like the chat log, it goes a
page at a time (`MessagesPageSize`), sorts by when, and counts at most 10,000 messages.

The hotel keeps every message sent to a friend, online or not (`messenger_messages`), word-filtered
as the friend saw it. Group chats in the messenger are not kept, so they are not here. The admin
group holds the node through its `*`; give it to anyone else on purpose, as private messages are
private.

## Currency log

Staff with `admin.players.view` get a **Currency** tab under Logs: every change to a player's
wallet, newest first, with the amount in or out, the cause (`catalog.purchase`, `market.redeem`,
`staff.give_currency`, ...) and what it names, who did it, and the other side (spent or given, to
or from another player, onto or off a marketplace offer, into or out of a wired chest). Narrow it
to a player (exact name or id), a currency, or a cause: a cause's start takes in its kin, so
`market` is every marketplace cause, and clicking a cause narrows to it. With a player, the top
shows what came in and went out of each currency across the filter. A player's page links to
their own. It pages, sorts and counts like the chat log (`CurrencyLogPageSize`).

It reads the server's currency ledger ([movements.md](movements.md#the-servers-currency-ledger)),
which grows only while movements are recorded: turn `Turbo:Movements:Enabled` on in the settings
(it applies at once). The page says when the ledger is not being kept. Changes from before
recording was on are not there.

## Room visits

Staff with `admin.players.view` get a **Room visits** page under Logs: who went into which room,
newest first, from the entry log the navigator's history keeps. Narrow it to one player (exact
name or id) or one room (by id). A room's **Visitors** tab shows its latest visits and links to the
rest, and a player's overview links to theirs.

Like the chat log, the page goes a page at a time (`RoomVisitsPageSize`) and counts at most 10,000
visits: the log grows with every room entered. It sorts by when and by room id, both of which its
indexes keep in order. A player or room that is gone shows by its id.

## Sanctions log

Staff with `admin.players.view` get a **Sanctions** page under Logs (`/logs/sanctions`): every ban
and caution the hotel has given, newest first, from `player_sanctions` (`GET /api/admin/sanctions`). Each
says on whom, why, who gave it (or the console), until when or for good, whether it was lifted and
by whom, and whether it holds now. Narrow it to one player (exact name or id), to bans or cautions,
and to those in force now or those that are over. A player's overview links to theirs. A mute and a
trade lock are not sanctions: they are permission changes, in the Permission log.

It goes a page at a time (`SanctionsPageSize`) and counts as the other logs do. It sorts by when
only. A player or staff member who is gone shows by their id.

The logs' pages are all under `/logs/` (`/logs/command-log`, `/logs/chat-log`, `/logs/messages`,
`/logs/currency-log`, `/logs/room-visits`, `/logs/sanctions`, `/logs/permission-log`), and `/logs`
opens the first one you may see.

## Permission editor

Staff with `admin.permissions.view` get a **Permissions** page: the panel's version of the `perm`
console command (see [permissions.md](permissions.md)). Its tabs:

- **Groups**: every group, heaviest first. A group's page shows its own nodes and meta, what it
  inherits and what inherits it, its members, its history, and the client level a member gets
  (with anything the client will show that the server refuses).
- **Players**: everyone in a group besides `default`, and any player by name. A player's page
  shows their groups (and the ones they reach through inheritance), their own nodes and meta,
  everything it resolves to, their client level, their history, and a **Check a node** box that
  explains why they do or don't hold a node, as `perm check` does.
- **Who has a node**: every group and player given a node, exactly or by wildcard (`perm search`).
- **Nodes**: every registered node and meta key, with what it does.

Recent changes to anyone, searchable by node, key or group (`perm log`), are the **Permission log**
under Logs.

Viewing changes nothing. **Changing** permissions also needs `permissions.manage`, and follows the
rule [permissions.md](permissions.md) sets for any editor outside the console: **you only hand out
what you have, and only to people below you.**

| You may | Only when |
| --- | --- |
| Edit a group (nodes, meta, name, weight, parents) or delete it | Its weight is **below your heaviest group's** |
| Create a group, or change a group's weight | The new weight is below your heaviest group's |
| Make a group inherit another | Both are below your heaviest group |
| Change a player (groups, nodes, meta) | Their heaviest group is **below yours**, so never yourself or your equals |
| Put a player in a group, or take them out | The player and the group are both below you |
| Grant, deny or unset a node | **You hold the node yourself**; for a wildcard, every node it covers |

"Your heaviest group" counts groups you reach through inheritance. So the top group (seeded as
`admin`, weight 100) and its members can only be changed from the server console: nobody outranks
them in the panel. Anything the panel refuses, the console can still do.

**Superuser.** A player who holds both `permissions.manage` and `permissions.superuser` is bound by
none of the rows above: any group, any other player and any node. They are still audited. It is
how a hotel with no console to hand (a hosted one) gives the top group to a second admin. No
wildcard grants the node, not even `*`: it is given by naming it, from the server console
(`perm user <player> set permissions.superuser true`), by another superuser (on their page under
Access, or `:perm user <player> set permissions.superuser` in the panel's Console), or by
the link of `Turbo.Main setup --owner` (see the first admin, above). A group that gives it, directly or through a parent,
can only be changed or joined by a superuser.

**You can't lock yourself out.** A superuser's own change is refused when it would leave *them*
without `permissions.superuser` and `permissions.manage`: deleting the group that gives it,
unsetting or denying it there, removing a parent it comes through, taking themselves out of that
group, or joining one that denies it. Whoever edits is always still a superuser afterwards, so the
panel and `:group` can't leave the hotel with none. Another superuser can still take it from you
(make someone else one first, then ask them), and the server console, which these rules don't
bind, is the way back.

The in-game `:group` command follows the same rule (it goes through the same
`IPermissionEditService`), and players are told when the panel puts them in a group or takes them
out, as `:group` tells them.

Every change is made as you: the permission log records your name, and the player's client and
room learn of it at once, exactly as with `perm`. Durations work as in the console (permanent, or
from an hour to 90 days in the panel); a temporary assignment sits beside a permanent one and wins
while it lasts. **Extend** adds the time to one already running instead of replacing its end.

The panel doesn't reload permissions from the database (`perm reload`) or turn on `verbose`; use
the console for those.

### Viewing as a group

To see what a group actually gets, open its page and press **View as**. For an hour (or until you
stop) you are a plain member of that group, everywhere: the panel shows only the pages and
actions the group has, and in the hotel your client, your avatar in a room, your commands and the
catalog all behave as they would for its members. A strip across the top of every page says which
group you are viewing as and until when, with **Stop viewing** to get your own permissions back.
It works even for a group that can't open the panel (you then see the banner and little else), and
the hotel tells you when it starts and ends.

You can only view as a group lighter than your heaviest that gives you nothing you don't hold
already, so viewing never adds a power; the button says why when it is greyed out. A superuser may
view as any group. If the group changes so that the rule no longer holds (it is made heavier, or
gains a node you lack), or you are sanctioned meanwhile, the view ends by itself.

Nobody else sees you as that group. A ban, a silence, a passkey link or a login ticket aimed at
you, and the permission editor's "only people below you", still go by your own permissions, and
your page under Permissions → Players shows them with the group you are viewing as beside them.
Only inside a room are you treated as the group: a room owner can kick you as they could one of
its members. How long it lasts is `Turbo:Players:Permissions:PreviewDurationMs`; the rule is in
[permissions.md](permissions.md#previewing-a-group).

## Who can make links for whom

A setup link gives whoever opens it the account, so it's guarded:

| Who asks | For whom | Allowed? |
| --- | --- | --- |
| Server console | Anyone | Always |
| A player, for themselves | Themselves | Only while they have no passkey yet (first setup) |
| A player, for someone else | Another player | Only with `admin.passkeys.reset`, and only if **every** permission the other player has is one the asker has too |

The last rule stops privilege escalation: a moderator with `admin.passkeys.reset` can reset a
helper, but not the owner, who can do things the moderator can't. Nobody can reset their own
passkey; they add more while signed in instead.

## Permissions

| Node | Allows |
| --- | --- |
| `admin.panel` | Signing in to the panel. Checked on every request, so removing it locks the person out at once. |
| `admin.passkeys.reset` | Making setup and reset links for other players (Access → Staff passkeys, `:adminsetup <name>`), within the rule above. |
| `admin.rooms.view` | The Rooms page: finding any room and seeing its settings, who is inside, rights and bans. |
| `admin.rooms.transfer` | With `admin.rooms.view`: giving any room to another player. |
| `admin.rooms.import` | With `admin.rooms.view`: [importing a room](#importing-and-exporting-rooms) from a file, furni, bots and pets included, for any player. Also installing a [pack](#packs) that brings rooms. |
| `admin.rooms.export` | [Putting any room into a new pack](#importing-and-exporting-rooms) to share, its wired included. |
| `admin.players.view` | The Players page: finding any player and seeing their profile, wallet, rooms and sanctions; and the Room visits and Sanctions logs. |
| `admin.approvals.view` | The Approvals page: what plugins, AI agents and MCP tools asked to do and wait for a yes, and what became of each. Deciding one needs its own node as well (`approvals.decide` unless it names another). |
| `admin.commandlog.view` | The Command log page: every logged command, who ran it, where from, and how it went. |
| `admin.chatlog.view` | The Chat log page: what players said in rooms, whispers included, and each line in context. |
| `admin.telemetry.view` | The Client health and Usage pages under Overview: how clients run (frame rate, memory, latency, chat lag, login times) and the events they log, down to one player's or room's reports. |
| `admin.catalog.view` | The Catalog page: the catalog's pages, offers and prices. |
| `admin.players.create` | Creating new players on the Players page. |
| `admin.tickets.issue` | Issuing a player a login ticket, and taking it away, for players whose every permission they hold. |
| `admin.players.system` | Marking a player as a system or service account, or a person again, for players whose every permission they hold. |
| `admin.accounts.manage` | Unlinking a player's Discord and signing them out of the public site, for players whose every permission they hold. |
| `admin.welcome.manage` | The Welcome message tab in Hotel controls: seeing and changing the message every player is shown when they log in. |
| `catalog.manage` | Changing the catalog on that page, and publishing it to players. |
| `admin.permissions.view` | The Permissions page under Access: seeing groups, any player's permissions and who has a node; and the Permission log under Logs. |
| `permissions.manage` | Changing permissions on that page, within the rule in [Permission editor](#permission-editor). The in-game `:group` command needs it too, and follows the same rule. |
| `permissions.superuser` | With `permissions.manage`: lifts the weight and held-node limits of the permission editor (see [Permission editor](#permission-editor)). No wildcard grants it. |
| `admin.settings.view` | The Settings page: every server setting, where its value comes from and what waits on a restart. Secrets are never shown. Also the Client page, and Catalog > Discounts and Rewards > Online rewards, which edit settings. |
| `admin.database.backup` | The Database page: building a backup of the tables chosen, downloading it as SQL and deleting it from the server; and freeing up the space of tables. A backup holds everything in its tables, so no wildcard grants it. |
| `admin.server.update` | The Updates page: what is live and what is new, starting an update, choosing whether the hotel updates by itself, and the updates' logs. An update puts new code on the server, so no wildcard grants it. |
| `settings.manage` | Changing settings on that page: overriding appsettings.json, replacing a secret, putting a setting back (see `docs/settings.md`). Also building and deploying the client with its imager, and where it goes (`docs/client-releases.md`). |
| `admin.content.view` | The game's [content](#content): the Achievements, Badges, Quests and Daily tasks tabs of Rewards; the Navigator, Public rooms, Room models and Room polls tabs of Rooms; the Catalog's Currencies tab; Groups; Packs; Appearance > Chat bubbles; and a pet type's palettes and lines in the Library's Pets tab. |
| `content.manage` | Changing that content: publishing achievements, pinning badges' rarity, giving or taking them (with `command.givebadge` or `command.takebadge` as well, as `:givebadge` and `:takebadge` need, each in the command log), and the rest. |
| `navigator.public.manage` | With `content.manage`: changing the navigator's Public tab (its categories and the rooms in them) under Rooms > Public rooms. |
| `admin.plugins.view` | The Plugins page: each plugin's manifest, whether it loaded and why not, and the capabilities, packet headers and migrations it added. |
| `admin.plugins.manage` | Reloading a plugin, scanning the plugin folders again, and turning a plugin off or on on that page. |
| `admin.plugins.install` | With `admin.plugins.manage`: installing a plugin package on that page, when `Turbo:Plugin:UploadEnabled` is on. No wildcard grants it. |
| `admin.plugins.uninstall` | With `admin.plugins.manage`: uninstalling a plugin on that page, its dry run, and the SQL export of its tables. No wildcard grants it. |
| `admin.client.repository` | With `settings.manage`: choosing the git repository and branch the Client page builds the client from. Building it runs that repository's code on the server, so no wildcard grants it. |

### How a route says who may call it

Every route behind the session declares its access, and `AdminSessionFilter` checks it before
the handler runs, the way `PermissionGate` checks a packet handler's `[RequiresPermission]`:

```csharp
var group = secured
    .MapGroup("/word-filter")
    .RequirePermission(PermissionNodes.Moderation.TOOL, NO_ACCESS)          // to see
    .RequirePermissionToChange(PermissionNodes.Moderation.FILTER_MANAGE, NO_MANAGE); // to change
group.MapPost("/test", TestAsync).ViewIsEnough("Trying a line changes nothing.");
```

- `RequirePermission(node, refusal)` on a group or a route: every request needs the node (a
  route's own comes on top of its group's). `RequireAnyPermission(refusal, nodes...)` takes any of
  them.
- `RequirePermissionToChange(node, refusal)` on a group: anything but a GET (or HEAD) needs the
  node.
- A note, with its reason, for a route that needs no more: `PanelOnly` (the caller's own account,
  their session, a list cut to what they hold), `ViewIsEnough` (a request that is not a GET but
  changes nothing, or an area with one node for both), `ChecksInHandler` (the handler decides from
  the request: the target's rank, a room's owner, a command's own node, a refusal written to the
  command log). `ViewIsEnough` and `ChecksInHandler` lift the group's `RequirePermissionToChange`
  from the route; what the group needs to be seen, and the route's own nodes, still apply.

`AdminAccessGuardTests` fails for a route that needs no node to be seen and is not `PanelOnly`, for
a change that has neither its group's `RequirePermissionToChange`, a node of its own nor a note, for
a note without its reason, and for a `PanelOnly` route that asks for a node. The session reads
what the staff member holds once a request (`GetResolvedAsync`), and the declarations and
`HoldsAsync` answer from that rather than asking the permission grain node by node; a node watched
with verbose permission logging is still asked of the grain, so it still shows in that log. A
handler still asks `grainFactory.HoldsAsync(http, node, ct)` for what it shows (a list that says
whether it may be changed) or what a `ChecksInHandler` route decides from the request, never to
decide who may call the route.

The dashboard needs only `admin.panel`, although it shows the figures `:status` reports in the
hotel (uptime, players online, rooms loaded, silos, memory, a coming maintenance or shutdown) and
`:status` needs `command.status`. That is on purpose: it is the panel's front page, its figures
are counts with no player data in them, and its busiest rooms are in the navigator anyway, so
every staff member who may open the panel sees it.

Everything else in the panel uses each command's own permission. The console runs commands
**as you**, with exactly your permissions, rate limits and confirmations, and logs them like
commands typed in the hotel. Room commands (`kick`, `mute`, ...) need a room, so the console
can't run them.

## Content

The game's content is changed in the place each part belongs to: **Rewards** has the achievements,
badges, quests and daily tasks, **Rooms** the navigator, public rooms, room models and room polls,
and **Catalog** the currencies. Each change is made at once and on record:

- **Achievements**, from the achievement catalog, by category. An edit (a level's requirement,
  badge, score or reward, the state, the dates, or the whole definition as JSON) is **checked** as
  the catalog checks every definition, then **published** as the achievement's next revision with
  a reason, kept in `achievement_audit`, and live at once. **Copy as a new achievement** starts one
  from another. Retiring keeps what players earned and gives nothing more.
- **Badges**: every code players hold or that has a pinned rarity, most held first. Pin a rarity
  (it reaches the hotel within the badge directory's `OwnerCountRefreshMs`), see who holds a badge,
  take it from them, or give it to a player. A badge no one holds yet is found by typing its code.
  Staff who may see the gamedata also edit its name and description (`badge_name_<code>`,
  `badge_desc_<code>`), saved to the external texts.
- **Navigator**: the room categories (name, order, shown, staff only, lowest rank, a permission
  node they need), the event categories and the tabs along the navigator's top. The client titles
  an event category by its number, never its name (the text
  `navigator.searchcode.title.eventcategory__<number>`), so a new one may ask for the number its
  text has (`number` in the request) and keeps it; left out, it takes the next free one. A change reloads
  the navigator's categories and drops the listings kept under a renamed or removed category, so
  players see it the next time they open the navigator. A category rooms are in, or an event
  category events are in, can't be removed. Staff picks are set in each room's settings.
- **Public rooms** (`/api/admin/content/navigator/public`): the navigator's Public tab. As on Habbo
  (official client capture 2026-10-13 .. 10-18), the tab is a list of categories, each one block
  (`official_<id>`) titled by its name, with its own "opens closed" and list or thumbnails, and
  the rooms staff put in it in the order they set, doorbell and invisible rooms included. A room
  can be in several categories, once in each; a category with no rooms is not sent. The staff
  picks category (`kind` `staffpicks`) lists the rooms picked from the room info or the room's
  page, newest pick first, titled "Staff Picks" by the client; a new hotel has it hidden, as
  Habbo's tab has none. Routes: `GET`; `POST /categories`, `PUT /categories/{id}`,
  `DELETE /categories/{id}`, `PUT /categories/order` (`ids`, every category once);
  `POST /categories/{id}/rooms` (`roomId`, `first`), `PUT /categories/{id}/rooms/order`,
  `POST /categories/{id}/rooms/{roomId}/move` (`toCategoryId`, `index`),
  `DELETE /categories/{id}/rooms/{roomId}`; `GET /preview`, the tab as the viewer's own search
  answers it now (each block's rooms with their users now, a plugin's room order applied). Changing
  needs `navigator.public.manage` as well as `content.manage` (`GET` says `canManage`); every
  change, refused ones too, is in the command log as `navigator public ...`. Players see it with
  their next search (Habbo pushes none). The panel's page (Rooms > Public rooms):
  categories down the left, dragged into order, each shown or hidden, opened closed, as a list or
  thumbnails, renamed, added or removed; the picked category's rooms on the right, dragged into
  order or onto another category to move them, removed, and added by searching a room by name,
  owner or id (first or last), or from a room's own settings, whose category list has the Public
  tab's; "Public tab now" beside it is the preview. A plugin's category
  (`hotel.Navigator.Public`, `docs/hotel-api.md`) shows "from plugin X" and stays editable; its
  changes are in the command log with source `plugin`. A plugin may order a category's rooms its
  own way with an `IPublicRoomOrder` policy (`docs/plugin-policies.md`).
- **Room models** (`/api/admin/content/room-models`): the floor plans rooms are built on, the `room_models` table. The list shows the hotel's models (the ones players pick from when they
  create a room), each with its size, its door, how many rooms are built on it and, for one the
  hotel leaves out because it does not read, why; **Rooms' own** lists the floor plans rooms drew
  themselves (`room_<room id>`). A model is its name, its heightmap (one row a line: `x` for no
  tile, `0` to `9` then `a` to `z` for a tile's height), where people come in and which way they
  face, and whether it is offered to players; the panel draws the plan as it is typed, and a
  click on a tile puts the door there. A save is checked as a room reads a model, so a character
  that is no height, a door on no tile, a name taken or one of a room's own (`room_<digits>`) is
  refused with why. A saved model is in the model cache at once: a room that is open keeps the
  plan it opened with and takes the change the next time it loads. A model rooms are built on
  can't be deleted, and a room's own floor plan is changed only in the room, with the floor plan
  editor, which moves what stands on it; here it can be deleted once no room is on it. Routes:
  `GET` (`q`, `kind` `stock`, `own` or `all`, `page`, `sort` `name` or `id`), `GET /{id}`, `POST`,
  `PUT /{id}`, `DELETE /{id}`. Every change, refused ones too, is in the command log as
  `room model add|save|delete <id> <name>`. Models move between hotels as a pack's `room-models`
  section (`docs/packs.md`): the Packs page's **Make a pack** writes the ones chosen, and
  installing it adds the names a hotel lacks; **Packs** on this tab leads there.
- **Groups** (`/api/admin/content/groups`; a place of its own, under Community): found by name, owner, group or room id. Staff rename a group (as typed, not
  word-filtered), put its badge back to the default, take any member, admin, request or block out,
  or delete it, whatever its size or `Turbo:Guilds:DeletionEnabled`. Each goes through the group's
  grain (`StaffRenameAsync`, ...) as the owner's own change would, the staff member named in the
  log. Deleting needs `guild.delete_any`, the node that deletes any group in the game, rather than
  `content.manage`, and every delete, refused ones too, is in the command log as `group delete
  <id>`. A group with a forum shows it (threads, messages, the last post) and who may read it, post,
  start threads and moderate; the settings are saved through the forum (`PUT
  /api/admin/content/groups/<id>/forum`) under its settings window's own rules (posting allows no more
  than reading, starting threads no more than posting, moderating starts at admins), which takes
  `moderation.tool` as it does in the game. A group without one says its owner opens one by buying
  a forum terminal. The deletion setting and the member cap are left out on purpose: in the client
  `group.deletion.enabled` hides the button from owners and staff alike, and the panel is where
  staff remove an abusive group whatever a hotel has set for its players. Its **Badge parts** tab
  has the badge parts and colours group badges are built from: added under the next id of
  their kind (ids are written into badge codes, so they are never reused), their files or hex
  changed, and read again by the group directory at once.
- **Pets** are edited in **Gamedata > Library > Pets**, where a pet type
  opens from the list of pet bundles as a furniture does. Its popup has the type's palettes (the
  body the info stand names, the rarity breeding weighs, whether the catalogue sells it), the
  lines it says (and the ones every type without lines of its own says), and its bundle. A type
  with palettes or lines and no bundle is listed over the bundles. The routes are still
  `/api/admin/content/pets`, so seeing them takes `admin.content.view` and changing them
  `content.manage`; staff with the library alone see the bundle only. A change reloads the pet
  providers, so pets in rooms use it at once.
- **Bots** have no page of their own: a room's page has **Bots** and **Pets** tabs for those standing in
  it (`/api/admin/rooms/<id>/bots`, `/pets`), which need what the room's settings need. A bot is
  set as its owner's skills could (name, motto, look, lines, roaming, dance; held to `Turbo:Bots`'
  lengths, not word-filtered) through its room grain (`StaffUpdateBotAsync`), so the room sees it,
  or taken back to its owner's inventory; a pet's name, level, energy, nutrition and riding and
  breeding permissions the same way.
- **Chat styles**, the chat bubbles, are edited in **Appearance > Chat bubbles**
  (see [Chat styles](#chat-styles)).
- **Daily tasks**: the tasks a player is given a few of each day at random (`Turbo:DailyTasks`),
  and the bonus ones once those are done. Each is an explore task (rooms other players own, each
  counted once) or a find task (using one of the furni named), rewarding points or a badge. A task
  is checked as the hotel checks it before giving it: one it would skip is refused with why, or
  can be saved off to finish later, and one already on that can't be given is marked. A change
  has the players online read the tasks again at their next one; tasks already given that day
  stay. Deleting one takes the players' tasks of it, unclaimed rewards with them.
- **Quests**: the campaigns and their quests, done in order, one at a time; a campaign with an
  end date is seasonal. The server counts `WEAR_BADGE`, `PET_EAT` and `FRIEND_REQUEST` quests; one
  of any other type is marked, as players can take it but it never moves. Quests are read on
  every use, so a change reaches players at once. Deleting a quest or a campaign takes the
  players' progress on it.
- **Room polls**: a poll is a room's, offered to everyone who enters it until they finish it or
  say no (no is final). Its questions are answered with one choice, several, a line or a text; a
  score poll's choice decides which follow-up comes next (a follow-up names its question, and asks
  after a choice whose category matches). Beside each question is what players answered: each
  choice's count, or the newest texts with who wrote them. Saving keeps a question by its id, and
  its answers with it; a question taken out loses its answers. Polls are read on every entry, so
  a change reaches players at once. A choice question needs two choices, each with a value of its
  own.

It needs `admin.content.view` to look and `content.manage` to change anything.

### Chat styles

Appearance > Chat bubbles (`/appearance/chat-bubbles`). Each chat bubble is a row in `player_chat_styles`: the id the client draws it by, its asset id, who
may speak with it (club members, owners of a bought or NFT style, ambassadors, staff, or no player
for a system style; **Staff may pick it anyway** lets staff past club and ambassadors, not past
owners or system), how it behaves (formatted text, notification), and how it is drawn: its reg points (`reg_points`, as `chat-style-definitions.json` has them) and its
bitmaps (`player_chat_style_bitmaps`, each kept untrimmed: the nine-slice counts from its edges).

The client's style picker and the server go by the same flags (`canUseChatStyle` in nitro-react,
`ChatStyles.CanSpeakWith` here): the picker offers what its user may speak with, and the server says a
line in a bubble its speaker may not use in the normal one. The server takes a changed flag at once;
the picker reads the flags from the chat bundle, so it follows once that is published.

Under the stage the game draws it too: the client's preview host in a frame (`Turbo:Admin:ClientPreviewUrl`,
its `preview.allowed_origins` naming the panel) is sent the draft on every change - each bitmap as saving
would send it, the reg points, the flags, the speaker and the bubble width - and the line says the size it
drew, or why it could not; nothing is saved. Another hotel's bubbles, or a theme's, come in a content
pack (`docs/packs.md`, *Chat styles*).

The stage draws the style picked as a room does: the client's own text renderer and fonts (vendored
from nitro-theme into the panel), the room's bubble widths and chat font sizes, the speaker's head
from the imager (`ImagerUrl`) and their shirt's colour in a coloured bubble, the icon and emblems
where a style has them. Any style is edited or copied: its colours round the wheel and its bitmaps
replaced; its words' face, size and colour; its flags; and every reg point, with guides drawn over
the bubble. The normal bubble (0) stays everyone's, and a style someone owns can't be deleted.

A style has a look - is drawable - once it has reg points, its bubble (`chat_bubble_base`) and its
picture in the picker (`selector_preview`). The pointer is not needed: Habbo ships styles without
one, and the client draws such a bubble with no pointer under it.

Every change builds `habbo-free-flow-chat-com` again (`ChatStyleService`), the drawable styles in
the hotel's order with the library's own bitmaps, as a **template** bundle in
`bundled/templates/` (source `built`), which the publish targets send with the rest and the client
loads from `asset.bundles.templates`. The looks come in from Habbo's client - the chat library
(`generated/habbo-free-flow-chat-com.hab`) of the release of Habbo's HTML client the hotel builds
from: `chatstyles_xml`, each style's `style_<assetId>_regpoints` and bitmaps, and the library's own
bitmaps (its tray and scrollbar) - and are taken in on **Sync &
publish**, under **From Habbo** > **Chat styles**, not on Chat bubbles. That category counts what
taking in the client's styles would do (`GET /api/admin/content/chat-styles/import-client`, which writes
nothing): the styles the hotel lacks, those whose look differs, and those changed here that Habbo
has drawn anew since, each listed with what of its look differs; **Take in** takes them, **Import**
leads to the [Import](#import) page, where another hotel's styles come in, as a pack
(`docs/packs.md`, *Chat styles*) or as the `habbo-free-flow-chat-com` bundle itself, and **Reset to Habbo's**
(`POST /api/admin/content/chat-styles/reset-client`) puts every style the client has back to the
client's own - its look, the hotel's changes replaced, and who may speak with it - leaving the
styles the hotel added itself. Each style taken in is given its
look, and one the hotel lacks is added, but who may speak with a style the hotel has stays as the
hotel set it. A style taken from the client and changed here since is marked *changed* (and has its
own filter): a new release leaves it as it is (`Turbo:Gamedata:ClientChatStyles` = `follow`), and
the category's **Replace the styles changed here too** gives it the client's look again. When
Habbo's client has changes the hotel hasn't taken in, a line over the styles on Chat bubbles says
how many and leads there. Seeing the category needs `admin.content.view` (and Sync & publish
itself, `admin.gamedata.view`); taking in needs `content.manage`. A release with a new chat library
is taken at the end of each asset sync on its own (see `docs/asset-bundles.md`).

The preview pieces (`src/preview`: text, bubbles, avatars, images, the stage) are the panel's own,
for other previews to draw with too.

## Media library

Gamedata > Library > Media finds the images the hotel can show (the image library, the client's own
images, plugins' images), and shows what a field stores for it and where it is shown. New ones are
brought in on the [Import](#import) page. See [media-library.md](media-library.md). Badges'
pictures are the Library's **Badges** tab instead: a page of them at a time, found by code, each
opened to download or delete it. The catalog's pictures and icons are the Catalog's **Images** tab.

## Hotel view

The **Hotel view** page edits the reception players land in: its backgrounds and their timed sets,
the five widget slots, the promos their schedules show and the words on them, with a preview at any
time. Its tabs are **Reception** (the preview beside its slots, backgrounds, look and widgets),
**Promos and news** (promos, articles), **Campaigns** (community goals, bonus rare, expiring pages)
and **Advanced** (every variable). Each view says how it saves: the reception, promos and variables
wait for **Save** and are one change set together; articles and campaigns save as you go. It needs
`admin.gamedata.view` to look and `gamedata.manage` to save; a save is one change set in the
gamedata history. `docs/gamedata.md` has the details.

**Pull from Habbo** reads Habbo's latest external variables and lists each reception variable
(`landing.view.*` and the ones the reception reads besides) that differs from the hotel's, with the
texts its promos name. **Current view**, where it starts, is what Habbo shows now and has scheduled
next: slots, backgrounds, look and the promos in them. **Everything Habbo has** adds every promo it
ever ran, thousands of variables that nothing shows. What you take goes into the draft, a number or
switch kept as one, and is saved with **Save** like any other change. On a hotel with an image
library of its own, the view's pictures it lacks are copied from Habbo as an asset job at once;
players see them once the assets are published. Ticking the hotel's variables that are not among
Habbo's removes those too: promos that are over, and any staff made themselves.

## Import

The **Import** page (Gamedata > Import & packs) takes any file for the hotel, or several at once, dropped anywhere on it: a content pack, a
furni, clothing, effect or pet bundle, the chat bubbles, a picture or a sound, a room, a capture of Habbo's
catalogue, a capture of its reward tracks. Each is read for what is in it, never for a kind chosen for it, and
nothing is kept until **Install** is pressed. Anyone who may see the gamedata, the catalog or the packs, import
rooms or manage the reward tracks has the page; what you may not install is refused with why.

It is the one place these are brought in. Where a file is missing or can be replaced (the Library, a furni's bundle,
the broken assets, the catalog's images, the media library, Rooms, Reward tracks, Chat styles, Packs), the page
has an **Import** or **Replace** button that leads here. One that knows what the file is to be called says so in the
address (`/import?to=throne`, `/import?to=c_images/album1584/ABC.gif`, or a folder, `/import?to=c_images/web_promo/`):
the page shows it, and keeps the first file that fits under that name, or every picture in that folder.

Some uploads stay where they are, as they belong to what is open: a picture uploaded from a field that
shows pictures, which would lose the editor's unsaved changes; a chat bubble's own pieces; a theme's images and
fonts; and a plugin.

Every file gets a card with what it is and what would become of it:

| What is dropped in | What the card shows | What Install does |
| --- | --- | --- |
| A content pack | Its plan, as on the [Packs](#packs) page: staff edits it would replace first, each with the hotel's value beside the pack's | Installs it as ticked |
| A furni bundle | Whether it is new, replaces the hotel's, or is the file the hotel has; the furni it would make, read from the file | Keeps it, and makes the furni and its offer unless unticked |
| A clothing bundle | The same, and the [clothing form](#clothing-dropped-in-by-itself) | Keeps it, and makes the piece unless unticked |
| An effect or pet bundle | The same | Keeps it |
| The chat bubbles (`habbo-free-flow-chat-com`) | The bubbles it adds, and those it draws otherwise with what differs | Takes their looks in. Who may speak with a bubble the hotel has stays as it is |
| A picture or a sound | Where it goes in the asset folder, to change when the file can't say: a picture as small as a badge is one, `icon_<number>.png` is a catalog icon | Keeps it at that path |
| A room's file | What would be built, and what is left out; whose it becomes, its name and its category ([Importing and exporting rooms](#importing-and-exporting-rooms)) | Builds it as a new room |
| A catalogue capture | The plan of [Importing Habbo's catalogue](#importing-habbos-catalogue) | Takes it in, one step to undo |
| A reward track capture | Its tracks, each with a tick | Takes in those ticked ([Reward tracks](reward-tracks.md)) |

A file of Habbo's name is not taken until staff tick that Habbo's goes. One the hotel can't tell is listed with why.
A gamedata file (furniture data, texts, a client config) is pointed to the page it is changed on.

One **Install** does them all, in the order they need each other: bundles, then files, then chat bubbles, then
clothing, then packs, then rooms, then reward tracks, then the catalogue. A file that fails says why and keeps back only what depends on it; **Install**
again does what is left, and makes nothing twice. As with every upload, players see it once the assets are
[published](asset-bundles.md#publishing).

### Clothing dropped in by itself

A clothing bundle only holds pictures: nobody can wear it until a piece names its parts. The card has the form for
one, filled in from the file:

- **Kind**, from its name, else its parts; **Gender**, from the `_M_`, `_F_` or `_U_` in its name.
- **Layers**, the one furthest back first, each with its picture and its colour: the wearer's first, their second, or
  none of theirs. The file does not say which layer takes which, so the first two are a guess to look at.
- **Hides other clothing**: what it covers, such as hair under a helmet. Nothing unless ticked.
- **Who can wear it**: everyone, club members, or only who owns it. Clothing only its owner wears comes from a
  furni that gives it: one the hotel has, or one dropped in with it. Without one the form says that nobody can get
  it yet.

`jacket_M_x` and `jacket_F_x` dropped in together share a form: two pieces, filled in once, given by the same furni.
A file of several pieces has **Add another piece**, each with its own layers.

Clothing the hotel already has gets no form. Its pictures are replaced and its pieces stay; parts the new file adds
can be added to one of them, and parts it no longer has are a warning.

**Make it wearable** unticked keeps the file without a piece. **Library → Clothing → Not wearable yet** lists those, each with the same form.
The bundles the routes below name are kept first, by `POST /assets/upload`, which gives their parts the hotel's numbers.

| Call | Answer |
| --- | --- |
| `POST /import/read` | Multipart `file` and `name` (default: the file's). What the file is, with nothing kept: `{ bundle }` (`kind`, `name`, `inHotel`, `isUnchanged`, `isHabbo`, `furniture`: the draft of a furni, `clothing`: what it draws, `problem`), `{ file }` (`path`, null when staff must say; `isPicture`, `width`, `height`, `inHotel`, `isUnchanged`, `isHabbo`, `problem`), `{ chatStyles }` (`styles`, `added`, `updated`, `isUnchanged`, `items`; needs `admin.content.view`) or `{ gamedata }`. 422 for a file it can't tell. |
| `POST /import/files` | Multipart `file`, `path` and `replaceHabbo`. Keeps a picture or a sound at a path of the asset folder. 204; 400 with why not. Catalog pictures need `catalog.manage`, every other file `gamedata.manage`. |
| `GET /gamedata/clothing/unworn` | The names of the clothing bundles no piece draws from. |
| `GET /gamedata/clothing/bundles/{name}` | What a bundle draws: its `kind` and `gender`, its `parts` with the colour guessed for each, the parts its pieces name that it has `lost`, its `pieces`, and a picture of it and of each layer. |
| `POST /gamedata/clothing` | `{ pieces: [ { bundle, parts: [ { type, number, color } ], kind, gender, club, owned, hides, pieceId } ], furnitureId }`. Makes them as one change of the gamedata history, or adds the parts to `pieceId`; answers `{ ids }`. With `furnitureId`, that furni gives them. |

The other kinds go through routes of their own, which check what each needs: a bundle `POST /assets/upload`
([asset-bundles.md](asset-bundles.md#admin-api)), the chat bubbles `POST /content/chat-styles/import`, a room
`POST /rooms/copies`, and packs and captures those of [Packs](packs.md#routes), the
[catalogue](#importing-habbos-catalogue) and the [reward tracks](reward-tracks.md#panel-api).

## Packs

The **Packs** page (Gamedata > Import & packs) lists the hotel's [content packs](packs.md) and makes new ones: a zip of data for the hotel's own
tables, such as furni, catalog pages, rooms, chat bubbles, achievements and the texts that name them. What a pack
brings is the hotel's from then on, so a pack is not turned off, rolled back or uninstalled. A zip that is a
plugin is refused as a pack, and a pack is refused on the Plugins page, each with the page it belongs on.

The page needs `admin.content.view`. Installing a pack, and seeing its plan, needs the node of each section it
brings, as making one does ([Who may install what](packs.md#who-may-install-what)).

**Import a pack** leads to the [Import](#import) page, which takes the zip and shows its plan, with nothing
installed. First comes what staff choose over, each
with the hotel's value beside the pack's and a tick:

- a row staff changed since the pack gave it takes the pack's value, unless unticked;
- a row of the hotel's own that differs stays, unless ticked;
- a row staff deleted stays deleted, unless ticked.

Then what would become of every other item, by section: added, updated, adopted (the hotel had it, equal),
unchanged, waiting for something the hotel lacks, or refused with why. A pack with rooms asks whose they become
and whether to build without what the hotel lacks. One with catalog pages asks which page the new ones go
under, whether to publish the catalog, and whether to delete the pages it gave before and no longer has.

The list shows each pack's version and when it was installed. Opening one shows what the hotel holds of it, and
**Install again** plans it afresh from the files the server kept: for what waits or was refused, and to bring
back what staff changed or deleted. A newer version is installed by importing its zip.

**Make a pack** writes the hotel's own content into a zip another hotel installs. Tick furni, clothing, catalog
pages, chat bubbles, rooms or anything else a pack takes. Beside the list is what the pack would hold, with
what each row brings along: a clothing furni its clothing and bundles, a page its furni and pictures
([Making a pack from a hotel](packs.md#making-a-pack-from-a-hotel)).

Installs and made packs are in the [command log](#command-log), refused ones included; a plan that goes
through is not. The routes are in [Content packs](packs.md#routes).

## Plugins

The Plugins page lists every plugin the server found: in the plugin folder
(`Turbo:Plugin:PluginFolderPath`) and in `Turbo:Plugin:DevPluginPaths`. For each, its manifest
(name, key, version, author, dependencies), whether it is **loaded**, **failed** (with why: a bad
manifest, a missing dependency, its tables that could not be migrated, an exception as it
started), **off** or **not loaded** yet, and what it added: the client capabilities it registered,
the incoming and outgoing packet headers it handles (`docs/plugin-packets.md`) and the migrations
applied to its tables. A folder whose `manifest.json` can't be read is listed as failed too. A
failed plugin is also at the top of the Overview, with why and what to do (one that names a type,
method or assembly that is gone was built against another server: rebuild it against this one),
for staff with `admin.plugins.view`.

With `admin.plugins.manage`:

- **Reload** loads one plugin again from its folder, as the console's `reload-plugin <key>` does.
- **Rescan** reads the folders again: new and changed plugins load, removed ones unload
  (`reload-plugins`, `:refresh plugins`). It says what it loaded and took away, and names each
  plugin that failed and why; a plugin failing does not make the scan fail.
- **Turn off** unloads a plugin and keeps it off across restarts; **Turn on** loads it again. A
  plugin can't be turned off while a loaded plugin depends on it. What is off is kept in
  `plugins.json` in the plugin folder (`{"Disabled": ["key"]}`), so it travels with the folder and
  can be edited by hand; the next scan or restart reads it.

The code of a plugin whose manifest says `"RequiresRestart": true` starts with the server
(`docs/plugin-loading.md`, "Plugins That Require a Restart"). When it is installed, updated
or turned on while the server runs, its code is checked at once and tagged **waits for a restart**;
the version running, if any, goes on until then. The top of the page names what waits, with
**Restart** for staff with `admin.server.restart`.

**Schedule** lists the plugins' scheduled tasks (`docs/plugin-scheduler.md`): each task's
schedule in words, its last run (when, how long, how it ended and the error), its next run, how
many runs were skipped because the one before was still going, and how many servers have it
loaded. With `admin.plugins.manage`, **Run now** runs one at once without moving its schedule;
a run now goes to the command log.

**Installing a package** is off unless the server sets `Turbo:Plugin:UploadEnabled` to `true`.
A package is a zip with `manifest.json` and the plugin's C# sources (`server/` by default) at its
root, or a zipped plugin folder (`dist/<key>` as a plugin's packaging script builds it): the server
compiles the sources as it loads the plugin (`docs/plugin-loading.md`), and a package holding an
executable file (an assembly, a native library) is refused. A **data plugin** (a theme, texts,
template patches: `docs/plugin-data.md`) is the same zip with no C# source. Who may install which:

| Package | Needs |
| --- | --- |
| A data plugin: no C# source, and only JSON, text, Markdown and PNG, GIF, JPEG or WebP files (or files with no extension) | `admin.plugins.manage` |
| A data plugin with a `gamedata/` folder (external texts or variables) | `admin.plugins.manage` and `gamedata.manage` |
| Anything else: C# sources, any other file (a page or script could run from the address a plugin's files are served at), or one replacing an installed plugin that has code | `admin.plugins.manage` and `admin.plugins.install`, which no wildcard grants: it is server code that runs with the hotel's own access |

The manifest is checked first (it needs `Name`, `Key` and `Version`, its key only letters,
digits, `.`, `_` and `-`), the package is checked for executable files, then what
the package holds against the table, and nothing is written to the plugin folder unless both pass;
a refusal says what it needs. The page always shows **Install**, **Link from GitHub** and
**Uninstall**, greyed out when they need a node the staff member lacks, with a line saying which
and a link to their own page under Access, where **Nodes** grants it. It is installed into `<plugin folder>/<key>`, replacing that
plugin's files if it is installed already, and loaded. `Turbo:Plugin:MaxUploadBytes` (16 MB)
bounds the package, packed and unpacked. A plugin from `DevPluginPaths` can't be replaced this way.

Every install keeps the version it replaces, zipped, in `<plugin folder>/.versions/<key>/`
(the newest `Turbo:Plugin:KeepVersions`, 3); the plugin's **Earlier versions** roll back to one,
through the same checks (a data plugin's with `admin.plugins.manage`), and the version rolled back from is kept in turn. A new version that does
not load is taken out again and the one it replaced put back, with why it failed. A manifest may
say which plugin API it was built for (`ApiVersion`); a server takes `PluginApi.OLDEST` to `PluginApi.VERSION` and refuses any other,
saying both. Both are 1: no plugin outside this project has been published, so the API stays 1
while it changes, and counts up from the first one that is. The hotel's own plugin (`hotel`, staff's
patches), whose manifest the server writes, is stamped with the server's API as it loads.

**Linked from GitHub**: a plugin can be installed from a GitHub repository's releases and kept up
to date. Link one by its URL (`https://github.com/owner/repo`) or `owner/repo`, following its
newest release or one tag, with an optional token for a private repository (sealed on disk with
`Turbo:Plugin:SecretKey`, or a `.plugin-key` made once beside the plugins; the panel only says a
token is set). What is installed is the plugin's sources at the release's tag (GitHub's source
archive of the tag, never a built asset): the folder of the repository holding the plugin's
`manifest.json`, the one named on the link (**Folder**) or, when it names none, the only one; it is
installed as an uploaded
package is, so linking, updating and rolling back need what installing needs. Every
`Turbo:Plugin:UpdateCheckMinutes` (60; 0: only on request) the links are checked and a newer
release shows as **Update available**; a link set to update on its own installs it then, except a
release staff rolled back from. **Check now** (with `admin.plugins.manage`) and **Update** run as
a job, with its steps and log on the page. `Turbo:Plugin:AllowedSources` limits the GitHub owners
plugins may be linked from (empty: any); `Turbo:Plugin:GitHubApiUrl` points at GitHub Enterprise.
A plugin repository needs no release build: a tag of its sources is a version. Links are kept in `plugins.json` under `Sources`.

**Uninstalling** a plugin (with `admin.plugins.uninstall`, which no wildcard grants) starts with a
dry run of what would go: its folder and the earlier versions kept of it, the GitHub links it was
installed from, and its data with how much of each:

- its **tables**: every table whose name starts with its manifest's `TablePrefix`, with their rows,
  and its migrations' history (`__EFMigrationsHistory_<prefix>`). Never a table the hotel's own
  model maps, nor one of another installed plugin whose prefix starts with this one's
  (`bug_` and `bug_report_`). A prefix that is empty or more than letters, digits and `_` matches
  nothing.
- its **settings** overridden on the Settings page. The settings know a plugin's config classes
  only while it is loaded, so for a plugin that is off or failed none are listed (the dry run says
  so): turn it on first to have them deleted too.
- the **grants** of its permission nodes and meta keys to groups and players: `plugin.<key>.*` (its
  panel nodes) and `<key>.*` (an `IPermissionNodeSource`'s prefix is the plugin id), wildcards and
  denials included, unless core uses that root.

Then one of two:

- **Uninstall, keep data** unloads it and deletes its folder, kept versions and links, and takes it
  out of `plugins.json`. Its tables, settings and grants stay: installing it again picks them up
  (its migrations are applied already, its settings and grants apply as it loads).
- **Uninstall and delete data** does that, then drops its tables, puts its settings back (each
  written to the settings history) and takes its grants away through the permission groups and
  players, so each removal is in the permission audit and reaches the players online.

Either needs the plugin's key typed again. **Download SQL** first writes its tables (each dropped
if there, created as it is now, and its rows inserted) to a file to keep. An uninstall is refused
while the plugin is loading or reloading, while a package is being installed (an update from a
link included), while another installed plugin depends on it, and for a development plugin
(`DevPluginPaths`: take it out of the list instead). Deleting data is refused when part of it
could not be looked at.

Every action on the page, refused ones included, is written to the command log as `plugin
<action> <key>` (`plugin source add owner/repo`, `plugin update owner/repo`, `plugin rollback key
version`, `plugin uninstall key delete-data`, `plugin export key`, ...) from the `panel`, whoever takes it.

## Server settings

The **Settings** page lists every option of every config section: its value, where that comes
from (its default, `appsettings.json`, the panel, or the environment) and whether a restart is
waiting on it. Staff with `settings.manage` override a value there. Most apply after a restart,
those marked **applies now** at once; the environment always wins over the panel; secrets can be
replaced but are never shown; what the panel stands on (its own address, the database) and what
names a program, a file or a folder of the server is changed only in the files and the environment. `docs/settings.md` has the details.

## The client

The **Client** page (Server → Client) builds and publishes the hotel's client. **Release** has the one that
is live, with its packet ids, and the git repository and branch the server builds the next one from, when you press
**Build and deploy** or at every push. Below it are the **Targets** it goes to: a folder on this server, or a web
host over SFTP, FTPS or FTP. Each deploy gives the client and the hotel new packet ids and a new encryption key.
`admin.settings.view` to see it, `settings.manage` to change anything, and `admin.client.repository` too to choose
the repository. [Client Releases](client-releases.md) has the steps, the settings and the routes;
[Packet Ids](packet-ids.md) what the ids are.

## Updating the hotel

The **Updates** page (Server → Updates) updates the hotel: the server with this panel and the site, which are one version.
It works on [a Linux server of your own](linux-server.md), and [on Ploi](../scripts/ploi/README.md#updates) with a second
daemon. The game client and its imager have [a page of their own](#the-client).
It needs `admin.server.update`, which no wildcard grants: the owner gives it on purpose, to themselves or to whoever
needs it.

- **The hotel** says which version is live, what is new and what came with it. **Update now** starts the update, and
  **Check now** looks right away instead of within five minutes.
- **While one runs**, the page shows its steps and its log: building, checking your plugins and your database, the
  countdown (with **Call it off**), the backup, migrating and starting. It goes on by itself when the server is back.
  [How an Update Goes](linux-server.md#how-an-update-goes) says what each step does.
- **Needs your yes**: the new version would not load a plugin you have, or deletes data. **Update anyway** goes on.
- **Automatic updates**: whether a new version goes live by itself, and at any time or only at one you choose.

A panel that is open in a browser when a newer one goes live says so at the top, with a button to load it. What you
were doing goes on working until then.

The server doesn't update itself. It writes what staff ask for to `.deploy/updates/request.json`, and the updater beside
it (`scripts/linux/deploy.sh`, started by `turbo-deploy.path`, or on Ploi by the daemon `scripts/ploi/update.sh --listen`)
takes it from there. A request only asks for the newest version: which repository and branch that comes from is in a file
only root can write, and on Ploi in the site's environment. Where nothing listens, the page says so.

What staff ask for or change is in the command log as `update`, from the panel. The routes are `GET` and
`POST /api/admin/updates` (`{ "anyway": false }`), `POST /api/admin/updates/check`,
`PUT /api/admin/updates/automatic` (`{ "enabled": true, "at": "05:00" }`) and `GET /api/admin/updates/logs/{name}`.

## Database backups

The **Database** page (Server → Database) backs up the tables you choose as one `.sql` file to
download. It needs `admin.database.backup`, which no wildcard grants: a backup holds everything in
its tables, private messages, login tickets and the settings' secrets among them. The owner gives it
on purpose, to themselves or to whoever needs it.

- **Choose the tables.** Every table of the database is listed with its rows and size. On MySQL the
  rows are the database's own estimate, marked `≈`. Find tables by
  name; **Choose all** or the tables found add to what is chosen already.
- **Build backup** writes them on the server, then the panel downloads the file. A large database
  takes a while: it runs as a job (see `JobWaitSeconds`), so the panel's proxy does not cut it off.
  One backup is built at a time, and none while space is freed up.
- **The file** starts with `SET NAMES utf8mb4`, `SET TIME_ZONE = '+00:00'`,
  `SET SQL_MODE = 'NO_AUTO_VALUE_ON_ZERO'` and `SET FOREIGN_KEY_CHECKS = 0`. Then, for each table,
  `DROP TABLE IF EXISTS`, its `CREATE TABLE` as `SHOW CREATE TABLE` gives it, and its rows in
  `INSERT` statements of up to `Turbo:Database:DumpStatementKb`. Running it
  (`mysql <database> < file.sql`, or an import in your database tool) puts those tables back as they
  were and leaves every other table alone. Every table is read in one consistent snapshot, so tables
  that refer to each other match.
- **Ready to download** lists the backups still on the server: download one again, or delete it.
  Each is kept `DatabaseBackupKeepMinutes` after it is built, then deleted; stopping or restarting
  the server deletes them too. The files are in `DatabaseBackupDirectory`, readable by the server's
  own user only.

A backup is what the database holds. What a grain has not written yet (a room's furni moved in the
last seconds) is not in it, as it would not be in `mysqldump`'s. For a backup of a whole hotel,
your host's database backups or `mysqldump` work as well and need no panel. Each update of the server makes
one of its own, with the hotel closed ([Database](database.md#backups-before-an-update)); this page doesn't list those.

### Freeing up space

A table's file never shrinks by itself: the room deleted rows leave is kept for that table's new rows.
**Free up space**, at the foot of the Database page, gives it back to the disk. It lists the tables with
10 MB or more to give back, all ticked, and rebuilds those you leave ticked one after another
(`OPTIMIZE TABLE`). It runs as a job too, and then says what each table gave back.

- **The hotel can stay open.** Each table is locked for a moment as its rebuild starts and ends. The
  disk needs room for a copy of the table meanwhile, so do a big one in a quiet hour.
- **A table somebody goes on using is left as it was**, and the page says so: the rebuild waits
  `Turbo:Database:OptimizeLockWaitSeconds` for it, since everyone else who asks for the table waits
  behind it. Any other table that fails is left as it was too, and the rest still have their turn.
- **When to use it:** after much was deleted, as when an update deletes old
  [gamedata](gamedata.md#how-it-works). A table that fills up again at once gains nothing.

Every backup built (with its tables), downloaded or deleted, and every table whose space was freed up, is in
the command log as `database`, from the panel. The routes are `GET /api/admin/database/tables`, `GET` and
`POST /api/admin/database/backups` (`tables`), `GET /api/admin/database/backups/{id}/file`,
`DELETE /api/admin/database/backups/{id}` and `POST /api/admin/database/optimize` (`tables`).

## Commands

| Command | Who | What |
| --- | --- | --- |
| `adminsetup` | A player with `admin.panel` and no passkey yet | Prints a link to make their first passkey. |
| `adminsetup <name>` | Server console, or a player with `admin.passkeys.reset` | Prints a setup or reset link for that player. |

## Configuration

All settings live under `Turbo:Admin`. On Ploi, the `.env` names in the right-hand column set
them.

| Setting | Default | Ploi `.env` | Meaning |
| --- | --- | --- | --- |
| `Enabled` | `false` | `TURBO_ADMIN_ENABLED` | Turns the API on. |
| `PanelUrl` | `http://localhost:5173` | `TURBO_ADMIN_PANEL_URL` | The panel's address: passkey domain, setup links, allowed browser origin. |
| `PasskeyRpId` | the `PanelUrl` host | `TURBO_ADMIN_PASSKEY_RP_ID` | Binds passkeys to a parent domain (`example.com`) instead. Every subdomain could then ask for them; leave it empty unless you need that. |
| `SetupLinkHours` | `24` | | How long a setup link works. |
| `SessionHours` | `12` | | How long a sign-in lasts. |
| `MaxSessionsPerPlayer` | `5` | | Sessions per person; signing in past it ends their oldest. |
| `SignInAttemptsPerMinute` | `10` | | Sign-in and setup requests per address per minute. |
| `CeremonyMinutes` | `5` | | How long the browser has to answer a passkey prompt. |
| `MaxCommandLength` | `1000` | | The longest command line the console accepts. |
| `RoomSearchPageSize` | `25` | | Rooms per page on the Rooms page. |
| `RoomModelsPageSize` | `50` | | Room models per page on the panel's Room models page. |
| `RoomSearchMaxLength` | `64` | | The longest room search text; longer text is cut. |
| `PlayerSearchPageSize` | `25` | | Players per page on the Players page. |
| `CommandLogPageSize` | `50` | | Entries per page on the Command log page. |
| `ChatlogPageSize` | `100` | | Lines per page on the Chat log page; a line in context shows half as many on each side. |
| `RoomVisitsPageSize` | `100` | | Visits per page on the Room visits page. |
| `SanctionsPageSize` | `50` | | Bans and cautions per page on the Sanctions page. |
| `ReportsPageSize` | `50` | | Reports per page on the Reports page. |
| `JobWaitSeconds` | `3` | | How long a request for long work (a catalog reset, rollback, restore from a file, import or publish) waits before it answers `202` and the panel asks after it at `GET /api/admin/jobs/{id}`. Keep it well under the proxy's timeout. |
| `JobKeepMinutes` | `30` | | How long a finished job's answer is kept for whoever started it. |
| `DatabaseBackupDirectory` | the system's temporary folder, `turbo-backups` | | Where the Database page writes a backup before it is downloaded. A relative path is under the server's own folder. Point it at a disk with room for the tables you back up. |
| `DatabaseBackupKeepMinutes` | `60` | | How long a backup is kept on the server to download, then deleted. |
| `CatalogRestoreMaxMegabytes` | `100` | | The largest file the catalog's Backups view restores from: a backup's downloaded file, JSON, gzipped or not. |
| `MessagesPageSize` | `100` | | Messages per page on the Messages page. |
| `CurrencyLogPageSize` | `100` | | Changes per page on the Currency log. |
| `PerformanceSampleSeconds` | `10` | | How often the Performance page's figures are taken. |
| `PerformanceHistoryHours` | `24` | | How many hours of figures are kept, in memory. |
| `PerformanceMaxPoints` | `360` | | The most points a Performance chart is sent; longer ranges are merged into this many. |
| `CatalogLayouts` | the client's layouts | | The page layouts the catalog editor offers, besides any a page already uses. |
| `CatalogFurnitureSearchLimit` | `25` | | Items the catalog editor's item picker lists at once. |
| `CatalogBuilderItemLimit` | `500` | | Items a catalog page builder's preview lists at once. |
| `ClientLoginUrl` | empty | `TURBO_ADMIN_CLIENT_LOGIN_URL` | The client's login address with `{ticket}` where the ticket goes, e.g. `https://hotel.example.com/client?sso={ticket}`. Set, a new ticket also comes as a login link, and an image address in the external variables that names no host is read under it. |
| `ClientPreviewUrl` | empty | `TURBO_ADMIN_CLIENT_PREVIEW_URL` | The client page the panel draws previews in with the game's own windows (the client's `?preview` host), e.g. `https://hotel.example.com/client`. Empty uses the page of `ClientLoginUrl`. The client takes a preview only from an origin its `preview.allowed_origins` external variable names: set it to the panel's origin (`PanelUrl`). |
| `ImagerUrl` | empty | `TURBO_ADMIN_IMAGER_URL` | The nitro-imager the panel draws avatars with, e.g. `https://imager.example.com`: the speakers' heads in the chat style previews. It must serve images to other sites (nitro-imager does). Empty, previews draw no avatars. The Client page sets it for an imager [the hotel builds](client-releases.md#the-imager). |
| `TicketMaxLifetimeDays` | `365` | | The longest a ticket from the panel can work for, short of never. |
| `RoomAlertMaxLength` | `500` | | The longest room alert the panel sends. |
| `RoomMuteMaxMinutes` | `60` | | The longest the panel mutes a player in a room. |
| `LiveBatchMs` | `1000` | | How long the live stream gathers changes before sending them. |
| `LiveHeartbeatSeconds` | `25` | | How often a quiet live stream sends a keep-alive and checks the session. Keep it under your proxy's read timeout (nginx 60s, Cloudflare 100s). |

Where the API listens is the web host's setting, `Turbo:WebApi:Url` (`TURBO_WEBAPI_URL`, default
`http://127.0.0.1:8090`), shared with the public API and the gamedata.

The panel itself has one build setting, `VITE_API_URL`. Leave it unset, so the panel calls
`/api/admin` on its own address. Set it only if Turbo's web host is on a different origin (the
panel adds `/api/admin` itself); `PanelUrl` must then still be the panel's address.

## Live updates

The panel keeps one stream open to the API (`/api/admin/live`, server-sent events) and fetches a page's
data again when the hotel says it changed, instead of asking every few seconds:

| What happens in the hotel | What the panel fetches again |
| --- | --- |
| A player logs in or their connection goes | The dashboard, that player's page, any player list showing them |
| A room loads, unloads or changes its settings | The dashboard, that room's page, any room list showing it |
| A player enters or leaves a room | The same, and that player's page |
| A player is banned or their ban is lifted | That player's page, and any player list showing them |
| Maintenance or a shutdown is scheduled, starts or is called off | The dashboard |
| What a player holds changes | Their permissions page, and the staff list |
| A call for help is sent, picked, let go, closed or taken back | The bell, and for staff with `moderation.tool` the reports and the report open |
| An approval is asked for, decided, expires or is carried out | For staff with `admin.approvals.view`, the Approvals list, the request open and the count in the menu |

Changes are gathered for a second (`LiveBatchMs`), so a busy hotel sends one message a beat rather
than one per footstep. Staff are only told the room and player ids they may see: someone without
`admin.rooms.view` hears that the dashboard moved, not which room. While the stream is up the
dashboard shows **LIVE**, and pages still ask once a minute for what no change is sent about (memory,
uptime, room bans, a ban running out). If the stream drops, the panel goes back to asking every 10 to 15
seconds and reconnects on its own. When it is back, it fetches what is on screen once to catch up.

A stream is checked at every keep-alive (`LiveHeartbeatSeconds`): signing out, the session
expiring or losing `admin.panel` ends it.

The stream turns nginx's buffering off itself (`X-Accel-Buffering: no`), so the `/api/admin/`
block needs nothing extra. Its keep-alive comes well inside nginx's 60-second `proxy_read_timeout` and
Cloudflare's 100-second limit. The hotel runs as one server today; the stream only hears about
players connected to the server the panel talks to.

## Songs

The trax songs that song disks play (see [sound.md](sound.md)) are the hotel's own data: there is
no stock list, so a hotel adds the songs it sells. The API is under `/api/admin/songs`. Reading needs
`admin.catalog.view`; adding, changing and removing need `catalog.manage` as well, since songs are
what the catalog's song disk offers sell.

| Request | Answer |
| --- | --- |
| `GET /api/admin/songs` | `{ "songs": [ { "id", "name", "author", "length", "official", "discs", "code" } ] }`, by id |
| `GET /api/admin/songs/{id}` | one song, the same fields and `"track"`; 404 when there is none |
| `POST /api/admin/songs` | adds a song from `{ "name", "author", "track", "length", "official", "code" }`; answers it as `GET /api/admin/songs/{id}` does |
| `PUT /api/admin/songs/{id}` | replaces a song's fields with the same body; 404 when there is none |
| `DELETE /api/admin/songs/{id}` | 204; refused (400) while any disk carries the song |

- `length` is in seconds. The client is sent milliseconds, and a jukebox moves on to its next
  disk when a song's length is up, so it has to match the track.
- `track` is the trax track in the client's own format (what the client's sound machine plays);
  the server stores and sends it and never reads it.
- `discs` is how many song disks carry the song, placed, in an inventory or in a jukebox.
- `code` is optional: an official song's catalog code, unique, which may not begin with a digit
  (the catalog's song disk page reads a product parameter beginning with one as a song id).
  `null` when the song has none.
- A refusal is `400` with `{ "message" }` saying why (no name, no track, a length of zero, a taken
  code); missing rights are `403`.

**Selling a song.** A song disk offer gives the `song_disk` furni (floor, category 8, "trax
song"), with the song's id as the product's extra parameter; buying one writes that id onto the
disk. The song disk page layout (`soundmachine`) plays a preview from the same parameter. A code
in the parameter instead of an id works for that preview only: the disk itself needs the id.

## Vouchers

The **Vouchers** tab of the catalog (`g u`) manages codes players type in the catalogue's voucher box for
credits, another currency, furniture and a badge, in any mix. A player redeems a voucher once;
**Uses in all** limits how many players may, and it is never exceeded, even with two silos redeeming
at the same moment. **Make many** makes a batch that gives the same, each with its own random code
after a prefix, and lists the codes to copy or download. Opening a voucher shows who redeemed it.
The API is under `/api/admin/vouchers`. Reading needs `admin.catalog.view`; adding, changing and removing
need `catalog.manage` as well.

| Request | Answer |
| --- | --- |
| `GET /api/admin/vouchers?q=&page=` | `{ "vouchers": [ { "voucher", "furnitureName" } ], "total", "pageSize", "canManage" }`, newest first; `q` matches the code or note |
| `POST /api/admin/vouchers` | adds a voucher from `{ "code", "credits", "currencyTypeId", "currencyAmount", "furnitureDefinitionId", "furnitureQuantity", "badgeCode", "maxUses", "expiresAt", "enabled", "note" }` |
| `PUT /api/admin/vouchers/{id}` | replaces a voucher's fields with the same body |
| `POST /api/admin/vouchers/generate` | `{ "count", "prefix", "voucher" }` makes `count` vouchers; answers `{ "vouchers" }` |
| `DELETE /api/admin/vouchers/{id}` | 204, and its redemptions go with it; 404 when there is none |
| `GET /api/admin/vouchers/{id}/redemptions` | `{ "redemptions": [ { "playerId", "playerName", "redeemedAt" } ] }`, newest first |

- Codes are letters, digits, `-` and `_`, kept in capitals. Players can type one in any case and
  with spaces. Generated codes never hold I, L, O or W (nor 0 and 1), as the client's voucher box
  tells players.
- `maxUses` is `null` for any number of players; `expiresAt` is UTC, `null` for never. A voucher
  that is off, expired or used up is refused just like an unknown code.
- A refusal is `400` with `{ "message" }`. Reasons: a taken or malformed code, a voucher that gives
  nothing, a currency or furniture there isn't, more than `MaxFurnitureQuantity` furniture, or uses
  set below what it has had.
- In the client, a voucher that gives furniture alerts with the furniture's name and description
  (its `PublicName`, else its name); otherwise it gives the plain "redeemed" alert. Credits and
  currencies are credited under `voucher:<id>:credits` and `voucher:<id>:currency`, so a retry never
  pays twice.
- A player who gets `Turbo:Catalog:Vouchers:FailuresPerHour` codes wrong in an hour (10) has every
  code refused until the hour is up. The other settings under `Turbo:Catalog:Vouchers` are
  `GeneratedCodeLength` (10), `MaxFurnitureQuantity` (50), `GenerateMax` (1000), `PageSize` (50)
  and `RedemptionsListed` (200).
- Deleting the furniture definition or currency a voucher gives leaves the voucher. It then gives the rest.

## Recycler

The **Recycler** tab of the catalog is the recycler's prize table: what a player gets for the
furni they put in. The table has levels, numbered 1 to 8 as the client draws its stars, each
with its odds and the furni it gives. A recycle rolls the levels from the rarest down, one in a
level's odds, and gives a furni of the first that comes up, or of the lowest level when none
does. A change is used by the next recycle. With no level that has a furni the hotel can give,
players are told the recycler is closed.

A level's panel shows its furni, takes another by classname or id, and changes its odds.
Deleting a level deletes its prizes. A pack brings levels and prizes too
([Content packs](packs.md#the-recycler)): a prize whose furni the hotel lacks is marked **not
in this hotel** and given by no recycle, and the prizes of a level the table has no odds for
are listed apart, as **Prizes without a level**, with a button that adds the level.

The API is under `/api/admin/recycler`. Reading needs `admin.catalog.view`; changing needs
`catalog.manage` as well.

| Request | Answer |
| --- | --- |
| `GET /api/admin/recycler` | `{ "levels": [ { "id", "level", "odds", "prizes": [ { "id", "level", "furni", "known", "name" } ] } ], "unlevelled": [ prizes ], "canManage" }`, lowest level first |
| `POST /api/admin/recycler/levels` | adds a level from `{ "level", "odds" }`; answers `{ "id" }` |
| `PUT /api/admin/recycler/levels/{id}` | changes a level's odds, with the same body; its number stays |
| `DELETE /api/admin/recycler/levels/{id}` | 204, and its prizes go with it; 404 when there is none |
| `POST /api/admin/recycler/prizes` | adds a furni to a level from `{ "level", "furni" }`; answers `{ "id" }` |
| `DELETE /api/admin/recycler/prizes/{id}` | 204; 404 when there is none |

- `known` is false for a prize whose classname no furni of the hotel has; `name` is the furni's
  display name.
- A refusal is `400` with `{ "message" }` saying why: a level outside 1 to 8, odds under 1, a
  number another level has, a furni that is a prize of the level already.

## Things to know

- **The database is migrated when Turbo starts** (`Turbo:Database:Migrate`, `Auto` by default; see
  [database.md](database.md)), so new code never meets an old schema. With `Migrate` set to
  `Check` or `Off`, apply the migrations first (`Turbo.Main migrate`, or your deploy step): for
  example `AddTicketExpiry` adds the column login reads, and without it **every game login
  fails** with "Unknown column 'expires_at'".

- **Changing the panel's domain** invalidates every passkey, since each passkey belongs to one
  domain. After moving, send everyone a setup link.
- **A server restart** changes nothing for the panel. Passkeys, sessions and open setup links are stored
  in the database (links and sessions by hash only) and keep working.
- **Passkey types.** Phones, laptops (Face ID, Touch ID, Windows Hello) and current security keys
  all work. Some very old security keys can't store the kind of passkey the panel uses
  (discoverable passkeys, so no name is needed); use another device for those staff.
- **Logging.** Turbo's log records every passkey setup and every link an admin makes, with who made
  it. Console commands go to the command log like in-game ones.

## Troubleshooting

| Symptom | Cause and fix |
| --- | --- |
| Opening `/login` (or any page but `/`) directly gives a 404 | Ploi's own `location /` block is still in the site's nginx config, or `nginx -t` fails and nginx is running the old config. See step 3 of the Ploi setup. Behind Cloudflare, a 404 cached from earlier: purge it ([cloudflare.md](cloudflare.md)). |
| The panel can still be reached at the server's own address | The site doesn't include the Cloudflare-only rule, or the reload failed. See [cloudflare.md](cloudflare.md). |
| "Cannot reach the admin API" | The API is off or unreachable. Check `TURBO_ADMIN_ENABLED=true`, that Turbo is running, and the nginx `/api/admin/` `proxy_pass` address. If Turbo's log says **"Web host could not listen on ..."**, something else holds that port: the hotel kept running without the panel. Free the port or change `TURBO_WEBAPI_URL`, then restart Turbo. |
| The passkey prompt fails with a security or domain error | The panel is opened at an address other than `TURBO_ADMIN_PANEL_URL`, or without HTTPS. Use the exact panel address, over HTTPS (or `localhost`). |
| "You do not have access to the admin panel" | The passkey works, but the player lacks `admin.panel`. Grant it. |
| "That setup link has expired or was already used" | Links work once, for 24 hours. Make a new one. |
| "Too many attempts" | The per-address sign-in limit. Wait a minute. Behind Cloudflare, check that nginx restores the real client address. |
| "<name> has permissions you don't, so you can't set up their passkey" | The guard above. Ask someone with at least that player's permissions, or use the server console. |
| Signed out unexpectedly | The session expired (12 hours), it was ended on the Account page or by a sign-in past `MaxSessionsPerPlayer`, or `admin.panel` was removed. |
