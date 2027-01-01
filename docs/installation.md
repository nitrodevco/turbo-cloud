# Installation

- [Introduction](#introduction)
- [Requirements](#requirements)
- [Getting Turbo](#getting-turbo)
    - [Bootstrapping](#bootstrapping)
    - [The Database](#the-database)
    - [Updating a Hotel You Have](#updating-a-hotel-you-have)
- [Running the Server](#running-the-server)
    - [What Listens Where](#what-listens-where)
    - [Another Owner, or a Lost Link](#another-owner-or-a-lost-link)
- [Connecting a Client](#connecting-a-client)
- [Your First Plugin](#your-first-plugin)
- [Next Steps](#next-steps)

## Introduction

Turbo is a Habbo hotel server written in C# on .NET and [Orleans](https://learn.microsoft.com/dotnet/orleans/).
It speaks Habbo's own protocol, so the Flash client and the [nitro-next](https://github.com/nitrodevco/nitro-next)
client both connect to it, and it is built to be extended: commands, packets, furni logic, wired
boxes, web routes, settings, database tables and client code all come from **plugins** that the
server compiles, loads and reloads while the hotel keeps running.

This page gets a server running on your machine, a client connected to it, and your first plugin
loaded.

> [!TIP]
> For a live hotel on a server of your own, one command asks what it should be and installs all of it: the
> server, the panel, the site, the client and its imager, with their database and web server.
> [Your Own Linux Server](linux-server.md).

## Requirements

- The **.NET SDK 11**. The exact version is pinned in `global.json`; `dotnet --version` should
  print an `11.x`.
- **MySQL 8** or **MariaDB 10.6+**, local or reachable.
- **Git**.
- **Node.js 22**, only if you write a plugin with a client module or run the client yourself.

## Getting Turbo

```shell
git clone https://github.com/nitrodevco/turbo-cloud.git
cd turbo-cloud
```

### Bootstrapping

Run the bootstrap script once:

```shell
sh scripts/bootstrap.sh            # bash or zsh
pwsh -File scripts/bootstrap.ps1   # PowerShell
```

It checks your SDK, turns on the repository's git hooks, creates `appsettings.Development.json`
from `appsettings.json` (with Turbo's own logs at `Debug`) and builds the server once.
`appsettings.Development.json` is yours: git ignores it, and it is where your local settings go.

### The Database

A new hotel takes three steps. Do them in this order, before the first start:

| Step | What it does |
| --- | --- |
| [1. Run a database server](#1-run-a-database-server) | MySQL or MariaDB, reachable from Turbo |
| [2. Point Turbo at it](#2-point-turbo-at-it) | The connection string |
| [3. Set up the hotel](#3-set-up-the-hotel) | `setup` makes the tables, fills in what a hotel starts with and hands you the link to make your account on |

#### 1. Run a database server

Anything MySQL 8 or MariaDB 10.6+ will do. Docker is the quickest:

```shell
docker run -d --name turbo-mysql -e MYSQL_ROOT_PASSWORD=turbo-dev -e MYSQL_DATABASE=turbo \
  -p 127.0.0.1:3306:3306 mysql:8.4 --character-set-server=utf8mb4 --collation-server=utf8mb4_unicode_ci
```

With a server you already have, use a user that may create databases, or create an empty `utf8mb4`
one and give the user every right on it.

#### 2. Point Turbo at it

In `appsettings.Development.json`, with the admin panel's API on as well, which your account is made
through:

```json
{
    "Turbo": {
        "Database": {
            "ConnectionString": "server=127.0.0.1;port=3306;user=root;password=turbo-dev;database=turbo"
        },
        "Admin": { "Enabled": true }
    }
}
```

#### 3. Set up the hotel

```shell
dotnet run --project Turbo.Main -- setup
```

It creates the database when it is missing, makes its tables, then asks **what the hotel starts with**. It
lists the groups of data: permission groups, currencies, room models, the navigator, pets, quests and more.
Press Enter for all of them, type the ones you want (`permissions pets`), or the ones to leave out with a
dash (`-quests -campaigns`). [A new hotel's rows](database.md#a-new-hotels-rows) says what a hotel lacks
without each. Keep `permissions`: without it players can't even talk, and nobody can be made the owner.

It ends with a link:

```
Make your account, which owns the hotel, with this link (it works once, until 2026-12-26 05:56 UTC):
  http://localhost:5173/setup#token=Qsg10KAc...
```

[Start the server](#running-the-server) and [the panel](admin-panel.md#setting-it-up-locally), then open it.
On that page you choose the name you want to play under, and make a passkey for the admin panel. The player
is made with every permission there is: the `admin` group, and superuser. Give your Discord user ID too and
the [public site](public-site.md)'s Discord sign-in is you from the start, with nobody to sign up. The page
then takes you into the panel, or into the hotel when `Turbo:Admin:ClientLoginUrl` has a client's address.

Whoever opens the link owns the hotel, so keep it to yourself. It works once, for a day; run `setup` again
for another.

To run it without questions, answer them in the command:

| Option | Meaning |
| --- | --- |
| `--data <groups>` | `all`, `none`, the ones to have (`permissions,pets`) or to leave out (`-quests,-campaigns`) |
| `--hotel <file>` | Where the hotel is, for its client ([below](#telling-the-client-where-the-hotel-is)) |
| `--addresses <file>` | The same for a hotel that moved to other addresses, and nothing else that changed |
| `--client <file>` | What the hotel builds its client from ([below](#having-the-hotel-build-its-client)) |
| `--owner` | Hand out an owner's link although the hotel has an owner |
| `--no-owner` | Hand out none |

`setup` can be run again: it fills only empty tables, and removes nothing.

> [!NOTE]
> Turbo refuses, in one readable message, to touch a database made by a newer version or to run a
> migration that would drop data. [The Database](database.md) explains each refusal, the `migrate`
> command, which makes the tables alone, and how to run the SQL files by hand.

#### Telling the client where the hotel is

A few addresses are not the server's settings but its client's: where it connects, who draws the groups'
badges, and where it loads the artwork from. `--hotel` takes them from a file, which is how the
[install script](linux-server.md) hands over what you answered:

```json
{
    "gameUrl": "wss://example.com/ws",
    "assets": {
        "protocol": "sftp",
        "host": "files.example.com",
        "port": 22,
        "user": "hotel",
        "password": "...",
        "folder": "/var/www/assets",
        "publicUrl": "https://assets.example.com"
    }
}
```

- `gameUrl` goes in the hotel's [external variables](gamedata.md), with the panel's address from
  `Turbo:Admin:PanelUrl`, so that it may show previews of the client, and the imager's from
  `Turbo:Admin:ImagerUrl`.
- `assets` becomes the hotel's first [publish target](asset-bundles.md#publishing), and is tried at once.
  `protocol` is `folder`, `ftp`, `ftps` or `sftp`; a `folder` needs no host or user. Left out, the hotel has
  no asset host. A password left out keeps the one it had.
- The settings the script writes in `appsettings.Production.json` are in force again where the panel had put
  others over them. It names each one it did that for.
- `moved` has the addresses the hotel had, each with the one it has instead:
  `{ "https://old.example/gamedata": "https://example.com/gamedata" }`. Every external variable that names one
  has the new one from then on. An asset host's own is followed without being named there.

#### Having the hotel build its client

`--client` does for a script what you do on the panel's [Client page](client-releases.md#setting-it-up): it
adds the folder the client is published to, sets the repository it is built from, and asks the running server to
build and deploy it, which it does within a minute or so, or once it starts.

```json
{
    "repository": "https://github.com/nitrodevco/nitro-next.git",
    "branch": "main",
    "folder": "/srv/turbo/www/client/current",
    "deployOnPush": true,
    "imager": true
}
```

A target or repository the panel has already stays as it is. With `deployOnPush`, a repository set here also turns
[Auto deploy](client-releases.md#auto-deploy) on. `imager` has [the imager](client-releases.md#the-imager) built with
the client: give it once, as it turns that on again each time.

`--addresses` takes the same file for a hotel that only has other addresses, as after
[`sudo turbo urls`](linux-server.md#other-addresses). Of the settings, only the addresses are put back to the
file's then. For the asset host it needs no more than `"assetsUrl": "https://assets.example.com"`: where the
hotel sends the artwork stays as the panel has it.

### Updating a Hotel You Have

A hotel that already has players needs none of the steps above:

1. Stop the server and back up the database.
2. Get the new version and start it. Turbo changes the tables itself (or run
   [`migrate`](database.md#turbomain-migrate) first).
3. Only if the hotel last ran a version from before 2026-12-24, read `scripts/sql/upgrade-old-rows.sql`.
   Each part has a date and says who needs it: a hotel last started before that date runs the part once,
   with the server stopped. A hotel that was kept up to date needs none of them.

A newer version sometimes starts a new hotel with something yours has no rows of. With the server
stopped, `setup --data <group> --no-owner` fills it in: it fills only tables with no rows at all, and
changes and removes nothing.

## Running the Server

Start the server:

```shell
dotnet run --project Turbo.Main
```

`dotnet run` starts it in the Development environment, which reads `appsettings.Development.json`, logs the
configuration sources it loaded, and reloads plugins as their files change.

### What Listens Where

Out of the box, only the game listens. The web host listens once any of its three parts is turned
on:

| What | Address | Setting |
| --- | --- | --- |
| Game, TCP (the Flash client) | `127.0.0.1:30000` | `serverOptions:TcpServer` |
| Game, WebSocket (nitro-next) | `0.0.0.0:9001` | `serverOptions:WebSocketServer` |
| Web host: everything below, on one address | `127.0.0.1:8090` | `Turbo:WebApi:Url` |
| Admin API, for the [admin panel](admin-panel.md) | `/api/admin` on the web host | `Turbo:Admin` (`Enabled: false`) |
| Public API and plugin web routes | `/api/public` and `/api/plugins` on the web host | `Turbo:Web` (`Enabled: false`) |
| Gamedata: the client's files, plugin modules | `/gamedata` on the web host | `Turbo:Gamedata` (`Enabled: false`) |
| Orleans silo and gateway (the server's own) | `127.0.0.1:11111`, `127.0.0.1:30001` | `Turbo:Orleans` |

[Configuration](configuration.md) explains how to change any of them.

### Another Owner, or a Lost Link

Nobody becomes the owner by signing up, on a developer's machine either: only `setup`'s link makes one. The
server may be running:

```shell
dotnet run --project Turbo.Main -- setup --data none --owner
```

Open the link and type a name. A name nobody has makes a new player. One the hotel has is asked about: say
it is you, and that player gets the owner's permissions and the passkey you make, which is also the way back
in for an owner who lost theirs. Whoever owned the hotel before still does; take that away in the panel, under
[Access](admin-panel.md#permission-editor).

## Connecting a Client

nitro-next is the client Turbo is developed with. Its [development guide](https://github.com/nitrodevco/nitro-next/blob/main/docs/development.md)
starts it with Yarn; point its `socket.url` at Turbo's WebSocket listener (`ws://localhost:9001`),
not at the TCP port or the Orleans gateway.

A client logs in with a **login ticket** (an SSO ticket), passed as `?sso=<ticket>` in the client's
address. The page the owner makes their account on ends with one. After that the hotel issues them in two
places:

- the [public site](public-site.md)'s **Play** button, once someone has signed in;
- the [admin panel](admin-panel.md#login-tickets)'s **Login ticket** card on a player's page.

A plain ticket works once; the panel can also issue one that can be used again.

## Your First Plugin

A plugin is a folder of C# sources, a `manifest.json` and any files it brings. The template gives
you both halves of one, a server half and a client module, with tests and one dev command:

```shell
dotnet new install ./docs/examples/turbo-plugin
dotnet new turbo-plugin -n Skills --key skills --turbo <path to turbo-cloud> --nitro <path to nitro-next>
cd Skills && npm run dev
```

Tell the server where it is, and the server loads it, compiles it again whenever you save a `.cs`
file, and swaps the new version in without a restart:

```json
{
    "Turbo": {
        "Plugin": { "DevPluginPaths": ["<path to Skills>/dist/skills"] }
    }
}
```

The template's sample is a skill book: a `:skills` command, a window and a toolbar icon in the
client, a setting and a weekly reset. [Directory Structure](structure.md) walks through each file.

## Next Steps

- [The First Hotel](first-hotel.md): from the empty database the server just made to a hotel
  you can play in: Habbo's data, room models, the navigator, the catalog, the currencies.
- [Configuration](configuration.md): where settings come from and how to change them.
- [Directory Structure](structure.md): what goes where in a plugin.
- [Packet Lifecycle](lifecycle.md): what happens between a click in the client and the reply.
- [Plugin Lifecycle](plugin-loading.md): how a plugin is compiled, loaded and reloaded.
