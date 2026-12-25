# Installation

- [Introduction](#introduction)
- [Requirements](#requirements)
- [Getting Turbo](#getting-turbo)
    - [Bootstrapping](#bootstrapping)
    - [The Database](#the-database)
    - [Updating a Hotel You Have](#updating-a-hotel-you-have)
- [Running the Server](#running-the-server)
    - [What Listens Where](#what-listens-where)
    - [Becoming the Owner](#becoming-the-owner)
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

A new hotel's database takes four steps. Do them in this order, before the first start:

| Step | What it does | How often |
| --- | --- | --- |
| [1. Run a database server](#1-run-a-database-server) | MySQL or MariaDB, reachable from Turbo | Once |
| [2. Point Turbo at it](#2-point-turbo-at-it) | The connection string | Once |
| [3. Make the tables](#3-make-the-tables) | `migrate` creates the database and its tables | Once by hand; Turbo does it itself after an update |
| [4. Fill in what a hotel starts with](#4-fill-in-what-a-hotel-starts-with) | `scripts/sql/fresh-start/`: permission groups, currencies, room models, the navigator... | Once, on a new hotel only |

#### 1. Run a database server

Anything MySQL 8 or MariaDB 10.6+ will do. Docker is the quickest:

```shell
docker run -d --name turbo-mysql -e MYSQL_ROOT_PASSWORD=turbo-dev -e MYSQL_DATABASE=turbo \
  -p 127.0.0.1:3306:3306 mysql:8.4 --character-set-server=utf8mb4 --collation-server=utf8mb4_unicode_ci
```

With a server you already have, use a user that may create databases, or create an empty `utf8mb4`
one and give the user every right on it.

#### 2. Point Turbo at it

In `appsettings.Development.json`:

```json
{
    "Turbo": {
        "Database": {
            "ConnectionString": "server=127.0.0.1;port=3306;user=root;password=turbo-dev;database=turbo"
        }
    }
}
```

#### 3. Make the tables

```shell
DOTNET_ENVIRONMENT=Development dotnet run --project Turbo.Main/Turbo.Main.csproj -- migrate
```

In PowerShell:

```powershell
$env:DOTNET_ENVIRONMENT = "Development"; dotnet run --project Turbo.Main/Turbo.Main.csproj -- migrate
```

It creates the database when it is missing, then its tables, and says what it did:

```
Database core: creating the database, 140 migration(s)
Database core: applying 20260208101510_InitialCreate (1/140)
...
```

> [!NOTE]
> Turbo refuses, in one readable message, to touch a database made by a newer version or to run a
> migration that would drop data. [The Database](database.md) explains each refusal and the
> `migrate` command.

#### 4. Fill in what a hotel starts with

The tables are empty now, and a hotel can't run on empty ones: without permission groups its players
can't even talk. `scripts/sql/fresh-start/` has a file for each group of data. To run them all, with the
database in Docker:

```shell
cat scripts/sql/fresh-start/*.sql | docker exec -i turbo-mysql mysql -uroot -pturbo-dev turbo
```

In PowerShell:

```powershell
Get-Content scripts/sql/fresh-start/*.sql | docker exec -i turbo-mysql mysql -uroot -pturbo-dev turbo
```

Without Docker, use the `mysql` client the same way
(`cat scripts/sql/fresh-start/*.sql | mysql -u root -p turbo`), or open the files in a database program
such as HeidiSQL or MySQL Workbench and run them.

Leave out what you don't want: no file needs another, and the order doesn't matter. The quests, the
campaigns, the reward tracks and the daily tasks are optional.
[A new hotel's rows](database.md#a-new-hotels-rows) lists what each file holds and what a hotel lacks
without it.

To check that it worked, this answers 11, 3, 36 and 4:

```sql
SELECT (SELECT COUNT(*) FROM permission_groups) AS permission_groups,
       (SELECT COUNT(*) FROM currency_types) AS currency_types,
       (SELECT COUNT(*) FROM room_models) AS room_models,
       (SELECT COUNT(*) FROM navigator_top_level_contexts) AS navigator_tabs;
```

If you skip this step, the server's log warns that the hotel has no `default` permission group: stop it, run
the files and start again.

### Updating a Hotel You Have

A hotel that already has players needs none of the steps above:

1. Stop the server and back up the database.
2. Get the new version and start it. Turbo changes the tables itself (or run `migrate` first, as in
   step 3 above).
3. Only if the hotel last ran a version from before 2026-12-24, read `scripts/sql/upgrade-old-rows.sql`.
   Each part has a date and says who needs it: a hotel last started before that date runs the part once,
   with the server stopped. A hotel that was kept up to date needs none of them.

A newer version sometimes starts a new hotel with something yours has no rows of. Run that file of
`scripts/sql/fresh-start/`, or all of them, with the server stopped: they fill only tables with no rows at
all, and change and remove nothing.

## Running the Server

Start the server in the Development environment:

```shell
DOTNET_ENVIRONMENT=Development dotnet run --project Turbo.Main/Turbo.Main.csproj
```

In PowerShell:

```powershell
$env:DOTNET_ENVIRONMENT = "Development"; dotnet run --project Turbo.Main/Turbo.Main.csproj
```

The Development environment reads `appsettings.Development.json`, logs the configuration sources
it loaded, and reloads plugins as their files change.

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

### Becoming the Owner

The hotel's owner is in the `admin` group and holds every permission. Name yourself in
`appsettings.Development.json`:

```json
{
    "Turbo": {
        "Owner": { "Name": "YourName" }
    }
}
```

The player with that name becomes the owner when they are created, or at the next start if they
already exist. With no owner named, in the Development environment the first player created on an
empty hotel becomes the owner (`Turbo:Owner:FirstPlayerInDevelopment`, on by default). A live
hotel never makes someone the owner for being first.

## Connecting a Client

nitro-next is the client Turbo is developed with. Its [development guide](https://github.com/nitrodevco/nitro-next/blob/main/docs/development.md)
starts it with Yarn; point its `socket.url` at Turbo's WebSocket listener (`ws://localhost:9001`),
not at the TCP port or the Orleans gateway.

A client logs in with a **login ticket** (an SSO ticket), passed as `?sso=<ticket>` in the client's
address. The hotel issues them in two places:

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
