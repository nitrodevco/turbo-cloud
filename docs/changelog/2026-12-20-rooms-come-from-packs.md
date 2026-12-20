---
title: "Rooms move between hotels in packs: a plugin's content/rooms/ folder replaces the panel's Rooms → Import page and the room copy routes"
date: 2026-12-20
pr: turbo-cloud@1c8a31f29
breaks: yes
who: "staff who import or export rooms on the panel, scripts that call the room copy routes, and plugins that implement IContentSection, override MissingAsync or replace IOwnerBootstrap."
---

**What**: a room is a file in a plugin's `content/rooms/` folder (`docs/packs.md`, *Rooms*), in
the room copy format the panel exported before. Installing the plugin builds each room once,
for the player the plan names or else the hotel's owner, and never builds it again: an update,
a second install and a rollback leave a built room alone, and one staff deleted stays deleted.
A room that names furni the hotel lacks waits and is built as the last of them is made, or at
once without them when the plan's tick says so. Whose the rooms are is kept with the plugin
(`plugin_content.room_owner`), so a room built weeks later goes to the same player. A room's
**Export** button opens Make a pack with the room chosen, and Make a pack takes rooms by id.
The file names the room's navigator category (`room.categoryName`), and a pack may bring that
category itself. Uninstalling a plugin keeps every room it built.

**Breaks plugins**: the panel's **Rooms → Import** page is removed, with
`POST /api/admin/rooms/copies/preview`, `POST /api/admin/rooms/copies` and
`GET /api/admin/rooms/{id}/copy`, and `canImportRooms` in `GET /api/admin/auth/me`. Exporting a
room now needs `admin.plugins.view` and `admin.plugins.manage` beside `admin.rooms.export`.
`IContentSection` has two new members, `Updates` and `Listed`; `WritePack(rows)` is
`WritePackAsync(rows, ct)`; and `MissingAsync` takes the install's `PluginContentOptions`.
`IOwnerBootstrap` has a new member, `FindOwnerAsync`. The migration
`AddPluginContentRoomOwner` adds one column at startup.

**Action**: `docs/upgrading.md`, *Rooms move between hotels in packs*. In short: to import a
room file, put it in a folder as `content/rooms/<name>.json` beside a `manifest.json`, zip it
and install it on the Plugins page. A section over `JsonContentSection<TItem>` that overrides
`MissingAsync` adds the `options` parameter; one that implements `IContentSection` itself also
answers `true` from `Updates` and `Listed` and returns its files from `WritePackAsync`. A
plugin that replaces `IOwnerBootstrap` implements `FindOwnerAsync`.
