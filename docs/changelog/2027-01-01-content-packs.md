---
title: "Content packs: a zip of data for the hotel's own tables, installed on the panel's Packs page"
date: 2027-01-01
pr: turbo-cloud@e40e4e4a6, turbo-admin@16b66e8
breaks: no
who: "anyone who shares hotel data between hotels; hotels whose deploy replaces the server's folder; hotels that scripted the room model import."
---

**What**: a content pack is a `pack.json` and a `content/` folder, with one JSON list a section: texts,
room layouts, the navigator, currencies, the catalog's root, and the sections of the other entries of this
day (`docs/packs.md`). It is not a plugin. Staff install it on the **Packs** page, where a plan first shows what
would become of each item, and its rows are the hotel's from then on: nothing to turn off, roll back or
uninstall. Rows are written through the editors the panel uses, and a ledger remembers which the pack gave.

Installing a newer version brings those rows up to it. Where staff changed one, the pack's value goes in, and
where the hotel has its own row or deleted one, the hotel stays as it is; the plan lists each with both values
first, and staff can choose the other way. An item that names something the hotel lacks waits, and is given by
itself when the furni or the page it waited for arrives. Nothing is installed as the server starts. **Make a
pack** writes the hotel's own rows into a pack for another hotel.

`ICatalogEditService.CreateRootAsync` makes a catalog's root. An event category is known by its number, as the
client titles it: `NavigatorEventCategoryRequest` takes a `Number` for a new one.

**Removed**: the room model import and export (`GET /api/admin/content/room-models/export`,
`POST .../import`) and `Turbo:Admin:RoomModelsImportMax`: models move between hotels in a pack.

**Action**: `docs/upgrading.md`, *Content packs*. In short: keep the `packs/` folder
(`Turbo:Packs:Directory`) across deploys, as the Ploi scripts do.
