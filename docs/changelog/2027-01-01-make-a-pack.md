---
title: "Make a pack brings what its rows use"
date: 2027-01-01
pr: turbo-cloud@9523af62a
breaks: yes
who: "scripts that list a section's rows or make a pack through the admin API, plugins that call `IPacks`, and staff who export rooms with the hotel's own furni in them."
---

**What**: **Make a pack** is a page of its own, where staff tick furni, clothing, catalog pages, chat bubbles,
rooms or any other content, found by name. What the rows use of the hotel's own goes into the pack with them: a
furni its bundle and behaviour, a clothing furni its piece and that piece's bundles, a catalog page its furni,
currencies and pictures, a room its furni. What is Habbo's or every hotel's is only named. The page shows all of
it before the zip is made. A section says what its rows use with `UsesAsync`, and what staff are shown of one with `LabelOf`.

**Breaks plugins**: `IPacks.KeysAsync` is `PackableRowsAsync`, which answers names beside the keys, and
`MakeAsync` takes what the new `DraftAsync` answers. `GET /api/admin/packs/sections/{name}` answers `rows` in place
of `keys`. `POST /api/admin/packs/make` takes what it took, and its pack may hold more than was asked for: whoever
makes one needs the node of those sections too. `POST /api/admin/packs/make/plan` answers what a pack would hold.

**Action**: read `rows[].key` where a script read `keys`. Staff who export rooms with the hotel's own furni in them
need `admin.gamedata.view` beside `admin.rooms.export`.
