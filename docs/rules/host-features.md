# Host Feature Rules

- [Hand items and vending](#hand-items-and-vending)
- [Assets](#assets)
- [Shared host pieces](#shared-host-pieces)
- [Web routes](#web-routes)
- [Themes](#themes)
- [Plugin content](#plugin-content)
- [AI continuations](#ai-continuations)

Rules for host-side features an operator drives from the admin panel: hand items and vending
configuration, asset discovery and jobs, the web host's routes, themes, plugin content, and AI
continuations.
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
- A furniture write gives a definition the behaviour an installed pack has for it only as it
  makes the definition or sets its logic (`FurnitureBehaviourApplier.Apply`), and only when the
  definition holds none. Preserve existing server fields and keep historical migration seed data
  frozen.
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
  also writes Habbo's full addresses of its library as `${image.library.url}...` (`OntoLibrary`):
  a hotel could not host a picture whose variable named Habbo's host, and before, the pull copied
  nothing at all while `image.library.url` was Habbo's.
- A name is checked as its kind's (`IAssetBundleStore.IsValidName(kind, name)`): an image library
  picture's has folders in it, which the check for a name alone refuses, and a sync then skips it.
- A furniture file's address at Habbo is the one the client builds (`RoomContentLoader`), from the
  name it loads the item by: `FurnitureAssetNames.BundleNameOf`, never furnidata's classname, at the
  highest revision of every item loaded under that name. The sync, the furniture status and its
  editor (`AssetName`), the used check and Habbo's icons all go by it. The sync once downloaded
  `post.it` under its own name at its own revision 0, which Habbo has no file for, so the Pad of
  Stickies (`post_it`, a second item in the same furnidata) never downloaded; the rename had been
  copied from nitro-studio, not the client. The `poster` item has no bundle of its own at all:
  what shows a definition's bundle shows `Posters` for it. The panel showed it as missing, and the
  editor offered to upload a `poster` bundle no client would load.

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
- **GitHub is asked through `GitHubClient`** (`Turbo.Runtime/GitHub`): a release by tag or the
  newest, the commit a branch is at, and the source archive of either. It takes the API address
  from the caller's config class and holds nothing plugin-specific.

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
- **What applies to one set goes on its group, never on the host.** A CORS policy or rate limit
  is added in `AddServices` under a name that says whose it is (`admin`, `gamedata`,
  `web-sign-in`) and put on the set's group with `RequireCors` / `RequireRateLimiting`; a session
  check is an endpoint filter on the group. The host has only what every set shares: forwarded
  headers, the failure handler, `UseCors()` and `UseRateLimiter()` with no default policy.
- **Being on one address is not being reachable from one place.** Which domain reaches which
  prefix is the proxy's decision (`scripts/ploi/`, and each site's `nginx.conf`): the panel's
  domain forwards `/api/admin/`, the public site's `/api/public/` and `/api/plugins/`. A route
  is never safe because "only the panel's domain reaches it"; an admin route still declares who
  may call it (`AGENTS.md`, *Admin API routes*).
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

## Themes

- Theme session initialization consumes variables and revision from one `IThemeFileService.ThemeViewAsync`
  result. Keep one materialization cache for session and live views; preserve default null projections,
  text URL placement and bounded revision retention. Do not pair independent variables/look reads.
- Theme creation and package installation (staging, the key reservation, publishing under the
  reload gate, rollback) are a boundary of the plugin manager: [`CONTEXT.md`](../../CONTEXT.md),
  *Hard boundaries*.

## Plugin content

What a plugin's `content/` folder gives the hotel (`docs/packs.md`). `PluginContent`
(`Turbo.Plugins/Content/`) owns the rules and the ledger; a section
(`IContentSection`, beside the service that owns its data) only says what an item is and how the
hotel reads, saves and removes its rows.

- **Default data is a pack, not a migration and not a table in C#.** A migration seeds what the
  code can't run without. What a player sees (room layouts, navigator tabs, currencies, the
  catalog) is installed from a plugin's `content/` by staff, never on start. The currency seed
  migration wrote rows into every hotel as it migrated, an install nobody asked for, and was
  retired for the `starter` pack.
- **A section writes through the editor the panel uses, as one batch with a dry run.** The
  editor's save of one row is a batch of one (`BatchSaves`), so a plugin's item and a row staff
  typed pass the same checks. The room model import had its own loop over the single save and its
  own "replace" rule beside the editor's. Removal has a dry run too: the uninstall plan listed
  every row a plugin gave, though the editor then refused the currency in use and the catalog's
  root, so it promised deletions that did not happen.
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
- **Waiting is for what the hotel can be given; refusing is for what is wrong with the item.**
  `MissingAsync` asks the domain's own check (`AchievementCatalog.LackingAsync` uses the lookups
  `Validate` uses) and never restates it. Installed at startup, the Habbo achievements were one
  import: a single missing badge text refused all 168 and logged a warning nobody saw.
- **A domain that has an audited write path is written through it, as one batch.** The
  achievements section publishes through `AchievementCatalog.ImportAsync`, which the panel and
  the console use: a new revision, never an edited row. `achievement sync` was a second way to
  bring definitions in, with its own report of missing texts and images.
- **What a section removes, its editor must still stand on.** Uninstalling removes last section
  first, which is not enough: a pack's achievement is archived, not deleted, and still pays in
  the pack's currency, so deleting that currency left the catalog refusing every later publish
  ("Invalid reward payload or currency"). What uses a row across sections is part of its
  editor's "in use" (`AdminCurrencyEditor.InUseAsync` counts achievements that pay in it).
- **What the server reads of installed content, it reads from the plugins' folders, by the
  content's revision.** `IInstalledPluginContent.ItemsAsync` answers a section's items of every
  plugin that has them installed, and `Revision` moves whenever that can change: an install, a
  take-back, a retry, an uninstall (with its data kept too, when only the folder goes). The
  furni library keeps the behaviours it read until the revision moves
  (`FurnitureBehaviourLibrary`). The revision was first counted on the ledger's saves, which an
  uninstall that keeps the data never makes, so a removed pack's behaviours went on being given.
- **A write that makes what content waits for says so after it has let go of its lock.**
  `GamedataFurnitureService` queues the classnames it made and calls
  `IPluginContentRetry.ArrivedAsync` once `GamedataWriteLock` is released; the retry gives the
  waiting items through that same service. Installs, take-backs and retries take turns
  (`PluginContent.InTurnAsync`), and an arrival that comes in during a turn is kept and run by
  whoever ends the turn, never started inside it: a section's own write may be what made the
  furni, and a retry begun there would wait for the turn its caller holds.
- **A retry is the waiting items only, as the plugin, without overwrite.** It never looks at the
  plugin's other rows, so what staff changed since the install stays unreported and unchanged
  until staff install the content again.
- **Wait only for what a row can't be written without.** A recycler prize is its level's number
  and a furni's classname, read when a recycle draws, so it is installed whether or not the
  hotel has either. Its first form waited for its level and had the level refuse to be taken
  back while it had prizes. The uninstall's plan, drawn before the plugin's own prizes go, then
  said every level stays, and the uninstall removed most of them.
- **A plan counts in what the plugin's own earlier sections bring.** A section names what its
  items give the hotel (`IContentSection.Brings`, in `ContentNames`' words), and the plan takes
  a later item whose every missing name is on its way as given, without asking its editor: the
  editor checks against rows a plan has not written. Before, a pack with a currency and an
  achievement that pays in it planned the achievement as waiting and installed it as given.
- **An item names exactly one row.** A furniture behaviour is for the classname it says and no
  colour variant of it. The compiled-in tables matched `fridge*2` by its base name, which a
  ledger can't follow: one item would stand for rows it does not list, and nothing could say
  which of them it gave.
- **What players come to own is made once** (`IContentSection.Updates` false). A room is its
  owner's once built, so the orchestrator answers unchanged for a row the plugin gave that still
  exists, without reading, hashing or comparing it, and the section refuses to take any back.
  Hashing a room to tell whether staff changed it would call every room a player furnished
  changed, and offer to write the pack's copy over it.
- **A row with no key of its own is matched by its id or not at all** (`Listed` false). The
  rooms section answers `ReadAsync` for the ids the ledger or a new plugin names and ignores a
  pack's keys, so a hotel's room is never adopted for sharing a file's name. Its rows carry no
  value; a room is exported only in `WritePackAsync`, for the rows a new plugin chose. Reading
  the value in `ReadAsync` would export every room of a pack on each update to compare it.
- **What a real write made is recorded without the caller's cancellation.** A room has no key to
  find it by afterwards, so one the ledger did not hear of is built again by the next install.
  The orchestrator reads back and saves with no token after a write that was not a dry run, and
  a section that makes costly things one by one answers for each (a failed or stopped one as
  refused) instead of throwing after some were made.
- **A choice that must hold for a later retry is stored with the plugin; one for this install is
  not.** Whose the rooms are is asked once and kept in `plugin_content.room_owner`: a furni that
  arrives weeks later brings no staff member to ask, and a room that waited must not go to
  someone else than the rooms built at the install. Building without the missing furni is said
  for one install and forgotten.
- **Nothing a section needs is asked of items the orchestrator will not write.** `MissingAsync`
  gets the items that would be written, not the whole pack: planning a room walks its every
  furni, and an update asked that of every room already built.
- **A row's target is what stays the same when the row is saved again.** The reward track store
  writes a track whole, so its row id changes with every save; the ledger's target is the track's
  own id. A target that moved would read as "staff deleted the row" at the next install.
- **An item never holds a number that is the hotel's own.** A reward track stores the id of the
  furni a prize draws, which is another number in every hotel: the item names the classname, the
  section writes the id, and reads the classname back. The seeded tracks held Habbo's numbers,
  which named no furni or the wrong one on every hotel but Habbo.
- **A plugin's write is logged as the plugin's, under the staff member who installed it.** The
  command log's source is `plugin` (`AdminActionLog.PLUGIN_SOURCE`) and the arguments end with
  `for <plugin key>`: the source column holds 16 characters, so the key does not go in it. An
  editor writes its line through `AdminActionLog`, and takes the plugin's key beside the actor;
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
  in the furni's value made one changed file read as every colour's change, and gave the file
  no owner to take it back. `bundles` has its own ledger rows and is installed before
  `furniture`.
- **The uninstall's plan tells a section what goes before it.** Sections are removed last
  first, so a bundle's furni are gone by the time it is asked. Asked alone, its dry run said
  "in use" for a bundle the uninstall then removed. A section that another's rows hold in
  place overrides `PlanRemovalAsync` and reads the leaving rows by `ContentNames.RowsOf`.
- **A folder in `content/` is a section.** There is no list of folder names set aside for
  sections' files (`files`, `bundles`): an item's files lie in its own section's folder, and a
  folder no section has is reported.
- **A section of files alone extends `FileContentSection`.** Bundles and catalog pictures
  differ in the key a path has, the hash and the store behind them; reading the folder, the
  faults, the ledger's value and the export are the base's.
- **What staff arrange is not what the plugin gave.** A catalog page's parent is where it is
  first put. The section hashes a page without it (`IContentSection.Compared`), so a page staff
  moved is still the plugin's and an update leaves it where it is. Hashed with the parent, a
  moved page would be kept as the hotel's for good, or moved back by every update.
- **An item of several rows is saved whole or not at all.** A catalog page is the page and its
  offers, saved as one step of the editor's history; an offer the editor refuses undoes the
  step. Half a page reads back as a page staff changed, and the next install would keep it.
- **A choice staff make of the hotel's rows names the row by its id.** The page new catalog
  pages go under is `PluginContentOptions.CatalogParentId`. Its first form was the page's link
  key, which a page need not have and the panel's own tree does not pick by. A pack names
  another row by its key; staff name the hotel's by what the panel holds.
- **Deleting what a pack no longer has is the ledger's call, never the pack's.** Only a section
  whose pack may be the whole table says it prunes (`IContentSection.Prunes`), and then only
  rows the plugin gave that are still as given go, through the section's own `RemoveAsync`,
  for a section the pack still has items of and whose file read without a fault. The catalogue
  import this replaced deleted every page its capture lacked, the hotel's own with them, and
  needed a mark on each page to be usable; a list that failed to read would have emptied the
  catalog.
- **What an install gives has arrived.** The orchestrator queues what each given item brings
  (`Brings`) for the retry, so an item of a later section or another plugin that waited for it
  is given with no section saying so. A section calls `IPluginContentRetry.ArrivedAsync`
  itself only for rows that are made outside an install (the furni library's own writes).
- **What a section ends an install with goes in `InstalledAsync`, not at the end of
  `WriteAsync`.** After a section's write come the ledger's save, the rows the install deletes
  and every later section. The catalog pages' section published at the end of its write: a
  page pruned by the same install stayed in front of players, a pack with pages and a front
  page published twice, and a publish that threw lost the ledger's record of pages already
  saved. The orchestrator calls `InstalledAsync` once every section is done, for each section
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
