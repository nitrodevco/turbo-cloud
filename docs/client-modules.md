# Client Modules

- [Introduction](#introduction)
- [1. A plugin with a module](#1-a-plugin-with-a-module)
    - [How the server builds a module](#how-the-server-builds-a-module)
    - [Start from the template](#start-from-the-template)
    - [A hotel to develop a plugin on](#a-hotel-to-develop-a-plugin-on)
- [2. The protocol: client.modules (version 1)](#2-the-protocol-clientmodules-version-1)
- [3. How the files are served](#3-how-the-files-are-served)
- [4. The client side](#4-the-client-side)
- [5. Texts and variables a plugin brings](#5-texts-and-variables-a-plugin-brings)
- [6. What it changed in the server](#6-what-it-changed-in-the-server)
- [7. Tests](#7-tests)
- [8. Open](#8-open)

## Introduction

A hotel that wants a window of its own, a toolbar icon or a drawing over an avatar does not fork
the client. It ships a **client module** in a plugin, and every client that connects runs it:

```tsx
import { assetUrl, defineModule } from '@nitrodevco/client-module-sdk';

export default defineModule({
    activate(api) {
        api.windows.register('skills', SkillsWindow);
        api.toolbar.add({
            id: 'skills',
            icon: assetUrl('skills.png'),
            tooltip: api.texts.get('skills.toolbar.tooltip', 'Skills'),
            onClick: () => api.windows.toggle('skills'),
        });
        api.messages.on('skills.state', (data) => skillStore.set(toSkill(data)));
    },
});
```

The module talks to the plugin's server half through [named messages](plugin-messages.md); its
words are the hotel's texts; its pictures are the plugin's `wwwroot/src/` files. This page is the
server's side: how a module is built, registered, served and announced. What a module can do in the
client (`api.windows`, `api.toolbar`, `api.links`, `api.events`, `api.state`...) is in
[Client Modules (Client Side)](https://github.com/nitrodevco/nitro-next/blob/pixi-render/docs/client-modules.md).

A plugin can bring code that runs in the client: a **client module**, a JavaScript ES module the
client loads and runs beside its own. The plugin brings its TypeScript source and the server builds
the module from it (§1, "How the server builds a module"): a plugin brings no built JavaScript. Server code stays in the plugin's C# sources; the module adds
what the player sees (a toolbar icon, a window, a drawing over an avatar) and talks to the plugin
through the plugin's named messages (`docs/plugin-messages.md`) or its own packets (`docs/plugin-packets.md`). A hotel turns a feature on or off by
installing or removing one plugin: its server half and its client half come and go together.

Client modules are a Turbo extension (`docs/client-capabilities.md`): a client that does not ask for
them (the Flash client, any other port) is never told of one and works as before.

## 1. A plugin with a module

```
plugins/hello/
  manifest.json
  server/             the server half's C# sources, which the server compiles
    HelloPlugin.cs
  client/src/         the module's TypeScript, which the server builds into hello.js
    index.ts
  wwwroot/
    src/              every file clients load (icons, images, data), served as it is (§3); no JavaScript
      hello.png
  gamedata/           optional: what the plugin brings of the client's gamedata (§5)
    external_texts.txt
    external_variables.json
```

A plugin's `client/src/index.tsx` (or `index.ts`) is its module's entry: the server builds the
module as the plugin loads, before it starts, registers it unless the plugin registered one itself,
and takes it away as it stops. Nothing to write; the template's plugin and a plugin with no plugin
class at all (`docs/plugin-loading.md`) rely on that. A plugin whose entry has another name, or
that decides as it starts whether to run one, registers it through the registry its host services
give it:

```csharp
public Task StartAsync(IServiceProvider services, CancellationToken ct)
{
    _module = services.GetRequiredService<IHostServices>()
        .GetRequiredService<IClientModuleRegistry>()
        .Register(Key, "client/src/index.ts");

    return Task.CompletedTask;
}

public Task StopAsync(CancellationToken ct)
{
    _module?.Dispose();

    return Task.CompletedTask;
}
```

- `Register(key, entry)`: `key` is the plugin's own key (another is refused), and `entry` a `.ts`
  or `.tsx` file under `client/src/`. Anything else (a path outside it, a `.js` file, a file that is
  not there) is refused (`ArgumentException`). The module is built before `Register` returns, from
  the cache when its sources are unchanged; one that does not build throws, and the plugin fails.
- One module per plugin; a second `Register` while the first is live is refused
  (`InvalidOperationException`). The module is one file, served as `<key>.js`: nitro-next runs the
  checked bytes, so it cannot import files beside it; the build bundles its sources and it loads its
  images and data from `wwwroot/src/` by address (§3, §4).
- Disposing the handle takes the module away. Unloading, reloading, turning off or uninstalling the
  plugin takes it away too, whether or not the plugin disposed it.
- Only a plugin can register: the registry in the host's own container has no folder to serve from
  and refuses.

`docs/examples/client-modules/hello` is a complete plugin: `HelloPlugin.cs`, its `manifest.json`,
`client/src/index.ts` (a toolbar icon, a me menu entry and the `hello/open` link opening a window, and
a small bar over the player's own avatar), its icon `wwwroot/src/hello.png`, and the texts and variables (the bar's colour and width) it brings. `Turbo.Tests` (`HelloExamplePluginTests`) builds and loads it
as a hotel would, so it keeps working as the server changes. Build it with
`dotnet build docs/examples/client-modules/hello/Hello.csproj` and copy `bin/Debug/net11.0/` to
`plugins/hello/`, or name that folder in `Turbo:Plugin:DevPluginPaths`, with its `client/src/` beside it.

### How the server builds a module

The server builds a plugin's module with esbuild, as nitro-next's SDK bundler preset
(`clientModuleBuildOptions` in `@nitrodevco/client-module-sdk/build`) does: the entry and what it
imports bundled into one ES module (`es2022`, JSX with the client's React, `process.env.NODE_ENV`
`"development"`), **not minified, with its source map inline**, so what a client runs reads as
the plugin's source and the browser's tools show the `.ts` files. The server needs no Node: it runs
esbuild's standalone binary, which ships beside it (`esbuild/esbuild` or `esbuild.exe`): building or
publishing `Turbo.Main` fetches the pinned version (`Turbo.Plugins/ClientBuild/ClientBuild.targets`)
for its platform (`-r <rid>` for another) from the npm registry, checks its SHA-512 and unpacks
it. A server without it fails each plugin with a client module, naming the path and how to get it.

What a module may import:

| Import | Is |
| --- | --- |
| `./skill`, `./made/index` | its own `.ts` and `.tsx` files (and `.json` data) under `client/src/` |
| `@nitrodevco/client-module-sdk`, `.../theme` | the SDK, which the server ships (a copy of nitro-next's runtime files, `Turbo.Plugins/ClientBuild/sdk/`) |
| `react`, `react/jsx-runtime`, `zustand` | the client's own, read as the module runs (the SDK's preset does the same) |

The copy is never edited by hand: `node scripts/client-module-sdk.mjs <nitro-next folder>` compares it
with nitro-next (`--ref origin/pixi-render` for a branch rather than the checkout), and `--write` takes
nitro-next's files and records their hashes and commit in `Turbo.Plugins/ClientBuild/sdk-pins.json`,
which a test checks the copy against.

Anything else fails the build: a package (`lodash`, `react-dom`, a `node_modules` the plugin brings:
none is read), a `.js` file (prebuilt or minified code), a file outside `client/src/`, a `data:` or
`https:` import. The plugin's own `tsconfig.json` is not read (its `paths` cannot point a package at
a file); type-check with it as you like (`npm run typecheck` in the template). Types are only taken
out, never checked, by the server.

A module that does not build fails the plugin (`Failed` in the panel's plugin list and the log),
with each error where it is, esbuild's line and column (from 0):

```
The client module of skills did not build:
client/src/index.tsx:3:22: "lodash" is not built into a client module: a module is its own sources under client/src/, @nitrodevco/client-module-sdk and the client's react, zustand; no other package is bundled.
client/src/SkillsWindow.tsx:14:10: Unexpected ";"
```

Builds are kept beside the plugins in `<plugins>/.client-builds/<key>/<hash>/<key>.js`, by a hash
of every file under `client/src/`, the SDK, esbuild's version and the options, keyed with a secret
the server makes once (`.client-builds/.key`), so a ready-made build copied in from elsewhere is
never found and served in place of one built here. A plugin that loads again unchanged (a restart, a reload, a server-half change) is not built again. Measured on the
template's module (five files, 34 KB built): about 90-140 ms to build, 1-3 ms from the cache. A file
under `client/src/` is a code file for hot reload: saving one loads the plugin again, which builds
the module and sends clients its new version. The build before is kept while it may still be
served; older ones are deleted.

### Start from the template

`docs/examples/turbo-plugin` is a `dotnet new` template for a plugin with both halves: the server
sources (a `TurboPlugin` of one line, a `[PluginSettings]` class for the panel, a permission node
source, a command, named messages and their handlers) and a client module in TypeScript and React written with nitro-next's
`@nitrodevco/client-module-sdk` (a window, a toolbar icon, a patch to the purse), with server and
client tests. Three commands:

```sh
dotnet new install <turbo-cloud>/docs/examples/turbo-plugin
dotnet new turbo-plugin -n Skills --key skills --turbo <turbo-cloud> --nitro <nitro-next>
cd Skills && npm run dev
```

`npm run dev` builds the server half and copies `client/src/` into `dist/skills/` and keeps it
current; name that folder once in `Turbo:Plugin:DevPluginPaths` and run the server in Development.
A saved `.cs` file is rebuilt and the plugin reloaded; a saved client file is copied and the plugin
reloaded, which builds the module again, so clients are sent its new address and run it without a
page reload (measured before the server built modules: about 2.5-3 s from saving a server line,
1.5 s from saving a client line, to the change in a player's open client).
`npm run package` makes the zip the panel's plugin upload takes. The server half builds against a
server's own assemblies (`TurboBin`, by default the checkout's `Turbo.Main/bin/Debug/net11.0`),
never copied beside the plugin. `Turbo.Tests` (`PluginTemplateTests`) compiles and loads the
template's server half and checks what its project references against the server's assemblies, so
the template keeps working as the server changes; the generated `README.md` has the rest.

`npm run make <kind> <name>` adds one piece in the shape the server and the client find by
themselves (`tools/make.mjs`; the README's "Recipes" table): `command`, `message` (with its fields,
and its handler or client listener), `logic`, `listener`, `setting`, `route`, `window`, `patch`
and `migration` (the plugin's tables and `dotnet ef migrations add`, no design-time factory).
`PluginTemplateTests` runs every kind on a copy of the template and loads the result.
`npm run clean-sample` takes the template's sample out, leaving an empty plugin that loads.

### A hotel to develop a plugin on

The hosts a plugin uses are off by default. One block for the server's
`appsettings.Development.json` (or the same keys as environment variables, `Turbo__Gamedata__Enabled=true`):

```json
{
  "Turbo": {
    "Plugin": { "DevPluginPaths": [ "<plugin folder>/dist/<key>" ] },
    "Gamedata": { "Enabled": true, "PublicUrl": "http://127.0.0.1:8094" },
    "Web": {
      "Enabled": true,
      "ClientUrl": "http://localhost:5173/?sso={ticket}",
      "PluginRoutes": { "PublicUrl": "http://127.0.0.1:8092" }
    },
    "Admin": { "Enabled": true, "PanelUrl": "http://localhost:5174" },
    "Owner": { "Name": "<your player name>" }
  }
}
```

- `Gamedata` serves the module, the plugin's `wwwroot/src/` and its texts; with `PublicUrl` the module's
  address is absolute, so the client (nitro-next's dev server on 5173) can load it from 8094 once its
  configuration lists the host: `"client.modules.hosts": [ "127.0.0.1:8094" ]` (section 4).
- `Web` serves the plugin's routes (`docs/plugin-web-routes.md`): clients call them at
  `PluginRoutes:PublicUrl`, and `ClientUrl`'s origin may.
- `Admin` is the API behind the panel's Settings and Plugins pages; `PanelUrl` is where the panel
  runs (passkeys are bound to it), here on 5174 beside the client (`yarn dev --port 5174` in
  turbo-admin). Scripts call the API with the panel's session token (`docs/admin-panel.md`,
  "Calling the admin API").
- `Owner:Name` makes your player the owner: the `admin` group, and a setup link for your panel
  passkey in the log at the next start (`docs/admin-panel.md`, "The first admin").

## 2. The protocol: `client.modules` (version 1)

| Direction | Header | Packet | Body |
| --- | --- | --- | --- |
| server → client | 19909 | `TurboClientModulesMessage` | `int count`, then per module `string key`, `string url`, `string version`, `string sha256` |
| client → server | 19912 | `TurboClientExtensionReportMessage` | `int count` (32 read at most), then per line `string owner`, `string kind`, `string subject`, `string reason`, `string message` |

- **Sent** straight after the capability answer, to a client that accepted `client.modules`, and
  again to every such client online whenever the set changes: a plugin with a module loads, unloads
  or reloads. It is always the whole set; a module no longer listed is to be taken away (an empty
  list takes them all away). A reload is sent as two lists, without the module and then with its new
  version.
- **`key`** is the plugin's key. **`version`** is its manifest's version, for people to read.
- **`url`** is the entry file's address, ending in `?v=` and the first 16 characters of its hash, so
  every version has its own address. It is absolute when the hotel set `Turbo:Gamedata:PublicUrl`
  (`https://gamedata.example.com/gamedata/plugins/hello/hello.js?v=...`), and site-relative
  (`/gamedata/plugins/hello/hello.js?v=...`) when the gamedata host is reached on the client's own
  site.
- **`sha256`** is the lowercase hex SHA-256 of the entry file as it is served. A client checks the
  file against it before running it; empty means unchecked (the server always fills it in).
- A module whose entry file has gone from disk is left out of the list until it is back.

The presence drops the packet for a session that did not accept the extension, so a client that
never asks is never sent one, the later changes included.

**`TurboClientExtensionReportMessage`** is the client telling the server what it found running the
plugins' client halves, for the extension inspector (`docs/extensions.md` roadmap step 5). `owner`
is a plugin key; `kind` is `module.refused` (reason `host`, `hash`, `load`, `url` or `exports`),
`module.failed` (`activate` threw), `patch.unmatched` (subject the template, reason the element key),
`patch.ineffective` (an op that matched but changes nothing the window draws: its code setting that
field, reason `<element key>.<field>`; a `bind` the client cannot bind, `<element>:bind`; an asset it
binds that did not load, `<element>:<url>`), `patch.conflict` or `patch.applied` (reason the ops applied; an
owner none of whose ops applied sends none).
It is never answered. The server keeps
each distinct line per plugin in memory, counted by player and bounded (100 plugins, 50 lines each,
subject and reason cut to 300 characters, the message to 1000), lists it under the plugin's `GET /api/plugins/{key}/contributions`,
and logs a refused module, an unmatched or an ineffective patch once per line and quarter hour, naming what to change:

```
A client refused plugin rarevalues's client module http://localhost:18441/...: its origin is not in
the external variable client.modules.hosts. Add the origin to that variable (admin panel: Texts &
variables), or serve plugin files from the client's own origin.
```

## 3. How the files are served

The gamedata host (`Turbo:Gamedata`, `docs/gamedata.md`) serves what every loaded plugin's
`wwwroot/` gives clients, whether or not it registers a module: a theme or data-only plugin whose
variables name its files (`asset.bundles.templates.overrides` pointing at its template libraries)
needs no module, and clients are sent none for it. Under `/gamedata/`, so the reverse proxy that
already passes the gamedata on passes the modules too. Two things of the folder are served, and
nothing else (`PluginFileAddresses`):

```
plugins/<key>/wwwroot/
  template-patches.json   its window patches: /gamedata/plugins/<key>/patches/<hash> (docs/extensions.md §4.5)
  src/                    every file clients load, at /gamedata/plugins/<key>/<path>:
    skills.png              /gamedata/plugins/<key>/skills.png
    styles/tab0.png         /gamedata/plugins/<key>/styles/tab0.png
    windows/welcome.json    a window defined as data (docs/plugin-data.md, "Windows of its own")
  anything else           not served: the hotel's to read, never a client's
```

- **`wwwroot/src/<path>` is at `/gamedata/plugins/<key>/<path>`**, and the built module beside its
  files as `<key>.js`, so `new URL('hello.png', api.baseUrl)` is `src/hello.png`. Every path a
  plugin names a file by - an overlay, a font, a loading screen picture, an image style's default, a
  patch's relative `asset`, a data window's `asset_uri` - is a path in `src/` (`"styles/tab0.png"`).
- **`wwwroot/template-patches.json`** sits beside `src/`, not in it. Clients get it only at
  `/gamedata/plugins/<key>/patches/<hash>`, the address `templates.patches` names, by the start of
  its hash: cached for good while the hash is its own; an older hash, from variables a client loaded
  before the file changed, is answered the file as it is now, revalidated. It is served as strict
  JSON (its comments, trailing commas and byte order mark taken out) with `"base": "../"` when it
  names none, so a relative `asset` in it, `styles/tab0.png`, loads from
  `/gamedata/plugins/<key>/styles/tab0.png`. A last segment there that is no hash is a file of
  `src/patches/`, as any of its files is.
- A file of `wwwroot/` outside `src/` (a readme, notes, the patch file as a plain file) is a 404, as
  is anything outside `wwwroot/`.
- GET only. A path that leaves `src/`, a hidden file or folder, a JavaScript file (`.js`, `.mjs`,
  `.cjs`: the module the server built, at `<key>.js`, is the only code served), an unknown key or a
  missing file is a 404. A plugin that unloads (turned off, uninstalled, reloading) is not served any more.
- `Access-Control-Allow-Origin: *`, as for every gamedata file: they are what every player's client
  downloads, never anything private. Do not put secrets in `wwwroot/src/` or the patch file.
- Asked for with `?v=` matching the start of the file's own hash (the address the list gives), it is
  cached for good (`immutable`). Asked for otherwise, as the files a module loads beside it are
  (`new URL('hello.png', api.baseUrl)`), it is `no-cache` with its hash as `ETag`, answered 304 while
  unchanged. Those files are therefore always current, and a new version's entry has a new address.
- The content type follows the extension (`.js`/`.mjs` as `text/javascript`, `.json`, `.css`,
  images, fonts).
- A file changed in `wwwroot/src/` is served as it is now at once. The module is built again at the
  plugin's next load, which a changed file under `client/src/` starts by itself in development (hot
  reload); clients are then sent its new hash and address.

A hotel with the gamedata host off (`Turbo:Gamedata:Enabled` false) and no `PublicUrl` gets a
warning in the log as a module registers: its clients could not load it.

## 4. The client side

The client decides how a module runs; nitro-next documents its side (its loader, the host allowlist
`client.modules.hosts` for modules on another site, the shared libraries a module takes from
`api.libs` (React, the theme's components) instead of bundling its own, and the `api` object). In
short (`api.version` 1):

- The client refuses an address on another site unless that site is in `client.modules.hosts`.
  A refusal is a console warning naming the origin to add, and a report to the server (§2), whose
  log names the variable: if the gamedata host is on another origin than the client, add that
  origin to `client.modules.hosts` or the module never runs.
  With a SHA-256 it fetches the file, checks it, and runs the checked bytes, so the module is one
  file; `api.baseUrl` is its folder's address, for the files it loads beside it.
  Without one it imports the address.
- It calls the module's default export `activate(api)`, and `deactivate()` when the module is no
  longer listed or the client leaves.
- `api` gives a module the client's own parts rather than a copy of them: windows
  (`windows.register/open/close/toggle`, drawn with the theme's own frames, `onTop` to stay above
  the others), `toolbar.add`, `meMenu.add/toggle`, `links.handle(prefix, fn)` and `links.open`
  (Habbo's own links too, `toolbar/memenu` among them), the plugin's packets
  (`packets.registerParser/registerComposer/send`, by the name the server half registered them under),
  the plugin's named messages by name (`messages.on(name, handler)`, `messages.send(name, object)`,
  read and written from the schema `client.messages` sends: `docs/plugin-messages.md`),
  `config.get` (external variables), `texts.get` (external texts), `sounds.play`,
  `room.avatarOverlay(fn)`, `room.leave()`, `hotelView.addLayer(component, { replacesBackground })` (drawn in the
  reception behind its widgets), `hotelView.addWidget(slot, component)` (a widget in one of the
  reception's widget slots 1-6, in place of the hotel's configured one; a plugin that picks its
  widgets on the server sends them in a named message and the module adds one per slot), `http.get/post/put/patch/delete` (the plugin's own web routes, signed in as
  the player: `docs/plugin-web-routes.md`), `notifications.registerLayout` and `notifications.add` (a bubble that may `stay` up
  until the module takes it down).
- Since 1.1 a module reads the client without its internals: `state` (the own user - id, name,
  figure, gender, motto, security level - their club, credits and activity points, and the room they
  are in, read-only, with `use(selector)` for components and `hasPermission(node, level?)`, which
  asks the permission nodes the server sent: `docs/permissions-client-gates.md`), `events.on`
  (room entered and left, avatars and furni added, removed and clicked, every line said),
  `contextMenu.add` (a button in another user's avatar menu, the own avatar menu or the furni
  infostand, shown while its condition passes) and `chatCommands.register` (a `:name` run in the
  client and offered by the chat input; returning `false` sends the line on, so a server command
  of the same name still runs). `api.libs.stores` is deprecated: the stores are the client's own
  and change between releases. A command only a server can carry out (it changes the hotel) stays a
  server command (`docs/commands.md`); a module's command is for what the client does.

## 5. Texts and variables a plugin brings

A plugin's words and settings for its client half are the hotel's external texts and variables, so
staff edit them in the panel like any other. A plugin brings its own in its folder:

- `gamedata/external_variables.json`: a JSON object, as a client config is (the panel's variable
  import reads the same), comments and trailing commas allowed.
- `gamedata/external_texts.txt`: `key=value` lines, as Habbo's texts file (`#` starts a comment).

As the plugin loads, before it starts, each key the hotel has none of is added: one change set for
its variables and one for its texts, by nobody, summarised "The plugin hello added its texts", in
the gamedata history like every other change. A key the hotel has of its own is never touched, so
a reload, a restart or an update adds only what is new. A text the file cannot hold (a key with
`=`, a line break) and a variable the hotel keeps itself are left out; a variables file that is not
JSON is logged and adds nothing. The plugin loads either way.

The hotel keeps what each plugin gave (`gamedata_plugin_values`): a key still holding the value the
plugin gave is **the plugin's own**; one staff changed (or linked to a setting or file) is the
hotel's from then on.

- **Sent only while the plugin is loaded.** The client's variables and texts files leave a plugin's
  own out while it is not loaded here: turned off, uninstalled with **Keep its data**, failed to
  start, or its folder gone. A theme's `asset.bundles.templates.overrides` therefore never points
  clients at libraries that are no longer served; the client loads the hotel's own instead. The
  rows stay in the hotel (the panel lists them) and are sent again as soon as the plugin loads. A
  key the hotel changed is always sent.
- **They follow the plugin.** When a new version brings another value for a key of its own, the
  load gives the hotel the new one (one change set by nobody, "The plugin hello updated its
  variables"); a key it brings no more is taken away. A key staff changed is never moved again.
- A key the hotel already holds at exactly the plugin's value when the plugin brings it (a hotel
  that ran the plugin before this was kept) becomes the plugin's. A key another plugin owns is left
  to that one.

A key staff remove while the plugin is installed comes back at its next load, as the plugin needs
it: change its value instead.

A **merged** variable is one several plugins add to rather than own: `asset.bundles.templates.overrides`
(a url per template library, `{ "<library>": "<url>" }` or that object as JSON text). What a plugin
brings of it is never given to the hotel; the client's file carries every loaded plugin's entries
(the first plugin's by key where two name one library) with the hotel's own entries over them, so
staff point a library elsewhere, or take a plugin's away with an empty url, by changing the hotel's
value. A plugin that unloads takes its entries with it. A plugin that gave the hotel the whole
variable before keeps nothing of it there once it loads again, while the hotel's value is still the
one it gave.

Uninstalling the plugin from the panel with **Delete its data** lists, in the dry run, the variables
and texts still as the plugin gave them, and takes those away (one change set each, by the staff
member who uninstalled it). One staff changed since is the hotel's now and stays, as does any key
the hotel had before the plugin. **Keep its data** leaves them all in the hotel, but its own are
not sent to clients until it is installed again (the panel's result says so, as it does when the
plugin is turned off).

## 6. What it changed in the server

- `Turbo.Primitives`: `IClientModuleRegistry` (a plugin's), `IClientModuleDirectory` (the host's:
  the list, the files, `Changed`), `ClientModuleSnapshot`, `ClientModuleSource`,
  `TurboClientModulesMessage`, `ClientCapabilities.CLIENT_MODULES`; `IPluginGamedataSeeds`;
  `PluginDataKind.Variable` and `Text`, and `PluginDataScope.Folder`; `GetValuesAsync`, `SeedAsync`,
  `RemoveUnchangedAsync` and `ReplaceUnchangedAsync` on the variable and text services;
  `IClientModuleDirectory.AddFiles` (a plugin's `wwwroot/` without a module: its `src/` and patch
  file), `PluginFileAddresses` (the addresses and the `src/` folder).
- `Turbo.Database`: `gamedata_plugin_values` (`GamedataPluginValueEntity`), what each plugin gave.
- `Turbo.Gamedata`: `ClientModuleRegistry` (paths, hashes, addresses), `ClientModuleBroadcast`
  (sends the list to everyone online on a change), the `/gamedata/plugins/` route in
  `GamedataServer`, `PluginGamedataSeeds` (the seeding and following, and an `IPluginDataOwner` for
  the uninstall), `LoadedPluginGamedata` (the plugins loaded here), and `GamedataFileService`
  leaving out the own values of a plugin that is not loaded.
- `Turbo.Plugins`: `PluginClientModules`, the registry bound to one plugin's folder, key and version,
  given through its `IHostServices` and disposed when it unloads, which serves its `wwwroot/src/` from the
  load and builds its module from `client/src/` before it starts (`PluginClientBuilder`, with the
  esbuild and SDK `ClientBuild/ClientBuild.targets` puts beside the server); the seeding before a
  plugin starts, and the handle that sends its own while it is loaded.
- `Turbo.Protocol`: `TurboClientModulesMessageComposer`, header 19909 by default.

## 7. Tests

- `ClientModuleBuildTests`: a plugin's TypeScript is built into one module on the client's own
  React, not minified, source map inline, a prebuilt `wwwroot/src/<key>.js` beside it ignored; a package
  (a `node_modules` in the plugin's folder too), a `.js` file and a syntax error each fail the plugin
  at their `file:line:column`; an unchanged module comes from the cache and a changed one is built
  again; a saved client source reloads the plugin with its module built again; without esbuild the
  error says how to get it.
- `ClientModuleTests`: a plugin's module is listed with its hash and address and sent to everyone
  online, and taken away when the plugin unloads without disposing it; the public address; an entry
  outside `client/src/` or prebuilt, another plugin's key, a second module and core's registry are
  refused; the gamedata host serves the files to any site, immutable by hash, revalidated otherwise,
  404 for anything else (a `.js` in `wwwroot/src/` too, and a file of `wwwroot/` outside `src/`), GET
  only; a client that does not ask is sent nothing; the wire layout; a plugin without a module has
  its `wwwroot/src/` served while it is loaded, and no module listed; its patch file is served at
  `patches/<hash>` with a `base` its relative pictures load from, never as a plain file.
- `PluginGamedataSeedTests`: loading adds what the hotel lacks once and keeps the hotel's own; the
  uninstall dry run lists, and deleting the data removes, only what is still as the plugin gave it.
- `PluginOwnedGamedataTests`: the client's files carry a plugin's own variables and texts only while
  it is loaded (turned off, on again, uninstalled keeping its data, installed again, failing to
  start) and the hotel's changes always; its own follow a new version's values and staff's stay; a
  key already at the plugin's value becomes its own.
- `HelloExamplePluginTests`: the example in `docs/examples/client-modules/hello` builds, loads, lists
  its module (built from its `client/src/index.ts`) and its icon, and gives the hotel its texts and
  variables. `PluginTemplateTests` loads the template with its module built from its `client/src/`.

## 8. Open

- **The panel** lists a plugin's data by kind; it shows variables and texts once it names the two new
  kinds (`variable`, `text`). Until then the uninstall still removes them and its summary counts them.
- **More than one module per plugin.** One entry file covers what a plugin needs today (it bundles
  the rest); a plugin that wants two independent modules can be split, or the registry can take a
  module name beside the key when one needs it.
