# Content packs

- [Introduction](#introduction)
- [A pack](#a-pack)
- [The sections](#the-sections)
- [What becomes of each item](#what-becomes-of-each-item)
- [When content is installed](#when-content-is-installed)
- [Who may install what](#who-may-install-what)
- [Uninstalling](#uninstalling)
- [Making a pack from a hotel](#making-a-pack-from-a-hotel)
- [The starter pack](#the-starter-pack)
- [Writing a section](#writing-a-section)
- [Routes](#routes)

## Introduction

A new hotel has no room layouts, no navigator tabs, no currencies and no catalog root: nothing a
player sees ([The First Hotel](first-hotel.md)). A **pack** brings that data. It is a plugin with
a `content/` folder, installed, updated, rolled back and uninstalled from the Plugins page as any
plugin is ([Admin panel](admin-panel.md#plugins)), from an upload or a GitHub link. There is no
second package format and no second place to install from.

Content differs from the rest of a plugin's files in one way: it becomes the hotel's. A plugin's
theme, patches and `gamedata/` are served while the plugin is loaded and gone when it is not
([Themes & Patches Without Code](plugin-data.md)). A plugin's content is written into the hotel's
own tables, through the same editor the panel saves that data with, and stays when the plugin is
turned off. Staff edit it afterwards like any other row.

> [!NOTE]
> Nothing is installed as the server starts or as a plugin loads. Content is installed when staff
> install, update or roll back the plugin, or ask for it again on the plugin's page.

## A pack

```
starter/
  manifest.json              { "Name": "Starter", "Key": "starter", "Version": "1.0.0", "Author": "Turbo" }
  content/
    currencies.json          one file per section: a JSON list of items
    room-models.json
    navigator-tabs.json
    navigator-categories.json
    event-categories.json
    catalog-root.json
```

A pack with nothing but a manifest and `content/` is a data plugin: it runs no code. A plugin with
code, a theme or `gamedata/` may have a `content/` folder too.

Each file is a list of items. Comments and trailing commas are allowed. An item names the hotel's
data the way staff do, never by a database id: a room model by its name, a tab by its search
code, a currency by its type. A field left out takes the default the table below gives. A field
the section does not know is an error for that item, so a misspelt one is reported rather than
ignored; the other items are still read.

```json
// content/room-models.json
[
  { "name": "model_s", "doorX": 0, "doorY": 3, "doorRotation": 2,
    "model": ["xxxxxx", "x00000", "x00000", "000000", "x00000", "x00000", "x00000", "x00000"] }
]
```

## The sections

Sections are installed in this order, so one whose items name another's comes after it.

| File | Its key | Fields (default when left out) |
| --- | --- | --- |
| `currencies.json` | The type, and for activity points their number: `credits`, `activity_points:5` | `name` (what `:give` takes it by), `type` (`credits`, `silver`, `emeralds`, `activity_points`), `activityPointType` (0 is duckets, 5 diamonds), `enabled` (true) |
| `room-models.json` | `name` | `doorX`, `doorY` (0), `doorRotation` (0, north; 2 east), `enabled` (true), `model` (the heightmap, one row a line) |
| `navigator-tabs.json` | `searchCode` | `visible` (true), `order` (0) |
| `navigator-categories.json` | `name` | `visible` (true), `staffOnly` (false), `minRank` (1), `requiredNode`, `order` (0), `automatic` (false), `automaticCategory`, `globalCategory` |
| `event-categories.json` | `number` | `name`, `visible` (true) |
| `achievements.json` | `key` | `category`, `source`, `reducer`, `state` (`Enabled`), `levels` (each a `requirement`, a `badgeCode`, a `score` (10) and `rewards`), and the rest of [what an achievement holds](achievements.md#what-an-item-holds) |
| `furniture-behaviours.json` | `furni`, the classname | one of `crackable`, `vending`, `crafting` (what that furni's logic reads), `usage` (`Controller` for a crackable, `Everybody` for a vending furni), `states` (a crackable's) |
| `recycler-levels.json` | `level`, its number, 1 to 8 | `odds`: one recycle in how many gives a prize of the level |
| `recycler-prizes.json` | The level and the furni: `2:eco_chair1` | `level`, `furni` (the classname) |
| `catalog-root.json` | Always `root`: a catalog has one | `title`, `name`, `icon` (0), `layout` |
| `rooms/<key>.json` | The file's name: a folder, with one file a room | A whole room, as a [room copy](#rooms) |

An event category is the one item with a number. The client never shows an event category's
name: it titles one by the text `navigator.searchcode.title.eventcategory__<number>`, in the
navigator and in the room ad purchase. So the number is what an event category is. A pack's
category takes its number when the hotel has none there, and a pack that adds one of its own
ships the text for its number in `gamedata/external_texts.txt`. A room category with a
`globalCategory` is titled by `navigator.flatcategory.global.<key>`; one without, by its name.

An achievement names no number: the hotel gives a new one its next free ID. It is never changed
in place either. A change is published as the achievement's next revision, through the catalog's
own audited import, and one that names a currency, a source, a badge image or a badge text the
hotel lacks waits for it ([Achievements](achievements.md#adding-your-own-achievements-without-code)).

The catalog's root is the page every tab hangs under. A hotel has one, so a pack's root is given
only to a catalog without one.

### Furniture behaviours

A furniture behaviour says what one furni does that Habbo's furni data does not: what a crackable
holds, which hand items a vending furni gives, a crafting table's recipes. It is stored on the
furni's definition, as the section its logic reads
([Gamedata](gamedata.md#what-a-pack-says-a-furni-does)).

```json
// content/furniture-behaviours.json
[
  { "furni": "fridge", "vending": { "handItems": [3, 4, 5, 6] } },
  { "furni": "bc_gift_14days", "states": 3,
    "crackable": { "rewards": [{ "subscription": "BuildersClub", "subscriptionDays": 14 }] } },
  { "furni": "spa_c20_bath",
    "crafting": { "recipes": [{ "code": "clothing_maskmint", "product": "clothing_maskmint",
      "ingredients": [{ "furni": "spa_c20_bbmint", "amount": 2 }] }] } }
]
```

- **An item is one furni, by its exact classname.** A colour of it (`rare_icecream*3`) is a furni
  of its own and has its own item: one colour's item says nothing about the others.
- **The section says the logic.** `crackable` is the `crackable` logic, `vending` is
  `vending_machine`, `crafting` is `crafting`. A furni on the default logic is moved to it. One
  that runs another logic is refused, naming that logic: staff chose it, or Habbo's files name
  it.
- **The hotel's row is the section on the definition.** A furni that holds one already is
  adopted when it is equal and kept when it differs, as any row. The furni's other extra data is
  never touched.
- **It waits for its furni.** On a hotel that has no furni of that classname the item waits, and
  is given when the furni arrives (below). It does not wait for what it names inside: a reward,
  an ingredient or a product is looked up when the box is cracked or the recipe is mixed, and one
  the hotel lacks is logged then. A crackable keeps its box until the hotel has every furni of
  the prize it drew.
- A furni made while the pack is installed (an import of Habbo's release, the Furniture page)
  takes the behaviour as it is made, so it never runs without it.

`docs/examples/furniture-behaviours` is a pack with one of each.

### The recycler

What the recycler gives for the furni a player puts in is two sections: the levels of its prize
table, each with its odds, and the furni of each level.

```json
// content/recycler-levels.json
[{ "level": 1, "odds": 1 }, { "level": 2, "odds": 5 }, { "level": 3, "odds": 40 }]

// content/recycler-prizes.json
[
  { "level": 1, "furni": "eco_fruits1" },
  { "level": 2, "furni": "eco_chair1" },
  { "level": 3, "furni": "eco_table1" }
]
```

- **A recycle rolls the levels from the rarest down.** One recycle in a level's `odds` gives a
  prize of it; when no level comes up, the prize is of the lowest level, whose own odds are never
  rolled. Every furni of a level is as likely as the next.
- **A level is its number, 1 to 8.** The client draws a star for each of the eight and titles
  one by the text `recycler.prizes.category.<level>`. A hotel has one level of each number, so a
  pack's level 3 is kept as the hotel's when the hotel's has other odds, as any row.
- **A prize waits for nothing.** It is kept under its level's number and the furni's classname,
  and a recycle gives it from the moment the table has that level and the hotel a furni called
  that. So a furniture pack can add its furni to the levels a hotel already has by shipping
  `recycler-prizes.json` alone, and a prize may be installed before its furni. The Recycler page
  marks a prize whose furni the hotel lacks, and lists the prizes of a level the table has no
  odds for apart, with a button that adds the level.
- **No table, no recycler.** With no level that has a furni the hotel can give, the client is
  told the recycler is closed.

Nothing ships in the server: a hotel takes the `habbo-recycler` pack (below) or enters its own
table on the panel's Recycler page, under Catalog.

### Rooms

`content/rooms/` holds whole rooms, one file each. A file is a room copy (`turbo-room-copy`):
the plan, look and settings, every furni with its state and wired, the bots and the pets
([Admin panel](admin-panel.md#importing-and-exporting-rooms) lists what is in one and how each
part is built). **Export** on a room's page makes a pack of that room, and the QX script **Room
Copy** saves the same file of a room on Habbo. A file is up to 32 MB, and its name is the room's
key in the pack.

- **A room is built once.** It is its owner's from then on: a later version of the pack never
  changes it, whatever its file says by then, and installing again builds no second one. A room
  its owner or staff deleted is not built again. Overwrite does nothing to a room. To have a
  second copy of a room, give its file another name.
- **None of the hotel's rooms is ever taken for a pack's.** A room has no key outside its pack,
  so a room is never adopted or kept: it is given, waits, or is refused.
- **Rooms go to the hotel's owner**, the player `Turbo:Owner` names, by name before Discord
  account; in development with nobody named, the first player. The install's plan has a field for
  another player's name. Whoever is named is remembered for the plugin, so a room that waited and
  a room a newer version adds go to the same player; an empty name is the hotel's owner again.
  Rooms already built stay whose they are. With no owner to give them to (they have not signed
  up, or the name is no player's), the rooms are refused, with why, and built by the next install
  that names one.
- **The owner's limits apply.** The room limit and the name rules are the ones they would meet
  making the room themselves, and a room over the limit is refused. A plan checks each room
  against the rooms the owner has now, not against the others of the pack: a pack of more rooms
  than the owner has places for plans as given, and the ones over are refused as it installs.
  Installing the content again, once there is room, builds those.
- **The room keeps its file's name and settings**, held to this hotel's limits. Its navigator
  category is named in the file (`room.categoryName`): the room goes into this hotel's category of
  that name when its owner may use it, and into none otherwise. A pack may bring the category
  itself, in `navigator-categories.json`, which is installed first.
- **A room waits for the furni the hotel lacks.** Furni are named by classname. A room that names
  one the hotel has no furni for is not built: the report lists the classnames, and the room is
  built when the last of them is made, or when the content is installed again. The plan has a
  tick to build such rooms without those furni, which leaves them out for good. A furni the file
  has no classname for is left out without waiting, since none can arrive for it.
- **Uninstalling never takes a room back**, with either choice about the plugin's data: what is
  in it may be players' by then. Deleting the data makes the hotel forget which rooms the plugin
  built, so installing it again builds them again.

A room built as the furni it waited for arrived has no staff member behind it: its `room.copy`
movements ([Movements](movements.md#the-room)) name actor 0.

## What becomes of each item

The hotel keeps a ledger of what each plugin gave it (`plugin_content_items`): the item's key,
the row it became, and a hash of that row as it was saved. The ledger is how a later install
tells a row staff changed from one still as the plugin gave it. The same rules apply to every
section:

| The hotel has | Outcome |
| --- | --- |
| No row under the key | **Given**: written through the section's editor. **Refused**, with the editor's reason, when it does not take the item. **Waiting** when the item names something the hotel lacks: it is given when the content is installed again once the hotel has it, and a furni it waits for gives it as the furni is made. |
| A row of its own, equal to the item | **Adopted**: nothing is written, and the ledger records the row. |
| A row of its own that differs | **Kept**: the hotel's row stays. |
| The row the plugin gave, still as given, and the pack has a new value | **Updated** |
| The row the plugin gave, equal to the pack | **Unchanged** |
| The row the plugin gave, changed by staff since | **Kept**: staff's change stays. |
| Nothing, where the plugin gave a row before | **Removed**: staff deleted it, and it stays deleted. |

Installing with **overwrite** writes the pack's value over a kept row. It does not bring back a
row staff deleted. An item a newer version of the pack no longer has keeps its row: an update
adds and changes, and never deletes.

A [room](#rooms) is the one item an update leaves alone: once built it is **unchanged** whatever
the pack says, and none of the hotel's rooms is adopted or kept.

The install answers a report, section by section, with each item's outcome and the reason for a
kept or refused one. In a line it reads like `3 added, 1 kept as the hotel's, 1 refused`.

## When content is installed

- **Installing a package**, **updating from a GitHub link** and **rolling back** install the
  content of the version that is then in place. A plugin that is turned off has its content
  installed too: content is the hotel's once given. A version that fails to load is taken out
  again, and brings no content.
- **Plan** shows what an install would do and changes nothing: the package is unpacked to a
  staging folder, every section runs as a dry run through its editor, and the answer is the same
  report an install gives. `POST /plugins/install/plan` and `/plugins/{key}/rollback/plan` take
  what the install routes take. The Plugins page shows the plan before it installs a package or
  rolls one back, with a tick to replace the rows the hotel keeps as its own, and what was done
  afterwards. A plugin that brings [rooms](#rooms) also asks whose they become, and offers to
  build the ones that wait without the furni the hotel lacks; each choice is planned again before
  it can be confirmed. A plan is drawn against the hotel as it is, with what the plugin's own earlier
  sections would give counted in: an achievement that pays in a currency the same pack adds is
  planned as given. The plugin's own `gamedata/` texts are not counted. An item that needs one
  shows as waiting in the plan and is given by the install.
- **The plugin's Content tab**, on its row of the Plugins page, shows what the hotel holds of it,
  section by section, and says when that is from another version than the plugin has now.
  **Install its content again** reads its folder as it is, behind the same plan. Use it after
  freeing a name an item was refused for, or to put the pack's values back over rows staff
  changed.
- A link set to update on its own installs with the defaults (no overwrite), and its job log has a
  line per section.
- **A furni the hotel gets later** gives what waited for it. When the furni library makes a furni
  (taking in Habbo's release, creating one on the Furniture page, renaming one), the items of
  every installed plugin that wait for that classname are installed, with the defaults, as the
  plugin; a room goes to the player the plugin's rooms were built for. The Content tab then shows
  them given. Nothing else of the plugin is looked at, so a row staff changed stays as it is.

A section that fails (its editor throws) is reported with why, and the other sections are
installed. The plugin's version is recorded as installed only when no section failed, so the
page shows content that is behind. A `content/` entry this server has no section for is reported
and left alone: a newer pack on an older server installs what the server knows.

## Who may install what

Content is written into the hotel's own tables, so a package that brings a section needs the node
the panel's page for that data needs, beside the node for plugins:

| Section | To install | To package |
| --- | --- | --- |
| Currencies, room models, navigator tabs, room categories, event categories, achievements | `content.manage` | `admin.content.view` |
| Furniture behaviours | `gamedata.manage` | `admin.gamedata.view` |
| Recycler levels, recycler prizes, catalog root | `catalog.manage` | `admin.catalog.view` |
| Rooms | `admin.rooms.import` | `admin.rooms.export` |

A room's furni, bots and pets are made out of nothing, so `admin.rooms.import` is worth as much
as giving furni out; a room's wired comes along whoever may read it in the room, so
`admin.rooms.export` is worth as much as reading any room's wired.

A refusal names the section and the node. Staff with `admin.plugins.install`, the node for
plugins with code, install any package.

## Uninstalling

A plugin's content is listed in the uninstall's dry run with the rest of its data
([Admin panel](admin-panel.md#plugins)): per section, how many rows would go and what stays.

- **Uninstall, keep data** leaves every row and the ledger. Installing the plugin again finds its
  rows unchanged.
- **Uninstall and delete data** removes the rows the plugin gave that are still as it gave them,
  last section first, then forgets the plugin in the ledger. What stays:
    - a row staff changed since;
    - a row the hotel had already (an adopted one);
    - a row in use, as its editor refuses to delete it: a currency players hold or an
      achievement pays in, a model rooms are built on, a category rooms or events are in, and the
      catalog's root;
    - every [room](#rooms): it is its owner's.

  An achievement is never deleted, because what players earned is kept. One still as the plugin
  gave it is archived instead, as its next revision, and is counted with the rows that go; one
  staff disabled stays disabled.

  A furniture behaviour is taken out of its furni's extra data, in one change set of the gamedata
  history. The furni keeps the logic, usage and states the behaviour gave it, so a crackable
  stays a crackable with nothing in it, and installing the pack again fills it. A furni that
  was made while the pack was installed took its behaviour as its own, so it is adopted, and
  stays.

  A recycler level goes without the prizes other plugins or staff put under it. Those stay
  under its number, are given by no recycle meanwhile, and are given again once the table has a
  level of that number.

## Making a pack from a hotel

**Make a pack**, on the Plugins page, puts the hotel's own rows into a pack. Choose sections, and
within a section the rows, by key; each section needs its node from the table above. The zip
holds a manifest and one `content/` file per section, written as an install reads them, and
nothing else. Installed on the hotel it came from, every item is adopted.

Rooms are the exception. A hotel has too many to list, so they are named by their id, and none
can be taken whole; each is written as `content/rooms/<id>.json`, read from the database once the
room's waiting writes are made. **Export** on a room's page opens Make a pack with that room
chosen. Installed on the hotel it came from, a pack's room is built as a second room.

A room's file never holds the room's password, the owner's name when the room hides it, the
rights, bans and word filter, what reward boxes give, or what chests, presents and players'
variables hold ([Admin panel](admin-panel.md#importing-and-exporting-rooms)).

**Make a plugin** ([Themes & Patches Without Code](plugin-data.md#in-the-panel)), which packages
a theme or the hotel's client changes, offers the same choice and carries the rows beside the
plugin's own files.

Both are `POST /plugins/{key}/package` with `content`. A pack names the hotel's own plugin
(`hotel`) and sends `contentOnly`, which leaves that plugin's files out and needs at least one
section.

## The starter pack

`starter` is what a hotel needs before anyone can play, as Habbo has it:

- the 36 room layouts the client's room creation window names (`model_a` to `model_z`, `model_0`
  to `model_9`);
- the navigator's four tabs (`official_view`, `hotel_view`, `roomads_view`, `myworld_view`);
- the ten room categories Habbo's players file a room under, with Habbo's names and text keys;
- Habbo's eleven event categories, by number;
- `credits`, `duckets` and `diamonds`, the three currencies the client draws in the purse;
- the catalog's root.

The categories are the lists Habbo's server sent on 2026-12-20 (hhus, `UserFlatCats` and
`UserEventCats`). Left out of Habbo's room categories: the six hidden ones, which no player can
choose, and the second `global personal space`, the one Builders Club rooms are filed under on
their own. A room category's name is its search code here, so two can't share one.

The official packs are in the `nitrodevco/turbo-packs` repository, one folder per pack. Link the
repository on the Plugins page and name the pack's folder, or upload the folder as a zip.
`habbo-achievements` is Habbo's achievement catalog
([Achievements](achievements.md#the-habbo-pack)); install it after `starter`, whose duckets its
level rewards are paid in.

`habbo-furniture` is what Habbo's furni do that its furni data does not say: 320 crackables with
their contents, 453 vending furni with their hand items and 53 crafting tables with 767 recipes
([Crafting](crafting.md#habbos-recipes)), each under its classname. Install it at any time: what
it has for a furni the hotel lacks waits for the furni.

`habbo-recycler` is a prize table to start from: five levels, at one in 5, 40, 200 and 2,000
above the first, of Habbo's 25 Eco furni (`eco_fruits1` to `eco_tree2`). Habbo's client holds no
table of its own, so this is not a record of Habbo's odds. Without it, or a table entered on the
Recycler page, the recycler is closed.

## Writing a section

A section is an `IContentSection` (`Turbo.Primitives/Plugins/Content/`), registered as a
singleton beside the service that owns the data. The plugin system finds every section in the
container and applies the ledger's rules; the section only says what an item is and how the
hotel reads, saves and removes its rows.

- **Go through the editor the panel uses.** `WriteAsync` calls the editor's batch save, so an
  item is checked, logged and reloaded as a row staff typed. A section over one of the panel's
  editors extends `EditorContentSection<TItem, TRequest>`; one whose items are one JSON file,
  `JsonContentSection<TItem>`.
- **The editor saves a batch, with a dry run.** One call for the whole section, each item
  answering the row it became or why it was refused, a refused one never stopping the rest. The
  editor's own save of one row is a batch of one (`BatchSaves`), so both paths check the same
  things. A dry run saves nothing and answers as the real one would: that is the plan.
- **Removal has a dry run too.** The uninstall's plan counts only the rows the section would
  really remove.
- **The key is what the client or staff know the row by.** A name, a search code, a type. When
  the client keys its own files by the row's number (an event category's title text), the number
  is the key, and a new row takes the number the item names.
- **`Normalize` writes an item the way the hotel stores it**: trimmed, cased as the editor cases
  it, every default filled in. Two items that mean the same must have the same JSON, or an
  untouched row reads as changed. After a write the ledger hashes the row as the hotel has it,
  read back through the section, so a value the editor adjusts is not taken for staff's change.
- **A field added later is null while it has its default**, so rows given before it hash as they
  did.
- **The hotel numbers its rows.** An item holds no id, and a new row takes the next the hotel
  has free. The ledger ties the item's key to the row it became.
- **What the hotel can be given later is waited for; what is wrong with the item is refused.**
  `MissingAsync` names what an item needs and the hotel lacks (a currency, a text, a plugin's
  source), asking the domain's own check rather than a copy of it. The item is written the next
  time the content is installed with those in place.
- **A section says what its items bring.** `Brings` names what the hotel has once an item is
  written, in the words `MissingAsync` uses (`ContentNames`): a currency, by its key. A plan
  writes nothing, so that is how it counts an earlier section's rows in. An item whose every
  missing name is on its way is planned as given without asking its editor, which would refuse
  it for the row that is not there yet.
- **Wait only for what a row can't be written without.** A row that names another by a key the
  hotel resolves when it is used (a recycler prize, by its level's number and its furni's
  classname) is installed as it is and read when it is used. It then needs no retry, and taking
  either side back leaves the other in place.
- **A domain with its own audited write path is written through that.** The achievements section
  builds the batch and lets the catalog check it. A batch the catalog refuses whole is gone
  through item by item, so the one at fault is refused and the rest are published together.
- **`RemoveAsync` takes a row back as far as its domain allows.** A row players' progress hangs
  on is not deleted: an achievement is archived, and answers as removed.

- **A section may hang on another table's rows.** A furniture behaviour is a section of a furni's
  definition: its row is the definition that holds the section, its key the classname, and an
  item whose furni is missing waits under `ContentNames.Furni`. The owner of that table says
  what arrived (`IPluginContentRetry.ArrivedAsync`) once its own write is over, never inside it:
  the retry writes through the same service, and would wait for the write that called it.
- **What players come to own is made once** (`Updates` false). A room is its owner's the moment
  it is built, so the ledger's row is all that is asked of it afterwards: the item is unchanged
  while the row exists and removed when it does not, and its value is never read back, hashed or
  compared. `RemoveAsync` refuses every row.
- **Rows without a key of their own are not listed** (`Listed` false). `ReadAsync` answers only
  the rows named by id, never the whole table and never by a pack's key, so nothing of the
  hotel's is adopted; a new plugin is given ids. Such a row has no value until it is packaged:
  `WritePackAsync` reads the rows it is handed, and is the one place a whole room is exported.
- **What staff choose for an install reaches the section** as `PluginContentOptions`, on the
  batch and in `MissingAsync`. A choice that must hold for what is installed later (whose the
  rooms are) is kept with the plugin's ledger row, since a furni that arrives brings no staff
  member to ask; a choice for this install alone (building without the missing furni) is not.
- **A write that can't be found again is recorded whatever became of the caller.** The ledger
  saves what a real write made without the request's cancellation, and a section that makes one
  costly thing an item (a room) answers for each, a failed or stopped one as refused, rather
  than throwing away the ones already made. A room nobody recorded would be built a second time.

`Turbo.Tests/Plugins/ContentSectionsTests.cs` runs every section over its real editor: what one
hotel packages, an empty hotel installs and then holds the same. Add a new section to it. A
section that needs more than an editor around it has that round trip in a class of its own
(`FurnitureBehaviourContentTests`, over the furni library; `RoomContentSectionTests`, over the
room copy service).

## Routes

Under `/api/admin/plugins`:

| Route | Does |
| --- | --- |
| `POST /install` (form `file`, optional `overwrite`, `roomOwner`, `roomsWithoutMissingFurni`) | Installs a package and its content; the answer's `content` is the report |
| `POST /install/plan` | The same checks and the report, with nothing installed |
| `POST /{key}/rollback`, `/{key}/rollback/plan` (`version`, `overwrite`, `roomOwner`, `roomsWithoutMissingFurni`) | Rolls back, or plans it |
| `GET /{key}/content` | What the hotel holds of the plugin, the sections its folder brings, and its version |
| `POST /{key}/content` (`overwrite`, `dryRun`, `roomOwner`, `roomsWithoutMissingFurni`) | Installs its content again from its folder |
| `GET /content-sections` | The sections this server installs, whether the caller may install and package each, and whether its rows are `listed` |
| `GET /content-sections/{name}` | The keys of the hotel's rows of one section, to choose from; none for a section that is not listed |
| `POST /{key}/package` (`content`: sections, each with optional `keys`; `contentOnly`) | Make a plugin with the hotel's rows, or a pack of them alone. Rooms take ids as their `keys`, and need them |

`roomOwner` names the player a plugin's [rooms](#rooms) are built for: left out, whoever was named
before; empty, the hotel's owner again. A report's `roomOwner` is who is named now, null for the
hotel's owner.

A plan that goes through is not in the command log, since it changes nothing; a refused one is.
