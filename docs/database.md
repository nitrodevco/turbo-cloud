# The database and its migrations

- [Introduction](#introduction)
- [Getting a database](#getting-a-database)
- [A new hotel's rows](#a-new-hotels-rows)
- [Beginning again](#beginning-again)
- [An old hotel's rows](#an-old-hotels-rows)
- [The settings (Turbo:Database)](#the-settings-turbodatabase)
- [What the server will not do](#what-the-server-will-not-do)
- [Turbo.Main migrate](#turbomain-migrate)
- [Several things at once](#several-things-at-once)
- [For people writing migrations](#for-people-writing-migrations)
- [A plugin's tables](#a-plugins-tables)
    - [From a route, a task or a singleton](#from-a-route-a-task-or-a-singleton)
- [Deploying with Ploi](#deploying-with-ploi)
- [When something is wrong](#when-something-is-wrong)

## Introduction

Turbo keeps its state in MySQL or MariaDB, and the schema moves forward with the server through
EF Core migrations. **By default the server migrates itself**: start it against an empty database,
or one made by an older version, and it brings the database up to date, says what it did, and
carries on. Nothing needs the .NET SDK on the server.

Migrations make and change tables; they put no rows in them. A new hotel gets what it starts with
(permission groups, currencies, room models...) from `scripts/sql/fresh-start/`, filled in once
by [`setup`](installation.md#3-set-up-the-hotel) or by hand ([A new hotel's rows](#a-new-hotels-rows)).

```
Database core: creating the database, 47 migration(s)
Database core: applying 20260208101510_InitialCreate (1/47)
Database core: applied 20260208101510_InitialCreate in 2.9 s
...
Database core: up to date at 20261006013342_AddHotelSettings, 47 migration(s) applied in 21.6 s
```

## Getting a database

Anything MySQL 8 or MariaDB 10.6+ will do, with a user that may create the database (or create the
database yourself and give the user rights on it). For local work, Docker is the quickest:

```bash
docker run -d --name turbo-mysql -e MYSQL_ROOT_PASSWORD=turbo-dev -e MYSQL_DATABASE=turbo \
  -p 127.0.0.1:3306:3306 mysql:8.4 --character-set-server=utf8mb4 --collation-server=utf8mb4_unicode_ci
```

then set `Turbo:Database:ConnectionString` (`appsettings.Development.json`, or the environment as
`Turbo__Database__ConnectionString`):

```
server=127.0.0.1;port=3306;user=root;password=turbo-dev;database=turbo
```

That is the whole setup of the server; a new hotel then needs its rows.

## A new hotel's rows

`scripts/sql/fresh-start/` has what a hotel starts with, a file for each group of data. `Turbo.Main setup`
lists them and runs all of them, or the ones you pick ([Set up the hotel](installation.md#3-set-up-the-hotel)):
no file needs another, and the order doesn't matter. Nothing installs them on its own, on a new hotel either.

| File | Fills | Without it |
| --- | --- | --- |
| `permissions.sql` | The permission groups, what each holds and which inherits which | Players can't even talk |
| `currencies.sql` | Credits, duckets and diamonds | The purse shows zero and nothing can be paid for |
| `room-models.sql` | Habbo's 36 floor plans | No room can be created |
| `navigator.sql` | The four tabs, and Habbo's room and event categories | A navigator with no tabs |
| `catalog.sql` | The catalog's root page | The catalog can take no page |
| `client-addresses.sql` | The addresses of the hotel's own gamedata files ([Gamedata](gamedata.md)), and the recycler's slots and cost, which follow their [settings](settings.md#external-variables-that-follow-a-setting) | A client that asks the hotel for them isn't told |
| `pets.sql` | The breeds of each pet type, and what each says | No breed to sell, and silent pets |
| `guilds.sql` | The parts and colours of the group badge editor | No group can be made |
| `help-topics.sql` | The call for help topics | Nothing to pick when reporting |
| `quests.sql` | Habbo's quest campaigns and their quests | Optional: an empty quest window |
| `campaigns.sql` | The bonus rare in the hotel view | Optional: none is shown |
| `reward-tracks.sql` | Habbo's reward tracks, with their tasks and prizes | Optional: none to follow |
| `daily-tasks.sql` | Daily tasks | Optional: none are given |
| `achievements.sql` | [Habbo's achievements](achievements.md#habbos-achievements), with their badges and rewards | Optional: none to earn |
| `recycler.sql` | The recycler's prize table: five levels of Habbo's Eco furni | Optional: the recycler is closed until the hotel has levels of its own |

With the server stopped:

```bash
dotnet Turbo.Main.dll setup                                    # asks which
dotnet Turbo.Main.dll setup --data pets,guilds --no-owner      # or without questions
```

`setup` runs the copies beside the server (`sql/fresh-start/`), each whole or not at all. The files are
plain SQL, so a database program runs them too, once `migrate` has made the tables:

```bash
cat scripts/sql/fresh-start/*.sql | mysql -u root -p turbo          # every file
mysql -u root -p turbo < scripts/sql/fresh-start/pets.sql           # or one of them
```

In PowerShell, `Get-Content scripts/sql/fresh-start/*.sql | mysql -u root -p turbo`, or name one file. Any
other client that runs a file will do. Then start Turbo.

Each file fills only tables with no rows at all, so it can be run again, on a hotel with players too,
and never brings back a row staff removed. It also means a file does nothing for a table that already
has a row of your own.

Chat bubbles have no file: the server takes Habbo's in when it has downloaded Habbo's client, and until
then everyone talks in the normal one ([Asset bundles](asset-bundles.md)).

## Beginning again

`scripts/sql/remove-all-players.sql` empties a hotel that was used, to begin it again.

> [!WARNING]
> It removes every player and everything they own: rooms, furniture, pets, groups, friends, wallets.
> There is no undo, so stop the server and back up first.

It keeps the hotel's setup (the catalog, definitions, permission groups, room models, navigator), so the
files above have nothing to add afterwards. A new hotel never needs it.

Ids start over, so what it can't empty goes to the next player or room of the same id: a plugin's own
tables, and the room thumbnails on disk. Its first lines say what to do about both.

## An old hotel's rows

`scripts/sql/upgrade-old-rows.sql` holds the one-time changes to rows that versions before 2026-12-24
made by migration. Each part names its date and says who needs it. A hotel that ran a version from
after that date has it already, and a new hotel has no such rows, so only a hotel upgraded over one of
those dates runs it: stop, back up, migrate, run the parts it needs, start.

Permissions are not in the file, because which staff may do what is the hotel's own choice. A hotel last
updated before 2026-10-25 grants the staff commands that came by then (bans and other sanctions, `:gift`,
the safety lock, the command log) in the admin panel; their nodes are in
[Operator commands](commands.md#41-operator-commands-built).

## The settings (`Turbo:Database`)

| Setting | Default | What it does |
| --- | --- | --- |
| `Migrate` | `Auto` | `Auto` applies what is pending at startup. `Check` applies nothing and refuses to start while anything is pending. `Off` does not look at the schema. |
| `AllowDestructiveMigrations` | `false` | Whether a migration that drops a table or a column may run on a database that has data. |
| `MigrationLockSeconds` | `60` | How long a migration waits for another one to finish. |
| `MigrationCommandTimeoutMinutes` | `30` | How long one statement of a migration may run. The usual 30 seconds is too short for an `ALTER` on a table with millions of rows. |
| `ServerVersion` | _(ask the server)_ | `mysql 8.4.0` or `mariadb 11.4.0`. Skips the question at startup, and lets `migrate --script` run with no connection. |
| `DumpStatementKb` | `1024` | The longest `INSERT` the server writes when it writes tables out as SQL (the admin panel's database backup, a plugin's table export). Rows are grouped up to it; keep it under the database server's `max_allowed_packet`. |
| `OptimizeLockWaitSeconds` | `10` | How long [freeing up a table's space](admin-panel.md#freeing-up-space) in the admin panel waits for whoever is using the table before it gives up on it. Everyone else who asks for the table waits behind it meanwhile. |

In the Ploi environment these are `TURBO_DB_MIGRATE`, `TURBO_DB_ALLOW_DESTRUCTIVE_MIGRATIONS`,
`TURBO_DB_MIGRATION_LOCK_SECONDS` and `TURBO_DB_SERVER_VERSION`.

`Auto` is right for a hotel on one server, which is nearly all of them. `Check` is for a hotel
whose deploy runs `Turbo.Main migrate` first (the Ploi scripts do) and wants the server to refuse a
database that is behind rather than quietly fix it. `Off` is for whoever owns the schema by hand.

## What the server will not do

A migration is never "just run". It stops, says why in one readable message, and exits with a
non-zero code (so a supervisor can see the server did not come up), in these cases:

- **The database was made by a newer version.** It has migrations this build does not ship.
  Migrations cannot run backwards, so an older server must not touch it: run the newer version, or
  restore a backup taken before the upgrade. (Minecraft refuses a world saved by a newer version
  for the same reason.) Applies in `Auto` and `Check`. A migration this build took back is not
  one of these: it is retired (see [For people writing migrations](#for-people-writing-migrations)),
  and `Auto` takes it out of the history.
- **A migration would delete data.** A pending migration that drops a table or a column is
  refused on a database that already has migrations applied. Back up, then set
  `AllowDestructiveMigrations` to `true` (or run `Turbo.Main migrate --allow-destructive`) for
  that one start. A brand new database is never asked: there is nothing to lose.
- **Another process is migrating.** One migrator per database at a time; a second waits up to
  `MigrationLockSeconds`, then stops and says so.
- **Nothing can be reached.** No connection string, or a server that is not running, is reported as
  that, with the setting to check, instead of a stack trace.
- **A migration fails.** The message names it and says how many earlier ones were applied. MySQL
  cannot roll back a schema change, so the database is left as the failure found it. Fix the cause
  (or restore a backup) and start again: applying resumes at that migration.

Before applying to a database that has data, the server warns that a backup is the only way back.
Take one: `mysqldump`, your host's backups, `Turbo.Main backup`, or the admin panel's **Database** page, which
writes the tables you choose as one `.sql` file (see [Database backups](admin-panel.md#database-backups)). The deploy
scripts make one each time ([below](#backups-before-an-update)).

## `Turbo.Main migrate`

The same migrator, run by hand, for a deploy step or a look at where things stand:

```bash
dotnet Turbo.Main.dll migrate                    # apply what is pending, then exit
dotnet Turbo.Main.dll migrate --status           # exit 0 up to date, 2 behind, 3 behind and it would delete data, 1 on a problem
dotnet Turbo.Main.dll migrate --script turbo.sql # write the SQL for a DBA to review or run
dotnet Turbo.Main.dll migrate --allow-destructive
```

- It starts nothing else: no sockets, no plugins, no game.
- `--script` writes every migration as SQL that is safe to run on a database at any earlier
  migration, and twice (an idempotent script), and changes nothing. With `Turbo:Database:ServerVersion`
  set it needs no connection at all.
- It migrates the emulator's own tables. **Plugins' tables are migrated when each plugin loads**,
  by the same migrator, so the same settings (and the same refusals) apply to them. A plugin whose
  tables cannot be migrated (a database from a newer version, a destructive migration not allowed,
  or `Migrate` set to `Check` while it is behind) is **not loaded**: the server carries on without
  it and the log says why. For that reason `Check` suits a hotel with no plugins that have tables;
  with plugins, leave `Auto`.
- It ignores `Migrate=Off` and `Check`: asking for a migration is the operator deciding.

## Backups before an update

```bash
dotnet Turbo.Main.dll backup hotel.sql.gz          # every table, in a new file; compressed when it ends in .gz
dotnet Turbo.Main.dll backup hotel.sql.gz --check  # only whether the disk has room for it
dotnet Turbo.Main.dll restore hotel.sql.gz         # the database as that file has it
```

Both deploy scripts use these. Once the hotel has closed, the new release backs the database up into `.deploy/backups`,
which keeps the last three (`TURBO_KEEP_BACKUPS`), and restores it if that release can't migrate or doesn't come up. A
deploy for which the disk has no room doesn't begin.

- `backup` never writes over a file, and a backup that was cut off leaves none. Only the server's own user can read it:
  it holds private messages, login tickets and the settings' secrets.
- `restore` reads the whole file through before it changes anything. Then it drops the tables the file doesn't have, a
  failed migration's among them, and puts back the others. Stop the hotel first: what changed since the backup is lost.
- They are on the same disk as the hotel. Keep a copy somewhere else too.

[Going Back](deployment.md#going-back) has the steps for going back by hand.

## Several things at once

One lock per database (MySQL's `GET_LOCK`, taken on a connection of its own) covers the emulator
and every plugin. Two servers started together, or a server started while a deploy migrates, take
turns, and the one that waited reads the state again once it has the lock, so nothing is applied
twice. The server releases the lock when its connection ends, so a migrator that is killed
mid-way never leaves the next start waiting on a lock nobody holds.

## For people writing migrations

The migrator's guarantees rest on how migrations are written:

- **A shipped migration is never edited.** A hotel that has applied it will not apply it again.
  A fix is a new migration. The one exception is taking out what the emulator no longer does by
  migration (2026-12-17: setting furni logics, now the furni library's; 2026-12-24: writing rows,
  now `scripts/sql`'s): a hotel that applied it keeps what it did, and one that had not gets the
  rest.
- **A migration taken back is retired, not only deleted.** Its id goes in the context's retired
  list (`IRetiredMigrations`; the emulator's are `CoreRetiredMigrations`), so a database that
  applied it is not refused as a newer version's. The migrator takes its row out of the history
  the next time it may write.
- **Migrations only move forward.** There is no promise that `Down` works; a backup is the way
  back.
- **Add the migration with the change.** `dotnet ef migrations add Name` from `Turbo.Database`
  (see `CONTRIBUTING.md`). A test fails if an entity changed and its migration is missing: that is
  the "Unknown column" that stops every login.
- **Prefer adding to taking away.** To rename or remove a column, add the new one in one release
  and remove the old one in a later one, once nothing reads it. A migration that drops anything
  makes every hotel with data stop and ask its operator; that should be a deliberate release.
- **A rewrite in place survives being run twice.** A migration that failed is run again from its
  first statement, and MySQL keeps what the statements before the failure did: a schema change is
  never rolled back, and it commits the data changes before it. A value rewritten in place (a
  number mapped to another, a JSON section reshaped) is then mapped a second time. Do every such
  rewrite in one transaction ahead of the schema changes, and end it by writing a mark the
  statements check, so a second run changes nothing (a helper table that ends holding the
  mark and is dropped last). Check for "already done" by the mark, not by "there
  is nothing to work from": a hotel with no rows to map still has values to rewrite. Test it on
  MySQL with the migration made to fail after the rewrite, then run again
  (`MySqlMigrationTests`).
- **A copy into new tables is made afresh each run, and its source goes last.** A migration that
  moves rows to tables of another shape drops the tables it makes if they are there, makes them,
  copies, and drops the source as its last statement. Its first statement reads the source: a run
  that finds the source gone - it finished and was not recorded - then stops before it drops the
  only copy (`MoveFigureDataToRows`). A raw `INSERT` gives every column that has no default:
  `created_at` has one, `updated_at` has none.
- **A cast of text sits in the `CASE` that checked the text.** A hotel's column can hold anything,
  and under strict mode a `CAST` of text that is no number fails an `INSERT ... SELECT` or an
  `UPDATE` whole. A `WHERE` that filters such rows out does not protect the cast: the server
  merges a derived table into the query around it and may weigh a condition on the cast value
  first. Write `CASE WHEN col REGEXP '^[0-9]+$' THEN CAST(col AS SIGNED) END`, and seed the
  test's database with a value that does not read (`MoveEffectAndPetNumbersToRows`).
- **A migration writes no rows.** What a new hotel starts with goes in the file of its group in
  `scripts/sql/fresh-start/`, guarded so it fills only an empty table and needing no other file
  (`FreshStartSqlTests` runs each on its own). A one-time change to rows
  hotels already have goes in `scripts/sql/upgrade-old-rows.sql` under its date, finds the old rows
  by what they still hold, and says who needs it. The exception is a change its own migration can't
  do without: moving rows out of a column it then drops, or making them unique for an index.
  `CoreMigrationsTests` names the five there are and fails on another.
- **One logical change per migration**, named for it, so the log reads well.
- **Plugins** keep their own history table (`__EFMigrationsHistory_<prefix>`) and table prefix, and
  are migrated by the same migrator as they load, so they get all of the above.

## A plugin's tables

A plugin's context derives from `PluginDbContextBase<T>` (`Turbo.Database.Context`) and declares
its tables, nothing else:

```csharp
public sealed class SkillsDb : PluginDbContextBase<SkillsDb>
{
    public DbSet<SkillRow> Skills => Set<SkillRow>();
}
```

- As the plugin loads, the host finds the context in its assembly, registers it (scoped, as any
  context) and migrates its tables; an uninstall that drops the plugin's data drops them. Every
  table is named with the manifest's `TablePrefix` (`"skills_"`), and no foreign key cascades.
- `dotnet ef migrations add <Name>` in the plugin's project needs no design-time factory: with no
  host to give it its options, the context reads the prefix from the plugin's `manifest.json` (in
  the working folder, the build folder or above them) and names the history table by it. Making a
  migration needs no database; `-- --connection "<connection string>"` or `TURBO_DB` gives one,
  `TURBO_DB_VERSION` the server version (default `8.0.0-mysql`). The template's
  `npm run make migration <Name>` writes the context and runs it.
- A context the plugin's own tests build over another provider (SQLite) declares a constructor
  taking `DbContextOptions<TContext>` and `TablePrefixProvider` beside the parameterless one: the
  host then gives it its options through that constructor, and `dotnet ef` still uses the
  parameterless one.
- A context registered by hand (`services.AddPluginDatabaseContext<TContext, TModule>()`) is left
  as the plugin registers it.
- Seed rows go in `OnModelCreating` with EF Core's `HasData`, after `base.OnModelCreating` (which
  names the tables by the prefix); the next migration inserts them.

### From a route, a task or a singleton

The context is scoped: one per request, never shared between two at once. A plugin's web routes,
scheduled tasks, commands, room listeners, message handlers and singletons are built once, as the
plugin loads, and live as long as it does. So they never take the context by constructor; they take
`IServiceScopeFactory` and open a scope per request or run:

```csharp
public sealed class ValuesRoute(IServiceScopeFactory scopes) : IPluginWebRoute
{
    public string Method => "GET";

    public string Pattern => "values";

    public async Task<PluginWebResult> HandleAsync(PluginWebRequest request, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SkillsDb>();

        return PluginWebResult.Ok(await db.Skills.CountAsync(ct));
    }
}
```

A service the plugin registers as a singleton (`services.AddSingleton<SkillBook>()`) does the same.
One that takes the context by constructor is refused as the plugin loads (its service provider
checks scopes): the plugin does not load, and its status on the panel's Plugins page and the log say
`Cannot resolve scoped service 'SkillsDb' from root provider`, or `Cannot consume scoped service`,
followed by this advice.

## Deploying with Ploi

`scripts/ploi/deploy.sh` runs the release's own `Turbo.Main migrate` once the hotel is closed and the database
backed up, so a failed migration ends with the backup restored and the old release back.
See `scripts/ploi/README.md`.

## When something is wrong

| You see | It means | Do |
| --- | --- | --- |
| `... has migrations this version of Turbo does not know` | The database was used by a newer Turbo. | Run the newer version, or restore a backup from before the upgrade. |
| `... pending migrations would delete some of it` | A release drops a table or column. | Back up, then allow destructive migrations for one start. |
| `Another process has been migrating this database` | A second Turbo or a deploy holds the lock. | Wait for it. The lock is freed the moment its holder's connection ends; if the holder died without closing it, MySQL frees it when it notices (see `SHOW PROCESSLIST`). |
| `... migration X failed` | X could not run; earlier ones are applied. | Fix what the message says, or restore a backup, and start again. |
| `The hotel has no default permission group` | A new hotel never got its rows. | Stop, run `Turbo.Main setup --data permissions --no-owner` ([A new hotel's rows](#a-new-hotels-rows)), start. |
| `... migration(s) behind` | `Migrate` is `Check` and the database is not current. | Run `Turbo.Main migrate`, or set `Migrate` to `Auto`. |
