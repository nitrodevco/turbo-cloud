# Gamedata

- [Introduction](#introduction)
- [How it works](#how-it-works)
- [Product data](#product-data)
- [External texts](#external-texts)
- [Figure data](#figure-data)
    - [Numbers](#numbers)
    - [The figure and effect maps](#the-figure-and-effect-maps)
    - [Effect and pet numbers](#effect-and-pet-numbers)
    - [What a player may wear](#what-a-player-may-wear)
- [Reading asset files (Turbo.Assets)](#reading-asset-files-turboassets)
- [Serving the files](#serving-the-files)
- [External variables](#external-variables)
- [Hotel view](#hotel-view)
- [Setting it up in production (Ploi)](#setting-it-up-in-production-ploi)
- [Settings (Turbo:Gamedata)](#settings-turbogamedata)
- [Permissions](#permissions)
- [Known limits](#known-limits)

## Introduction

The hotel keeps its gamedata in the database and builds the files the client loads from it:
FurnitureData, the external texts, the product data, the figure data, and the client's
configuration (its external variables). Habbo's releases are checked for updates and taken in after review,
without losing the hotel's own changes. Every change is recorded and can be rolled back.

It lives in `Turbo.Gamedata`, with its admin API in `Turbo.Admin/Api/GamedataEndpoints.cs` and its
pages under **Gamedata** in the panel's menu (Sync & publish, Library, Texts & variables), beside the
asset bundles (`docs/asset-bundles.md`).

Each of those pages waits on `GET /api/admin/gamedata`: Habbo's newest versions, whether you may change
the gamedata, and where clients load the files from. It builds no file. The files themselves, with the
variables that carry their addresses, are `GET /api/admin/gamedata/files`, which builds each that
changed since it was last asked for (all of them after a restart), so only **Sync & publish →
Gamedata** asks for it.

The Library's **Furniture** tab lists every floor and wall definition with its tags
(`FurnitureStatusIndex`): `hotel-own` (Habbo's newest release has no such item), `habbo-update`
(that release changes fields the hotel left alone), `edited` (it holds values of the hotel's own),
`no-bundle`, `bundle-failed`, `bundle-outdated` (Habbo names a newer revision of its asset), and
`not-sold` (no visible offer on a reachable page sells it, alone or in a pack, in either catalog),
`logic-mismatch` (below), and `custom-params-missing` (its logic reads the definition's custom
params, a step, an effect or a set of clothes, and it has none: the logic does nothing; nothing
refuses the save). The list is filtered by words, kind and tag (the **State** drop-down, with each
tag counted, and the furniture bundles no definition uses), and shows each definition's server
logic; the tags are worked out once and kept until a definition, a bundle, an asset file, Habbo's
release, a published catalog or the registered logics change.

**Changing many at once.** Tick rows, the box over them for the page, or **Select all** for
everything the search and filters find, on every page. The selection stays while you search, filter
and turn pages. The bar along the bottom then acts on the furniture selected and nothing else:
**Use Habbo's values**, **Set logic** (each its matching logic, or one logic for all) and **Repair
vending**, each described below. `GET /api/admin/gamedata/furniture/list/ids?q=&type=&tag=` returns
the ids of everything a search finds, in the list's order.

Each definition has a **matching logic**: the one a new definition of it would get, the logic the
server registers under its classname (colour variants: their base item's), else the one the
furni library knows it by (`StockFurnitureLogics`: its classname, a building block's step down,
the clothing and song disc categories), else the server logic its asset file's client logic names (`furniture_guild_customized` -> `guild_customized`, from the
newest read file in `habbo_furniture_assets`; `furniture_credit`, `furniture_roomdimmer`,
`furniture_habbowheel`, `furniture_randomstate` and `furniture_crafting_gizmo` name `exchange`,
`dimmer`, `habbo_wheel`, `random_state` and `crafting`; `furniture_lovelock`,
`furniture_hween_lovelock` and `furniture_wildwest_wanted` name `love_lock`, one friend furni
drawn on three engraving cards; `furniture_change_state_when_step_on`, the tents and vans the walking player's
own client opens, names plain furniture), else the logic its furnidata category stands for: a floor item in the client
category `vending_machine`, `gate`, `teleport` or `roller` is one, which its file never says
(to the client a fridge, a gate and a teleport are all `furniture_multistate`). The library's
names come before the client's: the client has the rose gold one-way door as a gate, and the
floats and the water as plain multistate. An import gives a new definition that logic. A definition running the default logic, or a logic the server has not
registered, where it has a matching one is tagged `logic-mismatch`: definitions made before
matching by classname existed (a group forum terminal sold as plain furniture opens no forum),
or whose logic a plugin later registered. A registered logic staff chose over the matching
one is left alone. The library's **Wrong logic** filter lists them, and `POST /api/admin/gamedata/furniture/logic`
fixes them: `{}` gives every tagged definition its matching logic, `{ "ids": [...] }` those
definitions theirs, and `{ "ids": [...], "logic": "..." }` those definitions one registered logic
(the panel's **Set logic**, on the furniture selected). A definition also gets what is known of a
furni of its classname on its new logic (a crackable's states, usage and contents; a vending machine's hand items; a
crafting table's recipes: [below](#what-a-furni-does)) and an effect provider's
usage, and each field it changed is in the history. Each call is one change set, rolled back as
a whole; rooms load the new logic as they load again. A room runs the `logic` column as it is,
so run the fix once after an upgrade that taught the library new furni.

**Hand items** in the Library are discovered from the avatar template's locally stored carry
actions and the hotel's figure bundles. Names come from imported `handitemN` texts; an unnamed
entry is shown by ID. Sync assets after a client release and import its texts to refresh the
catalogue. The catalogue and its PNG previews read local data only. A missing or unreadable
template explains what needs syncing; a temporary read failure keeps the last readable catalogue.
The avatar template is built from a downloaded client release: download and build that release
on Sync & publish (the **Sources** table on its Publish tab) first if the hotel does not yet have it.

The furniture filter **vending needs items** (`vending-config-missing`) lists floor definitions
running `vending_machine` whose default data has no valid positive hand-item list. Open Behaviour
to select items, choose the dispensing animation and usage policy, then Save. This uses the normal
definition edit and history, preserves unrelated JSON sections and extension fields, and keeps
custom IDs that the current catalogue does not list. Invalid JSON or section data must be corrected
in the raw field before the picker can edit it. The catalogue describes available hand items;
staff still confirm which items a particular machine gives.

**Repair vending** previews, for the floor definitions selected in the list whose hand items are
missing, the items known for them ([What a furni does](#what-a-furni-does)).
Those it can repair are ticked: review the proposed items, animation and logic, untick any to leave
alone, then apply. Saved access policies stay as they are unless a row's **Change it to the
default** is ticked; saved animation, extension fields and unrelated JSON sections are retained. Configured
custom item lists, wall furniture, unknown machines and custom logics are not overwritten.
Malformed sections and conflicting duplicate fields require manual correction in Behaviour.

The preview is versioned against the saved definition and known defaults. If any selected row
changed, was removed or is no longer eligible, the entire batch is rejected; refresh and review
it again. Repairs and their history commit together, and roll back through the existing history.
Loaded rooms pick up definition changes when they reload. There is no automatic startup repair.

`POST /api/admin/gamedata/furniture/vending-repair/preview` with `{ "ids": [...], "page": 0 }` lists
the preview of those definitions, or of every one without `ids`, in pages of at most 100.
`POST /api/admin/gamedata/furniture/vending-repair` accepts at most 100 distinct
`{id, version, useDefaultUsagePolicy}` selections under `items`. The preview requires `admin.gamedata.view`; apply also requires
`gamedata.manage`. Stale selections return 409 and invalid selections return 400.

`GET /api/admin/gamedata/hand-items` returns the local catalogue and its revision, whole: what a vending
furni's hand items are picked from. `GET /api/admin/gamedata/hand-items/list?q=&page=0` is the Library's
list: a page of the hand items whose id, name or figure library holds the words, with the count of
all it found. `GET /api/admin/gamedata/hand-items/{id}/preview` returns an item's PNG, or 404 when
unavailable. All three require `admin.gamedata.view`. Saving configuration uses
`PUT /api/admin/gamedata/furniture/{id}` and additionally
requires `gamedata.manage`.

A definition opened from the list edits every column it has: the furnidata fields, and the
server's own (`logic`, `usagepolicy`, `cangroup`, `cansell`, `extradata`, and its identity,
`classname` and `id`, its sprite id). The server's own are `FurnitureField.ServerOnly`: no Habbo
item says anything of them, so an import never compares or writes them, while edits to them are
change sets that roll back like any other. A classname another definition of the kind has, and a
sprite id another has with the same special type, are refused; extra data must be a JSON object.
The logic offered is every one the server has registered (`GET /api/admin/gamedata/furniture/logics`),
plugins' included; a name none registered is kept, and the furniture behaves as plain furniture.
One registered for the other kind of furniture (a floor furni's on a wall item) is refused, here and
when a logic is given to many at once, where one that can't run it refuses them all.
Whether it is floor or wall furniture is not edited: that changes which fields it has.

## How it works

- **Habbo's releases.** Every `ReleaseCheckMinutes`, and when staff press **Check Habbo**, Turbo
  reads `www.habbo.<HabboDomain>/gamedata/external_variables/0` for the revision (the
  `flash-assets-<revision>` of `flash.client.url`). It then downloads `furnidata_json/0`. New
  furniture data is kept in `habbo_releases`, gzipped, by its SHA-1. Nothing is taken in until
  staff do it, except the first time on a hotel with [`FillNewHotel`](first-hotel.md#taking-habbos-data-in) on.
  Each check deletes all but the newest `KeepHabboVersions` of each file: every version is the whole
  file, Habbo changes some offer ids every few days, and only the newest is ever read.
- **Habbo's hashes.** Each check first reads `www.habbo.<HabboDomain>/gamedata/hashes` (the same
  shape as the hotel's own, without the figure and effect maps the hotel builds itself), and each
  version it keeps of the furniture data, product data, texts, variables and figure data
  (`figurepartlist`) holds the hash Habbo listed it under (`habbo_hash`). The Sources table of Sync &
  publish (on its Publish tab) shows each hash. A version not taken in is marked **new hash**
  only while something in it waits on the From Habbo tab; one taken in, or that changed nothing
  the hotel would take, has no mark. The gamedata's row itself says how many items wait, also from
  a version already taken in (one rolled back since), and is up to date only when none do. Each
  check that finds a file changed keeps a new version, and the variables change often in keys the
  hotel owns or changed itself (never offered, so never taken in), so without that their row would
  always say new. A check goes on without the hashes when the list can't be read.
- **The definitions are the source.** `furniture_definitions` holds every furnidata field. Some
  are the columns the server already used (`xdim` is `width`, `canstandon` is `can_walk`,
  `height` is `stack_height`, `specialtype` is `category`). The rest are columns only the client's
  furnidata has: `public_name`, `description`, `part_colors`, `revision`, `client_category`,
  `furni_line` and so on.
- **Taking in an update** matches Habbo's items to definitions by kind and classname. Each field
  is compared three ways: Habbo's new value, Habbo's value when last taken in (kept in
  `habbo_furniture`), and the definition's.
  - A field still at Habbo's old value takes the new one.
  - A field the hotel changed keeps the hotel's value. When Habbo changed it too, the review
    reports it as kept.
  - A definition Habbo's items never matched before, whose fields differ from the item's, is a
    **clash**: a hotel made a furni of that classname, and a later release of Habbo's has one
    too. Nothing says they are the same furni, so nothing is written for it, and the review lists
    it first. Staff tick the ones that are Habbo's item; those are then merged as on a first
    import (Habbo's name, description and the other client-only fields, the hotel's own values
    for the rest) and follow Habbo's releases from then on. One left unticked stays the hotel's
    and is listed again by the next import. A hotel that has taken in no release yet has no
    clashes: its definitions are matched to Habbo's items by classname, as an imported hotel's
    must be. `POST /api/admin/gamedata/habbo/import/{releaseId}` takes the ticked definitions as
    `takeAsHabbo`.
  - An item the hotel has no definition of is added under Habbo's sprite id. If one of the
    hotel's own definitions holds that id, it gets the next of the hotel's own
    ([below](#the-hotels-own-numbers)). It arrives doing what is known of
    a furni of its classname ([below](#what-a-furni-does));
    existing definitions retain their saved configuration on later imports.
  - Definitions Habbo dropped are left alone.

  The first import of a hotel that already had definitions has nothing to compare with. The
  client-only columns take Habbo's values; the server's columns keep the hotel's, and are
  reported. From then on Habbo's updates reach them too.
- **What a class does.** A definition the import makes gets the logic its class stands for
  (`StockFurnitureLogics`, in Turbo.Database), ahead of its client logic and client category:
  the effect furni, the Banzai teleporter and the Black Hole, the pet products (with the rare
  seed's and the rebreed products' rarities), the wired chests and contracts, the badge
  displays, the Ancient boxes, a building block whose custom params step down, the clothing and
  song disc categories. A colour variant takes its base item's. A crackable, a vending furni and
  a crafting table get the logic of their behaviour, a pack's or the server's, ahead of these
  ([below](#what-a-furni-does)).
- **Furniture files.** Taking an update in runs in the background. It first reads the asset file
  of each furniture it needs (`FurnitureFileUrl`, `hof_furni/<revision>/<name>.swf`), once per
  asset and revision; a furniture's colours share one file. What a file says is kept in
  `habbo_furniture_assets`: its **states** (which set `total_states`), Habbo's logic and
  visualization, its size, its **directions** (which set the definition's `directions`), colours
  and layers. A file that can't be fetched or read keeps why, and is tried again by the next
  import.
  - States count the animations Habbo numbers 0-99 that are not transitions: one past the highest,
    so a lamp (off, then animation 1) has 2. Transitions (from 100, or marked `transitionTo` /
    `transitionFrom`) and special animations (below 0, a dice rolling) are not states.
  - Directions are the ways a floor furniture can face, as room directions 0 to 7: the ones its
    largest visualization draws, which Habbo's server goes by, or, when it draws none, the ones
    its logic gives in degrees (90 is 2). The two agree for all but a few dozen files, and where
    they differ Habbo went by the visualization: a football's logic gives 0 to 7 and 45, 90 and
    135, its visualization 0 to 7, and Habbo turned one all eight ways; a bell's logic gives 0,
    its visualization 0 and 2, and Habbo placed one facing 2 (official client capture
    2026-12-21). Where Habbo's server turns a furni other than its file says, which no file
    shows, `StockFurnitureDirections` (Turbo.Database, beside `StockFurnitureLogics`) holds the
    server's directions, and an import, **Use Habbo's values** and a draft from a bundle give
    those instead: the letter E (`bc_alpha1_e`, and its recolourable) draws 0, 2 and 3, the
    client turns it to 3, and Habbo's server put it back at 0, as for every other letter, so it
    has 0 and 2. A mismatch is found only by trying the furni on Habbo. In a room a furni faces only its directions: Move And Rotate
    steps through them, another wired turn to another way leaves it facing as it was,
    `@rotation` and `@occupation` count its place among them, a Habbo's move to another way
    turns it to its `defaultdir`, and a placement at another way is refused unless it asks for 0,
    which places it at its `defaultdir` (`docs/wired-stacks.md`). A definition without them (no
    file read yet, or furniture of the hotel's own) faces any way. A file read before Turbo
    kept directions this way (before 2026-12-21) is read again by the next import, so that import
    reads every file once more; it gives the directions to the definitions, and after it **Use
    Habbo's values** with **Directions** chosen does too.
  - `states` and `directions` merge like any other field. A hotel's own `total_states` stays when
    Habbo's file changes, and **Use Habbo's values** puts the file's back.
  - A first import reads every file Habbo has, about 18,000. The panel shows its progress.
- **Using Habbo's values.** On **Furniture**, staff select furniture, choose among the fields where
  any of it differs from Habbo (`canputstuffon`, `recyclable`, `states`, `directions`, ...), each
  with how many do, and replace the hotel's values with those of Habbo's newest release, taken in or
  not. `POST /api/admin/gamedata/furniture/habbo-values` takes `{ "fields": [...], "ids": [...] }`,
  every furniture Habbo has without `ids`, and `.../habbo-values/preview` counts what it would
  change. It is one change set (`habbo values`) that rolls back as one. The hotel's own furniture and the fields not chosen are left alone.
  The editor also offers **Use Habbo's** beside each field of one definition that differs.
- **Furniture of the hotel's own** is made from its bundle. Dropped on the Import page
  (`docs/admin-panel.md`, *Import*), a furniture bundle's own asset data is read
  (`FurnitureAssetReader`, in the answer of `POST /api/admin/import/read`) and prefills a definition: the classname is the
  bundle's name; `xdim`, `ydim` and `height` are its logic's dimensions; `directions` are its
  logic's directions; `states` counts its state animations as an import does; it is a wall item
  when its logic or visualization is one only wall items have (`furniture_stickie`,
  `furniture_window`, `furniture_poster`, `furniture_external_image_wallitem`), otherwise a floor
  item. Its logic is the one the server registers under its classname, else the server's logic its
  client logic names (`furniture_dice` is `dice`), else plain furniture. Whether it is a seat, a
  bed or a surface is not in a bundle and is left for staff. The draft lists its colours and the
  definitions already drawn from it. `POST /api/admin/gamedata/furniture` (`type` `floor` or
  `wall`, the `fields` by furnidata and server key, `colors`) makes the definition and one
  `classname*N` for each colour chosen, each under the sprite id above every one the hotel's
  definitions and Habbo's items of its kind use (or the `id` given), as one change set that rolls
  back as a whole. Its fields are checked as an edit's; a classname or sprite id another definition
  of its kind has is refused.
- **A pack's furni** (`content/furniture.json`, with the bundles beside it:
  [Content packs](packs.md#furniture)) are definitions of the hotel's own, made by the pack's
  install as one change set and checked as an edit's. A classname Habbo has is refused: a
  pack adds furni and never replaces Habbo's.
- **History.** Every import, edit and rollback is a change set in `gamedata_change_sets` and
  `gamedata_changes`. Each change records the fields before and after, and only those that changed.
  - A set older than `HistoryDetailDays` loses its changes, as the server starts and once a day after
    that. It stays listed with how many there were, but can't be opened or rolled back. The table's
    file keeps its size until you [free up its space](admin-panel.md#freeing-up-space).
  - Rolling a set back restores each field unless it has changed again since.
  - It removes each definition the set made, unless something uses it: a player's furni, an
    offer, a voucher, a marketplace sale, a prize, bound clothing, a pet's saddle or a Builders
    Club placement (`FurnitureDefinitionUse`).
  - It restores Habbo's items as last taken in, so the next import sees Habbo's changes again.
  - What it leaves alone is reported. A rollback can't itself be rolled back.
- **The offers** are stamped whenever the file is built, from the catalogs players see:
  - `offerid` is an offer in the normal catalog; `bcofferid` one in the Builders Club catalog.
  - A page shown in both catalogs (`display` `both`) gives both fields the same offer.
  - An offer counts when it is visible, it is listed on a page that catalog shows, and that page
    and every page above it are visible. Invisible pages and everything under them give no ids.
  - An offer of several furniture (a bundle) is not the furniture's offer. A single item wins over
    a pack, then the oldest offer.
  - `buyout` and `bc` say whether there is an offer, as in Habbo's file. Nothing is rented
    (`rentofferid` is `-1`).

  A catalog edited but not yet published stamps as it was.
- **The file** is written as Habbo writes it: `roomitemtypes` and `wallitemtypes`, each item's
  fields in Habbo's order for its kind, and no `partcolors` on an item without colours.
  Definitions are ordered by sprite id. It is built again when the definitions change or a
  published catalog replaces a catalog snapshot.

### What a furni does

Habbo's furni data says a furni is a `vending_machine`, and its file that it has three states.
Neither says which drinks it hands out, what is in a present box or what a crafting table makes:
Habbo's server knows that, and no file of Habbo's publishes it. So Turbo has lists of its own for
Habbo's furni (`FurnitureBehaviours`): 320 crackables, 371 vending furni and 53 crafting tables. A
pack says what its own furni do, or something else for one of Habbo's, in its
`furniture-behaviours` section ([Content packs](packs.md#furniture-behaviours)).

The vending items are from the per-furniture server configuration: for example,
[fridge.xml](https://github.com/80O/FurniData/blob/77aa627c7e05e2699442d06d1772386270f63fc1/Data/fridge.xml)
lists drinks `3,4,5,6`, and
[rare_icecream.xml](https://github.com/80O/FurniData/blob/77aa627c7e05e2699442d06d1772386270f63fc1/Data/rare_icecream.xml)
lists `4`. Newer entries are mapped from original NFT counterparts, external texts and Habbox
documentation; those entries do not all have direct XML evidence.

A behaviour is stored on the furni's definition: the `crackable`, `vending` or `crafting`
section of its extra data, with the logic that reads it, its usage and (a crackable's) its
states. The furni library reads the behaviours of every installed pack from the files the server
keeps of it (`FurnitureBehaviourLibrary`; of two packs with one classname, the first by key), and looks a
furni up there first and in the server's lists after (`FurnitureBehaviourSet`). It uses what it
finds wherever it makes a definition or sets a logic:

- **A furni as it is made** arrives with its behaviour: an import of Habbo's release, the
  Furniture page's create. A pack's item for it is then tied to the furni as adopted.
- **A furni the hotel had before the pack** is given the pack's by its install, as one change set
  of the history (`Behaviours of 12 furniture from the pack my-furni`). What the server gave it
  is replaced. Where staff made it do something else, the plan shows both and they choose.
- **A furni the pack names that the hotel lacks** makes the item wait. The furni library tells
  the installed packs of each furni it makes, once its own write is over, and the item is given
  then.
- **The logic fix** gives a furni moved to one of the three logics its behaviour, when it holds
  none.
- **Repair vending** offers the hand items known for a vending furni whose own list is empty or
  missing.

In the server's lists a colour variant (`rare_icecream*3`) does what its base item does. A pack's
item is for one classname exactly, and another colour has an item of its own.

## Product data

Product data gives the name and description the client shows for a catalog offer. The client
looks it up by the offer's name key (`catalog_offers.localization_id`). With no product of that
code, the client shows the furniture's own name.

Each check of Habbo also downloads its `productdata_json`, and keeps a new version in
`habbo_product_versions`.
- **Taking in:** **Sync & publish → From Habbo** (Product data) reviews a version and takes it
  in, in the background.
  Each product's name and description are compared three ways, as a text is. The hotel keeps a
  field it changed, and a product it removed. A product Habbo drops stays.
- **Editing:** staff search products by code, name or description, edit them, add the hotel's
  own, and remove them. Every change is in the history and rolls back.
- **In the catalog:** the offer editor suggests codes as the name key is typed, and shows what
  the client will show for it. That lookup (`/api/admin/product-data`) is open to anyone who sees the
  catalog.
- **The file** is `{"productdata":{"product":[{code,name,description}]}}` by code, served at
  `/gamedata/productdata_json/0`; point the client's `productdata.url` there.

Codes are case-sensitive: Habbo has codes that differ only in case. Habbo's one numeric code
(`25`) is kept as text, which is how the client keys it anyway.

## External texts

Each check of Habbo also downloads its `external_flash_texts`, and keeps a new version in
`habbo_text_versions`. **Sync & publish → From Habbo** (Texts) reviews one and takes it in, in the
background. Each key is compared three ways, as a furniture field is:
- Habbo's new value, Habbo's value when last taken in (`habbo_texts`), and the hotel's
  (`gamedata_texts`).
- The hotel keeps the texts it changed or removed.
- A key Habbo drops stays.

Staff search texts by key or value, edit them (a line break is written `\n`, as in the file), add
the hotel's own, and remove them. Every import and edit is a change set that rolls back. The file
is built from `gamedata_texts` by key and served like FurnitureData. The external variables point
the client's `gamedata.urls.externalTexts` at it; the client reads the `key=value` file as it
reads Habbo's.

The server reads the texts too, where it sends the client words rather than keys: command replies
and help, ban and maintenance messages, notices, and the names wired variables show beside their
values. Nothing is loaded at boot. `IHotelTextProvider` reads only the keys asked for, from
`gamedata_texts`, and keeps what it read (a key with no text included) for `TextCacheSeconds`, up
to `TextCacheSize` keys. A text that is only another's key (`${widget.memenu.dance1}`) is followed,
up to `TextKeyDepth` steps.
- A wired variable's names are read by family (`fx_`, `handitem`, the editor's dance and sign
  keys), once per room, and only the keys the hotel has come back.
- An import, edit or rollback forgets what was kept, and so does `:refresh texts`. Another silo sees
  the change within `TextCacheSeconds`.

## Figure data

The figure data is the colours and clothing avatars are drawn from, and who may wear each piece.
Each check of Habbo also downloads its `figuredata` (XML), and keeps a new version in
`habbo_figure_versions`.
- **Rows:** the hotel's figure data is rows of its own.
  - `figure_palettes` and `figure_colors`: a colour's id is its number.
  - `figure_set_types`: a kind of clothing (`hr`, `ch`, ...), by its type.
  - `figure_sets`: a piece, whose id is its number, and `figure_set_parts`, the parts it is drawn
    from, in order. One of the hotel's own has a `name`, which is what a content pack calls it
    ([Content packs](packs.md#clothing)): the pack's, or for a piece made here its bundle's. None of
    Habbo's has one.
  - `figure_parts`: one row for each part (a type and a number) a piece names or a library draws,
    with the library that draws it. Pieces refer to these rows, because pieces share parts.
- **Records:** the panel, the history and the imports read and write a colour (keyed
  `palette/id`), a kind (by its type) and a piece (by its number) as one record: its fields as
  JSON, by the names Habbo's file gives them. A record is how a row is shown and compared, not how
  it is kept.
- **Taking in:** **Sync & publish → From Habbo** (Figure data) reviews a version and takes it in,
  in the background. Each
  field is compared three ways, as a product's are; a piece's parts and hidden layers are each one
  field. Habbo's last record of each is in `habbo_figure_records`, with the row it became
  (`figure_id`).
- **Editing:** staff browse clothing by kind, colours and kinds. They change who may wear a piece
  (everyone, club), whether it is offered, sold or given to new looks, and a colour's hex and
  club level. A new piece is made from its bundle (`GamedataClothingService`): the form reads the bundle and
  staff say who wears it (`docs/admin-panel.md`, *Clothing dropped in by itself*); **Not wearable yet** lists
  the bundles without one. **All fields** edits the whole record, parts included. Staff may add the hotel's own
  records and remove any. Every change is in the history and rolls back.
- **The file** is the client's FigureData.json (`palettes` and `setTypes`), served at
  `/gamedata/figuredata_json/0` and listed in the hashes as `figurepartlist_json`. Point the
  client's `figuredata.url` there. It was checked against the studio's converter on
  Habbo's own file: the same 3,311 pieces and every colour, field for field.

### The hotel's own numbers

What comes from Habbo keeps Habbo's number. What staff make and what packs bring is numbered from
where Habbo is not, so a later release of Habbo's finds its numbers free (`CustomNumbers`):

| What | From | To |
|---|---|---|
| Floor furni, and wall furni apart | 50000 | |
| Clothing pieces, and clothing parts apart | 20000 | 99998: the client has a piece 99999 of its own |
| Clothing colours | 5000 | 9999: the client has its own from 10001 up, for swimwear |
| Avatar effects | 500 | 9999 |
| Achievements | 50000 | |
| Pet types | 100 | 999: a type's number is its place in a list every client loads |
| Chat bubbles | 500 | 999: the client reads one from 1000 up as an NFT bubble |

- **The next number** is the lowest above every one given in the range, so the number of something
  removed is not given again, until nothing is left above: then it is the lowest free one. The few
  numbers Habbo itself has in a range (the SnowWar jackets' parts, 20000 and 20001) are skipped.
- **A full range refuses** what needs a number, and says so. It never goes past its end.
- **A number once given stays.** What a hotel had before the ranges keeps the number it has, and an
  update of it finds it by its name.
- **One of Habbo's whose number the hotel already gave to something else** gets one of the hotel's
  own.

### Numbers

The number the client knows a colour, a piece or a part by is the number of the hotel's row for
it, so no two can share one. Habbo's own numbers are kept beside Habbo's records, as what a
release is matched by.

- **A row keeps the number it arrives with while no row has it.** Every colour, piece and part a
  hotel had before they were rows kept its number, so no saved figure changed. The one exception:
  a colour whose number another palette's colour had too got one of the hotel's own, because a
  figure names a colour by its number alone.
- **A record of Habbo's whose number the hotel took** for a piece or a colour of its own becomes a
  row under the next of the hotel's own. It is never laid over the hotel's row, and later releases change
  Habbo's row, found by Habbo's number (`habbo_figure_records.figure_id`). The review shows both
  numbers. Habbo's record keeps its number after the hotel removes the row, so the number is not
  handed out again. A row the hotel has under Habbo's number that is the very record Habbo ships
  is taken as Habbo's.
- **The panel offers** the next of [the hotel's own](#the-hotels-own-numbers) for a new piece or
  colour, never one the client's avatar render library uses for the placeholder figure it has built
  in (its `figure-data.json`, read from the hotel's copy of `habbo-avatar-render-lib`). A new colour
  can't take a number a colour of another palette has. A new palette gets the next number after the
  highest.
- **A part** is known by its type and number. One of Habbo's is found by Habbo's number
  (`figure_parts.habbo_id`), whatever number the hotel gave it. A part of an uploaded library gets
  one of the hotel's own, none arriving with it, unless its file already has a free one of those or
  a piece of the hotel's own named the part before the library came. The parts of one number that arrive together move together: the client draws a left sleeve from
  the right one's pictures of the same number. The library it comes in is stored with its pictures
  renamed to the new number (`docs/asset-bundles.md`, *Uploading*), and the pieces and the figure
  map name the part by it.
- **A clothing furni** (`specialtype` 23) lists the pieces it gives in its `customparams`, by
  Habbo's numbers. They are put in the hotel's numbers as the furniture data is taken in, so the
  definition, the comparison and Habbo's stored record all name the hotel's pieces.
- **A hand item** is drawn from the part (`ri`) the render library's `actions.json` names for it
  (the params of its carry and use actions), by Habbo's number. A part the hotel knows by another
  number is written there under the hotel's as the library is built
  (`AvatarTablesMapper.Actions`).

### The figure and effect maps

The client finds the library a clothing part or an avatar effect is drawn from in its figure map
(`figuremap.url`) and effect map (`effectmap.url`). Both are the hotel's own, built from its
bundles (`Turbo.Habbo/Libraries/ClientMaps.cs`) rather than Habbo's files:

- **FigureMap.json:** every clothing bundle with a file, with its revision and the parts
  `figure_parts` lists under it (`listed`). A part has one library, so no two list the same part.
  - A library Habbo's `figuremap.xml` lists has the parts it lists there; each asset sync lists
    them. A file holds more than Habbo's map lists for about a quarter of Habbo's libraries, and
    the client would then load the wrong library for a part, so Habbo's own list is kept. A part
    Habbo lists under two libraries is listed under one: the library that had it first (the first
    by name, for what a hotel had before parts were rows).
  - A library of the hotel's own has the parts its file holds (each
    `<size>_<action>_<type>_<id>_...` asset, and its other names for them), read as it is
    uploaded. A part another library draws is not taken from it: the upload's gets a number of its
    own ([Numbers](#numbers)).
  - A library uploaded under the name of one Habbo lists is that library replaced, and its
    numbers are read as Habbo's.
  - A library uploaded before parts were rows is given the parts its file holds as the server
    first starts after the upgrade. Its file is not renamed then, so a part another library
    draws stays that library's.
  - A library taken away leaves the map and keeps its rows, so the same file uploaded again gets
    the same numbers.
- **EffectMap.json:** an `fx` entry for every effect the hotel has - the number of its row
  (`avatar_effects`), its library and that library's revision - in number order, then the
  libraries that are no numbered effect as `effectmap.xml` lists them (the dances, type `dance`,
  ids `dance.1` to `dance.4`). An uploaded effect is a row like any other, so it has its entry.
  See [Effect and pet numbers](#effect-and-pet-numbers).

A bundle kept, changed or removed - by a sync, an upload or a delete - builds the map again at the
next request, and the external variables with its new address. A new hotel's
`figuremap.url` and `effectmap.url` point at the maps; **Sync & publish → Gamedata** lists them.

### Effect and pet numbers

An avatar effect and a pet type are rows too (`avatar_effects`, `pet_types`), each named for the
library that draws it: one library is one effect, or one pet type. The client keys its effect map
by library, so a library can't be two effects.

- **An effect's number** is Habbo's for one of Habbo's, which its library's file is drawn for (its
  animation's name, `fx.33`), and else one of [the hotel's own](#the-hotels-own-numbers). A library that
  is no numbered effect (a dance) has no row.
  - **Habbo's** is found by Habbo's number (`avatar_effects.habbo_id`): the first number Habbo's
    `effectmap.xml` lists its library under. Each asset sync reads the map into the rows before
    it downloads a file. A row keeps both numbers once it has them.
  - **Habbo's effect whose number the hotel gave one of its own first** gets one of the
    hotel's own. Its library is stored renamed to it: the
    animation's name, its sprites, and its pictures' names, in the library itself and in any
    library that draws from its pictures (`EffectLibraryNumbers`; Habbo's blue Freeze shield is
    drawn from the red one's).
  - **What else Habbo ships about such an effect** is read in the hotel's number as it is taken
    in: its texts (`fx_<n>`, `fx_<n>_desc`), its product (`avatar_effect<n>`), the
    `customparams` of a furni that names it, and the render library's actions table (the `fx`
    action's types, and each `fx.<n>` in a `prevents` list). The reviews compare the translated
    values, so an effect that only has another number here is no change. A furni names an effect
    when the stock table gives its classname a logic that reads one from its params
    (`StockFurnitureLogics`; `EffectCustomParams` lists those logics and which fields).
  - **An uploaded library** is the effect its file is drawn for when that is a free one of the
    hotel's own, and else the next of those, stored renamed. Uploaded under the name of one of Habbo's, it is that effect
    replaced, and its number is read as Habbo's.
  - **A library taken away keeps its row**, so its number is never handed out again and the same
    file uploaded later is the same effect.
  - A library kept before effects were rows is given its row when the server first starts after
    the upgrade (`EffectLibraries.AdoptAsync`), under its file's number unless an effect has that.
- **An effect the hotel has** is a row whose library has a file. Only such an effect is given to
  a player, sold in the catalogue or saved in a wired box (`IAvatarEffectProvider`,
  `docs/avatar-effects.md`). The server reads the rows as it starts and whenever a library is
  kept or removed; `:refresh effects` reads them again on a silo that did not make the change.
- **How long one use of an effect lasts** is on its row (`duration_seconds`), set on the bundle's
  page under **Assets**; empty is the hotel's usual length
  (`Turbo:Effects:DefaultDurationSeconds`).
- **A pet type's number** is its place in the client's list of pet types (`pet_types.id`,
  `renderer.petTypes`), which pets in the database are numbered by.
  - **Habbo's** has the place Habbo's `pet.configuration` gives it (`habbo_id`; `gnome` is both
    26 and 27, two rows), unless a pet of the hotel's has that place, when it takes one of
    the hotel's own.
  - **The hotel's own** takes the next place of [its own](#the-hotels-own-numbers) as it is
    uploaded. The places between Habbo's and those have an empty name in the published list.
  - **A place is never given twice.** A pet whose library is taken away keeps its row, and a
    publish writes an empty name at its place, so no type after it moves. A place the hotel's
    published list names another pet at is held for that pet.
  - The pets a hotel had before types were rows kept the places it had published them at; one
    it never published got Habbo's place.

### What a player may wear

Every figure a player puts on is fitted to the figure data: in the avatar editor, from a mannequin,
in a changing booth. The same happens at login, so club clothing comes off once the club has run
out. The rules are the ones the client's avatar editor offers clothing by:
- A piece must be offered (`selectable`), for the wearer's gender (`U` is anyone's), and within
  their club level. A member wears at the level the client is told: VIP.
- A piece **sold** (`sellable`) is worn only by players who own it (`player_figure_sets`). The
  client is sent what a player owns at login and whenever it changes. A row also keeps the
  number and series size of the limited clothing furni the piece was bound from, 0 for any
  other; that is shown in rooms ([avatar_collectibles](client-features.md#avatar_collectibles))
  and plays no part in what may be worn.
- A colour must be offered and within their club level. A piece takes no more colours than its
  parts have layers, and none when it takes no colour.
- Each kind is worn at most once. A kind the figure data makes mandatory for the wearer's gender
  and club (`mand_m_0`, `mand_f_1`, ...) is always worn.

A figure is fitted, not refused:
- A piece the player may not wear comes off. If its kind is mandatory, the first one they may
  wear goes on instead.
- A colour they may not use becomes the first one they may.
- Anything the figure data doesn't know is left out.

The client is told the look that was kept. Players with `figure.any` wear anything as they give
it. Until Habbo's figure data is taken in, figures are not checked.

Owned pieces are given and taken on a player's **Inventory** tab, under **Clothing for sale**.
Taking a piece takes it off the player at once. A player also owns the pieces of a clothing furni
they use (`FurniturePurchasableClothingLogic`): the furni is used up and bound to them.

## Reading asset files (`Turbo.Assets`)

`Turbo.Assets` reads Habbo's asset libraries in all three containers:

| Format | Reader | What it is |
| --- | --- | --- |
| `.swf` | `SwfLibrary` | Habbo's SWF libraries: `FWS` and zlib `CWS`. LZMA `ZWS` is refused for now. |
| `.hab` | `HabLibrary` | The HTML client's libraries: a zlib'd JSON manifest and its entries. |
| `.nitro` | `NitroBundle` | The client's bundles: a zip of the asset data, the sheet and its frames. |
| `.nitro` (old layout) | `LegacyNitroBundle` | Bundles from before they were zips: a big-endian count, then each file's name and zlib'd or gzip'd data. Its asset data keys its lists by name or id and holds the spritesheet. |

`FurnitureAssetReader.Read` tells them apart by their first bytes and reads a furniture's
`FurnitureAssetInfo` from any of them. Each file is checked against `AssetLimits` before it is
unpacked.

`NitroConverter.Convert` turns any of them into the `.nitro` bundle the client loads. It is the
studio's converter ported to C#, and writes what that converter wrote:

- **Asset data** (`AssetDataMapper`): the index, manifest, animation, assets, logic and
  visualization documents and palette colours, filtered to the sizes the client draws
  (`AssetDataFilter`). Keys come in the same order, numbers are read and written as JavaScript reads
  and writes them, and a value it would leave out is left out.
- **Avatar effects** (asset type `fx`): the `animation` document becomes the `animations` the
  client's effects play (sprites, frames of effect and body parts, avatar layering, overrides), and
  the effect's assets are kept at every size but its `sh_` shadows, as for clothing (`figure`).
- **Images**: SWF bitmaps (lossless, JPEG with alpha) decoded with SkiaSharp and kept as
  unpremultiplied bytes, never redrawn.
- **The sheet** (`SpriteSheetPacker`): the images the assets use, trimmed of transparent edges,
  identical ones sharing a place, packed by MaxRects. Frames are in the Pixi layout.
- **A prebuilt `.hab`** keeps its packed sheet, with its JSON brought to the current layout.
- **A `.nitro`** is taken as it is.
- **A `.nitro` of the old layout** is repacked as the current one, as a prebuilt `.hab` is: its
  JSON brought to the current layout, the spritesheet moved beside it as
  `<name>_spritesheet.json` and its frames named as their assets (the old ones carry the
  library's name in front: `lamp_lamp_64_a_0_0` is `lamp_64_a_0_0`).

It was checked against the studio's converter on 79 of Habbo's libraries (furniture, pets,
clothing), and on all 252 of Habbo's effect libraries: the asset data is byte for byte the same, and
every frame has the same name, trim and pixels (for the effects, the same name, trim and size). The
room library's `room_visualization` is mapped too, as the studio's converter maps it
(`AssetDataMapper.Room.cs`). The sheets pack differently, which the client does not see.

## Reading Habbo (`Turbo.Habbo`)

`Turbo.Habbo` is what reads Habbo and builds from it without a database: the lists of its libraries
and their addresses (`Libraries/`), its gamedata files (`HabboGamedataClient`, `Files/`), the
releases of its HTML client (`HabboClientSource` asks for one, downloads and checks it;
`HabboClientService` keeps them for the hotel) and what is built from one (`Client/`: the
libraries, the window templates, the UI theme and the chat bubbles). nitro-studio's server builds
with the same project, so both build the same files. It has no settings of its own: the addresses
are `HabboUrls` and the client's folder `HabboClientOptions`, which `Turbo.Gamedata` fills from
`Turbo:Gamedata` and `Turbo:Assets`. What the hotel keeps, and when it is built, stays in
`Turbo.Gamedata`.

## Serving the files

The gamedata files are routes on the hotel's web host (`Turbo:WebApi`), beside the admin and
public APIs. It serves the files the way Habbo serves its own:

| Address | What it is |
| --- | --- |
| `/gamedata/furnidata_json/0` | 307 redirect to the current build. Cached for `CurrentMaxAgeSeconds`. |
| `/gamedata/furnidata_json/<sha1>` | A build, by the hash of its content. Never changes: `immutable`, gzipped for clients that take it. |
| `/gamedata/external_flash_texts/0` and `/<sha1>` | The external texts, the same way: `key=value` lines, as Habbo serves them. |
| `/gamedata/productdata_json/0` and `/<sha1>` | The product data, the same way. |
| `/gamedata/figuredata_json/0` and `/<sha1>` | The figure data, as the client's FigureData.json. |
| `/gamedata/figuremap_json/0` and `/<sha1>` | The figure map, as the client's FigureMap.json (see [The figure and effect maps](#the-figure-and-effect-maps)). |
| `/gamedata/effectmap_json/0` and `/<sha1>` | The effect map, as the client's EffectMap.json. |
| `/gamedata/external_variables/0` and `/<sha1>` | The client's configuration, the JSON object Nitro loads (see [External variables](#external-variables)). |
| `/gamedata/hashes` | Each file's current hash, in Habbo's shape: `{"hashes":[{"name":"furnidata","url":".../furnidata_json","hash":"..."}, {"name":"external_texts", ...}]}`. The url is the file's address without its hash, built on `PublicUrl` (or the address the request came to). |

Those are the addresses on the web host. Clients know the files by the hotel's public address for them,
`Turbo:Gamedata:PublicUrl`, which a reverse proxy passes on to `/gamedata`. It is used exactly as it is
set, and need not end in `/gamedata` itself: with `https://gamedata.example.com` the furniture data is at
`https://gamedata.example.com/furnidata_json/0`, with `https://example.com/gamedata` at
`https://example.com/gamedata/furnidata_json/0`.

Builds are kept in `gamedata_builds`: the current one and the `KeepBuilds` before it, so a client
that loaded an address before a rebuild still finds it. The same content hashes the same on every
silo.

The furniture data, product data, texts and figure data are kept with what they were made from
(`made_from`): the change sets, what their table holds (MySQL's `CHECKSUM TABLE`), the catalog's
offers or the texts of plugins that aren't loaded, and the server's code. A server started again
serves the build it finds while that is the same, instead of reading the whole table to make it once
more. Anything that changed while it was stopped, a row edited by hand or an import, builds the file
again, and so does the first start of a new version. The other files are small and are built at each
start.

An edit builds the file again at once on the silo it was made on. Every silo also asks the database
whether a file's rows changed, at most every `FileCheckSeconds`: the newest change set (every
import, edit and rollback is one) and how many rows there are, or for the badge parts the rows
themselves. So another silo serves the edit within `FileCheckSeconds`, without a restart.

The external variables and texts a plugin brought and that still hold its value are written into
the files only while that plugin is loaded on the silo (`docs/client-modules.md` §5), so a theme
turned off or uninstalled with its data kept never points clients at files no longer served.

Point the client at the redirect, through a reverse proxy in front of the host:

```json
"furnituredata.url": "https://example.com/gamedata/furnidata_json/0"
```

When a catalog publish changes the furnidata (an item's offers moved), the `CatalogPublished`
packet carries the new file's hash, and clients online load that build at once. A publish that
leaves the furnidata as it was sends no hash.

Turbo now owns the hotel's FurnitureData; Nitro Studio no longer publishes it to the hotel.

## External variables

The client's configuration, what was its `nitro-config.json`, is kept by the hotel as its
**external variables** and served like the other files, as `external_variables`. Habbo serves its
own under that name as `key=value` lines; Nitro's values are typed (`true`, `120`, lists), so this
one is the JSON object Nitro loads. Turbo now owns the asset addresses in it; Nitro Studio no
longer publishes them.

- **The rows** are in `gamedata_variables`: a key, and its value as JSON (`"text"` in quotes,
  `true`, `120`, `[1, 2]`). Keys are case-sensitive, as they are to the client.
- **Staff** edit them under **Texts & variables → Variables**: search, add, change and remove a
  variable, or **Import** a whole config (paste or upload a `nitro-config.json`). An import adds
  the keys the hotel lacks and changes those that differ; the hotel's other variables stay,
  unless **Remove the hotel's variables the config doesn't have** is ticked: then those are
  removed too, listed in the review first. A variable that follows a setting or a file is never
  removed, nor the reception's (`landing.view.*` and the others the Hotel view page keeps), and a
  config with no keys can't remove anything. `renderer.petTypes` is the hotel's own, as the file
  addresses are: a publish writes it from the pet bundles, and an import neither sets nor removes
  it. Every edit and import is a change set and rolls back like any other.
- **A variable can follow something** instead of holding a value of its own. **Link** it on the
  Variables tab, and the file writes what it follows, built again whenever that changes:
  - **a server setting** (`Turbo:Web:HotelName`, say): its value configured now, so saving the
    setting on the Settings page builds the variables again at once on that silo, and on the
    others once they read the panel's overrides again, within `Turbo:Settings:CheckSeconds`
    (`docs/settings.md`). A secret setting can't be followed: the variables are public.
  - **a gamedata file's address**, as Habbo's external variables give theirs:
    `<PublicUrl>/<file>/<sha1>` of the file's current build (FurnitureData, product data,
    the external texts or the figure data). The client then loads exactly that build, cached for
    good, with no redirect. When the file is built anew (a catalog published, a text edited), the
    variables are too. Without `PublicUrl` the variable's own value is written instead.
- **The client's gamedata addresses follow their files** from the start: a new hotel
  has `furnituredata.url`, `productdata.url`, `figuredata.url` and `gamedata.urls.externalTexts`
  linked to theirs, with `/gamedata/<file>/0` as the value written while there is no `PublicUrl`
  (`scripts/sql/fresh-start/client-addresses.sql`; `upgrade-old-rows.sql` links an old hotel's, keeping the value each
  had). To serve one from elsewhere (a CDN), give it a value of its own. The same two scripts link
  `recycler.number_of_slots` and `recycler.ducket_cost` to the recycler's settings
  ([Settings](settings.md#external-variables-that-follow-a-setting)).
- **A file's client setting can be changed** on **Sync & publish → Gamedata**, under **Files the
  client loads**, for a client that reads its address under another key: the key chosen follows
  the file (added if the hotel lacks it), and the key that did before is unlinked, keeping the
  file's `/0` address. One change set, rolled back as one
  (`PUT /api/admin/gamedata/files/<file>/key`).
- **Following stops** when a variable is given a value of its own, or on **Unlink**, which keeps
  what it was: a setting's value, or a file's `/0` address (it redirects to the current build; an
  address by hash is pruned in time). An import leaves a variable that follows something alone.
  Links are change sets and roll back like edits.
- **The hotel view's promos and backgrounds are sent only while in use.** A promo's variables
  (`landing.view.<code>.widget`, `.conf`, `.layout`) or a background set's are in the file only if a
  schedule shows the code now or later ([Hotel view](#hotel-view)); the hotel keeps the others, and
  they come back when a schedule names them. Everything else the hotel keeps is written.
- **`wired.timezones` always offers UTC**, the zone every room starts in: the file writes it
  first when the list doesn't name it, and staff see their list as they kept it. The client
  offers a zone that is not on the list only while it is the room's own, and habbo.com's list
  names no UTC, so a room set to another zone could not be set back. It is also the zone a new
  time or date condition starts on.
- **Clients online** keep the variables they loaded until they reload. FurnitureData still reaches
  them at once through `CatalogPublished`.
- **The panel** draws catalog, furniture and badge pictures from the same variables
  (`docs/admin-panel.md`).

## Hotel view

The reception players land in is built by the client from its `landing.view.*` external variables,
and the words on it from the external texts. The panel's **Hotel view** page edits both, as the
client reads them (nitro-react's `HotelViewWidgets.ts`, after the official client's
`WidgetContainerLayout`), on four tabs: **Reception**, **Promos and news** (Promos, Articles),
**Campaigns** (Community goals, Bonus rare, Expiring pages) and **Advanced** (All variables).
Each of Promos to Expiring pages starts with the slots that show its widget, or a slot to put it
in.

| View | What it edits |
| --- | --- |
| **Reception** | The reception on a 1600 by 900 window at the time chosen, beside a list of its parts: the backgrounds, slots 1 to 6 and the look. The part chosen there, or by a click on the preview, is edited under both, as below. |
| **Reception: slots** | The five widget slots (`landing.view.dynamic.slot.<n>.*`): the widget each holds; for a container (`widgetcontainer`), the schedule of promos it shows (`.conf`, `date,code;...`); for a promo of its own (`generic`), that promo; the headings over slots 4 and 5, and whether slots 2 and 3 line up. And the bottom slot 6, beside the avatar, which takes only the layout's fixed widgets: the expiring catalogue page, the community goal and the next limited rare. |
| **Reception: backgrounds** | The six background layers (`landing.view.<layer>.uri` and `.visible`) and sets of them under a code that `landing.view.bgtiming` switches to from a time on. A set's layer left empty keeps the picture of the set before it, as the client does. Each set's moving objects too (`landing.view.[<code>.]bgobject.<1-20>`, `<picture>;<type>;<numbers>`): along a line, wandering, in a spiral, or an animation, as nitro-next's `movingBackgroundObjects.ts` reads them. |
| **Reception: look** | The colour and etching of every widget's text (`landing.view.common.*`), the panes' widths and the bonus rare's picture. What the fixed widgets read besides their slot: the next limited rare's switch (`next.limited.rare.countdown.widget.disabled`, the one variable the page saves outside `landing.view.`), the community goal's catalogue button and the page it opens (`landing.view.community.interactive`, `.catalog.target`), and the catalogue promo's and room hopper's targets, pictures and words, ready for when Nitro draws them. Each goal also shows its meter art (`reception/meter_level_<0-3>_<goal>.png`). |
| **Promos** | The promos schedules name, each under a code (`landing.view.<code>.widget`, `.conf`, `.layout`): its picture and where it and the column sit, and the column's headings, text, buttons, links and countdowns. Each element's words are an external text, edited beside it. Promos are made, copied and removed here; removing one takes it out of the schedules. |
| **Articles** | The promo articles a slot holding the **Promo articles** widget (`promoarticle`) shows: title, text, a picture under the image library, a button to a web page or a client link, and the dates they show between. Kept in `promo_articles`, saved at once (not with the variables), and sent in order, ten at most (`Turbo:Catalog:Reception:PromoArticleLimit`). Another silo sees an edit within `CacheSeconds`. |
| **Community goals** | Campaigns the hotel plays together, shown by a slot holding a community goal widget (`communitygoal`, `communitygoalvsmode`, `communitygoalvsmodevote`). The last one started is played. Each item bought from its catalogue page is a point; a versus goal has a page per side, and a voting one lets every player vote once, for a point to a side. Its levels (one to three scores, or how far a side must lead), prize bands, dates and words (`landing.view.community.headline.<code>`, ...) are edited here, with the standing and the best contributors. Kept in `community_goals` and `community_goal_contributions`. |
| **Bonus rare** | The bonus rare campaigns: the furniture given for every so many credits a player brings in (bought, or spent in the catalogue), and recording credits bought outside the client. See `docs/reception.md`. |
| **Expiring pages** | The catalogue pages the expiring page widget (`expiringcatalogpage`, `expiringcatalogpagesmall`) counts down to, in `catalog_page_expiries`: it shows the one that runs out first among those still to come (`GetCatalogPageWithEarliestExpiry`), by the page's name, with its words (`landing.view.pageexpiry.page.<name>.header` / `.desc`) and the image library's `reception/catalog_teaser_<name>.png`. The page stays in the catalogue; the widget only promotes it. A page needs a name to be counted down to, and its expiry goes with it when it is deleted. Saved at once. |
| **All variables** | Every `landing.view.*` variable as JSON, for what the other tabs have no form for. |

- **Times** in schedules are UTC, as the server reads them (`ReceptionSchedule`): from each time on,
  its code shows, until a later one starts. The server answers the client's `GetCurrentTimingCode`
  and `GetSecondsUntil` from them; nothing else is kept.
- **What the client is sent** (`HotelViewInUse`): the view's own variables (slots, background
  layers, look, what the fixed widgets read), and of the promos and background sets only those a
  schedule has left to show: the current one, and those still to start. A schedule is the `.conf`
  of a slot 1-5 holding `widgetcontainer`, `landing.view.bgtiming`, and slot 6's `.conf`, which the
  hall of fame reads. When a schedule moves on, the file is built again within `FileCheckSeconds`
  without the promo that is over. Nothing is deleted: the page keeps every promo until staff remove
  it.
- **Pull from Habbo** (`GET /api/admin/gamedata/hotel-view/habbo`) reads Habbo's variables as they
  are now and shows what would change. It takes the **current view** by the same rule, about 80
  variables, each schedule without its entries that are over; a schedule of the hotel's that differs
  from Habbo's only in those is no change. **Everything** (`?everything=true`) takes every promo
  Habbo's variables keep, about 2600 variables, nearly all of them long over: a save of
  about 400 KB, which a proxy in front of the panel must let through (`client_max_body_size` in
  `turbo-admin/scripts/ploi/nginx.conf`), where the current view's is about 10 KB.
  Habbo writes some pictures as full addresses of its own library (its background layers
  `https://images.habbo.com/c_images/reception/...`, the bonus rare's `//images.habbo.com/...`);
  the pull writes each as the client's library's, `${image.library.url}reception/...`, so it loads
  from wherever the hotel's library is. The pictures it shows from `${image.library.url}` that the
  hotel's own image library has no file of are offered too, whether `image.library.url` is the
  hotel's yet or still Habbo's, and are copied as an asset job
  (`POST /api/admin/gamedata/hotel-view/habbo/pictures`, `{ names }`, their paths under the library;
  409 while another runs).
- **Pictures** are addresses, shown beside the field as the client would load them;
  `${image.library.url}` is the client's image library. The hotel hosts the ones its reception
  shows, as it does the catalog's: every asset sync takes those its library lacks from Habbo
  (*Image library pictures*, [asset bundles](asset-bundles.md#syncing-from-habbo)) and a publish
  sends them to `c_images/`, then points `image.library.url` at that folder on the publish target
  ([Where players load them from](asset-bundles.md#where-players-load-them-from)). Until a publish
  has, players load Habbo's.
- **Habbo's snow** is moving objects of no background set's, `landing.view.bgobject.<1-15>`
  (`xmas2012/snowflake_size_1;randomwalk;...`), which a pull of the current view takes. The client
  draws those only while `landing.view.bgtiming` shows no code: a background set that is showing
  draws its own (`landing.view.<code>.bgobject.<n>`) instead, so a schedule of the hotel's that Habbo
  has none of (listed as the hotel's alone, and kept unless removed) hides the snow.
- **Saving.** Changes stay in the panel until **Save**, then go together as one change set
  (`IHotelViewService`, `PUT /api/admin/gamedata/hotel-view`), variables and texts alike, and roll back
  as one from the history. Only `landing.view.*` variables can be saved there. Players see the
  change when they next load the client.
- **Widgets the server answers** besides the tabs above:
  - The **daily quest** (`dailyquest` widget and promo element) offers the quests' current quests
    (each campaign's first one not done), easy or hard, and the one being done while there is one.
  - The **concurrent users** element counts the players connected to the host against
    `Turbo:Catalog:Reception:ConcurrentUsersGoal` (0, the default, turns it off). Once the goal is
    reached, each player may take `ConcurrentUsersRewardBadge` once, until the host restarts.
  - The **room hopper** (`roomhoppernetwork`) sends a player to a random room of its network
    (`landing.view.roomhopper.network.id`), from the rooms listed under
    `Turbo:Navigator:RoomNetworks:<id>`.
  - The talent promo and the room competition elements have no server behind them yet: the
    talent track and room competitions are not built.

## Setting it up in production (Ploi)

The address is yours to choose. The steps below serve the files under `/gamedata/` on a site that
already has a domain and a certificate, such as the public site (`https://example.com/gamedata/...`), so
no new Ploi site is needed: that site's nginx sends `/gamedata/` to the hotel's web host on loopback.
[An address of their own](#an-address-of-their-own) says what changes for
`https://gamedata.example.com`.

1. **On the Turbo site,** add to the **Environment** tab, then deploy:

   ```
   TURBO_GAMEDATA_ENABLED=true
   TURBO_GAMEDATA_PUBLIC_URL=https://example.com/gamedata
   ```

   `TURBO_GAMEDATA_PUBLIC_URL` is the whole address of the files; Turbo adds nothing to it but their
   names. They are served by the hotel's web host, on `http://127.0.0.1:8090` (`TURBO_WEBAPI_URL`). The log says
   `Web host listening on ..., serving the gamedata files` when it starts.
2. **On the site that serves them,** add the `location /gamedata/` block from
   `scripts/ploi/nginx-gamedata.conf` to its NGINX configuration (Site > Manage > Edit NGINX
   configuration), beside its other `location` blocks. On the public site, put it next to
   its `location` for `/api/`. Its `location /` stays: the longer prefix takes `/gamedata/`. Check with
   `sudo nginx -t`, then save.
3. **Check it** from anywhere:

   ```bash
   curl -sI https://example.com/gamedata/furnidata_json/0   # 307 to <sha1>, beside it
   curl -s https://example.com/gamedata/hashes              # urls under https://example.com/gamedata
   ```

4. **Take in Habbo's files first.** Under **Gamedata** in the panel, check Habbo and take in the
   furniture, texts, products and figures. Each file is built only from what the hotel has. Until
   the figure data is taken in, for example, its file has no clothing.
5. **Take in the client's config.** Under **Texts & variables → Variables**, **Import** the
   client's current `nitro-config.json`. Its gamedata addresses are skipped: they follow the
   hotel's files.
6. **Point the client at the variables** in its page (`index.html`), in place of its
   `nitro-config.json`:

   ```js
   window.NitroConfig = {
       'nitro.config.url': 'https://example.com/gamedata/external_variables/0',
   };
   ```

   `nitro.config.url` may also be a list, merged in order, to lay a small file of the deployment's
   own after the hotel's. The client loads the variables, and the files they name, from its own
   subdomain. The host allows that for any site, so the client's host needs no change.

### An Address of Their Own

For `https://gamedata.example.com`, set `TURBO_GAMEDATA_PUBLIC_URL=https://gamedata.example.com`, give
that domain a site with a certificate, and pass all of it on to `/gamedata/` on the web host. In
`scripts/ploi/nginx-gamedata.conf` that is these two lines, the rest as it is:

```nginx
location / {
    proxy_pass http://127.0.0.1:8090/gamedata/;
```

The last `/` matters: with it nginx puts `/gamedata/` where the `/` it matched was. The addresses in the
steps above are then `https://gamedata.example.com/furnidata_json/0`, and so on.

### Behind Cloudflare

The files go through the site's Cloudflare settings like the rest of it.
A build's address never changes and is sent `immutable`, so Cloudflare may cache it for good; a
cache rule on `/gamedata/*/` addresses is optional. Don't let Cloudflare cache `/0` or
`/gamedata/hashes` longer than their own `max-age` (`CurrentMaxAgeSeconds`), or clients keep
loading the old build after a change.

## Settings (`Turbo:Gamedata`)

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `false` | Whether the gamedata files are served, under `/gamedata` on the hotel's web host (`Turbo:WebApi:Url`, default `http://127.0.0.1:8090`; keep it on loopback, behind a reverse proxy). The files are built and Habbo is checked either way. |
| `PublicUrl` | empty | Where clients find the files, whole: `https://example.com/gamedata` or `https://gamedata.example.com`. Every address the client is given starts with it, those `hashes` lists and those written into the external variables. Empty takes the address a request came to, and writes none into the variables. |
| `HabboDomain` | `com` | The Habbo hotel updates come from. |
| `ReleaseCheckMinutes` | `30` | How often Habbo is checked. `0` checks only when staff ask. |
| `KeepHabboVersions` | `2` | Versions of each of Habbo's files (furniture data, texts, product data, figure data, variables) kept, newest first; at least one. |
| `FillNewHotel` | `false` | Whether a hotel that never took in Habbo's furniture, texts, product data or figure data [takes in the first it finds by itself](first-hotel.md#taking-habbos-data-in). |
| `HabboTimeoutSeconds` | `120` | How long a request to Habbo may take. |
| `ClientEnvironment` | `auto` | Which environment's HTML client the client libraries are built from: `production`, `sandbox`, or `auto` (the first with a release). Live: the next build reads it. See `docs/asset-bundles.md`. |
| `ClientKeepReleases` | `5` | Releases of Habbo's HTML client kept, besides any an environment is on. |
| `ClientBuildAfterDownload` | `true` | A release of Habbo's HTML client the hotel follows is built from as soon as it is downloaded, once no other asset job runs. Off, it is built at the next asset sync, or with Build now. |
| `ClientChatStyles` | `follow` | What a release with a new chat library does to the chat styles: `follow` takes its styles and updates those not changed here since, `replace` replaces changes made here too, `off` takes nothing. |
| `ClientDownloadMinutes` | `30` | How long downloading a release may take. |
| `FurnitureFileUrl` | `https://images.habbo.{domain}/dcr/hof_furni/{revision}/{name}.swf` | Where a furniture's asset file is, read when an update is taken in. |
| `FurnitureFileConcurrency` | `8` | Furniture files downloaded at once. |
| `KeepBuilds` | `10` | Builds of each file kept besides the current one. |
| `FileCheckSeconds` | `5` | How often a silo asks the database whether a file's rows changed: how soon an edit made on another silo reaches its files. |
| `PreviewItemLimit` | `500` | Items an import review lists. Its counts cover every item. |
| `TextPageSize` | `50` | Texts per page of a search. |
| `FurniturePageSize` | `60` | Furniture definitions per page of the panel's list. |
| `HistoryPageSize` | `25` | Change sets per page of the history. |
| `HistoryDetailDays` | `30` | How long a change set keeps the rows it changed, in days. Older sets stay in the history but can't be opened or rolled back. `0` keeps them for good. Live: the next daily cleanup reads it. |
| `TextCacheSeconds` | `300` | How long a text the server read is kept before it is read again. |
| `TextCacheSize` | `5000` | Texts kept at most; past it, what was kept is forgotten. |
| `TextKeyDepth` | `8` | Steps a text that is only another's key is followed. |
| `FigureCacheSeconds` | `300` | How often the figure data figures are checked against is compared with the database, and read again when it changed: how soon another server's edit reaches this one. An edit made here applies at once. |
| `CurrentMaxAgeSeconds` | `60` | How long `/0` may be cached. |

## Permissions

| Node | Gives |
| --- | --- |
| `admin.gamedata.view` | The **Gamedata** page: releases, reviews, definitions, variables, files and history; and the **Hotel view** page. |
| `gamedata.manage` | Checking Habbo, taking in updates, editing definitions, variables and the hotel view, importing a client config, rebuilding and rolling back; giving and taking players' clothing. |
| `figure.any` | Wearing any clothing and colour, whatever the figure data says of club, sale or selection. |

## Known limits

- `stack_height` keeps four decimals, as Habbo's heights have (`1.1125`, `0.0001`), so the file
  carries them as Habbo wrote them, and so does the definition snapshot rooms stack by (never
  below its minimum height). A placed item's `z` is rounded to two decimals in the room
  (`RoomObject.SetPositionZ`), and its column keeps three.
- An item Habbo gives no `name` is written with its classname.
- A player's club running out takes their club clothing off at their next login or look change, not
  the moment it runs out.
- An uploaded clothing library that draws a part another library already draws does not replace
  that part: it gets a number of its own. To redraw one of Habbo's parts, upload the library under
  Habbo's library name.
- One of Habbo's effects that has another number here (see
  [Effect and pet numbers](#effect-and-pet-numbers)) keeps Habbo's number in three places:
  - its inventory icon, `fx_icon_<n>` in `habbo-inventory-com`, so the effect is listed with no
    picture until the hotel adds one under its own number (`asset.overlays`);
  - its texts and product, when an asset sync gave it the number, until Habbo's texts and
    product data are taken in again: a sync makes no gamedata change set, so the texts move
    with the next import's;
  - the six effects the client draws with a whole-figure cache by number (33 to 36, 38 and 39).
- A furni of Habbo's that names an effect in its `customparams` is read in the hotel's numbers
  only when the stock table knows its classname as such a furni. One that staff gave an effect
  logic by hand keeps Habbo's number there.
- A pet type of Habbo's that has another place here keeps Habbo's number in Habbo's texts
  (`pet.type.<n>`, `pet.breed.<n>.<breed>`), products (`a0 pet<n>`) and in the pet behaviour the
  server keys by type.
- The effects the server will give are read per silo. A library uploaded on one silo is known on
  another after `:refresh effects` there, or its next start.
- A part Habbo's figure map lists under an id that is no number (`s03` and `s04` in
  `hh_people_pool`) is no row and is left out of the figure map: a piece names its parts by
  number, so no piece can name one.
- Each silo checks Habbo and builds the file on its own. Definitions changed on one silo reach
  another's file within `FileCheckSeconds`, and a setting a variable follows within
  `Turbo:Settings:CheckSeconds`; **Rebuild** in the panel forces one on the silo it reaches.
