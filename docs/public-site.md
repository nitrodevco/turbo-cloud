# Public site

- [Introduction](#introduction)
- [How it works](#how-it-works)
- [Setting it up locally](#setting-it-up-locally)
- [Setting it up in production (Ploi)](#setting-it-up-in-production-ploi)
- [Accounts in the admin panel](#accounts-in-the-admin-panel)
- [Configuration](#configuration)
- [The public API](#the-public-api)
- [Things to know](#things-to-know)

## Introduction

The public site is the hotel's front door, on its own domain (for example `example.com`), apart
from the admin panel. People:

1. **sign in with Discord.** Anyone with a Discord account can sign in.
2. **choose their name the first time.** The site suggests their Discord name, fitted to Turbo's
   name rules, and checks names as they type. They also pick a gender, and get that gender's
   default look. This makes their player. With the [new user flow](onboarding.md) on, the client
   then offers only the starter room, as they have a name already.
3. **press Play.** The client opens inside the page, from its own subdomain (for example
   `play.example.com`), logged in with a fresh login ticket.

It has two parts:

- **`turbo-web`**, a React app built to static files;
- **the public API** inside the Turbo server (`Turbo:Web`). Its routes are under `/api/public`
  on the hotel's web host (`Turbo:WebApi`, `127.0.0.1:8090` by default), which also serves the
  admin API under `/api/admin`. The public domain's nginx passes on `/api/public/` and
  `/api/plugins/` only, so it can reach nothing of the panel.

## How it works

- **Signing in.** `/api/public/auth/discord` sends the browser to Discord. The request asks for the
  `identify` scope only (id and username, no email). A random state goes along and is also kept
  in a cookie. Discord sends the person back to `/api/public/auth/discord/callback`, where the server
  checks that the two match, so no other site can finish a sign-in in someone's browser.
  - **Discord account already linked to a player:** they are signed in.
  - **Otherwise:** they go to `/welcome` to choose a name. They have `SignUpMinutes` to do it.
  - **Something goes wrong:** they go back to the front page with the reason. They may have said
    no on Discord, taken too long, or registration may be closed.
- **A sign-in to the site** is a random token in an `HttpOnly` cookie, kept as a SHA-256 hash in
  `web_sessions`, for `SessionDays`. It signs in to the site only. The game is a separate login.
- **Play** issues a ticket that works once, for `PlayTicketMinutes`, and opens `ClientUrl` with
  it in a frame. Each Play replaces the player's previous ticket, the same one-per-player ticket
  as the panel's **Login ticket** card, so a ticket issued from the panel is replaced too. A
  banned player is told so instead of getting a ticket. A plugin's play policy may refuse Play too
  (403 `{"message": "...", "redirectUrl": "..."}`, no ticket): the site shows the message and offers
  the address (`docs/plugin-web-routes.md` §3).
- **Links.** `player_discord_links` ties one Discord account to one player. The player's Discord
  username is refreshed on each sign-in. Signing up here makes the link; an admin can make theirs
  while being set up instead ([The first admin](admin-panel.md#4-the-first-admin)).

A name follows the same rules as the panel's **New player**: 3 to 15 letters, digits and
`- = ? ! @ : . , _`, not starting with `@`, and nobody else's, whatever the capitals. When their
Discord name doesn't fit, the suggestion drops the characters that aren't allowed. If that name is
taken, a number is added to it, and `Player` is the last resort. People can always type their own.

## Setting it up locally

1. Apply the migrations. The server applies them when it starts ([database.md](database.md));
   to do it ahead of time, run `dotnet run --project Turbo.Main -- migrate`.

   `AddPublicSite` adds `player_discord_links` and `web_sessions`. The `AddTicketExpiry` migration
   before it adds `security_tickets.expires_at`; without it, every game login fails.
2. **Make a Discord application** at <https://discord.com/developers/applications>. Under
   **OAuth2**:
   - copy the **Client ID** and reset the **Client Secret**;
   - add the redirect `http://localhost:5175/api/public/auth/discord/callback`.
3. **Configure Turbo** in `appsettings.Development.json`:

   ```json
   "Web": {
       "Enabled": true,
       "ClientUrl": "http://localhost:3000/?sso={ticket}",
       "Discord": { "ClientId": "...", "ClientSecret": "..." }
   }
   ```

   Put it under `Turbo`. Keep the secret out of the repository: use your local settings file or
   the `TURBO__Turbo__Web__Discord__ClientSecret` environment variable.
4. **Run the site:**

   ```bash
   cd turbo-web
   yarn install
   yarn dev        # http://localhost:5175, /api proxied to 127.0.0.1:8090
   ```

## Setting it up in production (Ploi)

The site has a Ploi site of its own on the public domain, next to the Turbo site and the panel
site. Like the panel, it is built by the Turbo site, with the server.

1. **On the Turbo site,** add to the **Environment** tab, then deploy, and restart the hotel if it was running
   (`bash scripts/ploi/restart.sh`):

   ```
   TURBO_WEB_ENABLED=true
   TURBO_WEB_SITE_URL=https://example.com
   TURBO_WEB_HOTEL_NAME=Turbo
   TURBO_WEB_CLIENT_URL=https://play.example.com/?sso={ticket}
   TURBO_DISCORD_CLIENT_ID=...
   TURBO_DISCORD_CLIENT_SECRET=...
   ```

   The Discord application's redirect must be `https://example.com/api/public/auth/discord/callback`.
   That is `TURBO_WEB_SITE_URL` plus `/api/public/auth/discord/callback`, exactly. Apply the migrations
   before the first sign-in.
2. **The site** is created in Ploi for `example.com`, without a repository. Set it up
   like the panel site ([admin-panel.md](admin-panel.md#2-the-panel-site)):
   - a certificate;
   - nginx from `turbo-web/scripts/ploi/nginx.conf`, with the `root`
     (`/home/ploi/ws.example.com/.deploy/www/site/current`, in the Turbo site's folder), the `proxy_pass` of its
     `/api/(public|plugins)/` block (`http://127.0.0.1:8090`, the web host's `TURBO_WEBAPI_URL`)
     and the hosts in its `Content-Security-Policy` set to yours. Keep that block to those two
     prefixes: `/api/admin` on the same host is the panel's.
   Delete Ploi's own `location /` block here too.
3. **The client's host must allow being framed by the site.** Its nginx sends
   `Content-Security-Policy: frame-ancestors https://example.com` and no
   `X-Frame-Options: DENY`/`SAMEORIGIN`. Otherwise the browser shows an empty frame and the
   console says it "set 'X-Frame-Options' to 'sameorigin'". Ploi's default site config sends that
   header, so in the client site's NGINX configuration replace
   `add_header X-Frame-Options "SAMEORIGIN";` with
   `add_header Content-Security-Policy "frame-ancestors https://example.com" always;`. The client
   must also log in with the ticket from its address (`?sso=`).
4. **Behind Cloudflare,** follow [cloudflare.md](cloudflare.md) for this site as for the panel.
   Without the real visitor address, everyone shares one sign-in rate limit.

## Accounts in the admin panel

Players made on the site are ordinary players. In the panel, staff with `admin.players.view` can:

- find them by Discord username (the **Discord** search mode);
- see a **Discord** badge in the list;
- see on their page which Discord account they sign in with and since when, and how many site
  sign-ins they have.

Staff with `admin.accounts.manage` can also, for themselves or for a player whose every
permission they hold:

- **sign them out of the site everywhere.** This ends their site sign-ins. Their Discord link and
  game sessions stay.
- **unlink Discord.** This also ends their site sign-ins. Signing in with that Discord account
  again then starts a new player, and the player can still log in with a ticket. To stop someone
  playing, ban them: the site then refuses Play.

Creating players and issuing tickets in the panel work as before, for players with or without
Discord. See [admin-panel.md](admin-panel.md#creating-players).

## Configuration

All settings live under `Turbo:Web`.

| Setting | Default | Ploi `.env` | Meaning |
| --- | --- | --- | --- |
| `Enabled` | `false` | `TURBO_WEB_ENABLED` | Turns the API on. |
| `SiteUrl` | `http://localhost:5175` | `TURBO_WEB_SITE_URL` | The site's address. Discord sends people back to it, sign-ins end on it, and cookies are marked secure when it is https. |
| `HotelName` | `Turbo` | `TURBO_WEB_HOTEL_NAME` | The hotel's name, shown on the site. |
| `ClientUrl` | empty | `TURBO_WEB_CLIENT_URL` | The client's address with `{ticket}` where the ticket goes. Empty, Play says the hotel can't be opened. |
| `AvatarImageUrl` | empty | `TURBO_WEB_AVATAR_IMAGE_URL` | A picture of a player's look, with `{figure}`. Empty shows their initials. |
| `RegistrationOpen` | `true` | `TURBO_WEB_REGISTRATION_OPEN` | Whether a Discord account without a player may make one. Existing players can sign in either way. |
| `SessionDays` | `30` | | How long a sign-in to the site lasts. |
| `PlayTicketMinutes` | `5` | | How long Play's ticket works. Its login uses it up anyway. |
| `SignUpMinutes` | `15` | | How long someone has to choose a name after their first Discord sign-in. |
| `SignInAttemptsPerMinute` | `20` | | Sign-in and sign-up requests per address per minute. |
| `PluginRoutes:*` | | | Plugins' player-facing routes at `/api/plugins/<key>/...` on this API, their limits and the token clients get for them: `docs/plugin-web-routes.md` §4. |
| `ShowVersion` | `true` | | Whether `/api/public/version` answers `{"version":"1.0.0","commit":"<sha>"}`: the commit the server was built from, so a deploy can be checked from outside. Off, there is no such endpoint. |
| `PublicApi:Enabled` | `true` | | Whether the public API's endpoints answer: see [The public API](#the-public-api). |
| `PublicApi:RoomThumbnailUrl`, `PublicApi:RoomImageUrl` | empty | | A room's thumbnail and full-size picture, with `{roomId}`. Empty leaves `thumbnailUrl` / `imageUrl` out. |
| `PublicApi:GroupMembersLimit` | `1000` | | The most members `groups/{id}/members` lists. |
| `PublicApi:MarketplaceBatchLimit` | `100` | | The most furni one `marketplace/stats/batch` call may name; a longer one is refused. |
| `PublicApi:DocsFile` | `api-docs.json` | | The file `api-docs` answers: a name in the server's folder, or a full path. The page a browser is answered is the file beside it of the same name, ending `.html`. |
| `PublicApi:MaxBodyBytes` | `65536` | | The longest body a marketplace batch call may send. |
| `PublicApi:HotLooksImagingUrl` | `/habbo-imaging/avatar/` | | The `url` the hot looks list names for drawing its looks. |
| `PublicApi:AllowedOrigins` | `*` | | Sites whose pages may read the public API from a browser. |
| `Discord:ClientId` | empty | `TURBO_DISCORD_CLIENT_ID` | The Discord application's client id. |
| `Discord:ClientSecret` | empty | `TURBO_DISCORD_CLIENT_SECRET` | Its secret. Without both, the site says Discord sign-in isn't available. |

## The public API

The API answers the routes of [Habbo's public Web API](https://www.habbo.com/api/public/api-docs/)
under `/api/public`, in the shapes Habbo's own API answers, so a tool or library written for Habbo
works with this hotel's address. Its *origins* routes are not served.

| Route | Answers |
| --- | --- |
| `GET users?name=`, `GET users/{id}` | A player. A hidden profile answers only its id, name, look and motto. |
| `GET users/{id}/friends`, `/groups`, `/badges`, `/rooms`, `/profile` | What the player's page lists; `profile` is all of it at once. 404 for a hidden profile. |
| `GET groups/{id}`, `GET groups/{id}/members` | A group, and its members (not those who only asked to join). |
| `GET achievements`, `GET achievements/{id}` | Every published achievement with what its levels ask, and a player's standing in them. |
| `GET badge/owners/{badgeCode}` | How many players have a badge, with its name and description. |
| `POST marketplace/stats/batch` | The marketplace's figures for floor (`roomItems`) and wall (`wallItems`) furni named by class name. |
| `GET rooms/{roomId}` | A room the navigator lists to anyone. |
| `GET lists/hotlooks` | The avatar editor's hot looks (`Turbo:Players:HotLooks`), as XML. |
| `GET ping` | An empty 200 while the API is up. |
| `GET api-docs` | This API as an OpenAPI 3.1 document: every route in this table with its parameters, the fields of its answer and the key it asks for. Opened in a browser, the same as a page. |
| `rooms/{roomId}/variables...`, `variables_profile...` | The Wired Variables endpoints, opened per room by a "Variable Global Add-on: Web API" and its keys. |

Where this hotel differs from Habbo:

- **Ids are numbers.** The hotel has no `hhus-...` unique ids: a player's, group's and room's
  `uniqueId` or `id` is its own id as text, and that is what the routes take.
- **No account levels.** `currentLevel` is 1 and `currentLevelCompletePercent`, `totalExperience`
  and `starGemCount` are 0, as the game's own profile says.
- **An achievement's `creationTime`** is its first active day when it has one, and is left out
  otherwise: the hotel keeps no day an achievement was made on.
- **A hot look's `hash`** is the hotel's own; how Habbo makes its hash is not documented.

The document at `api-docs` is a file, `api-docs.json` beside the server. The server's build
writes it from the routes themselves (`Turbo.Main api-docs --out <file>` writes it by hand; it
needs no database), so it describes the routes of the build that serves it, as the options ship:
a route a hotel has turned off is still listed. A server without the file answers 404. The site's
own routes, the panel's and plugins' are not in it.

The build writes a page of the same routes beside it, `api-docs.html`: one file with its style
inside and no script. `api-docs` answers the page to a caller whose `Accept` header names
`text/html`, which a browser's does, and the JSON to everyone else (`curl`, a `fetch`, a client
generator), so a person opens the address and a tool reads it. A hotel that gives its own
`DocsFile` and has no `.html` beside it answers the JSON to a browser too.

A JSON answer carries a weak `ETag`; sent back in `If-None-Match`, the answer is a 304.

## Things to know

- **A sign-up in progress lives in the server's memory.** If the server restarts while someone is
  choosing a name, they sign in with Discord again.
- **One Discord account, one player.** The site never asks for an email or password. Losing
  the Discord account means losing the way in; staff can still issue a ticket from the panel.
- **The API answers only `/api/public`.** The site calls it on its own origin through nginx, as
  the panel calls `/api/admin` on its own. Where the web host listens is `Turbo:WebApi:Url`
  (`TURBO_WEBAPI_URL`). Only the Wired Variables and public API endpoints answer other sites' pages
  (CORS), as Habbo's do: any site by default, never with credentials; `WiredApi:AllowedOrigins`
  and `PublicApi:AllowedOrigins` narrow that to a list (empty for none).
