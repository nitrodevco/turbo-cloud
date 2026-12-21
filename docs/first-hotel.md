# The First Hotel

- [Introduction](#introduction)
- [What a New Hotel Has and Lacks](#what-a-new-hotel-has-and-lacks)
- [Getting In](#getting-in)
- [The Starter Pack](#the-starter-pack)
- [Taking Habbo's Data In](#taking-habbos-data-in)
- [Room Models](#room-models)
- [The Navigator](#the-navigator)
- [The Catalog](#the-catalog)
- [Currencies and Credits](#currencies-and-credits)
- [Achievements](#achievements)
- [Furniture That Does Something](#furniture-that-does-something)
- [The Recycler](#the-recycler)
- [Reward Tracks](#reward-tracks)
- [Checking the Result](#checking-the-result)
- [Scripting It](#scripting-it)

## Introduction

[Installation](installation.md) leaves you with a server that starts, migrates its own database
and takes a client's connection. It does not leave you with a hotel: Turbo ships no database
dump, by design. The schema and the rules come from the migrations, and the content comes from
three places you drive yourself: the starter pack, which you install from the admin panel;
Habbo's own files, which the server downloads and you take in from the panel; and the panel's
editors and importers. Until you do, the hotel view opens on an empty catalog, a navigator with
no tabs, a purse at zero and a "Create room" that refuses every layout.

This page is the sequence from an empty database to a hotel you can play in, as installed from
nothing on 2026-10-29 and checked against `main` since. Each step says what is missing, what
fills it and how to tell it worked. Most of the time goes to downloads from Habbo.

> [!NOTE]
> Everything here is done once per hotel. Every step is idempotent: run it again and it changes
> nothing.

## What a New Hotel Has and Lacks

After the first start the migrations have seeded what the code needs to run: permission groups,
chat styles, pet breeds, guild badge parts and colours, the CFH topics, the quest campaigns and
the Habbo Club memberships (on a hidden catalog page). They have not seeded anything a player
sees:

| Table | Fills | Without it |
| --- | --- | --- |
| `furniture_definitions`, `gamedata_texts`, `gamedata_products`, `figure_sets` and `figure_colors` | [Taking Habbo's data in](#taking-habbos-data-in) | One furni, no clothing, no texts of its own |
| `room_models` | [The starter pack](#the-starter-pack) | Every room creation refused: `Rejected room creation by player 1: unknown model model_a` |
| `navigator_top_level_contexts`, `navigator_flatcats`, `navigator_eventcats` | [The starter pack](#the-starter-pack) | A navigator with no tabs and no categories |
| `currency_types` | [The starter pack](#the-starter-pack) | A purse at zero, prices that cannot be charged, `:give` that knows no currency |
| `catalog_pages`, `catalog_offers` | [The starter pack](#the-starter-pack) for the root, [the catalog](#the-catalog) for the rest | An empty shop, and nothing for a page to hang under |
| `achievement_definitions` | [The `habbo-achievements` pack](#achievements) | An empty achievements window, and nothing earned |
| The `crackable`, `vending` and `crafting` sections of `furniture_definitions.extra_data` | [The `habbo-furniture` pack](#furniture-that-does-something) | Fridges that hand nothing out, boxes with nothing in them, crafting tables without recipes |
| `recycler_levels`, `recycler_prizes` | [The `habbo-recycler` pack](#the-recycler) | A recycler that says it is closed |
| `reward_tracks` and the tables of their tasks, levels and prizes | [The `habbo-reward-tracks` pack](#reward-tracks) | No reward track sent to anyone |
| `players`, `security_tickets` | [Getting in](#getting-in) | No one to log in as |

## Getting In

The client logs in with a login ticket in its address (`?sso=<ticket>`,
[Connecting a client](installation.md#connecting-a-client)). The hotel issues tickets in two
places, the [public site](public-site.md)'s Play button and the
[admin panel](admin-panel.md#login-tickets)'s Login ticket card, and both need something first:
the site a Discord application, the panel a passkey. On a development hotel the shortest path
is the panel:

1. Name yourself the owner in `appsettings.Development.json`
   (`Turbo:Owner:Name`, [Becoming the owner](installation.md#becoming-the-owner)) and turn the
   admin API on (`Turbo:Admin:Enabled`, [Setting it up locally](admin-panel.md#setting-it-up-locally)).
2. Start the server. Nothing happens yet: the owner has no player.
3. Make the player. The panel cannot, since nobody can sign in to it, so insert the row:
   `INSERT INTO players (name, name_key, motto) VALUES ('YourName', 'yourname', '')`, the name
   key being the name in lower case (`PlayerNames.Key`). Restart: the log says
   `YourName (player 1) is now the hotel's owner` and prints the panel's setup link.
4. Open the setup link, create your passkey, and on your player's page issue a reusable login
   ticket. Open the client with it.

> [!NOTE]
> A ticket the server did not issue also works when written to `security_tickets` as it is, with
> `is_locked = 1` so a login does not use it up ([Login tickets](admin-panel.md#login-tickets)).
> It saves the panel round trip on a machine of your own. Never on a hotel other people reach.

## The Starter Pack

The `starter` pack is a plugin with no code, only data for the hotel's own tables
([Content packs](packs.md#the-starter-pack)): the 36 room layouts the client's room creation
window names, the navigator's four tabs, Habbo's room and event categories, the three currencies
the client draws in the purse, and the catalog's root. Installing it is the one step that turns
"Create room refuses every layout" into a hotel you can walk around.

1. Let the server take packages: `Turbo:Plugin:UploadEnabled` is `true`
   ([Plugins](admin-panel.md#plugins)).
2. On the panel's **Plugins** page, **Install** the pack's folder as a zip, or **Link from
   GitHub** `nitrodevco/turbo-packs` with the folder `starter`.
3. Install shows the plan before anything is written: every item and what would become of it. On
   an empty hotel every item is added. On a hotel that has some of this already, an equal row is
   adopted, and one that differs is kept as the hotel's. A link installs straight away, and its
   job says what became of each section.
4. Confirm the install. The plugin's **Content** tab then lists what the hotel holds of it.

```bash
B=http://127.0.0.1:8090/api/admin/plugins; A="Authorization: Bearer $TOKEN"
curl -s -H "$A" -F file=@starter.zip $B/install/plan     # what it would do, nothing installed
curl -s -H "$A" -F file=@starter.zip $B/install          # content.summary: "65 added"
```

It needs `admin.plugins.manage`, and `content.manage` and `catalog.manage` for what it brings.
The rows are the hotel's from then on: change them on the pages the sections below name, and
installing the pack again leaves your changes alone.

## Taking Habbo's Data In

On every start, and every `Turbo:Gamedata:ReleaseCheckMinutes`, the server reads Habbo's public
gamedata (`www.habbo.<HabboDomain>/gamedata/`) and keeps what it finds: the furniture data, the
texts, the product data, the figure data and the external variables. It applies none of it until
you do ([Gamedata](gamedata.md#how-it-works)). The asset sync, which downloads each furni's file
and converts it to a bundle the client draws ([Asset bundles](asset-bundles.md#syncing-from-habbo)),
starts on its own after the first check.

In the panel, under **Gamedata**, take in the furniture release, then the texts, the products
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

A furni's number, to the client, is the id its definition got here, so nothing made before the
import knows the furni by number. A pack names a furni by its classname for that reason.

## Room Models

A room is created on a model: the floor plan the client offers in its room creation window,
`model_a` to `model_z` and `model_0` to `model_9`, which it names by letter
(`CreateFlatMessageComposer`'s `model_<name>`). The server looks the name up in `room_models`
([NavigatorProvider.GetRoomModelIdByNameAsync](../Turbo.Navigator/NavigatorProvider.cs)). Habbo's
gamedata has no room models; the starter pack brings these 36. The built-in starter room
([New user flow](onboarding.md#starter-rooms)) needs `model_h` among them.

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

with the door at `3, 5` facing east. Add or change a model on the Rooms page's **Room models**
tab ([Content](admin-panel.md#content)): a save is checked as a room reads a model and is in the model
cache at once, with no restart. A model that does not read is left out of the load with an error
that names it, and the others load.

## The Navigator

The navigator's tabs are rows of `navigator_top_level_contexts`, the room categories rows of
`navigator_flatcats`, and the event categories rows of `navigator_eventcats`. The starter pack
brings Habbo's: the four tabs the client knows (`official_view`, `hotel_view`, `roomads_view`,
`myworld_view`), the ten categories a room may be filed under, and the eleven event categories.
Seven of the room categories are titled by a text of the client's
(`navigator.flatcategory.global.GAMES` is "Habbo Games"), and every event category by the text of
its number (`navigator.searchcode.title.eventcategory__5` is "Trading"), so their names in the
table are only what staff see.

Change them, or add your own, under **Content > Navigator** ([Content](admin-panel.md#content)).
From the API:

```bash
B=http://127.0.0.1:8090/api/admin/content/navigator; J="Content-Type: application/json"
curl -s -X POST -H "$A" -H "$J" -d '{"name":"Quizzes","visible":true,"orderNum":11}' $B/categories
```

The change reaches the navigator at once. The Public tab lists the rooms staff put in its
categories ([Public rooms](admin-panel.md#content)); a new hotel has none, which is fine.

## The Catalog

The catalog is a tree of pages under one root, and the editor makes every page under another
(`POST /api/admin/catalog/pages` answers "Say which page to put it under" without a parent). The
root itself comes with the starter pack, which gives it only to a catalog without one. Then,
under **Catalog**, fill it one of two ways, both planned or checked before anything changes and
both one step to undo:

- **A pack** brings pages with their offers, the pictures they show and the front page's
  featured items ([Catalog pages](packs.md#catalog-pages)). Install it on the Plugins page: the
  plan lists what each page becomes, and a page that sells furni the hotel lacks waits for them.
- **Backups > Restore from a file** puts back a catalog another hotel with the same furniture
  downloaded as a backup ([Catalog](admin-panel.md#catalog), "Backups").

Then **Publish**: nothing goes live before it (`POST /api/admin/catalog/publish`). Furniture no
page sells afterwards is under **Audit > Not sold**, to be put on pages by hand.

## Currencies and Credits

Every wallet credit, every catalog price and `:give` name a row of `currency_types`. The starter
pack brings the three the client draws in the purse: `credits` (type Credits), `duckets`
(activity points, type 0) and `diamonds` (activity points, type 5). A seasonal currency is added
under **Content > Currencies**, and the change reaches the wallets at once. Then give yourself
something to spend, in the hotel:

```
:give YourName credits 10000
```

or on your player's page in the panel ([Players](admin-panel.md#players)). The purse updates at
once. A hotel with no row of a kind is told nothing: the purse shows zero and a price in that
currency cannot be charged.

## Achievements

A new hotel has no achievements. Habbo's are the `habbo-achievements` pack: install it as you
installed the starter pack, from the folder `habbo-achievements` of `nitrodevco/turbo-packs`,
after the starter pack (its level rewards are paid in duckets) and after Habbo's texts are in
(they hold the badge names). Put the badge images where the client loads them from, and set
`Turbo:Achievements:BadgeAssetUrl` to that address or `BadgeAssetDirectory` to the folder.

The plan lists an achievement that still lacks something as waiting, with what it lacks: a badge
image, a badge text, the currency. Give the hotel those and choose **Install its content again**
on the plugin's Content tab. 113 of the 168 arrive disabled, because nothing in the hotel records
what they count yet ([Achievements](achievements.md#the-habbo-pack)).

## Furniture That Does Something

A definition's `logic` column says what a furni does when it is used, stepped on or placed.
The import sets it from three things it can read: a logic registered under the classname (the
wired boxes, the HC, group and costume gates, the totem and the hoppers), the client logic the furni's file names (`furniture_dice` is `dice`), and the
furnidata's category (`vending_machine`, `gate`, `teleport`, `roller`, which the file calls
`furniture_multistate` like any other).

What a fridge hands out, what a present box holds and what a crafting table makes is in none of
Habbo's files. It is the `habbo-furniture` pack: install it as you installed the starter pack,
from the folder `habbo-furniture` of `nitrodevco/turbo-packs`, before or after Habbo's furniture
is in. Installed before, each furni arrives with what the pack says it does; installed after,
the install gives it to the furni the hotel has. Without the pack a fridge is a vending machine
with nothing in it ([Gamedata](gamedata.md#what-a-pack-says-a-furni-does)).

Three groups it cannot place, because nothing in Habbo's data says what they are:

- **Gates in the `other` category** (`classic1_gate`, `xmas_c17_gate`, 32 on 2026-10-29): by
  name and their two states, on the furniture list, choose the rows and set `gate`.
- **Pet food, toys and accessories** (108): the `pet_*` logics, by name.
- **Hand-item providers in the `food` category** (75 trays and plates): `vending_machine` with
  their items, on the Behaviour editor.

A hotel that imported before the import read the category or the behaviours (before 2026-10-29)
has its fridges and gates on `default_floor`: the furniture list's **logic-mismatch** filter
flags them and one call fixes them (`POST /api/admin/gamedata/furniture/logic` with `{}`), and
**Repair vending** gives the machines the `habbo-furniture` pack lists their items
([Gamedata](gamedata.md)). Rooms load the new logic as they load again.

## The Recycler

The recycler gives a player a furni for the eight they put in, drawn from a prize table of
levels and their furni. A new hotel has no table, so the client is told the recycler is closed.
The `habbo-recycler` pack is one to start from: five levels of Habbo's Eco furni. Install it as
you installed the starter pack, from the folder `habbo-recycler` of `nitrodevco/turbo-packs`,
before or after Habbo's furniture is in: a prize is given once the hotel has a furni of its
classname. Or enter your own levels on the **Recycler** tab of the Catalog page
([Admin panel](admin-panel.md#recycler)).

## Reward Tracks

A new hotel has no reward tracks, so players are sent none. Habbo's Introduction and Habboween
2026 tracks are the `habbo-reward-tracks` pack: install it as you installed the starter pack,
from the folder `habbo-reward-tracks` of `nitrodevco/turbo-packs`, before or after Habbo's
furniture is in. Its furni prizes name their furni by classname, so a track is given once the
hotel has every furni it names; until then the plan lists the track as waiting, with the
classnames. Or make your own on the **Reward tracks** page ([Reward tracks](reward-tracks.md)).

## Checking the Result

- The server log at start: `Loaded room models: TotalModels=36, LeftOut=0`,
  `Loaded currency type mapping: Count=3`, `Loaded catalog snapshot: Type=Normal, TotalPages=...`,
  `Loaded navigator snapshot: TotalTopLevelContexts=4, FlatCategories=10, EventCategories=11`.
- The **Plugins** page, on the starter pack: every item given, none refused or waiting.
- In the client: the navigator has four tabs, **Create room** makes a room on `model_a`, the
  shop opens on its front page, a fridge bought and placed hands a drink out, and
  `:give` fills the purse.
- The panel's **Gamedata** overview counts the definitions without a bundle, the ones not sold
  and the logic mismatches: the first should be near zero once the asset sync is done, and the
  second falls as the catalog is filled.

## Scripting It

Everything above is one row of SQL and calls to the admin API, so a hotel of your own can hold
it in one script and run it after `bootstrap`: insert the owner, install the starter pack, take
Habbo's files in, install a catalogue pack and publish, give the credits. The panel's session token is the
one its sign-in stores (`turbo-admin-session` in the browser's local storage), or, on a machine of
your own, a row of `admin_sessions` holding the SHA-256 of a token you made up, upper-case hex,
read when the auth grain activates.
