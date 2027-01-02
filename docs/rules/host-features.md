# Host Feature Rules

- [Hand items and vending](#hand-items-and-vending)
- [Assets](#assets)
- [Furniture library](#furniture-library)
- [Shared host pieces](#shared-host-pieces)
- [Web routes](#web-routes)
- [Updates](#updates)
- [Themes](#themes)
- [AI continuations](#ai-continuations)

Rules for host-side features an operator drives from the admin panel: hand items and vending
configuration, asset discovery and jobs, the furniture library, the web host's routes, updating the hotel,
themes, and AI continuations.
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
- Furniture import applies known vending defaults only while creating floor definitions assigned
  the vending logic. Preserve existing server fields.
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

## AI continuations

- **AI continuations report queue rejection and close interrupted tool history.** An approval
  must not report success when its continuation was not queued. Cancellation after a tool may
  have changed state must persist an error result for every unanswered call, without replaying
  the tool. Updates to one provider's key merge the authoritative settings map in a database
  transaction; never replace the map from a silo's cached options.
