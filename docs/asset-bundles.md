# Asset bundles

- [Introduction](#introduction)
- [Uploading](#uploading)
- [Where bundles are kept](#where-bundles-are-kept)
- [Syncing from Habbo](#syncing-from-habbo)
- [Habbo's HTML client](#habbos-html-client)
- [Publishing](#publishing)
    - [Comparing with the target's copy](#comparing-with-the-targets-copy)
    - [Purging Cloudflare](#purging-cloudflare)
- [Broken assets](#broken-assets)
- [Checks](#checks)
- [Settings (Turbo:Assets)](#settings-turboassets)
- [Admin API](#admin-api)

## Introduction

The client draws furniture, clothing, avatar effects and pets from `.nitro` bundles: a zip holding the
library's asset data (`<name>.json`), its packed images (`<name>.png`) and their frames
(`<name>_spritesheet.json`). The hotel takes them from Habbo: a **sync** downloads each library
Habbo has that the hotel lacks, or has an older revision of, and converts it (`Turbo.Assets`,
`NitroConverter`). The bundles are kept on this server, and **published** to where the client loads
them: a folder on this server, or an FTP, FTPS or SFTP server. Players can't load a bundle,
however it came, until it is published. The admin panel's **Sync & publish** page holds both
steps, with what each has waiting over all its tabs: **From Habbo** shows what a sync would
download (and the gamedata and chat styles Habbo has that the hotel hasn't taken in), **Publish** holds the targets and how many files each lacks (the most any lacks is also
counted by the page's name in the menu), and **Checks** checks the bundles against the hotel's
furniture, clothing, effects and pets, and lists what players can't load. **Gamedata** lists the
files the client loads, each opened by its address when `Turbo:Gamedata:PublicUrl` is set. The **Library** lists each kind's bundles with its data
(Furniture, Clothing, Effects, Pets), and the badges' pictures the same way (a page at a time,
found by code).

## Uploading

The panel's [Import](admin-panel.md#import) page takes any file, and shows what it is before it is kept. The server
reads what the file is from its content, not its name or a kind chosen for it
(`AssetBundleService.ReadFileAsync`, and `UploadFileAsync` to keep it):

- **A library** (an SWF, a `.hab` or a `.nitro`, by its first bytes; a `.nitro` of the old layout,
  from before bundles were zips, by its layout, repacked as the current one) is converted, and its asset
  data says its kind (`AssetKindDetector`): a `pet` logic or `pet_...` visualization is a pet; any
  other logic or visualization is furniture; an animation of its own is an effect; assets named
  `h_...` are clothing. When the data says none of these, a bundle already of that name gives its
  kind. An effect or clothing library is converted again as one, dropping its shadows. It is kept
  as an upload, which a sync never replaces.
  A clothing library is kept by the parts it draws (`figure_parts`; `docs/gamedata.md`,
  *Numbers*). A part whose number another library draws gets the next free one, and the bundle is
  stored with that part's pictures renamed to it: its assets' names and the pictures they draw,
  its other names for them, and its sheet's frames (`FigureLibraryParts`). A sync does the same to
  one of Habbo's libraries whose part the hotel knows by another number. The file a hotel serves
  can so differ from the one uploaded, and uploading either again gives the same parts.
  An effect library is kept as the effect its file is drawn for (`avatar_effects`;
  `docs/gamedata.md`, *Effect and pet numbers*). When another effect has that number it gets the
  next free one, and the bundle is stored renamed to it (`EffectLibraryNumbers`), as a sync
  stores one of Habbo's that the hotel knows by another number. A pet library is a pet type at
  the next free place (`pet_types`). The bundle's page shows the number, and for an effect how
  long one use of it lasts, which staff can set there.
  A furniture bundle no definition draws from yet can be made one from its own data (see
  `docs/gamedata.md`, furniture of the hotel's own): the import offers it, and for a clothing
  bundle no piece draws from, the piece ([Clothing dropped in by itself](admin-panel.md#clothing-dropped-in-by-itself)).
  A content pack's bundles (`content/bundles/`, `docs/packs.md`) are kept the same way, as uploads,
  their parts and effects numbered as above, but without converting: a pack holds `.nitro` files as this
  server keeps them.
  Its pictures (`content/c_images/`) and sounds (`content/sounds/`) are kept at the same path
  here, as uploads too.
- **A picture or a sound** is kept at its path in the folder (`AssetFiles`), which its name gives for a
  catalog icon and its size for a badge; for any other picture staff say the path.
- **A gamedata file** (furniture data, product data, figure data, the figure or effect map, texts,
  variables or a client config, as JSON, XML or text; `GamedataFileDetector`) is recognised and
  not taken: the hotel builds its gamedata from the database. The panel points to where it is
  changed; a client config opens the Variables import with it.
- **Anything else** is refused as unknown (422), which the panel shows as a warning.

## Where bundles are kept

`Turbo:Assets:Directory` (default `assets`, under the server's folder) is laid out as an asset host
serves it, so it can itself be served, or published as it is:

| Kind | Folder | Named as | Client setting |
| --- | --- | --- | --- |
| Furniture | `bundled/furniture/<name>.nitro` | the classname without its `*N` colour | `asset.bundles.furni` |
| Effect | `bundled/effects/<lib>.nitro` | the effect map's `lib` | `asset.bundles.effects` |
| Pet | `bundled/pet/<name>.nitro` | the name `pet.configuration` lists | `asset.bundles.pets` |
| Figure (clothing) | `bundled/figures/<lib>.nitro` | the figure map's `lib` (`hh_human_body`, `shirt_U_...`) | `asset.bundles.avatar` |
| Template | `bundled/templates/<library>.nitro` | the client library (`habbo-free-flow-chat-com`) | `asset.bundles.templates` |
| Room | `bundled/room/<Name>.nitro` | the room's own library (`HabboRoomContent`, `TileCursor`, `SelectionArrow`, `PlaceHolderFurniture`, `PlaceHolderWallItem`, `PlaceHolderPet`) | `asset.bundles.room` |
| Furniture icon | `images/furni-icons/<asset>_icon.png`, `<asset>_<N>_icon.png` | the furniture's bundle, and its colour `*N` | `asset.urls.icons.furni` (`%libname%%param%_icon.png`) |
| Catalog icon | `c_images/catalogue/icon_<n>.png` | the icon's number | `catalog.icons.url` |
| Badge | `c_images/album1584/<code>.gif` | the badge code | `badge.asset.url` |
| Catalog picture | `c_images/catalogue/<name>.gif` (`.png`) | a page's `image_data` name, or what else of that folder the client shows: a featured item's, a wallpaper's for sale | `asset.urls.catalog` |
| Image library picture | `c_images/<folder>/<name>.png` (`.gif`, `.jpg`, `.webp`) | its path under the library, folders kept (`web_promo/summer.png`); uploaded on the [media library](media-library.md), copied from an imported room's background and billboards (`ads_bg/`, [Importing and exporting rooms](admin-panel.md#importing-and-exporting-rooms)), taken by a sync while the client shows it (the [hotel view](gamedata.md#hotel-view)'s among them), or copied with a pull of Habbo's | `image.library.url` |
| Trax sample | `sounds/sound_machine_sample_<n>.mp3` | the sample's number | `flash.dynamic.download.url` (the folder's root) and `flash.dynamic.download.samples.template` (`sounds/sound_machine_sample_%typeid%.mp3`) |

The catalog's pictures and icons and the badges are in the client's image library, as Habbo has them,
and are kinds of their own. Each path under `c_images/` belongs to one kind
(`ImageLibraryPaths.OwnerOf`), so a file has one record: `catalogue/icon_80.png` is the catalog icon and
`album1584/ADM.gif` the badge, whatever names them, and `album1584/NO2.png`, a notice's, is the
library's. Before, they were in `images/catalog`, `images/catalog-icons` and `images/badges`, as
nitro-studio lays them out. A server that starts with files there moves them (`ImageLibraryMove`), once,
and logs how many; of two different pictures of one name an upload is kept, and with two uploads the
second stays where it was, named in the log. The next publish sends them to their new places and points
the client there. The old copies stay on the target until staff tick them for removal, so clients with
the old addresses keep their pictures until they reload.

Each client variable above is the target's public address with the path after it. A publish
points the picture addresses there itself ([Where players load them from](#where-players-load-them-from)). The two
old wall items the client loads under another item's name (`RoomContentLoader`: `post.it` as
`post_it`, `post.it.vd` as `post_it_vd`) draw from that item's bundle, which is taken at the highest
revision of the two, as the client asks for it: Habbo's furnidata gives `post.it` revision 0 and has
no `post.it.swf`, only `post_it.swf`.

Each bundle has a row in `asset_bundles`: its kind and name, the revision it was taken at, where it
came from (`habbo`, `upload`, or `built` for a template the server builds from the hotel's own data: the chat styles, see `docs/admin-panel.md`), its SHA-1 and size, the ids that load it (the effects sharing an
effect's library, a pet's type), and, when it has no file, why. Files are written beside their
place and moved over it, so nothing ever reads half of one. Every server converting into the folder
must share it, and it must outlive a deploy: the Ploi scripts keep it in `.deploy/shared/assets`
(`TURBO_ASSETS_PATH`), not in a release folder a later deploy removes. `.before-updates` in it is theirs: the folder as it
was before the last three deploys, for [one that goes back](deployment.md#artwork-on-deploy).

## Syncing from Habbo

Preview and sync discovery share one catalog of completed listings. A fresh cached preview is
returned without reading Habbo; a stale one is returned immediately while one refresh runs behind
it. Cold previews and `relist=true` wait for active discovery. Each sync still performs its probing
pass, including after waiting for a preview that did not probe. Transfers continue outside the
discovery gate with the client release captured by their own listing.

A failed or cancelled listing leaves the last successful snapshot cached. Existing handling of
unreadable optional maps is unchanged: that kind is unlisted while the rest of the discovery can
complete. Shutdown cancels and joins background discovery and active or queued callers before
disposing catalog resources. This coordinates discovery on one host; it does not serialize bundle
transfers or add a transaction across remote listings and asset persistence.

Asset jobs stop accepting work when shutdown begins. The host cancels the current job and waits
for it, including metadata saves for completed file writes, within its shutdown deadline.
Run automatic sync on one designated host and route manual sync jobs to that host; the in-memory
job guard is not cluster-wide.

A sync (`Turbo.Gamedata/Assets`):

1. Reads Habbo's `external_variables` for the client revision (`flash-assets-<revision>` in
   `flash.client.url`) and the pet list (`pet.configuration`).
2. Lists what Habbo has:
   - **Furniture**, from Habbo's furnidata: each asset name, at the highest revision any item of it
     has. The file is `Turbo:Gamedata:FurnitureFileUrl`. Two kinds are loaded under names
     furnidata doesn't list, as nitro-studio lists them (`FurnitureAssetNames`):
     - **Posters.** Furnidata's one `poster` item has no file; each placed poster carries its id
       and the client loads `poster<id>` (`poster5`) at the `poster` item's revision. The ids are
       those Habbo's external texts name (`poster_<id>_name` or `_desc`); an id with a text but no
       file (Habbo has a few) fails as any 404 does. The `poster` definition counts as having a
       bundle once any poster has one, and the furniture list and its editor show how many poster
       bundles there are (`Posters`) where another definition shows its own bundle.
     - **Campaign versions** (`ads_cheetos_camp` for `ads_cheetos`, about fifty), each at its
       furniture's revision, and used while the hotel has that furniture.
   - **Effects**, from `effectmap.xml`: each library, with the highest revision. Files and the map
     are `Turbo:Assets:GordonFileUrl` (`{name}` is `effectmap.xml`, or `<lib>.swf`). The first
     number the map lists a library under is its effect's, read into `avatar_effects` before any
     file is downloaded; the other entries of a library that is no numbered effect (the dances)
     are kept with its bundle, for the effect map.
   - **Pets**, from `pet.configuration`: each name at the client revision. Its place in the list is
     Habbo's number for the type, read into `pet_types`.
   - **Clothing**, from `figuremap.xml` (`GordonFileUrl` too): each `<lib id revision>`, but
     `hh_pets` and `hh_human_fx`, which are drawn from elsewhere, as nitro-studio skips them.
   - **Room libraries**, the six the client converts of its own (`GordonFileUrl`, `<Name>.swf`), at
     the client revision; a generic library, named as its file.
   - **Badges** (`BadgeFileUrl`), except the Canadian hotel's (`<code>_HHCA`, `CanadianBadges`),
     which are never listed, downloaded, uploaded or kept as records, nor shown as broken: each code Habbo's external texts name (`badge_name_<code>` or
     `<code>_badge_name`), each the hotel has, and an achievement's levels no text names: for each
     `ACH_` badge, the levels above its highest are asked for until two in a row are missing (fifty at
     most), as nitro-studio finds them.
   - **Catalog icons** (`CatalogFileUrl`, `icon_<n>.png`, from 1) and **trax samples**
     (`SoundFileUrl`, `sound_machine_sample_<n>.mp3`, from 0), which Habbo lists nowhere: a sync asks
     for each number above the highest the hotel has (six at once) until 25 in a row are missing (100
     on the first), and stops where Habbo stops answering, going on from there next time. The preview
     asks for none and lists what the last sync found.
   - **Catalog pictures** (`CatalogFileUrl`): each name the hotel's catalog pages give in their
     `image_data`, as `<name>.gif`, and each of the library's `catalogue/` that anything below names.
   - **Image library pictures** (`LibraryFileUrl`), as the catalog's: each picture the client is
     shown from Habbo's image library, by its path under it, so a hotel that hosts its library
     ([Where players load them from](#where-players-load-them-from)) has every one; the client has
     no other host to fall back on. They are:
     - **the reception's** (`HotelViewPictures.Shown`): what its `landing.view.*` variables the
       client is sent name (a background layer's, a promo's layout and its elements' `image` and
       `rewardbadge`, a moving object's, Habbo's snowflakes among them), each promo article's, each
       expiring page's teaser (`reception/catalog_teaser_<page>.png`), each community goal's meter
       (`reception/meter_level_<0-3>_<goal>.png`) and prize (`reception/<goal>Reward.png`), and what
       it always draws (the hotel's top, the concurrent users meter). A promo no schedule shows is
       not the client's, and its picture is not taken.
     - **the rest of the client's** (`ClientLibraryPictures.Shown`): what its code names (room
       plans, camera effects and frames, notification pictures, group type icons, the targeted
       offers' defaults, a love lock's states); what the hotel's other variables address
       (`${image.library.url}...` anywhere in a value, a notification's picture among them), the
       `notifications/<type>.png` the client draws for a `notification.<type>` variable that names
       no `image`, the targeted offers' preview pictures and the gift card; what the hotel's window templates draw (each template bundle's
       layouts, `${image.library.url}catalogue/bc_top.png`); and each featured catalog item's and
       calendar gift's picture. A targeted offer's or a new player's gift's picture named in the
       server's settings is not listed.
     - **those named after what the hotel has** (`ClientGamePictures.ShownAsync`): its achievements'
       categories, quests and quest campaigns (`Quests/`), its daily tasks (`dailytasks/`), the group
       badge parts and their masks its `guild_badge_parts` rows name (`Badgeparts/badgepart_<file>.png`),
       the wallpapers, floors and landscapes its catalog sells (`catalogue/th_wall_<pattern>.png`), the
       built-in starter rooms (`nux/`), and the sheets of the Habbicons, which Habbo keeps beside its
       library (`HabbiconFileUrl`) and the hotel in it (`habbicons/<hash>/`): of the release its own
       `habbicons.hash` names and of the one Habbo's does now.

     A variable that names a picture by its full address at Habbo counts as one that names it under
     `${image.library.url}`.

   Pictures and sounds are kept as Habbo serves them, and have no revision: once had, one is not
   taken again.
3. Skips what is up to date: a library whose row has the same revision and a file, or failed at that
   revision in a way that won't pass (Habbo has no file, the file doesn't convert). An **upload is
   never replaced** by a sync.
4. Downloads the rest (`DownloadConcurrency` at once, retried as the gamedata client retries) and
   converts it (`ConvertConcurrency` at once): furniture and pets as they are, effects as `fx`,
   clothing as `figure`. A
   download that failed is tried again on the next sync; a 404 or 403 is not, until the revision
   changes. A library whose newer revision fails keeps the file of the one before. Habbo's maps
   (`figuremap.xml`, `effectmap.xml`) that are missing or unreadable leave that kind out of the
   sync, logged, rather than failing it.

A Habbo check (the timer, or **Check Habbo** on Sync & publish) starts a sync when
`Turbo:Assets:SyncAfterCheck` is on and none is running. The first sync on an empty folder takes the
whole hotel: about 14,000 furniture and 2,000 clothing libraries, which takes a while and several
GB.

## Habbo's HTML client

Habbo's own client (the Electron one) carries the libraries the UI is drawn from as `.hab` files:
the window manager's skins and every window's layouts, the chat bubbles, the avatar and room
renderers' extras, the room content. The hotel takes it as nitro-studio does
(`Turbo.Habbo/Client/HabboClientSource.cs`, and `HabboClientService.cs`, which keeps the releases):

1. Each environment - `production` (`www.habbo.com`), then `sandbox` (`sandbox.habbo.com`, which
   gets releases first) - is asked `/gamedata/clienturls`: `html-windows-version` is the release,
   `html-windows` its listing (`native-release.json`) or, for an older release, a `.zip` with
   `resources/app.asar` in it. An environment with no address serves no client (production's
   `"0"`), which is no error.
2. A release the hotel lacks is downloaded in the background, once whichever environment served
   it: the listing's `app.asar` must be the size and SHA-256 it says (a web page in its place is
   Habbo's filter refusing this server), and every file the release's own
   `release-manifest.json` lists must be in it as large and hashed as listed. Only then is it kept,
   in `.habbo-client/releases/<version>/` under the bundle folder (`app.asar` and a
   `release.json`); the environments' state is `.habbo-client/environments.json`. The newest
   `Turbo:Gamedata:ClientKeepReleases` are kept, and any an environment is on.
3. The release built from is the followed environment's: `Turbo:Gamedata:ClientEnvironment`
   (`production`, `sandbox`, or `auto`, the first of them with a release). It is a live setting,
   read as each build starts: **Build from** on the client's row changes it (with
   `settings.manage`), and the next build reads the other environment's release. Switching builds
   nothing by itself, and the templates of the release now followed wait like any other's.

It is asked on the release watcher's schedule (`ReleaseCheckMinutes`) and with **Check Habbo**
over every tab of Sync & publish, which asks for the gamedata, the HTML client and the libraries'
lists together; the sources have no check buttons of their own. The **Sources** table is on the
**Publish** tab, under the targets. Its **Habbo's HTML client** row shows the release built from, when Habbo built it and when the hotel
last built from it. It is up to date only when the newest release is downloaded and none of its
window templates or chat styles wait on the **From Habbo** tab. Opened, it has each environment,
counts of the release's libraries, the releases kept
and the bundles built, and folded under those, each on its own, the releases kept with their
libraries, and each bundle built from the release followed (marked when an upload stands in its
place and is left alone) with what the last build left out. The templates' problems are on the
Checks tab. **Build now** builds every one again
as an asset job, whether its library changed or not, and the chat styles' bundle
(`habbo-free-flow-chat-com`) from the styles as the hotel has them; it takes nothing new of
Habbo's window templates (below). A release the hotel follows is built from as
soon as it is downloaded, once no other asset job runs (`Turbo:Gamedata:ClientBuildAfterDownload`,
on by default; off, it is built at the next asset sync).

What the hotel takes from the followed release:

- **Room libraries.** Each one the client has as `local_include/<Name>.hab` is read from it rather
  than from gordon, at the revision its manifest hash gives.
- **Chat styles.** `generated/habbo-free-flow-chat-com.hab`'s styles and the library's other
  bitmaps. Each style's look as taken is kept (`.habbo-client/chat-styles.json`), so a style
  changed here since is known - marked *changed* on the chat styles tab. A release with a new chat
  library is taken at the end of the sync as `Turbo:Gamedata:ClientChatStyles` says: `follow`
  (the default) adds its new styles and updates every one not changed here, `replace` replaces the
  changed ones too, `off` takes nothing. **Sync & publish** > **From Habbo** > **Chat styles** lists
  what taking them in would add, update and keep, and takes them at any time, replacing the ones
  changed here only when ticked to.
- **Texts.** `habbo-localization-com`: the client's embedded texts, `default_localizations` with
  each language's `default_localizations_<lang>` over it, as `DefaultLocalizations_<lang>.json`
  (13 languages in a current release).
- **Sounds.** `habbo-sound-manager-flash10-com`: the client's own sounds (the UI's, the games' and
  the cuckoo clock's), each as the library has it, `<asset>.mp3` (21 in a current release). The
  client has no copy of its own, so a hotel that has not published this bundle plays none of them.
- **The renderers' own libraries**, built as nitro-studio builds them
  (`Turbo.Gamedata/Habbo/Client/ClientBundleBuilder.cs`) at the end of every asset sync and kept as
  templates with the source *built*:
  - `habbo-avatar-render-lib`: the avatar additions (the typing and muted bubbles, the idle Zs, the
    numbers) on one sheet as `avatar_addition_<name>`, and the tables the renderer starts from -
    `geometry.json`, `part-sets.json`, `figure-data.json` (the placeholder figure),
    `built-in-animations.json`, `action-offsets.json` and `animations.json`, converted from the
    library's XML - with `actions.json` from Habbo's `HabboAvatarActions.xml` in the gordon folder.
    Without the actions an avatar only stands, so when they can't be read a bundle built with them
    is kept.
  - `habbo-room-object-visualization-lib`: its bitmaps on one sheet - the Variable FX's under their
    own names, the others (the snowballs, the pet's experience bubble) as `<library>-<asset>` - and
    `variable-fx-tables.json`, each icon's offset and the renderer each id draws with.

  A bundle is stamped with its library's hash (and the actions'), so a sync builds it again only
  when they change; an uploaded one is left alone.
- **The window templates and the client's art** (`ClientTemplates.cs`, nitro-studio's
  `packTemplateBundles`): a bundle for every other library of the client's own (`generated/`) with a
  `<layout>` or a bitmap, so one Habbo adds needs no change here. Some have art and no layout, their
  `templates` empty: `habbo-air` (the loading screen), `habbo-loader-ui` (the login screens and the new
  user flow) and `habbo-room-content`, which nothing asks for: it is the same files as
  `HabboRoomContent`, the room bundle rooms are drawn from here and in Habbo's client. The client ships
  no copy of any, so what a hotel has not published is not drawn. A library with neither
  (`habbo-configuration-com`) gets no bundle, and a library's fonts are left out: they would make the
  window manager's bundle, which every boot loads, nearly four times as large. Each has
  `templates.json` - every layout converted as nitro-theme's `layoutToTemplate` converts it, keyed
  `<library>/<asset>`, each window with its style (its own, 0 included, else its parent's, as
  the official client's `WindowParser` gives it), a frame's content area from its window layout and a composite
  window's window layouts (`skins`) from the window manager's element description - the asset data, and
  every bitmap the library has as `<library>-<asset>.png` (a layout's bitmap is found in its own
  library, else the window manager's). A layout the client would refuse and a bitmap no library has
  are listed in the sync's log as template problems. The bundles are stamped with the release's
  libraries and built together; the bundle of a library the release no longer has is taken away,
  and an uploaded one is left alone.
  **Only the first build takes the templates by itself.** Once the hotel has them, a release that
  would change them (a library with a bundle whose hash changed, one packed here with no
  bundle yet, a bundle whose library is gone) is not built from: the sync, the build after a
  download and Build now all leave the templates as they are and say so, because a published
  template is what players and the theme studio see. **Sync & publish** > **From Habbo** >
  **Window templates** lists those libraries (`GET /api/admin/gamedata/habbo/client/templates`) with
  what each would change (*Comparing Habbo's window templates*, below), and
  **Take them in** builds them as an asset job (`POST` the same address); they then go out with
  the next publish. The libraries the templates were built from are kept with their hashes in
  `.habbo-client/build.json`; a hotel whose build predates that sees every library with a bundle
  listed as changed once, at the first release after the upgrade. A change to how templates are
  packed, or to a library with no template, builds them again without asking.
  The templates come from the HTML client alone. Habbo's AIR client, which the same clienturls
  still name (`flash-windows-version`, `flash-windows`), is never downloaded: what it once had that
  the HTML client lacked - the window manager's `cursed_dragon_adoption_*` bitmaps, and the
  Progression menu's list named `menu_items` (`habbo-toolbar-com/prog_menu_view_xml`) - is in the
  HTML client's own libraries by release 116.
- **The UI theme** (`Turbo.Habbo/Client/Theme/`): built from the window manager library's element
  description, window layouts and skins, and put into `habbo-window-manager-com.nitro` beside its
  templates - `theme.png` (every sprite on one sheet, each edge extruded into a 1-pixel gutter),
  `theme_spritesheet.json` and `theme-variants.json` - with its `theme-*` sprites named in the asset
  data. Every row of the element description whose window type a theme component draws is a
  variant, so a release's new skins are in the theme with no change here. What a variant says is
  the library's too: its row and window layout's fields, its skin's art and size, and where its
  frame's layout places it (a header's margins, a scaler's corner, a frame's content area). A frame
  cascades only the parts nitro-theme's `Frame` draws from it: the windows of its content carry
  their template's styles. Nothing hand-written corrects the library: where nitro-theme draws a
  component otherwise than the official client, it does so in its own code. A row whose window
  layout draws a part with a skin no component draws (build 140's dialog frame 8, whose title bar
  is a container) is left out, and the build says so in `.habbo-client/build.json`.
  Which layer a group of skin entities becomes (sprite, nine-slice, composite, tile) and where each
  entity sits in it is nitro-theme's rule, `utils/skinLayers.ts`: `SkinArt`'s `GroupLayer` /
  `SlotLayer` follow it, and a change there is made here too.

## Publishing

A publish target is kept in `asset_publish_targets`, edited on the **Publish** tab of Sync & publish. The
[install script](linux-server.md#the-asset-host) makes the first one, when you give it an asset host:

| Field | |
| --- | --- |
| Name | What staff call it. |
| Protocol | `folder` (a path on this server), `ftp`, `ftps` (explicit TLS) or `sftp`. |
| Host, Port, User, Password | For FTP, FTPS and SFTP. Port 0 is the protocol's own. |
| Remote path | The folder the asset host serves from; `bundled/...` goes under it. A path on this server for `folder`, and never `Turbo:Assets:Directory` or a folder it is in: the key below is kept there. |
| Public URL | Where the client reaches it (`https://...`): the addresses the panel shows, and the client's picture addresses a publish points at it ([Where players load them from](#where-players-load-them-from)). |
| Allow self-signed | FTPS only. |
| Cloudflare zone, token | Optional: the zone the public URL is served through, and an API token allowed to purge its cache. |

The password is sealed with AES-GCM before it is saved, and never sent back to the panel; leaving it
empty when editing keeps it, unless the protocol, host or port changed: a saved password goes only to
the server it was entered for, so it is dropped and entered again. The key is `Turbo:Assets:SecretKey` (32 bytes, base64), or, when that is
empty, one made once and kept in the bundle folder as `.publish-key`, so a database dump alone does
not give the passwords away. SFTP host keys are trusted on first connection and must match after; a
changed key refuses to connect until staff forget the old one.

A publish sends only what the target lacks or holds an older copy of, by the hash recorded for it in
`asset_published_files`, largest first, `PublishConcurrency` at once. Each file is uploaded beside its
place and renamed over it. What is sent is recorded as it goes, so a publish that stops resumes where
it was. A **dry run** only counts. **Delete removed** also deletes from the target what the hotel no
longer has. Each publish is kept in `asset_publishes`, the target's history.

Before it sends anything (not on a dry run), a publish draws the furniture's icons
(`PublishedFurnitureIcons`) and makes its pets known (`PublishedPets`).

**Furniture icons** are drawn from each furniture bundle as nitro-studio draws them
(`Turbo.Assets/Conversion/FurnitureIcon.cs`, a port of its `shared/furni-icon.ts`; on a sample of
Habbo's furniture every icon, each colour too, is the Studio's to the pixel): the size-1
visualization's layers, each its `<type>_icon_<letter>` asset at its offset, alpha and ink, tinted by
the colour, back to front by `z + id`, a group furniture's colour layers in a group's default colours.
One is drawn for the bundle and one for each colour `classname*N` the hotel's furniture has. Its row
keeps the bundle's hash as its revision, so it is drawn again only when the bundle changes; one no
bundle or colour wants any more is removed (and, with **Delete removed**, from the target). A bundle
with no icon to draw from has Habbo's (`FurnitureIconUrl`, at its revision), as the Studio takes it.

Then the pets:

- **`renderer.petTypes`**, the client's pet types, where a type's id is its place in the list. It
  is written from the pet types (`pet_types`; `docs/gamedata.md`, *Effect and pet numbers*): each
  type's library at its place, the list grown to the highest. A type whose library the hotel has
  no file of is written as an empty name, so no type after it moves; a place no type has stays as
  the list had it. A change is saved as a variable change, so it is in the gamedata history.
- **`pet_breeds`**: every palette a type's bundle can be drawn in that has no row yet, with the
  bundle's `breed` (else the palette's id) and `colorTag` (else -1). A master palette, and one for a
  part alone (tags without `body`: hair, a tail, a hat), are left out. Rows already there keep their
  rarity and sellability, and the server's pet breeds are read again.

The job's log says what changed; the history entry's error names the first file that failed, and why.

### Where players load them from

Once a publish has sent every file (not a dry run, and none failed), it points the client's picture
addresses at the target (`PublishedAddresses`), so players load the hotel's pictures from its own host
with no variable to set by hand. Each is the target's public URL with the kind's folder and the
client's placeholders after it, as nitro-studio's `buildConfigUrls` writes them:

| Variable | Pointed at |
| --- | --- |
| `image.library.url` | `<public URL>/c_images/` |
| `asset.urls.catalog` | `<public URL>/c_images/catalogue/%name%.gif` |
| `catalog.icons.url` | `<public URL>/c_images/catalogue/icon_%name%.png` |
| `asset.urls.icons.furni` | `<public URL>/images/furni-icons/%libname%%param%_icon.png` |
| `badge.asset.url` | `<public URL>/c_images/album1584/%badgename%.gif` |

The client has no other host to fall back on, so an address moves only to a target that holds that
kind of picture:

- **only a kind the hotel has pictures of that are not all staff uploads.** A sync takes every picture
  of a kind the hotel shows, and a publish draws every furniture icon; a few uploads alone are not the
  whole kind, and the address may name a host that has the rest. The image library is taken whole by
  a sync ([Syncing from Habbo](#syncing-from-habbo)), so it moves once a sync has taken it.
- **only to a target whose public URL is an `http(s)` address.** One with none, or another kind of
  address, leaves every address as it is, and the job's log says so.

The addresses change as one change set by the staff member who published, in the gamedata history,
and only when one differs. A hotel that publishes to two targets has its clients pointed at the one it
published to last, so give the public URL only to the target players load from. A client config
imported afterwards may point them elsewhere again until the next publish.

The library's folders with a variable of their own are pointed by the same publish, in a change set of
their own:

| Variable | Points at |
| --- | --- |
| `image.library.catalogue.url` | `<public URL>/c_images/catalogue/` |
| `catalog.asset.url` (wallpapers, floors and landscapes for sale) | `<public URL>/c_images/catalogue` |
| `image.library.questing.url` | `<public URL>/c_images/Quests/` |
| `image.library.dailytasks.url` | `<public URL>/c_images/dailytasks/` |
| `image.library.badgepart.url` (the group badge editor) | `<public URL>/c_images/Badgeparts/` |
| `habbicons.url` | `<public URL>/c_images/habbicons` |

They hold full addresses, never `${image.library.url}Quests/`: the client fills in one `${...}` and not
one in what that was. Each waits until the hotel has every picture Habbo lists of its kind, and
`habbicons.url` until it has the sheets of its `habbicons.hash`; the job's log names those that wait, and
a sync then another publish moves them.

Any other variable that names a picture by its full address at Habbo
(`https://images.habbo.com/c_images/...`) is written as `${image.library.url}...` once the hotel has the
picture. The log names the variables that still show one from Habbo. Links to Habbo's pages (its help
center, its shop) are no pictures and are left alone.

A publish never moves the bundles' own addresses. When the target itself gets another public URL on a hotel's own
server, [`sudo turbo urls`](linux-server.md#other-addresses) moves all of these along. A hotel that has none of one is given the target's by the same
publish, as a change set of the server's own:

| Variable | Given |
| --- | --- |
| `asset.bundles.furni` | `<public URL>/bundled/furniture/%libname%.nitro` |
| `asset.bundles.avatar` | `<public URL>/bundled/figures/%libname%.nitro` |
| `asset.bundles.effects` | `<public URL>/bundled/effects/%libname%.nitro` |
| `asset.bundles.pets` | `<public URL>/bundled/pet/%libname%.nitro` |

Each waits until the hotel has every library Habbo lists of the kind, by the same lists a
[sync](#syncing-from-habbo) goes by: with only some, players would see the rest as placeholders. The job's
log names the ones that wait. They are Habbo's lists as last read, and read again only while one of the
four is missing. The template and room libraries (`asset.bundles.templates`, `asset.bundles.room`) are
left to the client's configuration, as a hotel may have only some of the client's.

A client config imported afterwards replaces the four with its own, and they stay so: leave them out of the
file, or remove the variables and publish again.

### Comparing with the target's copy

A file pending as **changed** can be compared with the copy the target holds, before it is sent:
**Compare** on its row (or **Compare all**, the 100 largest changed files) reads the target's copy
through the target itself (folder, FTP, FTPS or SFTP, so it works without a public URL) and says what
differs from the hotel's copy. It needs `gamedata.manage`, as testing a target does: it connects with the
target's stored password. A bundle is unpacked to compare it only up to 32 MB a file and 128 MB in all (the
target's copy comes from outside the hotel); past that it is `unreadable`, saying which.

- a bundle's window templates (`templates.json`) added, removed or changed, and for a changed one the
  window's own properties that changed (its size), its elements added and removed, those changed with
  each property before and after (`y 96 → 95`, `params.scale`), and the text keys its elements name
  (`${catalog.title}`). An element goes by its name, and one without by the nearest named element above
  it and its tag (`header/bitmap`); a window that changed in none of these has its elements in another
  order, or inside others;
- its texts (`DefaultLocalizations_<language>.json`), per language: keys added, removed and changed,
  with the text before and after;
- every other file in it (images, asset data) added, removed or changed, with its bytes and, for a PNG
  or a GIF, its pixel size on each side; the panel shows both sides of an image.

The client build stamp a JSON file is packed with (`"version":"99_classic-js-69df354f4175"`) is set
aside: a bundle whose only difference is that stamp is **stamp only**, nothing changes for players.
Each comparison also shows the hotel's bundle row (its source, revision and when it last changed),
the stamp of each copy, and whether the target's copy is the one recorded as sent. A copy read is kept
in memory (64 MB in all, by target, path and recorded hash) until a publish sends the file again.

### Comparing Habbo's window templates

A library waits under **From Habbo** > **Window templates** because Habbo changed anything in it, often
code no template is made of. So each one listed says what taking it in would change of the hotel's
templates (`1 window changed, 1 file added`, or that no window or image changes), and **Compare** opens
each change, as above, from the hotel's bundle to the one the release would be built into. That bundle
is packed for the comparison as a take would pack it (`ClientBundleBuilder.PackTemplates`) and not kept,
so what it says is what taking it in writes; all the waiting libraries take about half a second. It
reads only the hotel's own files, so `admin.gamedata.view` is enough. A library added has every window
added, one gone every window removed, and one whose bundle can't be read says why.

### Purging Cloudflare

A target with a Cloudflare zone and token asks Cloudflare, after each publish that sent something, to
purge exactly the addresses of the files it sent (the public URL and each file's path), 30 a request
(`POST {CloudflareApiUrl}/zones/{zone}/purge_cache` with `files`): a file that was missing is otherwise
served from Cloudflare's cache as missing for hours after it is published. The token is sealed like the
password, never sent back to the panel and never logged; a zone needs the public URL. A purge that
fails is logged, and the history keeps how many addresses were purged and why one failed (`purged`,
`purgeError`); the files were sent either way.

## Broken assets

The **Checks** tab of Sync & publish, under the checks and the window templates' problems (what
the last build from Habbo's HTML client could not pack as the client wants it), lists everything players can't load, from four sources, each
with the fixes that apply (`habbo`: take it from Habbo with a sync, or the catalog pictures by name;
`upload`: the [Import](admin-panel.md#import) page, set to keep the next file under the missing one's name; `publish`):

| Source | What it lists |
| --- | --- |
| `client` | The addresses players' clients were refused (`Invalid response 404 for <url>`), as the client errors plugin's notices of new and returning issues tell them (`docs/plugin-notices.md`), kept in `asset_broken_reports`. Read only while that plugin is loaded. An address under a target's public URL whose file the hotel has is published (the target, or a cache in front of it, lacks it); one it does not have is taken from Habbo or uploaded. |
| `check` | Everything the checks below found that is broken (not `furniture-unused`), whole. |
| `catalog` | The pictures catalog pages show that the hotel does not have, with the pages. |
| `badge` | The badges players hold with no picture (but the Canadian `_HHCA` ones), by how many players hold each. |

Staff may ignore one with a note (`asset_broken_ignores`); it stays listed, marked, until it is
brought back.

## Checks

| Check | Severity | What it finds |
| --- | --- | --- |
| `furniture-missing` | error | Furniture definitions whose asset name has no bundle: the client draws a placeholder. |
| `file-missing` | error | Bundles whose row says they have a file that the folder doesn't have. |
| `failed` | warning | Libraries that could not be downloaded or converted, with why. |
| `effects-missing` | warning | Effects the catalog sells that no bundle carries. |
| `pets-missing` | warning | Pet types with breeds that have no bundle. |
| `furniture-unused` | warning | Furniture bundles no definition names. |

Each lists how many, and up to `CheckSampleLimit` of them. What they found is kept, and they go over
the bundles again on the next visit after a bundle, a definition, the effects on sale or the pet types
change, or a file is put in, renamed or taken out of a bundle folder, by hand too.

## Settings (`Turbo:Assets`)

| Setting | Default | |
| --- | --- | --- |
| `Directory` | `assets` | Where bundles are kept. |
| `GordonFileUrl` | `https://images.habbo.{domain}/gordon/flash-assets-{revision}/{name}` | Where Habbo's client libraries and effect map are. |
| `SyncAfterCheck` | `true` | Sync after a Habbo check. |
| `DownloadConcurrency` | `6` | Downloads at once. |
| `ConvertConcurrency` | `4` | Conversions at once. |
| `PublishConcurrency` | `4` | Uploads at once. |
| `PublishTimeoutSeconds` | `30` | How long connecting to a target may take. |
| `UploadMaxMegabytes` | `64` | The largest file an upload in the panel may be. |
| `JobLogLimit` | `300` | Lines of a job's log kept. |
| `PageSize` | `60` | Bundles per page of the panel's list. |
| `CheckSampleLimit` | `25` | Examples each check lists. |
| `CloudflareApiUrl` | `https://api.cloudflare.com/client/v4` | Cloudflare's API, for a target's purge. |
| `CloudflarePurgeBatch` | `30` | Addresses purged a request (Cloudflare takes up to 30). |
| `SyncPreviewMinutes` | `15` | How long Habbo's lists are kept for the view of what a sync would download; read again when asked, and by every sync. |
| `SyncPreviewItemLimit` | `500` | Libraries each kind of that view lists; its counts cover them all. |
| `BadgeFileUrl` | `https://images.habbo.{domain}/c_images/album1584/{name}` | Where Habbo's badges are; `{name}` is `<code>.gif`. |
| `CatalogFileUrl` | `https://images.habbo.{domain}/c_images/catalogue/{name}` | Where Habbo's catalog icons and pictures are. |
| `LibraryFileUrl` | `https://images.habbo.{domain}/c_images/{name}` | Where Habbo's image library pictures are; `{name}` is the path under it (`web_promo_small/summer.png`). A hotel view pulled from Habbo writes its full addresses on this host under `${image.library.url}` instead. |
| `HabbiconFileUrl` | `https://images.habbo.{domain}/habbicons/{name}` | Where the Habbicons' sheets are; `{name}` is the release and the file (`<hash>/habbicons.json`). |
| `SoundFileUrl` | `https://images.habbo.{domain}/dcr/hof_furni/mp3/{name}` | Where Habbo's trax samples are. |
| `FurnitureIconUrl` | `https://images.habbo.{domain}/dcr/hof_furni/{revision}/{name}_icon.png` | Habbo's icon of a furniture, for a bundle with none to draw (`{name}` is the classname, `*` as `_`). |
| `SecretKey` | empty | The key passwords are sealed with (secret). |

## Admin API

Under `/api/admin/assets`. Reading needs `admin.gamedata.view`; changing needs `gamedata.manage` as well.
Kinds are `furniture`, `effect`, `pet`, `figure`, `template`, `room`, `furni-icon`, `catalog-icon`,
`badge`, `catalog-image`, `library-image` and `sound`; protocols `folder`, `ftp`, `ftps`, `sftp`. Times are UTC.
A refusal is the panel's usual `{ "message": "..." }` (`AdminResults.Error`) with 400, 404 or 409.

**Job** (`AssetJob`): `{ id, kind: "sync"|"publish"|"client-build", title, status: "running"|"done"|"failed"|"canceled",
phase, total, done, failed, log: string[], error, result, playerId, startedAt, finishedAt }`. One job
runs at a time; starting another while one runs is 409.

| Call | Answer |
| --- | --- |
| `GET /assets` | `{ directory, canManage, kinds: [ { kind, bundles, failed, bytes } ], job: AssetJob \| null, checks: { errors, warnings }, targets }`. `bundles` and `bytes` count the bundles with a file; `checks` counts the checks that found something, by severity; `targets` the publish targets. |
| `GET /assets/bundles?kind=&q=&status=&page=` | `{ items: [ AssetBundle ], total, pageSize }`. `status` is `all`, `ok`, `failed` or `unused`; `q` matches the name, or an id. `page` from 0. |
| `GET /assets/bundles/{kind}/{name}` | `AssetBundle` and `{ path, files: [ { name, size } ], effectDurationSeconds }`: what the zip holds, and for an effect how long one use lasts (null: the hotel's usual length). |
| `PUT /assets/effects/{id}/duration` | Body `{ seconds }`, null for the hotel's usual length. 204; 404 for an effect the hotel has no row of, 400 for less than a second. |
| `GET /assets/bundles/{kind}/{name}/file` | The `.nitro` file. |
| `POST /assets/upload` | Multipart `file`, `name` (default: the file's) and `replaceHabbo` (`true` to keep it over Habbo's library of that name, else 400), any bundle or gamedata file, found by its content (see Uploading). `{ type: "bundle", bundle: AssetBundle }` or `{ type: "gamedata", gamedata: "furnidata"\|"productdata"\|"figuredata"\|"figuremap"\|"effectmap"\|"texts"\|"variables" }`; 422 with why when it can't be told what it is, 400 for a file it can't take. |
| `GET /assets/pending?relist=` | What a sync would download, without downloading it: `{ domain, revision, listedAt, kinds: [ { kind, listed, habboLibraries, upToDate, uploads, new, updated, items: [ { name, reason: "new"\|"updated", habboRevision, hotelRevision, error } ], truncated } ] }`, furniture, clothing, effects, pets, room libraries, badges, catalog icons and pictures, image library pictures and trax samples. Habbo's lists are read again after `SyncPreviewMinutes`, or now with `relist=true`; 502 when Habbo can't be read. |
| `DELETE /assets/bundles/{kind}/{name}` | 204. A Habbo library is downloaded again by the next sync. |
| `POST /assets/sync` | Starts a sync; answers the `AssetJob`. |
| `GET /assets/job` | The job running or last run; 204 before the first. |
| `POST /assets/job/cancel` | 204; 409 when none runs. |
| `GET /assets/checks` | `{ items: [ { id, severity: "error"\|"warning", title, detail, count, samples: string[], kind, status } ] }`. `kind` and `status` (when set) open the bundle list the check is about. |
| `GET /assets/targets` | `{ items: [ AssetTarget ] }` |
| `POST /assets/targets` | Body `AssetTargetInput`; answers the `AssetTarget`. |
| `PUT /assets/targets/{id}` | Body `AssetTargetInput`; `password` null keeps it, `""` clears it; `cloudflareToken` likewise. `cloudflareZoneId` empty purges nothing. `AssetTarget` says `cloudflareZoneId` and `hasCloudflareToken`, never the token. |
| `DELETE /assets/targets/{id}` | 204, with what it recorded and its history. |
| `POST /assets/targets/{id}/test` | `{ ok, message }`: connected and listed the folder, or why not. |
| `POST /assets/targets/{id}/publish` | Body `{ dryRun, deleteRemoved }`; answers the `AssetJob`. |
| `POST /assets/targets/{id}/forget-host-key` | 204: the next SFTP connection trusts the key it is shown. |
| `GET /assets/targets/{id}/compare?path=` | Needs `gamedata.manage` (it reads the target with its stored password, as a test does). `{ items: [ AssetComparison ], total }`: the file at `path` (404 when the hotel has none), or without it every file pending as changed, the 100 largest (`total` counts them all). |
| `GET /assets/targets/{id}/compare/image?path=&entry=&side=` | A PNG or GIF a comparison names: the file at `path`, or its `entry` in that bundle, as the target holds it (`side=target`) or the hotel does; 404 for anything else. |
| `GET /gamedata/habbo/client/templates` | The libraries of Habbo's HTML client whose window templates wait: `{ version, environment, takenVersion, items: [ { library, change } ] }`, `change` 0 added, 1 updated, 2 removed; 409 when no release is downloaded. `POST` takes them in and answers the `AssetJob`. |
| `GET /gamedata/habbo/client/templates/compare` | What each of them would change: `{ items: [ { library, change, result: "changed"\|"stamp-only"\|"same"\|"unreadable", problem, stampBefore, stampAfter, windows, entries, entriesChanged } ] }`, the rest as `AssetComparison` has it, from the hotel's bundle to the release's; 409 as above, or when the release has no window manager. |
| `GET /gamedata/habbo/client/templates/compare/image?library=&entry=&side=` | A PNG or GIF such a comparison names, as the hotel's bundle has it (`side=hotel`) or Habbo's release does; 404 for anything else. |
| `GET /assets/targets/{id}/history` | `{ items: [ { id, startedAt, finishedAt, playerId, playerName, dryRun, uploaded, skipped, deleted, bytes, error, purged, purgeError } ] }`, newest first. |
| `GET /assets/broken` | `{ sources: [ { id, title, read, note, count } ], items: [ { source, key, title, kind, name, detail, count, actions: ("habbo"\|"upload"\|"publish")[], link, ignored: { note, playerId, playerName, ignoredAt } \| null } ] }`. A source's `count` leaves out the ignored. |
| `POST /assets/broken/ignore` | Body `{ source, key, note }`; 204. |
| `POST /assets/broken/unignore` | Body `{ source, key }`; 204, 404 when it was not ignored. |

`AssetBundle`: `{ kind, name, revision, source: "habbo"|"upload"|"built", hash, size, ids: number[], error,
updatedAt, used }`. `used` is whether the hotel names it: a furniture definition for furniture, a
breed's type for a pet; an effect and a clothing library are always used.

`AssetTarget`: `{ id, name, protocol, host, port, user, hasPassword, remotePath, publicUrl,
allowSelfSigned, hostKey, pending, lastPublish }`. `pending` is how many bundles it lacks or holds an
older copy of; `lastPublish` is the newest history entry, or null.

`AssetComparison`: `{ kind, name, path, size, result: "changed"|"stamp-only"|"same"|"not-on-target"|"unreadable",
problem, targetSize, targetAsRecorded, source, revision, updatedAt, stampBefore, stampAfter, windows: [ { id,
change, elementsAdded, elementsRemoved, elementsChanged: [ { element, edits } ], textKeysAdded, textKeysRemoved,
edits: [ { property, before, after } ] } ], texts: [ { language,
added, removed, changed, edits: [ { key, change, before, after } ] } ], entries: [ { name, change, bytesBefore,
bytesAfter, widthBefore, heightBefore, widthAfter, heightAfter } ], entriesChanged }`. `change` is `added`,
`removed` or `changed`; `edits` holds a language's first 200 keys and `entries` the first 300 files
(`entriesChanged` counts them all).

`AssetTargetInput`: `{ name, protocol, host, port, user, password, remotePath, publicUrl, allowSelfSigned }`.
