# Content packs

- [Introduction](#introduction)
- [A pack](#a-pack)
- [The sections](#the-sections)
- [What becomes of each item](#what-becomes-of-each-item)
- [Installing a pack](#installing-a-pack)
- [Who may install what](#who-may-install-what)
- [Making a pack from a hotel](#making-a-pack-from-a-hotel)
- [On the server](#on-the-server)
- [Writing a section](#writing-a-section)
- [Routes](#routes)

## Introduction

A new hotel has what `setup` gave it (room layouts, the navigator, currencies, and Habbo's achievements,
reward tracks and a table for the recycler if you want them, [Database](database.md#a-new-hotels-rows))
and what it took in of Habbo's ([The First Hotel](first-hotel.md)). A **content pack** brings more: furni,
clothing, effects, pets, catalog pages, chat bubbles, rooms, achievements, recycler prizes, and the texts
that name them. It is a zip, installed on the panel's **Import** page beside any other file ([Admin panel](admin-panel.md#import)).

A pack is installed once, and what it brings becomes the hotel's. Every item is written into the
hotel's own tables, through the same editor the panel saves that data with, and staff change or
delete it afterwards like any other row. So there is nothing to turn off, roll back or uninstall.
Installing a newer version of a pack brings what it gave up to date.

A pack is not a [plugin](extensions.md). A plugin is code, a theme or changes to the client, which work while
the plugin is loaded and are gone when it is not. A pack holds the hotel's data and nothing that
runs. A zip that is the one is refused where the other goes, with the name of the right page.

> [!NOTE]
> Nothing is installed by itself. The server installs a pack when staff install it, after showing them
> what it would do. The one thing that comes later is an item that [waited](#waiting-items) for
> something the hotel lacked, such as a furni.

## A pack

```
my-pack/
  pack.json                  what the pack is
  content/
    texts.json               one file per section: a JSON list of items
    currencies.json
    room-models.json
    chat-styles.json
    chat-styles/             the files of a section whose items have some
    bundles/                 a section that is files alone
```

```json
// pack.json
{ "key": "my-pack", "name": "My Pack", "version": "1.0.0", "author": "Me" }
```

The `key` tells one pack from another: letters, digits, `.`, `_` and `-`. A zip with the key of a pack the
hotel has is that pack's next version. `pack.json` and `content/` lie at the zip's root, or in its one top
folder. A pack may be up to 256 MB, packed and unpacked (`Turbo:Packs:MaxUploadBytes`).

Some items come with files: a chat style has its bitmaps. Those lie in a folder named after the
section, beside its list (`content/chat-styles/<assetId>/chat_bubble_base.png`), and the list
says nothing of them. A file that changes in a later version is a changed item. A section may
be files alone: `content/bundles/` has no list, and each `.nitro` file in it is an item.

Every list and every folder in `content/` is a section. One this server has no section for is
reported, so a misspelt folder is not passed over.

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

Two packs to start from are in `docs/examples`: `achievements`, with its texts, and `furniture-behaviours`.
Zip the folder's contents to install one.

## The sections

Sections are installed in this order, so one whose items name another's comes after it.

| File | Its key | Fields (default when left out) |
| --- | --- | --- |
| `texts.json` | `key`, the client's key of the text | `value` ([Texts](#texts)) |
| `currencies.json` | The type, and for activity points their number: `credits`, `activity_points:5` | `name` (what `:give` takes it by), `type` (`credits`, `silver`, `emeralds`, `activity_points`), `activityPointType` (0 is duckets, 5 diamonds), `enabled` (true) |
| `room-models.json` | `name` | `doorX`, `doorY` (0), `doorRotation` (0, north; 2 east), `enabled` (true), `model` (the heightmap, one row a line) |
| `navigator-tabs.json` | `searchCode` | `visible` (true), `order` (0) |
| `navigator-categories.json` | `name` | `visible` (true), `staffOnly` (false), `minRank` (1), `requiredNode`, `order` (0), `automatic` (false), `automaticCategory`, `globalCategory` |
| `event-categories.json` | `number` | `name`, `visible` (true) |
| `bundles/<kind>/<name>.nitro` | The file's path without its type: `furniture/throne` | The file itself: the library furni are drawn from (`furniture`, [Furniture](#furniture)), clothing, an effect or a pet (`clothing`, `effects`, `pets`, [Clothing](#clothing)), or one of the room's own (`room`, `template`) |
| `clothing.json` | `key`, what the pack calls the piece | `type`, `gender` (`U`), `access` (`everyone`; `club`, `owned`), `club` (1 for the club's), `selectable` (true), `preselectable` (false), `hides`, and its `parts` ([Clothing](#clothing)) |
| `effects.json` | `library`, the bundle that draws it | `name`, `description`, `duration` in seconds ([Effects and pets](#effects-and-pets)) |
| `pets.json` | `library`, the bundle that draws it | `name`, `breeds`, `speech` ([Effects and pets](#effects-and-pets)) |
| `c_images/<path>` | The file's path under the client's image library: `album1584/PCK1.gif` | The file itself: a badge, a catalog picture or icon, or any other picture ([Pictures and sounds](#pictures-and-sounds)) |
| `sounds/<name>.mp3` | The file's name | The file itself: one of the client's trax samples |
| `furniture.json` | The kind and the classname: `floor:throne`, `wall:poster` | `type` (`floor`), `classname`, and any field of the Furniture page by its furnidata name (`name`, `description`, `xdim`, `ydim`, `cansiton`, `height`, `logic`...), each a plain furni's when left out; `extradata`, an object of its sections |
| `chat-styles.json` | `clientStyleId`, the number the client knows the bubble by | `assetId`, `regPoints`, who may speak with it (`clubOnly`, `staffOnly`, `ambassadorOnly`, `purchasable`, `system`, `staffOverrideable`, `allowHtml`, `notification`; false), and the bitmaps in `chat-styles/<assetId>/` |
| `achievements.json` | `key` | `category`, `source`, `reducer`, `state` (`Enabled`), `levels` (each a `requirement`, a `badgeCode`, a `score` (10) and `rewards`), and the rest of [what an achievement holds](achievements.md#what-an-item-holds) |
| `reward-tracks.json` | `id` | A whole track: `theme`, `enabled` (true), `startsAt`, `endsAt`, `premium`, `tasks` with their `levels`, and `prizes`, whose furni are named by classname ([Reward tracks](reward-tracks.md#tracks-in-a-pack)) |
| `furniture-behaviours.json` | `furni`, the classname | one of `crackable`, `vending`, `crafting` (what that furni's logic reads), `usage` (`Controller` for a crackable, `Everybody` for a vending furni), `states` (a crackable's) |
| `recycler-levels.json` | `level`, its number, 1 to 8 | `odds`: one recycle in how many gives a prize of the level |
| `recycler-prizes.json` | The level and the furni: `2:eco_chair1` | `level`, `furni` (the classname) |
| `catalog-root.json` | Always `root`: a catalog has one | `title`, `name`, `icon` (0), `layout` |
| `catalog-pages.json` | `name`, the page's link key | A whole page: `parent`, `title`, `layout` (`default_3x3`), `icon` (0), `images`, `texts`, `display` (`Regular`), `folderOnly` (false), `minRank` (1), `requiredNode`, and its `offers` ([Catalog pages](#catalog-pages)) |
| `catalog-front-page.json` | Always `front-page`: a catalog has one | `featured`: the front page's featured items, each a `title`, an `image`, an `expires` and what it opens ([The front page](#the-front-page)) |
| `rooms/<key>.json` | The file's name: a folder, with one file a room | A whole room, as a [room copy](#rooms) |

An event category is the one item with a number. The client never shows an event category's
name: it titles one by the text `navigator.searchcode.title.eventcategory__<number>`, in the
navigator and in the room ad purchase. So the number is what an event category is. A pack's
category takes its number when the hotel has none there, and a pack that adds one of its own
ships the text for its number in `texts.json`. A room category with a
`globalCategory` is titled by `navigator.flatcategory.global.<key>`; one without, by its name.

An achievement names no number: the hotel gives a new one its next free ID, from 50,000. It is never changed
in place either. A change is published as the achievement's next revision, through the catalog's
own audited import, and one that names a currency, a source, a badge's picture or a badge text the
hotel lacks waits for it ([Achievements](achievements.md#adding-your-own-achievements-without-code)).

A reward track is written whole, through the save the panel's Reward tracks page makes. It names
its furni prizes by classname, and waits until the hotel has every one of them
([Reward tracks](reward-tracks.md#tracks-in-a-pack)).

The catalog's root is the page every tab hangs under. A hotel has one, so a pack's root is given
only to a catalog without one.

### Texts

`content/texts.json` holds the texts that name what the rest of the pack brings: an achievement's badge, an
event category, a recycler level.

```json
// content/texts.json
[
  { "key": "badge_name_ACH_Snow1", "value": "Snowed in" },
  { "key": "badge_desc_ACH_Snow1", "value": "Visit %limit% snowy rooms." }
]
```

- **They are the hotel's own texts**, as the panel's Texts page saves one, and all of an install are one
  change set of the texts' history ([Gamedata](gamedata.md#how-it-works)). Players have them once the
  texts are published.
- **A text the hotel has is staff's to choose over**, Habbo's included: it stays as it is unless they
  tick the pack's.
- **A furni's name and description are not here.** They are fields of the furni.
- The client's variables are not part of a pack.

### Furniture

A pack brings furni of its own in two sections: what each furni is, and the library it is drawn
from.

```
content/
  furniture.json
  bundles/
    furniture/
      throne.nitro
```

```json
// content/furniture.json
[
  { "classname": "throne", "name": "Throne", "description": "Sit like a king.",
    "xdim": 1, "ydim": 1, "cansiton": true, "height": 1.1 },
  { "type": "wall", "classname": "mypack_poster", "name": "Poster" }
]
```

- **A furni is its definition**, made through the furni library as the Furniture page makes one
  ([Gamedata](gamedata.md#how-it-works)). All the furni of one install are one change
  set of the gamedata history. The hotel numbers it: the id the client knows it by is its row's.
- **An item says only what is not a plain furni's.** A field left out is the default a new
  definition has, and an update that leaves a field out sets it back to that. The fields are
  the Furniture page's, by the name furnidata or the server has for them; a name it does not
  know is an error for that item.
- **A colour is a furni of its own**, as everywhere: `throne*2` has its own item, and is drawn
  from the bundle `throne`.
- **The bundle is its own item.** `bundles/furniture/throne.nitro` is the library of every furni
  called `throne` or `throne*N`. It is kept as an upload is
  ([Asset bundles](asset-bundles.md#uploading)), so a sync of Habbo's libraries leaves it alone,
  and it goes to players with the next publish. The ledger keeps its hash: a changed file is a
  changed item. It is a `.nitro` as this server keeps them; convert an SWF or an older `.nitro`
  by importing it and making the pack from that hotel.
- **Habbo's furni and libraries are Habbo's.** A furni whose kind and classname Habbo has in
  any release the hotel took in, or a bundle the hotel has from Habbo, is never written by a
  pack: it stays as the hotel's own, and ticking the pack's refuses it with that reason
  instead. Start a pack's classnames with its key.
- **Its name and description** are the `name` and `description` fields, which furnidata
  carries. Any other text goes in [`texts.json`](#texts).
- **What a furni does comes with its behaviour.** A furni with a
  [behaviour](#furniture-behaviours), its own pack's or another's, needs no `logic` in its item:
  the behaviour gives the furni its logic, its usage (not a crafting table's) and a crackable's
  states, and the item leaves them alone on every install. An item that says the behaviour's own
  logic, as one made from a hotel's furni does, means the same. One that says another logic takes
  the furni off its behaviour. The behaviour's section is left out of the furni's `extradata`: it
  is the behaviour's to give, and the furni's item neither holds it nor removes it. What staff
  make a furni do that no installed pack says is a change like any other.
- **What names a furni waits for it.** A behaviour, a reward track or a room in the same pack is
  installed after the furni; one in another pack that waited is given once the furni is made.

### Clothing

A pack brings clothing in two sections: the bundles that draw it, and the pieces made of them.

```
content/
  clothing.json
  bundles/
    clothing/
      jacket_U_neon.nitro
```

```json
// content/clothing.json
[
  { "key": "neon-jacket", "type": "cc", "gender": "U", "access": "owned",
    "parts": [
      { "bundle": "jacket_U_neon", "type": "cc", "number": 1, "layer": 0, "colour": 1 },
      { "bundle": "jacket_U_neon", "type": "ls", "number": 1, "layer": 0, "colour": 1 },
      { "bundle": "jacket_U_neon", "type": "rs", "number": 1, "layer": 0, "colour": 1 } ] }
]
```

- **The `key` is the piece's name**, in the pack and on the hotel: small letters, digits, `-`, `_` and
  `.`. The hotel gives the piece its number ([Gamedata](gamedata.md#the-hotels-own-numbers)), and an
  update changes the piece and keeps that number, so an outfit saved with it stays the same outfit.
- **A part is named by its bundle, its type and the number that bundle's file has for it**, whatever
  number the hotel gave it. So two packs may number their parts alike. Parts may come from more than
  one bundle, and one of Habbo's is `{ "habbo": 3001, "type": "ls" }` in place of `bundle` and `number`.
- **`colour`** is which of the piece's colours a part takes, from 1; 0, or left out, for a part that is
  not coloured. A piece uses the palette the hotel has for its kind: a pack brings no colours, palettes
  or kinds of its own.
- **`access`** says who may wear it: `everyone`, `club` from a `club` level, or `owned`, which is only who
  was given it, as a clothing furni does.
- **A piece waits for its parts**, and is made once the hotel has their bundles.
- **A piece a newer version no longer has stays.** Players may be wearing it, and the plan says so.
- **Habbo's libraries are Habbo's.** A bundle with the name of one of Habbo's is refused. One with the
  name of a bundle the hotel has of its own stays as the hotel's unless staff tick the pack's, and a
  piece drawn from it is refused until they do.

### Effects and pets

An effect or a pet is there once the hotel has its bundle, `bundles/effects/<name>.nitro` or
`bundles/pets/<name>.nitro`, which also gives it its number. A second file says what the bundle does not:

```json
// content/effects.json
[ { "library": "NeonGlow", "name": "Neon glow", "description": "You glow.", "duration": 3600 } ]

// content/pets.json
[ { "library": "dragonfly", "name": "Dragonfly",
    "breeds": [{ "palette": 1, "breed": 1, "name": "Blue" }],
    "speech": ["Bzzz!"] } ]
```

- **An effect's `duration`** is how many seconds one use of it lasts; the hotel's usual length when left
  out.
- **A pet's `breeds`** are the palettes it comes in. Each has the `palette` and the `breed` its bundle
  numbers them by, and may have a `name`, a `rarity` (0), a `colorTag`, and whether the catalog sells it
  (`sellable`, true; `rare`, false). `speech` is the lines it says.
- **Names are texts of the hotel**, saved under the number it gave the effect or the pet. They are not
  put in `texts.json`, whose keys would hold another hotel's numbers.
- Habbo's effects and pets are never changed by a pack.

### Names in place of numbers

Each hotel numbers its own clothing, effects and pets for itself. So a pack never holds such a number:
where the data has one, the pack has the name in braces, and the number is put there as the pack is
installed. Making a pack of a hotel's own data puts the names back.

| In | It names | For example |
| --- | --- | --- |
| A clothing furni's `customparams` | The pieces it gives | `{neon-jacket},3001` |
| A furni's `customparams`, where its logic reads an effect | The effect | `{neonglow}` |
| A pet product's `customparams`, and the pets its `extradata` names | The pet it is for | `{dragonfly} 4 9 0 {neonglow}` |
| A crackable's `requiredEffectId` and `requiredEffectIds` | The effects it is hit under | `[116, "{neonglow}"]` |
| A catalog page's bot, effect and pet offers | An outfit, an effect, a pet | `"param": "{neonglow}"` |
| A reward track's bot, effect and pet prizes | The same | `"reward": "{neonglow}"` |
| A room's bots, mannequins, football gates, and wired that changes a bot's clothes | Outfits | `hd-180-1.cc-{neon-jacket}-92` |
| A room's pets | The type their `figure` starts with | `{dragonfly} 1 D4D4D4` |
| A room's wired that gives or asks for an effect | The effect, in the box's `effect` | `"effect": "{neonglow}"` |

- **A piece is named by its `key`, an effect or a pet by its bundle.** Capitals make no difference.
- **Habbo's keep Habbo's number**, without braces. A hotel that had to give one of Habbo's another number
  puts its own there.
- **A pet's offer ends in the pet too**, as in `a0 pet{dragonfly}`: the client reads the type from the
  offer's name.
- **An item that names something the hotel lacks waits for it.**

### Chat styles

A chat style is the bubble a line is said in: `content/chat-styles.json` lists the styles, and
`content/chat-styles/<assetId>/` holds each style's bitmaps as PNG files, by the client's names:

| File | Is |
| --- | --- |
| `chat_bubble_base.png` | The bubble, stretched to its text |
| `selector_preview.png` | Its picture in the bubble selector |
| `chat_bubble_pointer.png`, `chat_bubble_color.png`, `icon.png` | The pointer under it, the part in the speaker's colour, a picture of its own; each optional |
| `chat_bubble_emblem.png`, `chat_bubble_emblem_multiline.png` | Its emblem, and the one a line of several rows has; each optional |

`regPoints` is the client's own object: `scale9`, `pointerY`, `faceXY`, `textFieldMargins` and the rest.

```json
// content/chat-styles.json
[
  { "clientStyleId": 510, "assetId": "mypack_plane", "clubOnly": true,
    "regPoints": { "scale9": { "x": 7, "y": 7, "width": 37, "height": 9 }, "pointerY": 21 } }
]
```

- **One batch, one build.** A pack's styles are saved through the chat style service, as
  Appearance > Chat bubbles saves one, and the bundle the client draws them from is built once
  after them all. A style is in that bundle once it has reg points, its `chat_bubble_base` and
  its `selector_preview`.
- **A bitmap is compared by what it draws.** The ledger keeps a hash of each bitmap's size and
  pixels, not of its file. A PNG saved again by another program is the same bitmap, and a
  changed picture is a changed item.
- **Habbo's styles are Habbo's.** A style whose look the hotel took from Habbo's client (Sync &
  publish, From Habbo) is never written over by a pack: it stays as the hotel's own, and ticking
  the pack's refuses it with that reason. Give a pack's own styles numbers from 500 to 999,
  which are the hotel's ([Gamedata](gamedata.md#the-hotels-own-numbers)).
- **The asset id is the style's name in the client's files**, so no two styles share one. A
  pack's style whose asset id another style has is refused; start a pack's asset ids with its
  key.

### Furniture behaviours

A furniture behaviour says what one furni does that Habbo's furni data does not: what a crackable
holds, which hand items a vending furni gives, a crafting table's recipes. It is stored on the
furni's definition, as the section its logic reads ([Gamedata](gamedata.md#what-a-furni-does)).
The server knows what Habbo's own furni do, so a pack says it for furni of its own, or to have one
of Habbo's do something else.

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
  adopted when it is equal and kept when it differs, as any row. What the server itself gave one
  of Habbo's furni is nobody's choice, and is replaced. The furni's other extra data is never
  touched.
- **It waits for its furni**, and for an effect of a pack's own that a crackable names. On a hotel
  that has no furni of that classname the item waits, and is given when the furni arrives (below).
  It does not wait for what else it names inside: a reward,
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

A new hotel is offered a table of Habbo's Eco furni as it is set up
(`scripts/sql/fresh-start/recycler.sql`, [Database](database.md#a-new-hotels-rows)), and staff change
it on the panel's Recycler page, under Catalog.

### Pictures and sounds

A pack brings any file the client loads from its image library, and its sounds.

```
content/
  c_images/
    album1584/
      PCK1.gif
    catalogue/
      mypack_header.gif
      icon_9001.png
    Quests/
      mypack_quest.png
  sounds/
    sound_machine_sample_90001.mp3
```

- **A file's path is its key.** `content/c_images/` is laid out as the client's `c_images/` is,
  so a file goes where the client asks for it: badges in `album1584/`, the catalog's pictures and
  icons in `catalogue/`, and any other folder, Habbo's or one of the pack's own.
- **A file is what its name says.** A PNG, GIF, JPEG or WebP under its own ending, 4 MB at most.
  A badge and a catalog picture are asked for as `.gif` and may be a GIF or a PNG. The
  Habbicons' list (`habbicons/*.json`) is the one file that is no picture. Any other is refused,
  with why, and the rest of the pack goes in.
- **A file the hotel has is kept unless staff choose the pack's**, Habbo's as well as the
  hotel's own, as any row. So a pack can replace a picture of Habbo's, if staff say so.
- **What players see comes with a publish.** A file is kept as an upload, so the next asset
  publish sends it and a sync from Habbo leaves it alone.
- **A badge's picture gives what waited for it.** An achievement is not enabled without the
  picture of each badge it awards, and goes in once the pack, another one or staff bring it.

### Catalog pages

A pack sells what it brings on pages of its own. Three sections make them: the pictures the
pages show, the pages with their offers, and, for a whole catalogue, the front page.

```
content/
  c_images/
    catalogue/
      mypack_header.gif
  catalog-pages.json
  catalog-pages/
    mypack_thrones/
      icon.png
```

```json
// content/catalog-pages.json
[
  { "name": "mypack_thrones", "parent": "furni", "title": "Thrones",
    "images": ["mypack_header"], "texts": ["Sit like a king."],
    "offers": [
      { "credits": 25, "products": [{ "furni": "throne" }] },
      { "name": "mypack_throne_pair", "credits": 40, "currency": "activity_points:5", "points": 10,
        "products": [{ "furni": "throne", "amount": 2 }] }
    ] }
]
```

- **A page is its link key**, the `name` the client opens it by. The hotel's page of that name
  is adopted when it is equal and kept when it differs, as any row. A page without a name can't
  be in a pack, and neither can the root, which `catalog-root.json` brings. Start a pack's page
  names with its key.
- **A page is saved whole, through the catalog's editor**: the page and every offer on it, as
  one step of the editor's history, so the Catalog page can undo one page of an install. A page
  the editor refuses part way is put back as it was. Nothing is in front of players until the
  catalog is published ([Admin panel](admin-panel.md#catalog)); the plan has a tick to publish
  once, after every section has written and the pages the install deletes are gone, which takes
  every other unpublished edit live with them.
- **Where a new page goes.** Under the page its item names (`parent`, a link key: one of the
  pack's own pages, in any order, or one of the hotel's); when it names none, or one the hotel
  lacks, under the page staff picked in the plan; otherwise under the root, as a tab.
- **Where it sits afterwards is staff's.** Its parent and its place among the pages beside it
  are not compared, so a page staff moved is still as the pack gave it: an update changes
  what it says and sells and leaves it where it is.
- **An offer names what it gives by name**: a furni by its classname (`furni`), its second
  price's currency by its key (`currency`, as `currencies.json` keys one; `points` is how
  much). `type` is `Floor` when left out, `amount` 1, and `param` is the product's extra
  parameter (a badge's code, a bot's figure). An offer's `name` is its name key, the classname
  of its first furni when left out. `canGift`, `canBundle` and `visible` are true, `clubLevel`
  0, and `clubGiftDays` makes the offer a club gift.
- **An update keeps an offer's id.** An offer the newer pack has under the same name is changed
  in place, so a wishlist or a featured item that names it still does. One the pack no longer
  has is deleted, and the offers end in the pack's order.
- **A page waits for the furni and the currency it names.** A page with one offer the hotel has
  no furni for is not made, the report lists the classnames, and the page is given when the
  last of them is made. A page under one of its pack's pages waits with that page: made alone,
  it would be a tab.
- **A limited series is the hotel's to start.** A pack's offer has none: Make a pack writes an
  offer that sells one as a plain offer.
- **Pictures are files.** `c_images/catalogue/<name>.gif` is the header or teaser a page names
  `<name>` in its `images` ([Pictures and sounds](#pictures-and-sounds)).
- **An icon is a number or a file.** `icon` names one of the client's `icon_<n>.png` by its
  number. A page with an icon of its own brings it as `catalog-pages/<name>/icon.png` and says
  no number: the hotel gives the file its next free one, and uses that number again for another
  page that brings the same picture.
- **A newer pack's missing pages stay**, as every section's rows do, unless the install is asked
  to delete them ([below](#what-becomes-of-each-item)). The catalog is backed up first.

#### The front page

`content/catalog-front-page.json` is the catalog's featured items, the pictures the front page
opens with. It is for a pack that is a whole catalogue: the items are one thing, and a hotel
either has the pack's or keeps its own.

```json
// content/catalog-front-page.json
[
  { "featured": [
    { "title": "Thrones", "image": "catalogue/feature_thrones.png", "page": "mypack_thrones" },
    { "title": "A pair", "image": "catalogue/feature_pair.png",
      "page": "mypack_thrones", "offer": "mypack_throne_pair", "expires": "2027-01-31T00:00:00Z" }
  ] }
]
```

- **An item opens one thing by name**: a `page` by its link key, the `offer` of that name on
  that page, or a `product` code. `expires` is when it comes off, in UTC; left out, never.
- **The items are saved together, in the pack's order**, four at most, through the editor's own
  save of the featured items. A hotel whose front page already differs keeps its own unless
  staff tick the pack's.
- **It waits for the pages it names**, and is given as the last of them is made.
- **`image` is a path the client loads**, after `image.library.url`. No section brings that
  file: host it where the hotel's other promo pictures are.

### Rooms

`content/rooms/` holds whole rooms, one file each. A file is a room copy (`turbo-room-copy`):
the plan, look and settings, every furni with its state and wired, the bots and the pets
([Admin panel](admin-panel.md#importing-and-exporting-rooms) lists what is in one and how each
part is built). **Export** on a room's page makes a pack of that room, and the QX script **Room
Copy** saves the same file of a room on Habbo. A file is up to 32 MB, and its name is the room's
key in the pack.

- **A room is built once.** It is its owner's from then on: a later version of the pack never
  changes it, whatever its file says by then, and installing again builds no second one. A room
  its owner or staff deleted is not built again unless staff tick to bring it back. To have a
  second copy of a room, give its file another name.
- **None of the hotel's rooms is ever taken for a pack's.** A room has no key outside its pack,
  so a room is never adopted or kept: it is given, waits, or is refused.
- **Rooms go to the hotel's owner**, the player `Turbo:Owner` names, by name before Discord
  account; in development with nobody named, the first player. The install's plan has a field for
  another player's name. Whoever is named is remembered for the pack, so a room that waited and
  a room a newer version adds go to the same player; an empty name is the hotel's owner again.
  Rooms already built stay whose they are. With no owner to give them to (they have not signed
  up, or the name is no player's), the rooms are refused, with why, and built by the next install
  that names one.
- **The owner's limits apply.** The room limit and the name rules are the ones they would meet
  making the room themselves, and a room over the limit is refused. A plan checks each room
  against the rooms the owner has now, not against the others of the pack: a pack of more rooms
  than the owner has places for plans as given, and the ones over are refused as it installs.
  Installing the pack again, once there is room, builds those.
- **The room keeps its file's name and settings**, held to this hotel's limits. Its navigator
  category is named in the file (`room.categoryName`): the room goes into this hotel's category of
  that name when its owner may use it, and into none otherwise. A pack may bring the category
  itself, in `navigator-categories.json`, which is installed first.
- **A room waits for what the hotel lacks**: furni, which are named by classname, and the clothing,
  effects and pets it [names](#names-in-place-of-numbers). It is not built meanwhile: the report lists
  them, and the room is built when the last of them is made, or when the pack is installed again. The
  plan has a tick to build such rooms without them, which leaves them out for good: an outfit loses the
  piece, a box its effect, and the pet is not there. A furni the file
  has no classname for is left out without waiting, since none can arrive for it.

A room built as the furni it waited for arrived has no staff member behind it: its `room.copy`
movements ([Movements](movements.md#the-room)) name actor 0.

## What becomes of each item

The hotel keeps a ledger of what each pack gave it (`content_pack_items`): the item's key,
the row it became, and a hash of that row as it was saved. The ledger is how a later install
tells a row staff changed from one still as the pack gave it. The same rules apply to every
section:

| The hotel has | What the install does |
| --- | --- |
| No row under the key | **Given**: written through the section's editor. **Refused**, with the editor's reason, when it does not take the item. **Waiting** when the item names something the hotel lacks ([below](#waiting-items)). |
| The row the pack gave, still as given, and the pack has a new value | **Updated** |
| The row the pack gave, equal to the pack | **Unchanged** |
| The row the pack gave, changed by staff since | **Updated**, unless staff untick it: the pack's value replaces theirs. |
| A row of its own, equal to the item | **Adopted**: nothing is written. The row follows the pack from now on. |
| A row of its own that differs | **Kept**, unless staff tick the pack's |
| A row that differs, as the server itself gave it (what one of Habbo's furni does) | **Given**: nobody at the hotel chose it. |
| Nothing, where the pack gave a row before | **Removed**: staff deleted it and it stays deleted, unless they tick to bring it back. |

A [room](#rooms) is the one item an update leaves alone: once built it is **unchanged** whatever
the pack says, and none of the hotel's rooms is adopted or kept.

### What you choose

In three of those cases people made the hotel differ from the pack, so the plan asks. It lists
them first, each with the hotel's value beside the pack's, field by field, and a tick:

| Listed under | Without a choice |
| --- | --- |
| **Changed by staff since the pack gave it** | The pack's value goes in |
| **The hotel has its own** | The hotel's stays |
| **Deleted by staff** | It stays deleted |

A choice is for that install. The next one asks again about every row that still differs, so a
change you want to keep through an update is one to untick each time.

### What a newer version no longer has

An item a newer version of the pack no longer has keeps its row: an update adds and changes. In
a section whose pack may be the whole table (catalog pages, for a pack that is a catalogue), the
report lists such a row as **no longer in the pack**, and the plan has a tick, **Delete the catalog
pages it gave before and no longer has**:

- Only a row the pack itself gave, still as it gave it, is **deleted**. A row staff changed
  since is kept and named, and so is one its editor refuses to delete (a page with a club gift,
  a limited series, or pages that stay under it). A row the hotel had already is never looked
  at.
- Only in a section the pack still has items of, and never while the pack's file has a fault:
  a list that fails to read must not empty the catalog.
- The catalog is backed up before a page goes.

### Waiting items

An item that names something the hotel lacks waits for it, and the report says what that is. Nothing is
written of it meanwhile. It is given when the pack is installed again with that in place, and for these
by itself:

- **A furni.** When the furni library makes one (taking in Habbo's release, creating one on the
  Furniture page, renaming one, another pack), every item of every installed pack that waits for that
  classname is given.
- **Clothing, an effect or a pet.** When staff import its bundle, make a piece of it or take in Habbo's
  clothing, what waits for it is given.
- **What an install gives.** A front page that waited for a page is given once the page is, whichever
  pack brought it.

It is read from the files the server keeps of the pack ([below](#on-the-server)), and nobody is there to
ask, so it replaces nothing staff changed, a page goes under the page its item names or becomes a tab, and
a room goes to the player the pack's rooms were built for. Nothing else of the pack is looked at.

## Installing a pack

The [Import](admin-panel.md#import) page takes the zip and shows its plan: what would become of every item, with
nothing installed. Each section runs as a dry run through its editor, so the plan gives the same report the
install does.

- **A plan is drawn against the hotel as it is**, with what the pack's own earlier sections would give
  counted in: an achievement that pays in a currency the same pack adds is planned as given.
- **It asks what only staff can say.** First [what differs](#what-you-choose). A pack that brings
  [rooms](#rooms) asks whose they become, and offers to build the ones that wait without what the hotel
  lacks. One that brings [catalog pages](#catalog-pages) asks which page the new ones go under, and offers
  to publish the catalog and to delete the pages it gave before and no longer has.
- **Each choice is planned again** before it can be confirmed, so what is confirmed is what is shown.

The install answers the same report, section by section, with the reason for each item that was kept, refused
or waits. In a line it reads like `3 added, 1 kept as the hotel's, 1 refused`.

A section that fails (its editor throws) is reported with why, and the other sections are
installed. The pack is marked **not finished** until an install comes to its end. A `content/` entry
this server has no section for is reported and left alone: a newer pack on an older server installs
what the server knows.

**Install again**, on a pack's row of the Packs page, does the same from the files the server keeps. Use it after freeing a
name an item was refused for, to try what waits, to bring back what staff deleted, or to put the pack's
values back over rows staff changed.

## Who may install what

Seeing the Packs page needs `admin.content.view`. A pack is written into the hotel's own tables, so
installing one, and its plan, needs the node the panel's page for each kind of data needs, and so does
putting the hotel's own into a new pack:

| Section | To install | To put in a pack |
| --- | --- | --- |
| Currencies, room models, navigator tabs, room categories, event categories, pets, chat styles, achievements | `content.manage` | `admin.content.view` |
| Reward tracks | `admin.rewardtracks.manage` | `admin.rewardtracks.manage` |
| Texts, asset bundles, clothing, effects, furniture, furniture behaviours, sounds | `gamedata.manage` | `admin.gamedata.view` |
| Pictures (`c_images`) | `catalog.manage` for the files in `catalogue/`, `gamedata.manage` for the rest | `admin.gamedata.view` |
| Recycler levels, recycler prizes, catalog root, catalog pages, catalog front page | `catalog.manage` | `admin.catalog.view` |
| Rooms | `admin.rooms.import` | `admin.rooms.export` |

A room's furni, bots and pets are made out of nothing, so `admin.rooms.import` is worth as much
as giving furni out; a room's wired comes along whoever may read it in the room, so
`admin.rooms.export` is worth as much as reading any room's wired.

A refusal names the section and the node, and nothing of the pack is installed.

## Making a pack from a hotel

**Make a pack**, on the Packs page, puts the hotel's own rows into a pack. Tick what it holds: furni,
clothing, catalog pages (a page with the pages under it), chat bubbles, rooms, or rows of any other
section, one by one, all that a search finds, or every one. Each section needs its node from the table above.

**What a row uses comes with it.** The page shows what the pack would hold before it is made, with
what each row that was not ticked is there for:

| A row of | Brings |
| --- | --- |
| Furniture | Its bundle, its behaviour, and the clothing, effect and pets it names |
| Furniture behaviours | The furni it is, the furni inside (a crackable's rewards, a recipe's ingredients and product), and the effects it takes |
| Clothing, effects, pets | Their bundles |
| Catalog pages | The furni, currencies, effects, pets and clothing it sells, its badges, and its pictures. Not the page it is under |
| The catalog's front page | The pages it opens, and its pictures |
| Achievements | Each level's badge, and the currencies it pays |
| Reward tracks | What its prizes give, and its texts |
| Recycler prizes | The furni. Not its level: a hotel's levels and their odds are its own |
| Event categories, navigator categories | The text that titles it |
| Rooms | The furni in it, and the clothing, effects and pets |

A badge brings its picture and the texts of its name and description. What those rows use comes along
too: a page that sells a clothing furni brings the furni, its piece, and the bundles of both.

Only the hotel's own rows come along. What a row uses that is Habbo's, or that every hotel has, is listed
under **Uses … it doesn't bring** and is only named in the pack. The hotel that installs it has the same
one, or the row [waits](#waiting-items) for it.

Whoever makes a pack needs the node of every section in it, those that came along too. The zip holds
`pack.json` and the sections' files, written as an install reads them. Installed on the hotel it came
from, every item is adopted.

To send an update to the hotels that have a pack, make it again with the same key and a higher version.

Rooms are found by name, owner or id, since a hotel has too many to list, and can't be taken whole. Each
is written as `content/rooms/<id>.json`, read from the database once the
room's waiting writes are made. **Export** on a room's page opens Make a pack with that room
ticked. Installed on the hotel it came from, a pack's room is built as a second room.

A room's file never holds the room's password, the owner's name when the room hides it, the
rights, bans and word filter, what reward boxes give, or what chests, presents and players'
variables hold ([Admin panel](admin-panel.md#importing-and-exporting-rooms)).

## On the server

| What | Where |
| --- | --- |
| The packs the hotel has | `content_packs`: each one's key, name, version, when it was installed, and whose its rooms are |
| The ledger | `content_pack_items`: a row an item, with what the hotel holds of it |
| Each pack's files, its latest version only | `packs/<key>/`, under the server's folder (`Turbo:Packs:Directory`) |

The files are what a waiting item is given from and what **Install again** reads. Keep the folder across
deploys; the [Ploi scripts](deployment.md) do (`.deploy/shared/packs`). A hotel that lost it
loses nothing it has: the Packs page says a pack's files are missing, and installing its zip again puts them
back.

## Writing a section

A section is an `IContentSection` (`Turbo.Primitives/Packs/`), registered as a
singleton beside the service that owns the data. The installer (`Turbo.Packs`) finds every section in the
container and applies the ledger's rules; the section only says what an item is and how the
hotel reads and saves its rows.

- **Go through the editor the panel uses.** `WriteAsync` calls the editor's batch save, so an
  item is checked, logged and reloaded as a row staff typed. A section over one of the panel's
  editors extends `EditorContentSection<TItem, TRequest>`; one whose items are one JSON file,
  `JsonContentSection<TItem>`.
- **The editor saves a batch, with a dry run.** One call for the whole section, each item
  answering the row it became or why it was refused, a refused one never stopping the rest. The
  editor's own save of one row is a batch of one (`BatchSaves`), so both paths check the same
  things. A dry run saves nothing and answers as the real one would: that is the plan.
- **The key is what the client or staff know the row by.** A name, a search code, a type. When
  the client keys its own files by the row's number (an event category's title text), the number
  is the key, and a new row takes the number the item names.
- **`Normalize` writes an item the way the hotel stores it**: trimmed, cased as the editor cases
  it, every default filled in. Two items that mean the same must have the same JSON, or an
  untouched row reads as changed. After a write the ledger hashes the row as the hotel has it,
  read back through the section, so a value the editor adjusts is not taken for staff's change.
- **A field added later is null while it has its default**, so rows given before it hash as they
  did. A section whose item is the row's own fields (furniture) writes only those that differ
  from a plain row, for the same reason.
- **What the hotel reads back is what the pack says.** An untouched row's value must equal the
  pack's item, or the item is updated again on every install. A part of the row another
  section gives (a furni's behaviour section) is left out of the value, and kept by the write.
  A part an item may say or leave to that section (the same furni's logic) is in the value:
  `ReadAsync` names the section in the row's `SharedWith`, `ValueFor` answers the row as an item
  that leaves it out sees it, and the write leaves it too.
- **A row the server itself gives is not the hotel's own.** A section that has such rows says
  which they are (`IsBuiltIn`), and a pack's goes over them without asking.
- **The hotel numbers its rows.** An item holds no id, and a new row takes the next the hotel
  has free. The ledger ties the item's key to the row it became.
- **What the hotel can be given later is waited for; what is wrong with the item is refused.**
  `MissingAsync` names what an item needs and the hotel lacks (a currency, a text, a plugin's
  source), asking the domain's own check rather than a copy of it. The item is written the next
  time the pack is installed with those in place.
- **A section says what its items bring.** `Brings` names what the hotel has once an item is
  written, in the words `MissingAsync` uses (`ContentNames`): a currency, by its key. A plan
  writes nothing, so that is how it counts an earlier section's rows in. An item whose every
  missing name is on its way is planned as given without asking its editor, which would refuse
  it for the row that is not there yet.
- **A section says what its rows use.** `Uses` names each row of another section that one stands
  on, for a new pack to bring along: a furni its bundle, a piece of clothing its parts' bundles.
  A use (`ContentUse`) is the row's section and key with the words for it (`ContentNames`), and the pack
  maker follows it from there, so a section names only what its own rows say. Names in
  braces are found by putting the row through the translation that writes its numbers
  (`ContentUse.Numbered`). What a row may well be without, such as a badge's description, has no words, so
  nobody is told that the pack lacks it.
- **Only the hotel's own rows come along.** `OwnAsync` is every row the section lists, unless
  some of those are on every hotel: Habbo's chat styles, and credits, duckets and diamonds. Staff may still tick one of them.
- **A key that says little has a label.** `LabelOf` gives what staff know the row by and, where rows
  lie under each other, its parent: a catalog page's title and the page above it.
- **Wait only for what a row can't be written without.** A row that names another by a key the
  hotel resolves when it is used (a recycler prize, by its level's number and its furni's
  classname) is installed as it is and read when it is used. It then needs no retry, and deleting
  either side leaves the other in place.
- **A domain with its own audited write path is written through that.** The achievements section
  builds the batch and lets the catalog check it. A batch the catalog refuses whole is gone
  through item by item, so the one at fault is refused and the rest are published together.
- **A section may hang on another table's rows.** A furniture behaviour is a section of a furni's
  definition: its row is the definition that holds the section, its key the classname, and an
  item whose furni is missing waits under `ContentNames.Furni`. The owner of that table says
  what arrived (`IPackRetry.ArrivedAsync`) once its own write is over, never inside it:
  the retry writes through the same service, and would wait for the write that called it.
- **An item's files lie beside the list, and the section reads them.** A
  `JsonContentSection` whose items come with files overrides three members: `ReadFilesAsync`
  puts what tells each file from another into the item (a chat style's bitmaps, each as a hash
  of its pixels), `FilesOfAsync` writes the files of the rows a new pack takes, and
  `FileValueOf` leaves what the files say out of the list. `WriteAsync` reads the bytes from the
  batch's `Folder`, the pack's `content/`, so the ledger and a waiting item hold a hash and
  never a file.
- **A table Habbo's releases also fill keeps Habbo's rows.** The section refuses to write over
  a row that is Habbo's, whatever the install was asked to replace
  (`ChatStyleService.HabboStyleIdsAsync`, a furni `habbo_furniture` has, a bundle whose source
  is not an upload).
- **A file several rows stand on is an item of its own.** A furni's bundle is not part of the
  furni's value: every colour of the furni is drawn from it, and a changed file would read as
  so many changed furni. It has its own section and ledger rows, installed before the rows that
  use it. A section whose items are files alone extends `FileContentSection`
  (`AssetBundleContentSection`, `ImageContentSection`): it says the key a path has and
  how a file is hashed, and reads and keeps the files.
- **What staff arrange is left out of what is compared** (`Compared`). A catalog page's parent
  is where it is first put, not what it is: the section hashes the value without it, so a page
  staff moved is not taken for one they changed, and an update does not move it back. It is also
  what staff are shown of both where the hotel differs from the pack.
- **An item that is several rows is saved whole or not at all.** A catalog page is the page and
  its offers. The section groups them as one step of the editor's history and undoes that step
  when an offer is refused, since half a page would read back as a page staff changed.
- **A section whose pack may be the whole table can delete** (`IPruningContentSection`). Only then does the
  install offer to delete what the pack no longer has, and only the rows the ledger says the pack
  gave and that are still as given are handed to `RemoveAsync`. It has a dry run too: the plan names only
  the rows the section would really delete.
- **What a section ends an install with is its `InstalledAsync`.** It is called once every
  section of the pack has written and deleted, for each section the install added, changed or
  deleted a row of, and never on a plan. The catalog's sections publish there when the install
  asked. A failure there is reported as the section's error, and its rows stay.
- **What players come to own is made once** (`Updates` false). A room is its owner's the moment
  it is built, so the ledger's row is all that is asked of it afterwards: the item is unchanged
  while the row exists and removed when it does not, and its value is never read back, hashed or
  compared.
- **Rows without a key of their own are not listed** (`Listed` false). `ReadAsync` answers only
  the rows named by id, never the whole table and never by a pack's key, so nothing of the
  hotel's is adopted; a new pack is given ids. Such a row has no value until it is packed:
  `WritePackAsync` reads the rows it is handed, and is the one place a whole room is exported.
- **What staff choose for an install reaches the section** as `PackInstallOptions`, on the
  batch and in `MissingAsync`. A choice that must hold for what is installed later (whose the
  rooms are) is kept with the pack's row, since a furni that arrives brings no staff
  member to ask; a choice for this install alone (building without the missing furni) is not.
- **A write that can't be found again is recorded whatever became of the caller.** The ledger
  saves what a real write made without the request's cancellation, and a section that makes one
  costly thing an item (a room) answers for each, a failed or stopped one as refused, rather
  than throwing away the ones already made. A room nobody recorded would be built a second time.

`Turbo.Tests/Packs/ContentSectionsTests.cs` runs every section over its real editor: what one
hotel packs, an empty hotel installs and then holds the same. Add a new section to it. A
section that needs more than an editor around it has that round trip in a class of its own
(`FurnitureContentTests` and `FurnitureBehaviourContentTests`, over the furni library and the
bundle store; `AssetFileContentTests`, over the asset folder; `ChatStyleContentTests`, over the chat style service and its bundle;
`RoomContentSectionTests`, over the room copy service; `CatalogPageContentTests`, over the
catalog's editor and its picture store).

## Routes

Under `/api/admin/packs`, for staff with `admin.content.view`:

| Route | Does |
| --- | --- |
| `GET /` | The packs the hotel has, and whether the caller may install any |
| `POST /plan` (form: the zip as `file`, the install's options as JSON in `options`) | The report of what installing the zip would do, with nothing installed |
| `POST /install` (the same form) | Installs it, and answers the same report |
| `GET /installed/{key}` | One pack and what the hotel holds of it |
| `POST /installed/{key}/plan`, `/installed/{key}/install` (the install's options) | The same from the files the server keeps |
| `GET /sections` | The sections this server installs, whether the caller may install and pack each, and whether its rows are `listed` |
| `GET /sections/{name}` | The hotel's rows of one section, to choose from: `key`, `name` and `parent`; none for a section that is not listed |
| `POST /make/plan` (`content`: sections, each with optional `keys`) | What a pack of those rows would hold, with nothing made: `sections` with their rows, each `for` the row that uses it or null when it was chosen, and `named`, what they use that the pack only names |
| `POST /make` (the same `content`, and `key`, `name`, `version`, `author`) | The pack, as its zip. Rooms take ids as their `keys`, and need them |

An install's options, each of which may be left out:

| Option | Is |
| --- | --- |
| `choices` | What staff chose where the hotel differs, by section and then item: `{ "achievements": { "ACH_Snow": false } }`. True takes the pack's value, false leaves the hotel as it is |
| `roomOwner` | The player its [rooms](#rooms) are built for: left out, whoever was named before; empty, the hotel's owner again |
| `roomsWithoutMissingFurni` | Builds its rooms without the furni, clothing, effects and pets the hotel lacks |
| `catalogParentId` | The id of the hotel's page its new [catalog pages](#catalog-pages) go under when their items name none |
| `publishCatalog` | Publishes the catalog once, at the end of an install that added, changed or deleted a page or the front page |
| `prune` | Deletes the catalog pages it gave before and no longer has |

Only `roomOwner` is remembered. An item's `outcome` in a report is one of `given`, `adopted`, `kept`, `waiting`,
`refused`, `removed`, `updated`, `unchanged`, `dropped` (no longer in the pack, its row left) and `pruned`
(deleted for that reason). One staff are to choose over has a `conflict` too (`staff-changed`, `hotels-own` or
`staff-removed`), with `hotelValue` and `packValue`.

Installs, made packs and everything refused are in the command log. A plan that goes through is not, since it
changes nothing.
