# No-code: themes and patches in the panel

- [Introduction](#introduction)
- [A data plugin](#a-data-plugin)
    - [Chat bubbles](#chat-bubbles)
    - [Windows of its own](#windows-of-its-own)
- [Style properties (theme.json)](#style-properties-themejson)
- [The base theme (habbo) and extends](#the-base-theme-habbo-and-extends)
- [In the panel](#in-the-panel)
- [Themes made in the panel, and where edits land](#themes-made-in-the-panel-and-where-edits-land)
    - [A theme's texts](#a-themes-texts)
- [The hotel's own data plugin](#the-hotels-own-data-plugin)
- [Who gets which theme](#who-gets-which-theme)
- [Live reload](#live-reload)
    - [Replacing audience resolution](#replacing-audience-resolution)
- [Replacing the theme-file provider](#replacing-the-theme-file-provider)
- [Not yet](#not-yet)

## Introduction

A theme, a recolour or a hidden button needs no C#. This page is what a hotel owner does in the
admin panel, and what a theme author puts in a folder. The patch format itself is nitro-next
`docs/template-patches.md`; the framework model is `docs/extensions.md` §4.5-4.6.

## A data plugin

A plugin with no C# source (none of the files its manifest's `Sources` names, `server/**/*.cs`
by default: `docs/plugin-loading.md`) is a **data plugin**: its files are all it has. It is installed, turned off and on, updated, rolled back and uninstalled from the Plugins page
as any plugin is, and it runs no code - not on the server, and not in the client either (a
`client/src/` in it is never built, and no `.js` file is served). Of its `wwwroot/`, clients get
its `src/` and its patch file, nothing else (`docs/client-modules.md` §3).

```
plugins/mytheme/
  manifest.json            { "Name": "My theme", "Key": "mytheme", "Version": "1.0.0", "Author": "me" }
  theme.json               its style properties (below)
  wwwroot/
    template-patches.json  its window patches, listed for clients without naming it (patches/<hash>)
    src/                   every file clients load, each by its path here (/gamedata/plugins/mytheme/<path>)
      windows/welcome.json a window of its own, as data (below), listed for clients without naming it
      frame.png            files its patches and styles name ("frame.png")
      styles/pixel.woff2   a font its text.fonts names ({ "Pixel": "styles/pixel.woff2" })
  gamedata/
    external_texts.txt     its phrases (key=value), editable by staff; a theme's are its look (below)
    external_variables.json
  content/
    room-models.json       data it gives the hotel for good: room layouts, navigator tabs, currencies...
    chat-styles.json       its chat bubbles (below)
    chat-styles/
      mytheme_plane/       one folder per bubble, by its asset id: chat_bubble_base.png, ...
    furniture.json         furni of its own, and
    bundles/furniture/     the .nitro each is drawn from (docs/packs.md, Furniture)
```

`content/` is the one folder whose data stays when the plugin is turned off: it is written into
the hotel's own tables as the plugin is installed, and is the hotel's from then on. A data plugin
with nothing but `content/` is a **pack** (`docs/packs.md`).

### Chat bubbles

A theme's chat bubbles need no code. They are content (`docs/packs.md`):
`content/chat-styles.json` lists them, each with:

- its `clientStyleId`, the number the client knows the bubble by. It is the item's key.
- its `assetId`. The folder `content/chat-styles/<assetId>/` holds its bitmaps, by the client's
  file names: `chat_bubble_base.png`, `chat_bubble_pointer.png`, `selector_preview.png`,
  `chat_bubble_color.png`, `icon.png`, `chat_bubble_emblem.png`,
  `chat_bubble_emblem_multiline.png`.
- its `regPoints`, the client's object: `scale9`, `pointerY`, `faceXY`, `textFieldMargins`, ...
- who may speak with it: `clubOnly`, `staffOnly`, `ambassadorOnly`, `purchasable`, `system`,
  `staffOverrideable`, `allowHtml`, `notification`. Each is off unless given.

The bubbles are saved when the plugin is installed or updated, not each time it loads. They are
saved as the panel saves one (Appearance > Chat bubbles) and built into the hotel's chat bundle,
once for them all. What becomes of each follows the rules every section has
([Packs](packs.md#what-becomes-of-each-item)):

- A bubble the hotel has none of is added. One whose asset id another style has is refused.
- A bubble the hotel has under that client id, drawn otherwise, stays the hotel's.
- A bubble the plugin gave follows the plugin's next version, bitmaps included, until staff
  change it. Staff's change then stays.
- A bubble Habbo's client draws is never written over
  ([Packs](packs.md#chat-styles)).

A bitmap that is no image, or a style without a `clientStyleId` or an `assetId`, is reported in
the install's plan and left out; the other styles are read.

```json
// Comments and trailing commas are allowed.
[ { "clientStyleId": 39, "assetId": "mytheme_plane", "clubOnly": true,
    "regPoints": { "scale9": { "x": 7, "y": 7, "width": 37, "height": 9 }, "pointerY": 21 } } ]
```

### Windows of its own

A theme can bring windows the game does not have - a welcome card, a rules dialog - with no code:
each `wwwroot/src/windows/<name>.json` is one, a Habbo window template with what its buttons do and where
players open it from (the format is nitro-next `docs/template-patches.md`, "Windows as data"). While
the plugin is loaded each is listed for clients in `templates.windows` by `<plugin key>/<name>`, and
the link `window/<plugin key>/<name>` opens it from a notice, a hotel view button, a catalogue page or
a habbo page. In the panel: **Theme studio > New window** (an info card, a dialog, a list, tabs, blank,
or a copy of a window of the game), then its card above the preview - title, a me menu entry or a
toolbar icon, what each button does (close it, open another window or a link, show a page) - and the
studio's editors for how it looks. Admin API:
`GET /plugins/{key}/windows`, `PUT /plugins/{key}/windows/{name}` (the whole file; refused with what is
wrong when no client could draw it: a template without its size or elements, an element without a
tag or its rect, a button naming no element (or showing none), a link that is no in-client link, an entry without its
caption or icon), `DELETE /plugins/{key}/windows/{name}`; `admin.plugins.manage`, written to the
command log. **Make a plugin** packages them with the rest of the theme.

## Style properties (`theme.json`)

Named, typed values a theme's patches read, so staff change a colour once instead of in every op:

```json
{ "styles": {
    "frame.header": { "type": "color", "default": "#6b6861", "group": "Windows", "label": "Window header" },
    "frame.art":    { "type": "image", "default": "frame.png", "overlay": "habbo-window-manager-com/theme-habbo-frame-frame-default" },
    "purse.width":  { "type": "number", "default": 180, "min": 100, "max": 400 }
} }
```

| `type` | Staff type | Clients get |
| --- | --- | --- |
| `color` | `#rrggbb` (or `#aarrggbb`) | the `0xAARRGGBB` number a patch's `color` is |
| `number` | a number, within `min`/`max` | the number |
| `image` | an upload, or a url | its address; with `overlay`, also the hotel's `asset.overlays` entry of that bitmap |
| `font`, `text` | text | the text |
| `position` | `x,y` (`84,153`) | `{ "x": 84, "y": 153 }`, what a root patch's `position` and `frame.overrides` take |

A patch names one as a value: `{ "element": "help_button", "set": { "color": "${style:frame.header}" } }`
(the whole value, so a colour stays a number), or inside text: `"caption": "${style:shop.name}'s shop"`.
`${style:otherkey:name}` reads another plugin's. Clients get the values in the merged variable
`templates.styles` (`{ "mytheme:frame.header": 4285229153 }`): the theme brings its defaults, and
the hotel's own entries are staff's changes, kept in the variables' history and kept when the theme
is updated.

A property can also name where else its value goes, so it restyles something with no patch at all:

- `overlay` (an image): the library bitmap it stands in for, its `asset.overlays` entry.
- `variable`: a variable themes add entries to and the path in it, `[ "frame.overrides", "catalog",
  "color" ]`. One of `frame.overrides`, `loading.screen`, `text.styles.overrides`, `text.fonts`,
  `text.overrides`, `asset.overlays`, `asset.bundles.templates.overrides`, `templates.patches`,
  `templates.windows`, `templates.styles`. A colour goes there as
  `#rrggbb`, anything else as clients get it. An entry the theme's own `external_variables.json` gives
  stays its own.

A property with `"default": null` gives clients nothing until staff set it: the client draws its own.

## The base theme (`habbo`) and `extends`

Turbo ships Habbo's own look as a theme: `habbo`, the style properties hotels change most, each with
no default (`Turbo.Gamedata/Plugins/Themes/habbo/theme.json`). With no change a client draws exactly
as without it.

| Group | Properties | Goes to |
| --- | --- | --- |
| Windows | `window.frame`, `window.framePlain`, `window.header`: frame 3 (64x64) and its untinted pieces, header 3 (6x20), the art of the catalogue, inventory, navigator and most windows | `asset.overlays` |
| Catalogue, Navigator | `catalog.color`, `catalog.position`, `navigator.color`, `navigator.position` | `frame.overrides` |
| Purse | `purse.frame`: border 9 (15x16) | `asset.overlays` |
| Fonts | `font.text`, `font.title`: the font of the windows' text and titles | `text.styles.overrides` |
| Loading screen | `loading.background`, `loading.backgroundImage`, `loading.logo`, `loading.text`, `loading.textColor`, `loading.bar` | `loading.screen` |

A theme says `"extends": "habbo"` (or the key of another theme) and gets every property of it that it
does not name again. Naming one again changes only the fields it gives, so a theme sets Habbo's
catalogue colour and art with defaults alone:

```json
{ "extends": "habbo", "styles": {
    "catalog.color": { "default": "#b0452c" },
    "catalog.position": { "default": "330,110" },
    "window.frame": { "default": "catalog-frame.png" },
    "purse.frame": { "default": "purse-border.png" }
} }
```

The hotel's own plugin extends `habbo`, so the **Theme studio**'s Theme settings list these with no theme file:
staff restyle the hotel's frames, colours, fonts and loading screen from the panel. A theme that
extends another plugin needs it installed; one that extends in a circle is refused.

## In the panel

Everything a theme author changes is under one sidebar section, **Appearance**; the Plugins page
links to it. Its **Themes** entry holds the theme studio, the themes and the editors below, each a
tab along the header of the others; **Chat bubbles** stands beside it. Every editor there saves into the theme staff are **working on** (below): this hotel's
own by default.

- **Appearance > Themes**: every plugin that is a theme (the hotel's own always) as a tree under the
  base theme `habbo`, each under the theme it `extends`, with its status (Live, In development, Off,
  or its plugin's state when it is not loaded), who gets it in a few words, and how many style
  properties it has (and declares itself) and staff changed. **Edit** opens it in the Theme studio;
  its **More** has the rest: **Work on it** (the theme the editors save into, tinted in the list),
  **Who gets it** (below), Preview as this theme, its images, its template patches (brought into
  sight under the themes), **Duplicate**, **Make a plugin** (a zip of it for another hotel, below),
  and turning its plugin off or on. Admin API: `GET /plugins/themes`. **New theme** makes one
  (below). Under the themes are every template patch players' clients are given (below), and the
  **Working on** picker is in the page's header.
- **Theme studio > Theme settings** (the theme is picked at the top right of the studio's header,
  the same tree): an area picker (the
  `theme.json` groups; the base theme's say what each restyles) over each style property as a
  picker (colour, number, image upload, font), with **Reset** and a "changed" mark. Reset says
  whose default it goes back to: **Habbo's own** for one the base theme declares, or the theme's
  that named a default again (each property's `origin` in `GET /plugins/{key}/styles`, beside the
  theme's `extends`). Saving writes the hotel's entry; **Preview** reloads the embedded client, which
  reads the new values as it starts. An uploaded image is kept in the hotel's own data plugin
  (below), so updating the theme keeps it; **Pick an uploaded image** uses one from its Images. A
  property standing in for a skin's art (the window frames', the title bars', the purse's: an image
  style with an `overlay`) is not changed in Theme settings: it and Changes link to its skin under
  the studio's Skins, where it is replaced.
  A style with no default says "Habbo's own". Every appearance save says who has it: "saved - live
  for N players now", the players online whose look it is part of (Live reload, below).
- **Appearance > Images** (a theme picker, the theme you work on by default; uploads land in the theme shown): the images in its `wwwroot/src/styles/` (the hotel's:
  `plugins/hotel/wwwroot/src/styles/`). Upload a PNG, GIF, JPEG or WebP (at most 2 MB, checked by its
  content; one of the same name is replaced) and copy its **Path** (`styles/tab0.png`: what a patch's
  `asset` and an image style take, its path in `wwwroot/src/`, resolved against the plugin's served files) or its **Address**
  (what a variable such as `asset.overlays` takes). Uploading and removing need
  `admin.plugins.manage` and go to the command log. Admin API: `GET`/`POST /plugins/{key}/images`
  (form field `file`, optional `name`), `DELETE /plugins/{key}/images?path=styles/x.png`.
  **Fonts**, beside them: upload a WOFF2, WOFF, TrueType or OpenType file (at most 2 MB, checked by
  its content) and clients load it as the family its file name says (`pixel.woff2` is `pixel`) before
  their first text: the hotel's `text.fonts` entry `{ "pixel": "<its address>" }`. A **font** style
  property (the base theme's Text and Window titles) then offers it beside the faces the client
  ships. Admin API: `GET`/`POST /plugins/{key}/fonts` (form field `file`, optional `name`),
  `DELETE /plugins/{key}/fonts?path=styles/pixel.woff2` (the family goes with it). A theme plugin
  names its own fonts in its `gamedata/external_variables.json` `text.fonts`, each a path in its
  `wwwroot/src/`, as its overlays are.
- **Appearance > Themes**, under the themes: the template patches by who made them - the theme
  worked on (this hotel's own by default), then each plugin
  (its `wwwroot/template-patches.json`, read through `GET /plugins/{key}/template-patches`; turn the
  plugin off or on there) - each with how many players' clients report it applied / unmatched /
  ineffective (a clash beside them; a report is put beside the patch whose op names the element it
  is about), and an **outdated** line when its window or an element it names is gone from the
  client the hotel runs. The hotel's own patches: make one, edit its
  ops as JSON (checked as it is saved: an op names its `element` and does one of `set`, `remove`,
  `insert`, `move`, `wrap`, `bind`, `arrange`), turn it off without losing it, or remove it. The client's alt-click inspector
  ("copy patch") gives JSON that pastes straight in. A window's frame - its colour, style and where
  it first opens - is one patch on its root: `{ "element": "", "set": { "color": 4288688176,
  "position": { "x": 84, "y": 153 } } }`; a window the client draws without a template is named by
  its frame id instead of a template (`wired-setup`, listed in the client's `skins.json`). A `bind` op
  gives an element a value per window or per row of a list - the catalogue's tabs an icon each - with
  `${ctx.<key>}`, `${item.<key>}` (with `"items": true`), `${text.<key>}` and `${style:<name>}` filled as
  the client draws it, once (they do not nest: `${text.icon.${item.index}}` names no text); the check
  refuses an unknown field or placeholder and one inside another, and a relative `asset` is one
  of the hotel's own served files (nitro-next `docs/template-patches.md`, "A binding as data").
  An `arrange` op moves and sizes an element once the window is laid out, as a module's
  `api.templates.arrange` does: each of `x`, `y`, `width`, `height` a number or a formula over
  `${<element>.<measure>}`, `${window.<measure>}` and `${ctx.<key>}` (`${catalog.header.image.y} + 83`,
  `${ctx.hasHeaderImage} ? 290 : 0`); the check refuses an unknown field, function or measure and a broken
  formula with the client's own sentence, and one longer than 500 characters, nested deeper than 32
  (brackets, calls, choices, signs) or calling with more than 16 values (nitro-next `docs/template-patches.md`,
  "An arrangement as data").
  **Test**, under the ops, shows the window's element tree with them applied before saving: what each
  op changes, and each one naming an element the window lacks (clients would report it unmatched).
- **Outdated**, at the top of Themes: when a patch names a window or an element gone from the
  client's `template-index.json` (a client update renamed or removed it), the page says how many
  before any player's client reports them unmatched, each with why, and **Show only them**
  (`?show=outdated`) lists just those: the working-on theme's patches that are on, and those of
  plugins that are on. Elements a patch adds itself (`insert`, `wrap`) count as there.
- **Appearance > Texts**: the texts windows show, by window (pick one; every text key it shows with
  the text players see, edited in place) or by what they say (type "Earnings" to find
  `earnings.title`, with the windows showing it).
- **Theme studio**, a bitmap picked (on the canvas or in Layers): **Look > Picture** shows the
  picture the window draws of its own - its `asset_uri`, a bitmap of the client's template bundles
  named `<library>-<asset>` (`habbo-toolbar-com-purse_icon`) - greyed and marked *own* while the
  theme changes none. Picking one opens on every bitmap of the bundle the window's template is in
  (its library's; the window manager's for a theme's own window), read where the client loads it
  (`asset.bundles.templates`), with the theme's uploaded images and an upload beside them. A
  bundle's bitmap is written as the template names one, `{ "element": "<key>", "set": { "vars": {
  "asset_uri": "habbo-toolbar-com-purse_icon" } } }`: the client keeps a name there as it stands,
  where a `bind`'s relative `asset` is read beside the theme's files. A theme's own image is bound
  over the window's code, `{ "element": "<key>", "bind": { "asset": "styles/coin.png" }, "override":
  true }`. A window whose code sets the picture itself draws its own over an `asset_uri`: give that
  one an image of the theme's.
- **Theme studio > Skins** (a section on the left, under Windows; the theme worked on picked at the
  top right): the skins by part, grouped (windows, buttons, boxes, scrollbars...), each part opening
  to its styles. A part picked draws its styles on the studio's canvas, on the same dotted board as a
  window, as players see them (tinted, nine-sliced, replaced art included); a style picked is drawn in
  each of its states, and the inspector's Design shows all of it: what the part is, its style, tint,
  states and how much of its art is replaced; **Sprites**, each with its size, nine-slice and the
  `asset.overlays` key that replaces it, to **Replace** or give back (Habbo's again); and **Drawn by**,
  folded, the windows drawing it, each opening in the studio. **Every picture**, at the top of Skins:
  every sprite of the theme sheet by part, the replaced ones alone at a click; an image dropped on one
  (or picked from it) replaces it. A window's patches, with what clients report of them and other
  plugins' patches on it, head the studio's Changes tab, over everything else the theme changes. The panel reads the client's windows and skins from its own files: `template-index.json` (the Theme studio's windows) and `skins.json`, which the client's build
  writes beside its page (nitro-next `docs/template-patches.md`, "The skin map"), through
  `GET /api/admin/client/windows/index` and `/api/admin/client/windows/skins` (`admin.plugins.view`; read beside
  `Turbo:Admin:ClientPreviewUrl`, else `ClientLoginUrl`, and kept 10 minutes, `?fresh=true` reads them
  again: the studio's **Sync**). **Upload a set** (Every picture) replaces many sprites at once: pick files,
  a folder or a zip, and each file is matched to a sprite by its name - the sprite's own
  (`theme-habbo-frame-3-frame-3-default.png`) or the skin and part (`frame-3-plain.png`,
  `button-0-hovering.png`, `border-9.png` for a one-sprite skin; a name two sprites take is no match) -
  in a review table (matched, unmatched, a later file for the same sprite, and a size that is not the
  sprite's, which a nine-slice would cut wrongly) with the art drawn in the window's preview before
  anything is saved. **Apply** uploads the matched files into the chosen plugin's images and writes
  every overlay in one change: `PUT /plugins/{key}/overlays` `{ "overlays": { "<library>/<asset>":
  "<url>" | null } }` (`admin.plugins.manage`, one command log line), every entry checked before any
  is written; a sprite the base theme declares as an image style (the window frames, the purse) is
  set through that style, so a theme's reset gives it back.
- **Appearance > Themes > a theme's More > Make a plugin** (the theme worked on's template patches,
  under the themes, have it too): a zip of it under a new key, name and version, ready
  to install on another hotel. A theme's package carries this hotel's style values as its defaults
  (and the images uploaded for them); the hotel's own plugin's carries its enabled patches, its
  images, and a `theme.json` that extends `habbo` with the base theme's values staff changed. A
  package can also carry the hotel's own rows as `content/`, chosen in the dialog under **Hotel
  data** (`POST /plugins/{key}/package` with `content`: the sections, each with the keys chosen
  or all of its rows). The Plugins page's **Make a pack** makes one of those rows alone:
  `docs/packs.md`, "Making a pack from a hotel".
- **Gamedata > Texts**, filtered to a plugin: the phrases it brought, each marked when staff changed
  it from the plugin's default, with the default beside it to put back. A label's text key is in
  its caption: the client's alt-click inspector copies a label as a patch whose `caption` is
  `"${earnings.title}"`, and `earnings.title` is the key to edit (or to give in a plugin's
  `gamedata/external_texts.txt`). In the Theme studio, a picked element's **Text** shows the key its
  caption links, with a link mark in the field while the texts have that key; typing offers the
  texts that say it (by words or key), and picking one, or typing its key whole, makes the caption
  `${key}`. Words no text holds are kept as the element's own caption; typed over a linked key, they
  can instead become that text's new words in the theme, everywhere it shows.
- **Installing** one needs `admin.plugins.manage` only, not `admin.plugins.install`: it runs no
  code. That holds while its files are data (JSON, text, Markdown, images, fonts); one bringing texts or
  variables needs `gamedata.manage` as well, and one with a `content/` folder the node of each
  section it brings (`docs/admin-panel.md`, "Installing a package").

## Themes made in the panel, and where edits land

**Appearance > Themes > New theme** makes a theme as a data plugin of its own: a name, a key, and the
theme it starts from - Habbo's own (`habbo`), this hotel's, or any installed theme - which it
`extends`. The server writes `plugins/<key>/` as a package would install it - `manifest.json` (no sources),
`theme.json` `{ "extends": "<parent>", "styles": {} }`, an empty
`wwwroot/template-patches.json` and `wwwroot/src/styles/` - and loads it. **Duplicate** makes a copy of a
theme as this hotel has it (what **Make a plugin** packages: its files, the hotel's values of its
styles as its defaults, the images uploaded for them) under a new key, with its patches' names. Both
need `admin.plugins.manage` and go to the command log. Admin API: `POST /plugins/themes`
`{ "key", "name", "extends": "habbo" | <theme> | null, "copyOf": <theme> | null }`.

Creation and duplication reserve the key while they build a complete theme in
`plugins/.theme-staging/`, outside plugin discovery. Publication moves the complete directory into
place and loads it under the plugin manager's reload gate. Another creation or package install
for that key (including a different spelling of its case) is refused while publication is in
progress. Newly appeared plugins are checked again before publication. Copy, cancellation or
load failure removes only the operation's own staged or published files so the key can be retried;
if cleanup fails, it is logged and the original error is returned. An operation marker detects a
folder replaced by an outside writer so rollback leaves that replacement alone. These guarantees
coordinate operations on one host; external filesystem writers, multiple server processes sharing
the folder, and crash recovery are not covered by a filesystem transaction.

The panel's **Working on** picker (at the top right of the Theme studio's and the Themes page's
headers, with the folder it writes) is where staff edits land, XenForo's
development mode: one choice for every editor, kept in the browser, `hotel` by default. The Theme
studio keeps a theme's unsaved changes in the browser too, as they are made: another theme picked, a
link followed away or the page reloaded, they are offered back (**Bring them back** or **Discard**)
when the studio opens on that theme again, with a warning naming the windows saved since. Working on
a theme, its edits are written into its own files and the theme is loaded again:

- a style property: its default in the theme's `theme.json` (an inherited one is named again with
  only its `default`; **Reset** takes it away, back to the parent's), an image by its path in the
  theme's `wwwroot/src/` - `PUT`/`DELETE /plugins/{key}/styles/{name}?target={key}`, an image upload
  `POST /plugins/{key}/styles/{name}/image?target={key}`. Without `target` (or `target=hotel`) the
  change is this hotel's value, as above;
- a window patch: the theme's `patches.json` (names, on/off) and the `wwwroot/template-patches.json`
  clients load - `GET`/`POST /plugins/{key}/patches`, `DELETE /plugins/{key}/patches/{id}` (the
  hotel's own are `key` `hotel`; the list's `base` is where clients load the plugin's files, which
  the panel's preview reads a draft's relative pictures against). A theme whose patches were
  written by hand lists those of its file, each named by its window, until the first save;
- images and fonts: its `wwwroot/src/styles/`; a font's family and a skin set's bitmaps
  (`PUT /plugins/{key}/overlays`) its `gamedata/external_variables.json` `text.fonts` and
  `asset.overlays`, each by its own path (a bitmap an image style stands in for: that style's default);
- texts: its `gamedata/external_texts.txt` - `GET`/`PUT /plugins/{key}/texts` `{ "texts": { "<key>": "<text>" | null } }`
  (`admin.plugins.manage`, one command log line; a key is one line up to its first `=`, a text one
  line, `
` for a break). The hotel's own texts stay Gamedata > Texts'.

### A theme's texts

A theme's `gamedata/external_texts.txt` is part of its look, not given to the hotel: clients drawing
the theme get them in the merged variable **`text.overrides`** `{ "<key>": "<text>" }` (only the
theme's own keys, never a copy of the hotel's texts) and lay them over the hotel's texts at start. A
key staff changed on Gamedata > Texts is the hotel's: the hotel has a text for it that isn't Habbo's
as last taken in (or Habbo has none of it), and the theme's text of that key is left out as the
variables are written - a text staff save takes it away at once. A key the hotel has no text of, or
still has Habbo's, shows the theme's. Two themes of a chain giving one key: the nearer one's (the theme's
over the one it extends). A plugin that is no theme still gives the hotel the texts it has none
of, as before; a theme that gave the hotel texts before it was one takes back those staff left as
they were when it loads (staff's edits stay the hotel's).

Only a data plugin's files are written; a plugin with code is its author's to change, and refused.
The theme's **Make a plugin** is then its package, with every change in it, for another hotel to
install.

## The hotel's own data plugin

What staff make is kept as a plugin too: the folder `plugins/hotel/` (key `hotel`), made the
first time something is saved. `patches.json` holds staff's patches with their names and whether
they are on; `wwwroot/template-patches.json` is what clients load (the enabled ones), served at
`/gamedata/plugins/hotel/patches/<hash>` as every plugin's is; `wwwroot/src/styles/` holds uploaded
images and fonts, and `wwwroot/src/windows/` its windows. It is listed on the Plugins page like any other, and turning it off takes every
staff patch away at once.

## Who gets which theme

A theme is a plugin with a `theme.json` (the hotel's own `hotel` always is one). Like XenForo's
styles, each has a **status**, may be the hotel's **default**, and may be **chosen by players**;
nothing of it is a setting, it is the hotel's data (`gamedata_themes`, `player_themes`), changed on
**Appearance > Themes** (**Who gets it**, `admin.plugins.manage`, audited) or
`PUT /api/admin/plugins/themes/{key}/audience`.

| Status | Who draws it |
| --- | --- |
| **Live** | everyone, when it is the default (or there is no default, as before themes had an audience); a player who chose it, when players may choose it |
| **In development** (a theme no one set) | its **audience** only: the players and permission groups it names (a group held by inheritance counts), and staff with `appearance.themes.preview` who choose it or open **Preview as this theme** |
| **Off** | nobody, but as the theme one that reaches them extends |

- **A new theme starts in development.** One made in the panel (**New theme**, **Duplicate**) or
  newly installed has no row, so it reaches no player, only staff who may preview themes, until
  staff set it Live. The themes a hotel had before themes had an audience (2026-10-26) were every
  player's: when it upgrades, `scripts/sql/upgrade-old-rows.sql` leaves a marker, and the next start,
  its plugins loaded, gives each theme then loaded a Live row and takes the marker away.
- `habbo` (Habbo's own look) and `hotel` (the hotel's own) are always Live: every chain ends in
  them, so neither can be put in development or off.
- A client draws one theme's **chain**: the theme and every theme it `extends`, plus every plugin
  that is no theme (a client module's patches). The hotel's own entries of the merged variables are
  the `hotel` theme's, so they are drawn only where `hotel` is in the chain (its template library
  addresses, `asset.bundles.templates.overrides`, always).
- A session's theme is, in order: a development theme the player chose and may have, a development
  theme whose audience they are in, the theme they chose while it may be chosen, the default.
- The external variables every client loads are the default's. While any theme is in development or
  may be chosen, they also name `theme.session.url` (the gamedata host's `/gamedata/theme`): before
  it connects the client posts `{ "ticket": "<its login ticket>", "theme": "<staff's preview>" }`
  there (the ticket is looked at, not used up) and gets `{ theme, variables, choices, chosen }`;
  `variables` are its theme's merged variables, built once per theme, or null when they are the
  file's own. A client never takes the address from its page's query: the ticket goes there.
- **Choosing**: the client's **Other settings** lists **Hotel default** and the themes the player
  may choose; picking one sends the Turbo named message `turbo.theme.choose { key }` (answered
  `turbo.theme.chosen { key, ok, message }`, `docs/plugin-messages.md`). A kept choice is followed
  by the player's new look, `turbo.theme.changed`, sent to them alone (Live reload, below), and the
  client draws it with no reload: the login used up the page's ticket, so a reload would not log in.
- **Preview as this theme** opens the client page with `?theme=<key>`: honoured for that load for a
  player who may have the theme.

## Live reload

A change to the look a player draws reaches their client as it is saved, with no reload: a theme's
or a data plugin's style values, patches, images, overlays and fonts (saved in the panel, or a data
plugin's file changed on disk, below), the hotel's own entries of them, the hotel's texts, who
gets which theme (status, the default, an audience), and a player's own choice of theme. Not
Habbo's: a Turbo feature, over a Turbo named message.

- Every such change ends in the client's variables or texts being built again; a moment later
  (200 ms, a burst is one) the server works out each online player's theme again and its **look**:
  the merged variables of its chain (`templates.patches`, `templates.windows`, `templates.styles`,
  `asset.overlays`, `frame.overrides`, `text.styles.overrides`, `text.fonts`, `text.overrides`,
  `loading.screen`, `asset.bundles.templates.overrides`) and the hotel's texts address
  (`gamedata.urls.externalTexts`),
  named by a **revision** (a hash of them).
- A player whose look's revision is not the one their client draws - the one it was given before it
  connected (`/gamedata/theme`), the last one sent, or else the default's as of the last time - is
  sent `turbo.theme.changed { theme, revision, url }` (`docs/plugin-messages.md`). Everyone else is
  sent nothing: a change to a theme reaches only the players whose chain has it; a change to the
  hotel's texts or a plugin that is no theme reaches everyone.
- **A player's choice** changes no file: once it is kept, `turbo.theme.choose`'s handler works out
  that player's look alone (`IThemeLiveReload.SendLookAsync`) and sends it as above when their
  client draws another.
- The client reads `url` (`GET /gamedata/theme/live/<revision>`: `{ theme, variables }`, the same
  for good, so cached for good; the newest 64 looks are kept) and draws what changed over what is
  open (nitro-next `docs/template-patches.md`, "Live reload"); its room session is untouched.
- **Saving** in the panel then asks `GET /api/admin/plugins/themes/live` (`admin.plugins.view`), which sends
  a change not sent yet and answers `{ players, online, at }`: the players the last change was sent
  to, of those online. That is the save line's "live for N players now".
- **A data plugin's files on disk** (a plugin with no C# source, in the plugins folder or
  `Turbo:Plugin:DevPluginPaths`, with their subfolders): a change to any file that is no code file
  reloads that plugin, `Turbo:Plugin:DebounceMs` after the last of a burst, and so reaches the players
  drawing it.
- Each silo sends its own players the changes made on it.

### Replacing audience resolution

A host replaces `IThemeAudiences` after the content module's registrations. That interface
requires `IThemeResolver`; its default DI alias resolves the same audience singleton. Live reload
uses only batch resolution, never the concrete audience provider. `ResolveAsync` receives every
online player and their accepted preview request (null without one) and returns the default and
one permitted theme per player. It rechecks permissions and saved choices without owning client
display state. Preserve batch reads rather than calling session initialization for every player.

Both session initialization and live reload use the host's singleton `IThemeClientState`.
Replacement audience providers inject it and call `NoteDrawn` in `SessionAsync` with the accepted
preview request (null when rejected) and `Look.Revision` from the same `ThemeViewAsync` result
used for the session variables.
Live reload compares that revision, records updates there, and forgets offline players. Keeping
a second private tracker would break that comparison. Existing callers need no changes;
implementers follow `docs/upgrading.md`, "Theme audience providers (2026-10-28)".

## Replacing the theme-file provider

The built-in content module registers `IThemeFileService` for theme variables, revisioned looks
and file-invalidation notifications. It extends `IGamedataFileService`; the default registration
aliases that base interface to the same singleton so file reads and theme invalidation share one
cache. Audience selection and live reload depend on the capability, not `GamedataFileService`.

A host replacing this provider registers its `IThemeFileService` implementation after the
content module's registrations. The base file-service alias then resolves that implementation
too. Replacing only `IGamedataFileService` does not replace the theme capability. The replacement
must preserve content revisions, retained look lookup and invalidation notifications. This is a
host DI capability; it does not add a second plugin lifecycle or make theme-audience policy
replaceable by itself.

`ThemeViewAsync` returns one `ThemeView`: the complete revisioned `Look` and its `SessionVariables`
projection. Session initialization consumes this pair once, so invalidation between two separate
reads cannot make tracking describe variables the client was not given. The built-in provider
shares one materialization cache across this method, `ThemeVariablesAsync` and `ThemeLookAsync`.
The session projection stays null for the requested default theme; otherwise it contains the merged
entries without the external-text URL. The complete look includes that URL when present. Null and
an empty named theme chain are separate cache identities, preserving their different selection rules.

Replacement providers must produce the pair from one build, without an independent-read fallback.
Revision hashing and bounded retained-look lookup stay with the provider. Variables-only calls do
not retain revisions; a subsequent view/look request retains that cached build. See `docs/upgrading.md`,
"Theme-file providers (2026-10-28)". This pairs the two projections; it does not add transactional
publication across concurrent database and plugin-file edits or guarantee one build under overlapping
cold requests.

## Not yet

- A template library a theme swaps whole (`asset.bundles.templates.overrides`) and the loading
  screen reach a player at their next load: live reload sends them, the client reads them as it starts.
- Changes made on another silo reach the players on this one at their next load.
- Working on a theme, **Chat bubbles** still saves the hotel's own, and the studio's Skins show
  the hotel's skin replacements.
- One language per hotel: texts are the hotel's external texts, so "per language" is per hotel.
