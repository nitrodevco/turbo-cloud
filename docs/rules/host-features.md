# Host Feature Rules

- [Hand items and vending](#hand-items-and-vending)
- [Assets](#assets)
- [Furniture library](#furniture-library)
- [Shared host pieces](#shared-host-pieces)
- [Web routes](#web-routes)
- [Updates](#updates)
- [Themes](#themes)
- [Content packs](#content-packs)
- [AI continuations](#ai-continuations)

Rules for host-side features an operator drives from the admin panel: hand items and vending
configuration, asset discovery and jobs, the furniture library, the web host's routes, updating the hotel,
themes, content packs, and AI continuations.
[`CONTEXT.md`](../../CONTEXT.md) says which type owns each of them.

## Hand items and vending

- Hand-item catalogues read locally stored client actions, figure assets and imported texts.
  Keep server hand-item IDs distinct from sprite-part IDs. Vending edits preserve unrelated
  extra-data sections and custom IDs, and use the definition history rather than direct writes.
- **A figure asset's name carries its part type**:
  `h_<action>_<part type>_<part id>_<direction>_<frame>`, so a carried item is `h_crr_ri_317_2_0`.
  The catalogue once looked for `h_crr_317_…`, and its test fixture used the same made-up name, so
  the tests passed while every real hand item showed "Asset missing". A fixture for client art is
  named as a real bundle names it: open one (`assets/bundled/figures/hh_human_item.nitro` is a
  zip) before writing it.
- A furniture write gives a definition the behaviour a pack or the server has for it only as it
  makes the definition or sets its logic (`FurnitureBehaviourApplier.Apply`), and only when the
  definition holds none. Preserve existing server fields.
- Vending repairs require an explicit versioned preview selection. Revalidate after beginning the
  selected-row transaction, preserve custom JSON and saved access unless explicitly accepted,
  and commit the entire selected batch with its history. Import defaults never rewrite existing
  definitions implicitly.

## Assets

- Asset discovery captures client releases per run. Preview, sync and background discovery share
  the catalog's coordination and publish only completed, uncancelled results. Shutdown drains
  queued callers as well as active reads before disposing the catalog's resources.
- Asset jobs admit and retain their task under the same lock as shutdown. Stop rejects new jobs,
  cancels the active job and awaits its final metadata flush while its dependencies remain alive.
- A build from Habbo's HTML client takes the window templates by itself only the first time.
  After that, every automatic path (the sync, the build after a download) and Build now leave
  them when the release would change them, and only `takeTemplates` builds from it: the next
  publish sends whatever is built, so an automatic rebuild put Habbo's new windows in front of
  players without anyone choosing to. A new caller of `ClientBundleBuilder.BuildAsync` passes
  `takeTemplates: false` unless staff asked for exactly that. The environment built from
  (`ClientEnvironment`) is a live setting: read it through the monitor, never keep it.
- The comparison staff read before taking templates in packs them through the same
  `ClientBundleBuilder.PackTemplates` the take does, and both comparisons (Habbo's templates, a
  publish target's copy) read their differences through `BundleComparer`. A change to how a
  bundle is packed goes into `PackTemplates`, or the comparison says one thing and the take writes
  another.
- `HabboClientService` reads and writes `environments.json` and each release's folder only while
  holding its one gate (`_state`). Two downloads end side by side, and the panel reads the status
  while they do; Windows refuses to replace or rewrite a file another of them has open, which
  failed the download that asked and left its environment on no release (the Windows quality job
  failed on it about two runs in five). A new read of those files takes the gate, or is a
  `...Held` method whose caller does.
- Which of the reception's variables matter is said once, in `HotelViewInUse`: the served
  `external_variables` and the pull of Habbo's current view both ask it. Habbo's variables keep
  every promo it ever ran (2600 of them, about 80 in use), so a new variable the client reads under
  a promo's or background set's code goes into its `CodeKeyPattern`, or the file fills up with the
  old ones again.
- Which image library pictures the reception shows is said once, in `HotelViewPictures`: the
  asset sync lists them from it (`Shown`) as it lists the catalog's pictures from the pages, and
  the pull of Habbo's view offers them from it (`Of`). A widget that loads a library picture by a
  name of its own (a teaser by page, a meter by goal) goes into `Shown`. The rest of the client's
  library pictures are said once, in `ClientLibraryPictures`: a client view that loads one by a
  path of its own code goes into its `FIXED`, and one named by a new table or variable into
  `Shown`. A publish points `image.library.url` at the hotel's own copy and the client has no
  fallback, so a picture left out of both is broken for players, not loaded from Habbo. The pull
  also writes Habbo's full addresses of its library as `${image.library.url}...`
  (`HabboLibraryAddresses`):
  a hotel could not host a picture whose variable named Habbo's host, and before, the pull copied
  nothing at all while `image.library.url` was Habbo's.
- Every path under `c_images/` belongs to one kind, which `ImageLibraryPaths.OwnerOf` says: the
  catalog's pictures and icons (`catalogue/`) and the badges (`album1584/*.gif`) are kinds of their
  own in the library's folders. Code that starts from a library path asks it before it looks a file or
  a record up; taking `LibraryImage` for granted gave one file two records, and a delete of one took
  the other's picture.
- A library picture the client names after a row (a quest, a daily task, a badge part, a wallpaper for
  sale) goes into `ClientGamePictures`. A library folder with a variable of its own goes into
  `PublishedAddresses.FOLDERS`, with a full address: the client fills in one `${...}` and not one in
  what that was. It moves only once the hotel has every picture of it.
- No picture address of ours names Habbo's host, in code, settings or the client's config: the sync
  copies the picture and the address is the library's. `HabboUrls`, where a sync copies from, is the
  one place that names it.
- A name is checked as its kind's (`IAssetBundleStore.IsValidName(kind, name)`): an image library
  picture's has folders in it, which the check for a name alone refuses, and a sync then skips it.
- A picture another host has is taken into the image library through `IImageLibraryCopies`, and the
  hotel's own address for the library comes from its `GetAddressAsync`, never from
  `image.library.url` alone: that names Habbo's until a publish moves it, and a picture written as
  Habbo's address plus the hotel's own path is at neither. The client fills in no
  `${image.library.url}` in a furni's map data, so a furni is given the full address.
- What names a library picture is listed in `MediaLibrary.UsesAsync`, or the media library calls the
  picture unused and staff can delete it from under what shows it.
- A furniture file's address at Habbo is the one the client builds (`RoomContentLoader`), from the
  name it loads the item by: `FurnitureAssetNames.BundleNameOf`, never furnidata's classname, at the
  highest revision of every item loaded under that name. The sync, the furniture status and its
  editor (`AssetName`), the used check and Habbo's icons all go by it. The sync once downloaded
  `post.it` under its own name at its own revision 0, which Habbo has no file for, so the Pad of
  Stickies (`post_it`, a second item in the same furnidata) never downloaded; the rename had been
  copied from nitro-studio, not the client. The `poster` item has no bundle of its own at all:
  what shows a definition's bundle shows `Posters` for it. The panel showed it as missing, and the
  editor offered to upload a `poster` bundle no client would load.

## Furniture library

- Habbo's furniture data is held as its file, never parsed: `HabboFurnitureList` keeps the bytes and
  where each item is, and parses an item for whoever asks (`Find`, `Items`). Held as `JsonObject`s
  the 10 MB file took 90 MB for as long as the server ran. What goes over the whole release takes
  the items one at a time and keeps only what it needs of each (the import preview).
- A definition is compared with a value through `FurnitureField.Holds`, which reads the column, never
  by writing both out as JSON: the list compares every field of every definition when it is first
  opened. Habbo's last taken-in values (`habbo_furniture.data`) are read only for the definitions
  that differ, a couple of dozen of 18,000 on a hotel that takes Habbo's in.
- What runs for every definition looks its answer up. `StockFurnitureLogics` tried 580 patterns as
  regular expressions on each name, more than half of the list's first load; a whole name is now
  found in a dictionary, and only a pattern with a wildcard is tried.
- What every page of the panel waits on does no work for one of them. The gamedata status built all
  seven client files to name them, which only Sync & publish shows: after a restart Clothing, Effects
  and Pets stayed blank for seconds over lists that take milliseconds. The files are a route of their
  own (`/gamedata/files`), and a page asks for the assets' overview, which goes over every bundle when
  one changed, only when it shows it (`useGamedataAndAssets`).
- A version of Habbo's keeps its whole file in its row, so its line in the panel is read through
  `ToSnapshots()`, which leaves the file in the database.
- A table that gets a row for each version or each change says when a row goes, in the change that
  adds it: Habbo's versions past `KeepHabboVersions` go with each check, and a change set's rows after
  `HistoryDetailDays` (`GamedataHistoryCleanup`), the set itself staying. Nothing deleted either, and
  Habbo's files alone grew by over a megabyte a day. A change records the fields that changed, never
  the record whole: one field of every furni once wrote 20 MB. What asks whether something ever
  happened asks the sets (`GamedataChangeSets.Touching`), which outlast both.
- A stored record is in the one shape Habbo's is read in, so an import compares the texts first and
  parses only a record that differs: reading all 4,000 figure records to find nothing changed took
  138 MB.
- The furniture data is written an item at a time, as the definitions are read
  (`FurnitureDataWriter.WriteAsync`): it is built on the next request after every edit, and making
  all 18,000 items as `JsonObject`s before writing one took 145 MB for a 10 MB file. A new field gets
  its writer in `FurnitureField`, beside its reader. Reading fewer columns would save nothing: those
  the file leaves out are nearly empty.
- What takes whole tables to work out is kept in a `KeptUntilChanged`, by a version that says
  cheaply what it was made from, read before the rows: `RowsStamp` for a gamedata table,
  `BundlesStamp` for bundles, `IAssetBundleStore.FolderStamp` for their files. A copy that only had a
  time limit (the figure data) read 4,000 records again every five minutes to find nothing changed.
  Everything it looks at goes into the version, and whatever writes a bundle's row sets its
  `UpdatedAt`: the sync changed a pet's types without, and nothing kept could have noticed.
- A client file made from a whole table is kept with its origin (`BuildOrigin`, `made_from`), so a
  restart serves it without making it again: every restart took a second and 195 MB to find nothing
  changed. Whatever such a build reads goes into its origin (`GamedataFileService.MadeFromAsync`),
  read before the rows, or a restarted server serves the file from before it changed. A stamp is not
  enough there: a row edited by hand while the server is stopped shows only in the table's checksum.
- What the list does to many takes the ids of the furniture selected, and `null` ids mean every
  definition: a new action gets a dialog of its own in `SelectionBar`, not a button in the toolbar.

## Shared host pieces

Three things every panel-driven feature needs live once, in `Turbo.Runtime`. Asset jobs and plugin
jobs were two copies of one runner, and only the asset copy waited for its job at shutdown; the
publish-password and repository-token sealers were two copies of one class. A feature that needs
one of these uses it, and does not copy a neighbour.

- **A background job the panel watches** runs on `HostJobs<TKind>` (`Turbo.Runtime/Jobs`). The
  feature's own class owns one, maps `HostJobSnapshot<TKind>` to the feature's snapshot, and is
  registered as the hosted service that calls `StopAsync`, so shutdown rejects new jobs, cancels
  the one running and waits for what it still saves. `AssetJobs` and `PluginJobs` are the two
  examples; what differs between them (per-step totals, or counted steps with the outcome as the
  last log line) is in the feature's progress adapter, not in the runner.
- **A secret kept in the database or a file** is sealed by a `SecretSealer` subclass
  (`Turbo.Runtime/Secrets`) that names its key: the `[SecretSetting]` option when set, or else a
  key file made once in the feature's folder. Each feature keeps its own key, so what one sealed
  stays readable when another's key is replaced.
- **An option that names a program, a file or a folder is a `[StartupSetting]`**, and so is the
  address of an API a saved secret is sent to. `settings.manage` is a permission to run the hotel,
  not the machine it runs on: with the camera's renderer command, the plugin folder and the file
  `api-docs` answers in the panel, it was both. `ServerSettingsTests` fails on a name ending in
  `Command`, `Script`, `File`, `Folder`, `Path` or `Directory` without the attribute.
- **A saved secret goes only where it was entered for.** When staff change the address it is sent
  to (a publish target's host, an AI provider's `Url`, a client repository's), the secret is
  dropped or the change refused until it is entered again; otherwise whoever may change the address
  reads the secret at a server of their own.
- **A program that runs others' code gets an environment made for it**, as `BuildCommands`
  (`Turbo.Gamedata/ClientReleases/Building`) gives git and the client's build: the few variables it
  needs by name, never the server's own, where `start.sh` puts the whole `.env` with the database's
  password. A token goes to the one program that needs it, in its environment and for one host; in an
  argument or an address every user of the machine can read it.
- **A commit staff name is found on its branch, and reached from the branch's newest**
  (`ClientSourceBuild.FindAsync`, `ClientGit.CheckOutAsync`), never asked of the host by its hash.
  GitHub gives out the commits of every fork and pull request under the repository's own address, so a
  hash alone would let whoever may press Build run a stranger's code, past the permission that choosing
  the repository takes; and a plain git server gives out none that way.
- **`ClientReleaseService` alone publishes the client**, and the hotel's ids change as the last step of its
  deploy, once every target has the whole client. There were four ways (an upload, a build sent with a token,
  a hook at another host, the Linux scripts' own build), and each had to learn again when the ids may
  change. Another process that wants a client asks the running server for one
  (`Turbo.Main setup --client`, `AskForBuildAsync`); it does not publish.
- **What has to go on while the hotel restarts is a service of its own**, never a child of the host: the
  imager (`scripts/imager/serve.mjs`). It and the hotel (`ClientImager`) meet only in a folder, each writing its
  own file whole (beside it, then moved): what is wanted with a request id, and what became of it with the
  time. A name changed on one side is changed on the other, and in both tests
  (`scripts/tests/test_imager_service.py`, `ImagerServiceStub`).
- **The hotel works out what another process needs of it and hands over the values**, as `ImagerSettings` does in
  `wanted.json`. The service read them from the served external variables over a copy of the client's own
  configuration, so it knew neither which address is a folder on this server (each bundle went out through
  the web server and back) nor when one moved. What is handed over goes stale, so its owner looks whether it
  changed (`ClientImagerWatcher`).
- **What happens when somewhere else changes is polled** (`ClientRepositoryWatcher`,
  `PluginUpdateWatcher`): a hotel need not be reachable from there, and no secret has to be set up at
  the other end. What was found is marked as seen *before* it is acted on, and the mark is taken back
  only when the server itself was stopped: a build that fails, or that takes the server down with it,
  is otherwise begun again every minute.
- **GitHub is asked through `GitHubClient`** (`Turbo.Runtime/GitHub`): a release by tag or the
  newest, the commit a branch is at, and the source archive of either. It takes the API address
  from the caller's config class and holds nothing plugin-specific.

And one rule for a host service that takes several implementations of an interface:

- **What a plugin should be able to add to is not read as `IEnumerable<T>` from the container.** A
  plugin's container is its own and loads later, so a service holding the host's list never sees
  it: quests could not be a plugin because the fact recorder kept the listeners it was built with,
  and the earnings vault kept its sources the same way. Give the interface a registry over
  `CopyOnWriteList<T>` that is asked at each use, filled by an `AssigneeFeatureProcessor<T>` (both in
  `Turbo.Runtime`; `IncomeRewardSourceRegistry` is the shortest example), and log and skip one that
  throws. Drop core's own `AddSingleton` lines: the scan covers core's modules too, so both would
  register each twice.

Long work on the whole database from the panel (a backup, a rebuild of tables) takes `DatabaseWorkLock`
(`Turbo.Admin/Tables`): a backup reads every table as it was at one moment, and MySQL fails that read for
a table rebuilt since. A statement that locks a table sets `lock_wait_timeout` first, as `TableOptimizer`
does: while it waits, everyone who asks for the table waits behind it, and the database's own limit is a
day or more.

## Web routes

The hotel has one web host, `WebApiHost` in `Turbo.WebApi`, on one address (`Turbo:WebApi:Url`).
There were three (the panel's API, the public API and the gamedata files), each a copy of the same
Kestrel set-up, failure handler and forwarded-header rules on a port of its own, and a hotel
needed a proxy rule per port.

- **A project adds routes by registering an `IWebApiRoutes`**
  (`services.AddSingleton<IWebApiRoutes, XRoutes>()` in its module); the route classes stay in
  the project's own `Api` folder. Nothing builds a `WebApplication` or listens on a port of its
  own, and no project gets a `Url` option.
- **Every set maps under its own prefix**: `/api/admin` (the panel), `/api/public` (the public
  API and the site's own routes), `/api/plugins/<key>` (plugins' routes, through
  `IPluginWebRoutes`: `docs/plugin-web-routes.md`), `/gamedata` (the client's files). A new set
  takes a new prefix under `/api`; it does not map onto another set's.
- **An address given to a client starts with the hotel's own, never with `/gamedata`.**
  `Turbo:Gamedata:PublicUrl` is the whole public address of the files, and need not end in `/gamedata`:
  that is only where the web host has them. Build one from `GamedataFiles.RootOf` (or
  `IGamedataHost.PublicUrl`) and the file's own path, and answer a redirect relative to the address
  asked. Six places each put `/gamedata` behind the setting, so a hotel could not give the files a
  domain of their own.
- **A web server in front passes each set on by its prefix, and two places say which.** For a hotel
  installed with `scripts/linux`, `setup/caddy.sh` there writes them all; with Ploi it is the examples in `scripts/ploi` and in the panel's
  and the site's repositories. A new prefix, a larger upload or something new a page may load (its
  `Content-Security-Policy`) goes in both, and the panel's `/api/admin` in no other site. A path that is
  passed on unchanged includes the path itself: `wss://example.com/ws` has nothing behind it.
- **An answer that stays open ends when the server stops.** Kestrel waits for every open answer before it
  stops, and the host cuts a slow stop off: rooms and players are then not saved. A stream waits on
  `IHostApplicationLifetime.ApplicationStopping` too, as `LiveEndpoints` does. Without it one open panel made
  each restart, such as after a deploy, take 30 seconds and end uncleanly.
- **What applies to one set goes on its group, never on the host.** A CORS policy or rate limit
  is added in `AddServices` under a name that says whose it is (`admin`, `gamedata`,
  `web-sign-in`) and put on the set's group with `RequireCors` / `RequireRateLimiting`; a session
  check is an endpoint filter on the group. The host has only what every set shares: forwarded
  headers, the failure handler, `UseCors()` and `UseRateLimiter()` with no default policy, and the
  rest of a refused upload.
- **A route refuses an upload without reading it, and its sender still reads why.** Kestrel closes the
  connection on a body over the size limit, so a sender that writes it all before it reads (.NET's
  `HttpClient`) got a broken pipe, not "larger than 64 MB" or the 401 of a session that had ended.
  `WebApiHost.LetSenderFinishAsync` lifts the limit once the answer is made, for every route, so a
  route does not read a refused body itself. It is Kestrel's five seconds: a sender like that who takes
  longer still loses the answer. One that reads while it sends (curl, a browser) does not need it.
- **Being on one address is not being reachable from one place.** Which domain reaches which
  prefix is the proxy's decision (`scripts/ploi/`, and each site's `nginx.conf`): the panel's
  domain forwards `/api/admin/`, the public site's `/api/public/` and `/api/plugins/`. A route
  is never safe because "only the panel's domain reaches it"; an admin route still declares who
  may call it (`AGENTS.md`, *Admin API routes*).
- **A member added to a snapshot the panel shows is added to its response record too**
  (`<Name>Response` and its `From`, in the project's `Api/Contracts`), in the same change as the
  panel's type in `turbo-admin/src/api/`. `FurnitureDefinitionDetail` gained `Directions` and the
  panel's `FurnitureDefinition` did, but `FurnitureDefinitionResponse` did not, so the editor
  showed every furni's directions as empty and as differing from Habbo's, even after an import had
  filled them; `FurnitureListTests` now checks every member of the detail reaches the JSON.
- **A JSON file staff pick is read with `AdminJsonBody.ReadAsync`**, with the most bytes the route
  takes. Model binding refuses a body over Kestrel's 30 MB and answers a wrong one with an empty
  400; this raises the limit for that route alone and says in words what is wrong with the file.
  The catalogue capture and the room copy both read through it.
- **A public route says what it answers where it is mapped**, with
  `.WithApiDoc(new ApiDoc(tag, summary) { Response = typeof(...) })`. The server's build writes
  `api-docs.json` from those (`Turbo.Main api-docs`, the `TurboApiDocs` target), and
  `api-docs.html` from that document (`ApiDocumentPage`: the page shows what the document holds
  and reads nothing else, so a new thing a route says of itself goes into the document first).
  `/api/public/api-docs` serves the files, the page to a browser. `ApiDocumentTests` fails on a route under `/api/public`
  that is neither documented nor on its list of the site's own routes.
- **Mapping a route reads options and nothing else.** The document is written without a hotel:
  the route classes are constructed over `DescribeOnlyServices`, where an options class is its
  defaults and every other service refuses to be called. An endpoint class that queries the
  database or calls a grain in its constructor or in `Map` breaks the build's document step. A
  route that exists only when an option is on is in the document only when the option's default
  is on.

## Updates

The server never updates itself: an updater beside it does (`scripts/linux/deploy.sh`, which `scripts/ploi/update.sh` runs where the installer wasn't),
and the two leave each other files in `Turbo:Updates:Directory` ([`scripts/linux/README.md`](../../scripts/linux/README.md),
*What an update is*). `Turbo.Operations/Updates` is the server's end of it.

- **A request from the panel only asks for the newest version.** A repository, branch, commit or command in it would let
  whoever gets into the panel run their own code as the hotel's user. So a new choice of that kind is a setting on the
  server's side, in `turbo.conf` and in the `.env` that `update.sh` reads, not a field of `request.json`.
- **There is one updater.** What Ploi needs differently is a setting that `update.sh` hands `deploy.sh` (where the folders
  are, what listens), not a script that updates its own way. The panel and the site were deployed by themselves there, so
  they could be of another version than the server (`scripts/tests/test_ploi_update.py`).
- **Whoever stops the server asks it to.** A script that ends a running server goes through `turbo_stop` in
  `scripts/ploi/lib.sh`, which has players warned with the restart countdown, and not through `kill` or `systemctl`.
  A deploy used to end it without a word.
- **The two ends may be of different versions**: the server that runs is the old one while the script is the new one's. A
  file neither knows is no answer, not an error; a word or field is added, and none gets another meaning.
- **What a newer version may refuse is asked before the hotel closes**: a plugin it would not load (`Turbo.Main
  check-plugins`), data its migrations delete (`migrate --status`), a disk without room for the backup (`backup --check`).
  A new refusal at startup gets such a question too. The migrator refused to delete data only once it ran, so a hotel
  would have closed, failed and gone back for something a look beforehand tells.
- **The database changes only between the backup and the note's removal** (`.deploy/undo`). Anything a deploy does to the
  database or to what is live goes in there, so that one that fails or is cut off is undone whole.
- **What a server changes in its files as it starts has to go back too**, as the version before doesn't know of it. Only
  the folder of `Turbo:Assets:Directory` does (`turbo_keep_assets` in `scripts/ploi/lib.sh`): one that moves files in
  another folder that releases share keeps that one the same way, or leaves the old files there. The server moved its
  catalog pictures and badges to new folders, and a hotel whose update then failed had none of them
  (`scripts/tests/test_deploy_undo.py`).

## Themes

- Theme session initialization consumes variables and revision from one `IThemeFileService.ThemeViewAsync`
  result. Keep one materialization cache for session and live views; preserve default null projections,
  text URL placement and bounded revision retention. Do not pair independent variables/look reads.
- Theme creation and package installation (staging, the key reservation, publishing under the
  reload gate, rollback) are a boundary of the plugin manager: [`CONTEXT.md`](../../CONTEXT.md),
  *Hard boundaries*.

## Content packs

A pack gives the hotel rows of its own tables (`docs/packs.md`). `PackInstaller` (`Turbo.Packs/`) owns the
rules (`PackRules`) and the ledger; a section (`IContentSection`, beside the service that owns its data)
only says what an item is and how the hotel reads and saves its rows.

- **A pack is not a plugin.** Packs were a `content/` folder in a plugin first. The hotel's own rows
  then came with what a plugin has and a row has not: on and off, rollback, an uninstall that
  tried to take back what players used. A pack is installed once, and what it gave is the hotel's.
  A plugin that ships hotel data ships a pack beside it.
- **The pack wins over what staff changed of its rows, and staff are asked first.** An update exists
  to bring the hotel up to the pack, and keeping every edited row left hotels on old versions with
  no word of it. Where people made the hotel differ (`PackConflict`), the report carries both values
  and the plan asks; what goes by itself is in `PackRules.Decide` and nowhere else. A new
  section answers `Compared` with what staff can read, since that is what they are shown.
- **Without somebody to ask, nothing staff did is replaced.** A retry has no plan, so it writes only
  items that waited, as the hotel itself, and leaves a row staff made or changed meanwhile.
- **Default data is neither a migration nor a table in C#.** What every new hotel starts with is in
  `scripts/sql/fresh-start/` (`docs/database.md`), which `setup` runs when staff say so; what a
  hotel adds later is a pack staff install. The one exception is what Habbo's own furni do
  (`Turbo.Database/Furniture/Defaults/`), which lies beneath what a pack says. No row is ever put
  in on start: the currency seed migration wrote rows into every hotel as it migrated, an install
  nobody asked for, and was retired.
- **A section writes through the editor the panel uses, as one batch with a dry run.** The
  editor's save of one row is a batch of one (`BatchSaves`), so a pack's item and a row staff
  typed pass the same checks. The room model import had its own loop over the single save and its
  own "replace" rule beside the editor's.
- **An item's key is what the client knows the row by, checked in the client.** Event categories
  were keyed by name, with a new "no two of one name" rule in the editor to make that work, until
  Habbo's own list and `RoomAdsCatalogWidget` showed the client never shows the name: it titles a
  category by `navigator.searchcode.title.eventcategory__<id>`. The key is the number, the new
  row takes the number the item names, and the name rule was taken out again.
- **`Normalize` gives an item the JSON the hotel's row reads back as**: trimmed, cased and
  defaulted as the editor stores it. The ledger's hash is of the row as the hotel has it after
  the write, read back through the section, never of what the pack held, so a value the editor
  adjusts does not read as "staff changed it" at the next install.
- **A pack holds no id and reserves none.** A new row takes the next id the hotel has free, and
  the ledger ties the item's key to it. Achievement packs declared id ranges
  (`IAchievementPack.IdRanges`, 1001 for Habbo's, 100000 for a hotel's own) so that two packs
  could not collide, and the catalog refused an id outside its owner's range. The key was
  already unique, and the client compares an achievement's id only with itself.
- **Nor does it hold a number of the hotel's inside a value.** Clothing, effects and pets are
  numbered by each hotel, and their numbers are in outfits, furni params, offers, prizes and wired.
  A section writes each through `ContentNumbers.ToPack` as it reads the hotel's row and through
  `ToHotel` as it gives one (`docs/packs.md`, *Names in place of numbers*), asks `ToHotel().Missing` in
  `MissingAsync`, and passes `Normalize` through `ContentNumbers.Tidy`. Where the numbers are is said
  once for each kind of data (`FurnitureContentNumbers`, `RoomCopyNumbers`, `EffectCustomParams`,
  `ContentTranslation.Figure`), and the same function goes both ways. A new place that holds such a
  number goes in there, or a pack of it puts the wrong clothes on somebody in the next hotel.
- **Waiting is for what the hotel can be given; refusing is for what is wrong with the item.**
  `MissingAsync` asks the domain's own check (`AchievementCatalog.LackingAsync` uses the lookups
  `Validate` uses) and never restates it. Installed at startup, the Habbo achievements were one
  import: a single missing badge text refused all 168 and logged a warning nobody saw.
- **What the hotel has to have is asked of what is being published, not of all it holds.** The
  catalog checked every achievement's badge image and text on each import, so on a hotel that
  started with Habbo's and had no badge images yet, turning one off was refused over another's.
- **A domain that has an audited write path is written through it, as one batch.** The
  achievements section publishes through `AchievementCatalog.ImportAsync`, which the panel and
  the console use: a new revision, never an edited row. `achievement sync` was a second way to
  bring definitions in, with its own report of missing texts and images.
- **What uses a row across sections is part of its editor's "in use".** A pack's achievement pays in
  the pack's currency, and deleting that currency left the catalog refusing every later publish
  ("Invalid reward payload or currency"). `AdminCurrencyEditor.InUseAsync` counts the
  achievements that pay in it.
- **What the server reads of installed packs, it reads from the files it keeps, by their
  revision.** `IInstalledPacks.ItemsAsync` answers a section's items of every pack the hotel has,
  and `Revision` moves whenever that can change: an install or a retry. The furni library keeps
  the behaviours it read until the revision moves (`FurnitureBehaviourLibrary`).
- **A write that makes what a pack waits for says so after it has let go of its lock.**
  `GamedataFurnitureService` queues the classnames it made and calls `IPackRetry.ArrivedAsync` once
  `GamedataWriteLock` is released; the retry gives the waiting items through that same service.
  Installs and retries take turns (`PackInstaller`'s `_turn`), and an arrival that comes in during a
  turn is kept and run by whoever ends the turn, never started inside it: a section's own write may be
  what made the furni, and a retry begun there would wait for the turn its caller holds.
- **Wait only for what a row can't be written without.** A recycler prize is its level's number
  and a furni's classname, read when a recycle draws, so it is installed whether or not the
  hotel has either. Its first form waited for its level, which the prize never needed.
- **A plan counts in what the pack's own earlier sections bring.** A section names what its
  items give the hotel (`IContentSection.Brings`, in `ContentNames`' words), and the plan takes
  a later item whose every missing name is on its way as given, without asking its editor: the
  editor checks against rows a plan has not written. Before, a pack with a currency and an
  achievement that pays in it planned the achievement as waiting and installed it as given.
- **A pack holds any file the hotel keeps.** The files section took catalog pictures alone at
  first, so an achievement's badges had to be uploaded by hand before its pack. `ImageContentSection`
  and `SoundContentSection` take a file by its path in the asset folder, whichever kind keeps it,
  and what may be kept under a name is `AssetFiles.ProblemOf`, for a pack and an upload alike. A
  new kind of asset gets its place in a section in the same change.
- **A file is read before it is kept, by the code that keeps it.** `IAssetBundleService.ReadFileAsync` and
  `UploadFileAsync` share their reading, and `AssetFiles` places a picture for the preview, for the
  import and for a pack. A preview with a reading of its own would promise what the install refuses.
- **What the Import page installs goes through the route of the page that owns it.** `ImportEndpoints`
  reads files and keeps those with no route of their own (pictures and sounds); packs, captures, rooms, chat
  bubbles, bundles, furni and clothing use theirs, with their checks, and the panel's `runImport` only orders the
  calls. Something new to import gets its place in `recognise.ts` or `/import/read`.
- **No page has an upload window for what Import takes.** Nearly every page had one, each with rules of its own:
  the Library's replaced Habbo's file without a word, and a badge's picture had a route for itself. A page that lacks a file links to Import, and says what the file is to be kept as
  with `importTo` (`lib/importTo.ts`). What stays beside a field is an upload into an editor with unsaved
  changes (the image picker), and it keeps its file through the import's route.
- **A section whose rows are changed on more than one page says what each needs**
  (`IContentSection.InstallNodesOf`): catalog pictures need the catalog's node and badges the
  gamedata's, though both are `c_images`.
- **An item names exactly one row.** A pack's furniture behaviour is for the classname it says and
  no colour variant of it. The server's own lists do match `fridge*2` by its base name, which a
  ledger can't follow: one item would stand for rows it does not list, and nothing could say
  which of them it gave.
- **What the server gives by itself is not the hotel's own** (`IContentSection.IsBuiltIn`). A
  fridge taken in from Habbo holds the server's drinks, which nobody at the hotel chose, so an
  install gives a pack's over them without asking staff to choose. The ledger has that row as given,
  never adopted.
- **What players come to own is made once** (`IContentSection.Updates` false). A room is its
  owner's once built, so the installer answers unchanged for a row the pack gave that still
  exists, without reading, hashing or comparing it. Hashing a room to tell whether staff changed it
  would call every room a player furnished changed, and write the pack's copy over it.
- **A row with no key of its own is matched by its id or not at all** (`Listed` false). The
  rooms section answers `ReadAsync` for the ids the ledger or a new pack names and ignores a
  pack's keys, so a hotel's room is never adopted for sharing a file's name. Its rows carry no
  value; a room is exported only in `WritePackAsync`, for the rows a new pack takes. Reading
  the value in `ReadAsync` would export every room of a pack on each update to compare it.
- **What a real write made is recorded without the caller's cancellation.** A room has no key to
  find it by afterwards, so one the ledger did not hear of is built again by the next install.
  The installer reads back and saves with no token after a write that was not a dry run, and
  a section that makes costly things one by one answers for each (a failed or stopped one as
  refused) instead of throwing after some were made.
- **A choice that must hold for a later retry is stored with the pack; one for this install is
  not.** Whose the rooms are is asked once and kept in `content_packs.room_owner`: a furni that
  arrives weeks later brings no staff member to ask, and a room that waited must not go to
  someone else than the rooms built at the install. Building without the missing furni is said
  for one install and forgotten.
- **Nothing a section needs is asked of items the installer will not write.** `MissingAsync`
  gets the items that would be written, not the whole pack: planning a room walks its every
  furni, and an update asked that of every room already built.
- **A row's target is what stays the same when the row is saved again.** The reward track store
  writes a track whole, so its row id changes with every save; the ledger's target is the track's
  own id. A target that moved would read as "staff deleted the row" at the next install.
- **An item never holds a number that is the hotel's own.** A reward track stores the id of the
  furni a prize draws, which is another number in every hotel: the item names the classname, the
  section writes the id, and reads the classname back. The seeded tracks held Habbo's numbers,
  which named no furni or the wrong one on every hotel but Habbo.
- **A pack's write is logged as the pack's, under the staff member who installed it.** The
  command log's source is `pack` (`AdminActionLog.PACK_SOURCE`) and the arguments end with
  `for <pack key>`: the source column holds 16 characters, so the key does not go in it. An
  editor writes its line through `AdminActionLog`, and takes the pack's key beside the actor;
  the reward track editor had a private copy of the log's write that could only say `panel`.
- **A file that comes with an item is told by what it holds, not by its bytes.** A chat style's
  bitmap is in the item's value as a hash of its size and pixels (`ChatStyleService.PixelsOf`).
  The hotel keeps Habbo's PNG files as Habbo wrote them and its own as its encoder writes them,
  so a hash of the file would call a style changed for being saved again. The bytes are read
  from the pack's folder as the item is written (`ContentBatch.Folder`); the ledger never holds
  them.
- **A domain whose every save rebuilds something saves a section as one batch.** The chat style
  service built the client's bundle after each style, and a plugin's seed looped over the single
  save. `SaveManyAsync` saves them in one transaction, so a later style is checked against the
  earlier ones and a dry run leaves nothing, and builds once. The single save is a batch of one.
- **A second way in is removed when a section replaces it.** A plugin's `chatstyles/` folder was
  read on every load with its own rule for which bubbles to add, and the panel took a whole
  bundle file. Both went with the `chat-styles` section: one format, one set of outcomes.
- **A row's value is what the pack would say of it, or it is updated forever.** The ledger
  takes an untouched row for changed when its read-back differs from the pack's item, and
  writes it again on every install. So the furniture item leaves out what another section puts
  on the definition (its behaviour's section) and every field that is a plain definition's, and
  the write keeps what it leaves out. Check a new section with a second install of the same
  pack: every item is unchanged.
- **A shared file is its own section, not a field of the rows that use it.** A furni's bundle
  in the furni's value made one changed file read as every colour's change. `bundles` has its own
  ledger rows and is installed before `furniture`.
- **A folder in `content/` is a section.** There is no list of folder names set aside for
  sections' files (`files`, `bundles`): an item's files lie in its own section's folder, and a
  folder no section has is reported.
- **A section of files alone extends `FileContentSection`.** Bundles and pictures
  differ in the key a path has, the hash and the store behind them; reading the folder, the
  faults, the ledger's value and the export are the base's.
- **What staff arrange is not what the pack gave.** A catalog page's parent is where it is
  first put. The section hashes a page without it (`IContentSection.Compared`), so a page staff
  moved is still as the pack gave it and an update leaves it where it is. Hashed with the parent,
  a moved page would be listed as changed by staff, and moved back by every update.
- **An item of several rows is saved whole or not at all.** A catalog page is the page and its
  offers, saved as one step of the editor's history; an offer the editor refuses undoes the
  step. Half a page reads back as a page staff changed, and the next plan would say so.
- **A choice staff make of the hotel's rows names the row by its id.** The page new catalog
  pages go under is `PackInstallOptions.CatalogParentId`. Its first form was the page's link
  key, which a page need not have and the panel's own tree does not pick by. A pack names
  another row by its key; staff name the hotel's by what the panel holds.
- **Deleting what a pack no longer has is the ledger's call, never the pack's.** Only a section
  whose pack may be the whole table can (`IPruningContentSection`), and then only
  rows the pack gave that are still as given go, through the section's own `RemoveAsync`,
  for a section the pack still has items of and whose file read without a fault. The catalogue
  import this replaced deleted every page its capture lacked, the hotel's own with them, and
  needed a mark on each page to be usable; a list that failed to read would have emptied the
  catalog.
- **What an install gives has arrived.** The installer queues what each given item brings
  (`Brings`) for the retry, so an item of a later section or another pack that waited for it
  is given with no section saying so. A section calls `IPackRetry.ArrivedAsync`
  itself only for rows that are made outside an install (the furni library's own writes, an uploaded
  bundle's parts, effect or pet, a piece of clothing staff make).
- **What a section ends an install with goes in `InstalledAsync`, not at the end of
  `WriteAsync`.** After a section's write come the ledger's save, the rows the install deletes
  and every later section. The catalog pages' section published at the end of its write: a
  page pruned by the same install stayed in front of players, a pack with pages and a front
  page published twice, and a publish that threw lost the ledger's record of pages already
  saved. The installer calls `InstalledAsync` once every section is done, for each section
  that added, changed or deleted a row; sections that end with the same thing share one call
  that does nothing the second time (`CatalogContentPublish`).
- **An item that is the whole of something has one constant key and one constant target.** The
  catalog's root and its front page are one item each: the featured items are deleted and made
  again by every save, so their row ids are no target, and the ledger knows the front page as
  the one thing it is.

## AI continuations

- **AI continuations report queue rejection and close interrupted tool history.** An approval
  must not report success when its continuation was not queued. Cancellation after a tool may
  have changed state must persist an error result for every unanswered call, without replaying
  the tool. Updates to one provider's key merge the authoritative settings map in a database
  transaction; never replace the map from a silo's cached options.
