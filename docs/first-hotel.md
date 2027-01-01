# The First Hotel

- [Introduction](#introduction)
- [What a New Hotel Has and Lacks](#what-a-new-hotel-has-and-lacks)
- [Getting In](#getting-in)
- [Installing a Pack](#installing-a-pack)
- [Taking Habbo's Data In](#taking-habbos-data-in)
- [Room Models](#room-models)
- [The Navigator](#the-navigator)
- [The Catalog](#the-catalog)
- [Currencies and Credits](#currencies-and-credits)
- [Achievements](#achievements)
- [Furniture That Does Something](#furniture-that-does-something)
- [The Recycler](#the-recycler)
- [Checking the Result](#checking-the-result)
- [Scripting It](#scripting-it)

## Introduction

[Installation](installation.md) leaves you with a server that starts, migrates its own database
and takes a client's connection. It does not leave you with a hotel: Turbo ships no database
dump, by design. [`setup`](installation.md#3-set-up-the-hotel) makes the tables, fills in what a hotel starts
with and hands you the link you make your account on, and the content comes from three places you drive
yourself: Habbo's own files, which the server downloads and you take in from the admin panel; the
[packs](packs.md) you install; and the panel's editors and importers. Until you do, the shop is empty and there is no furniture, clothing or text of Habbo's.

This page is the sequence from an empty database to a hotel you can play in, as installed from
nothing on 2026-10-29 and checked against `main` since. Each step says what is missing, what
fills it and how to tell it worked. Most of the time goes to downloads from Habbo.

> [!NOTE]
> Everything here is done once per hotel. Every step is idempotent: run it again and it changes
> nothing.

## What a New Hotel Has and Lacks

`setup`, run before the first start ([Set up the hotel](installation.md#3-set-up-the-hotel)), gives the
hotel its permission groups, currencies, room models, navigator, pet breeds, group badge parts, call for
help topics and an empty catalog's root, and Habbo's quests, reward tracks and daily tasks if you want them.
Its link makes the owner: you. On a server the [install script](linux-server.md) set up, all of this is done, and the
first two of these come by themselves.
What is left:

| Table | Fills | Without it |
| --- | --- | --- |
| `furniture_definitions`, `gamedata_texts`, `gamedata_products`, `figure_sets` and `figure_colors` | [Taking Habbo's data in](#taking-habbos-data-in) | One furni, no clothing, no texts of its own |
| `player_chat_styles` | The server itself, once it has downloaded Habbo's client ([Asset bundles](asset-bundles.md)) | Everyone talks in the normal bubble |
| `catalog_pages`, `catalog_offers` | [The catalog](#the-catalog) | An empty shop: a root page, with no furniture or club membership to buy |
| `achievement_definitions` | [The `habbo-achievements` pack](#achievements) | An empty achievements window, and nothing earned |
| The `crackable`, `vending` and `crafting` sections of `furniture_definitions.extra_data` | [The `habbo-furniture` pack](#furniture-that-does-something) | Fridges that hand nothing out, boxes with nothing in them, crafting tables without recipes |
| `recycler_levels`, `recycler_prizes` | [The `habbo-recycler` pack](#the-recycler) | A recycler that says it is closed |

## Getting In

`setup` printed the owner's link. Lost it? [Get another](installation.md#another-owner-or-a-lost-link).

1. Turn the admin API on (`Turbo:Admin:Enabled`) and start the panel
   ([Setting it up locally](admin-panel.md#setting-it-up-locally)), then start the server.
2. Open the link (`.../setup#token=...`). Choose the name you play under, link your Discord account for signing
   in on the [public site](public-site.md) if you like, and create your passkey. It works once, for a day.
3. The page then has a button into the panel, and one into the hotel when `Turbo:Admin:ClientLoginUrl` has the
   client's address. That one opens the client with a login ticket in its address (`?sso=<ticket>`,
   [Connecting a client](installation.md#connecting-a-client)).

More tickets come from the [admin panel](admin-panel.md#login-tickets)'s Login ticket card, on a
player's page, and the [public site](public-site.md)'s Play button, which needs a Discord application.

> [!NOTE]
> A ticket the server did not issue also works when written to `security_tickets` as it is, with
> `is_locked = 1` so a login does not use it up ([Login tickets](admin-panel.md#login-tickets)).
> Never on a hotel other people reach.

## Installing a Pack

What Habbo's files don't say, a [content pack](packs.md) brings: a plugin with no code, only data for
the hotel's own tables. Turbo's are in the `nitrodevco/turbo-packs` repository, one folder each, and the
sections below say which to install for what.

1. Let the server take packages: `Turbo:Plugin:UploadEnabled` is `true`
   ([Plugins](admin-panel.md#plugins)).
2. On the panel's **Plugins** page, **Install** the pack's folder as a zip, or **Link from
   GitHub** the repository with the folder's name.
3. Install shows the plan before anything is written: every item and what would become of it. On a
   hotel that has some of this already, an equal row is adopted, and one that differs is kept as the
   hotel's. A link installs straight away, and its job says what became of each section.
4. Confirm the install. The plugin's **Content** tab then lists what the hotel holds of it.

```bash
B=http://127.0.0.1:8090/api/admin/plugins; A="Authorization: Bearer $TOKEN"
curl -s -H "$A" -F file=@habbo-recycler.zip $B/install/plan     # what it would do, nothing installed
curl -s -H "$A" -F file=@habbo-recycler.zip $B/install          # content.summary says what was added
```

It needs `admin.plugins.manage`, and the nodes for what it brings
([Who may install what](packs.md#who-may-install-what)). The rows are the hotel's from then on: change
them on the pages the sections below name, and installing the pack again leaves your changes alone.

## Taking Habbo's Data In

On every start, and every `Turbo:Gamedata:ReleaseCheckMinutes`, the server reads Habbo's public
gamedata (`www.habbo.<HabboDomain>/gamedata/`) and keeps what it finds: the furniture data, the
texts, the product data, the figure data and the external variables. It applies none of it until
you do ([Gamedata](gamedata.md#how-it-works)), unless `Turbo:Gamedata:FillNewHotel` is on. The asset
sync, which downloads each furni's file and converts it to a bundle the client draws
([Asset bundles](asset-bundles.md#syncing-from-habbo)), starts on its own after the first check.

With `FillNewHotel` on, which the [install script](linux-server.md#habbos-data) proposes, a new hotel does the rest of
this section by itself: it takes in the first texts, product data, figure data and furniture it finds, and once the
first sync has all the artwork, publishes it to each asset host. Each only happens while the hotel has none of it, so
later updates wait for you, and it goes on after a restart. An import that failed is tried again after
`ReleaseCheckMinutes`. Go on with [the catalog](#the-catalog) when the furniture is in.

Without it, in the panel, under **Gamedata**, take in the furniture release, then the texts, the products
and the figures, one after another: the server runs one import at a time and answers
"Something of Habbo's is being taken in; wait for it to finish" to a second. The furniture import
reads every furni's file for its states, about 14,000 files on the first run, and takes ten to
twenty minutes; the others take seconds. The same from the API, with a panel session's token
([Calling the admin API](admin-panel.md#calling-the-admin-api)):

```bash
B=http://127.0.0.1:8090/api/admin/gamedata; A="Authorization: Bearer $TOKEN"
curl -s -H "$A" $B                            # latestRelease.id, latestTexts.id, ... and importedAt
curl -s -X POST -H "$A" $B/habbo/import/1     # the furniture; then poll $B/habbo/import/job
curl -s -X POST -H "$A" $B/texts/import/1
curl -s -X POST -H "$A" $B/products/import/1
curl -s -X POST -H "$A" $B/figures/import/1
```

A definition the import makes gets the logic its classname, its file's client logic or its
furnidata category names, and the behaviour Sulake's data gives its class, hand items of the
vending machines included ([Gamedata](gamedata.md#how-it-works)). What it cannot know is under
[Furniture that does something](#furniture-that-does-something).

## Room Models

A room is created on a model: the floor plan the client offers in its room creation window,
`model_a` to `model_z` and `model_0` to `model_9`, which it names by letter
(`CreateFlatMessageComposer`'s `model_<name>`). The server looks the name up in `room_models`
([NavigatorProvider.GetRoomModelIdByNameAsync](../Turbo.Navigator/NavigatorProvider.cs)), and
`scripts/sql/fresh-start/room-models.sql` fills it with Habbo's 36. Without them every room creation is
refused (`Rejected room creation by player 1: unknown model model_a`), and so is the built-in starter
room ([New user flow](onboarding.md#starter-rooms)), which takes `model_h`.

A model is a name, a heightmap, the door and two flags:

| Column | Holds |
| --- | --- |
| `name` | What the client asks for: `model_a` |
| `model` | The heightmap, one text row per tile row. `x` is no tile; `0` to `9` and `a` to `z` are a tile at that height (`a` is 10). Rows may differ in length: a short row is `x` to the right. |
| `door_x`, `door_y`, `door_rotation` | The door tile and the way in (`0` north, `2` east, `4` south, `6` west) |
| `enabled` | Offered to room creation |
| `custom` | A plan the floor plan editor saved for one room; never offered |

A small plan, the top left corner of the classic `model_a`:

```
xxxxxxxxxxxx
xxxx00000000
xxxx00000000
xxxx00000000
xxxx00000000
xxx000000000
xxxx00000000
```

with the door at `3, 5` facing east. To add plans of your own, the panel's
**Rooms** page has them on its **Room models** tab ([Content](admin-panel.md#content)): add them
one by one, or **Import** a JSON file of them (`POST /api/admin/content/room-models/import`); a
model is checked as a room reads it, one that does not read is refused with why, and a saved one
is in the model cache at once. Rows inserted with SQL are read at the next start
([RoomModelProvider](../Turbo.Rooms/Providers/RoomModelProvider.cs)), where a model that does not
read is left out with an error that names it and the others load.

## The Navigator

The navigator's tabs are rows of `navigator_top_level_contexts`, the room categories rows of
`navigator_flatcats` and the event categories rows of `navigator_eventcats`.
`scripts/sql/fresh-start/navigator.sql` fills them with Habbo's own: the four tabs its client knows
(`official_view`, `hotel_view`, `roomads_view`, `myworld_view`), its 17 room categories, of which players
see 11, and its 11 event categories. Without them the window opens with no tabs at all.

Habbo names most room categories in lower case or capitals (`global games`): the client shows the
text of their `global_category` (`navigator.flatcategory.global.GAMES`, "Habbo Games") instead. The hidden
ones are no longer offered but still name the rooms filed under them. An event category's title goes by
its id (`navigator.searchcode.title.eventcategory__2`), so keep the ids.

Change, hide or add to them in the panel, under **Content > Navigator** ([Content](admin-panel.md#content)),
or from the API:

```bash
B=http://127.0.0.1:8090/api/admin/content/navigator; J="Content-Type: application/json"
curl -s -X POST -H "$A" -H "$J" -d '{"name":"Competitions","visible":true,"orderNum":18}' $B/categories
```

The change reaches the navigator at once. The Public tab lists the rooms staff put in its
categories ([Public rooms](admin-panel.md#content)); a new hotel has none, which is fine.

## The Catalog

The catalog is a tree of pages under one root, and the editor makes every page under another
(`POST /api/admin/catalog/pages` answers "Say which page to put it under" without a parent). The root
itself comes from `scripts/sql/fresh-start/catalog.sql`, in both catalogs. Under **Catalog**, fill it
one of three ways, both planned or checked before anything changes and both one step to undo:

- **Import** takes Habbo's catalogues in from a JSON capture of what its client was sent: the
  pages where Habbo has them, the offers for the furniture you took in, and the front page's
  featured items ([Importing Habbo's catalogue](admin-panel.md#importing-habbos-catalogue)).
  **Plan it** lists what would be made and what is left out and why; **Import** makes it.
- **A pack** brings pages with their offers, the pictures they show and the front page's
  featured items ([Catalog pages](packs.md#catalog-pages)). [Install it](#installing-a-pack): the
  plan lists what each page becomes, and a page that sells furni the hotel lacks waits for them.
- **Backups > Restore from a file** puts back a catalog another hotel with the same furniture
  downloaded as a backup ([Catalog](admin-panel.md#catalog), "Backups").

A new hotel sells no Habbo Club membership. When neither way brought any, add them by hand
([Catalog](admin-panel.md#catalog), "Habbo Club memberships").

Then **Publish**: nothing goes live before it (`POST /api/admin/catalog/publish`). Furniture no
page sells afterwards is under **Audit > Not sold**, to be put on pages by hand.

## Currencies and Credits

Every wallet credit, every catalog price and `:give` name a row of `currency_types`.
`scripts/sql/fresh-start/currencies.sql` gives a hotel with none the three the client draws in the purse: `credits`
(type Credits), `duckets` (activity points, type 0) and `diamonds` (activity points, type 5). Under **Content > Currencies** staff rename, disable or add others;
the change reaches the wallets at once. Then give yourself something to spend, in the hotel:

```
:give YourName credits 10000
```

or on your player's page in the panel ([Players](admin-panel.md#players)). The purse updates at
once. A hotel with no row of a kind is told nothing: the purse shows zero and a price in that
currency cannot be charged.

## Achievements

A new hotel has no achievements. Habbo's are the `habbo-achievements` pack:
[install it](#installing-a-pack) from the folder `habbo-achievements` of `nitrodevco/turbo-packs`,
after Habbo's texts are in (they hold the badge names). Put the badge images where the client loads them from, and set
`Turbo:Achievements:BadgeAssetUrl` to that address or `BadgeAssetDirectory` to the folder.

The plan lists an achievement that still lacks something as waiting, with what it lacks: a badge
image, a badge text, the currency. Give the hotel those and choose **Install its content again**
on the plugin's Content tab. 113 of the 168 arrive disabled, because nothing in the hotel records
what they count yet ([Achievements](achievements.md#the-habbo-pack)).

## Furniture That Does Something

A definition's `logic` column says what a furni does when it is used, stepped on or placed.
The import sets it from four things it can read: a logic registered under the classname (the
wired boxes, the HC, group and costume gates, the totem and the hoppers), the stock table
(`StockFurnitureLogics`: the pet products, the wired chests, the effect, game and configuration
furni), the client logic the
furni's file names (`furniture_dice` is `dice`), and the furnidata's category (`vending_machine`,
`gate`, `teleport`, `roller`, which the file calls `furniture_multistate` like any other).

What a fridge hands out, what a present box holds and what a crafting table makes is in none of
Habbo's files. It is the `habbo-furniture` pack: [install it](#installing-a-pack),
from the folder `habbo-furniture` of `nitrodevco/turbo-packs`, before or after Habbo's furniture
is in. Installed before, each furni arrives with what the pack says it does; installed after,
the install gives it to the furni the hotel has. Without the pack a fridge is a vending machine
with nothing in it ([Gamedata](gamedata.md#what-a-pack-says-a-furni-does)).

Two groups it cannot place, because nothing in Habbo's data says what they are:

- **Gates in the `other` category** (`classic1_gate`, `xmas_c17_gate`, 32 on 2026-10-29): by
  name and their two states, on the furniture list, choose the rows and set `gate`.
- **Hand-item providers in the `food` category** (75 trays and plates): `vending_machine` with
  their items, on the Behaviour editor.

A hotel that imported before the import read the category or the behaviours (before 2026-10-29)
has its fridges and gates on `default_floor`. In the furniture list, filter by **Wrong logic**,
**Select all** and **Set logic** to each its matching logic (or call
`POST /api/admin/gamedata/furniture/logic` with `{}`); **Repair vending**, on the same selection,
gives the machines the `habbo-furniture` pack lists their items ([Gamedata](gamedata.md)). Rooms load the
new logic as they load again.

## The Recycler

The recycler gives a player a furni for the eight they put in, drawn from a prize table of
levels and their furni. A new hotel has no table, so the client is told the recycler is closed.
The `habbo-recycler` pack is one to start from: five levels of Habbo's Eco furni. [Install
it](#installing-a-pack) from the folder `habbo-recycler` of `nitrodevco/turbo-packs`,
before or after Habbo's furniture is in: a prize is given once the hotel has a furni of its
classname. Or enter your own levels on the **Recycler** tab of the Catalog page
([Admin panel](admin-panel.md#recycler)).

## Checking the Result

- The server log at start: `Loaded room models: TotalModels=36, LeftOut=0`,
  `Loaded currency type mapping: Count=3`, `Loaded catalog snapshot: Type=Normal, TotalPages=...`,
  `Loaded navigator snapshot: TotalTopLevelContexts=4, FlatCategories=17, EventCategories=11`.
- In the client: the navigator has four tabs, **Create room** makes a room on `model_a`, the
  shop opens on its front page, a fridge bought and placed hands a drink out, and
  `:give` fills the purse.
- The panel's **Gamedata** overview counts the definitions without a bundle, the ones not sold
  and the logic mismatches: the first should be near zero once the asset sync is done, and the
  second falls as the catalog is filled.

## Scripting It

Everything above is SQL and calls to the admin API, so a hotel of your own can hold it in one
script and run it after `bootstrap`: run `setup`, take Habbo's files in, install the packs, import a
capture and publish, give the credits. The panel's session token is the
one its sign-in stores (`turbo-admin-session` in the browser's local storage), or, on a machine of
your own, a row of `admin_sessions` holding the SHA-256 of a token you made up, upper-case hex,
read when the auth grain activates.
