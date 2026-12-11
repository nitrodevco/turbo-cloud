# Host Feature Rules

- [Hand items and vending](#hand-items-and-vending)
- [Assets](#assets)
- [Shared host pieces](#shared-host-pieces)
- [Themes](#themes)
- [AI continuations](#ai-continuations)

Rules for host-side features an operator drives from the admin panel: hand items and vending
configuration, asset discovery and jobs, themes, and AI continuations.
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
- `HabboClientService` reads and writes `environments.json` and each release's folder only while
  holding its one gate (`_state`). Two downloads end side by side, and the panel reads the status
  while they do; Windows refuses to replace or rewrite a file another of them has open, which
  failed the download that asked and left its environment on no release (the Windows quality job
  failed on it about two runs in five). A new read of those files takes the gate, or is a
  `...Held` method whose caller does.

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
