# Host Feature Rules

- [Hand items and vending](#hand-items-and-vending)
- [Assets](#assets)
- [Shared host pieces](#shared-host-pieces)
- [Web routes](#web-routes)
- [Themes](#themes)
- [AI continuations](#ai-continuations)

Rules for host-side features an operator drives from the admin panel: hand items and vending
configuration, asset discovery and jobs, the web host's routes, themes, and AI continuations.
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
  the vending logic. Preserve existing server fields and keep historical migration seed data frozen.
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
