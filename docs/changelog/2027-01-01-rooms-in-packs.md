---
title: "Rooms move between hotels in packs: a room is a file in a plugin's content/rooms/ folder, and a room's Export makes a pack of it"
date: 2027-01-01
pr: turbo-cloud@1c8a31f29
breaks: yes
who: "staff who export rooms on the panel, scripts that call the room copy route, and plugins that implement IContentSection or override MissingAsync."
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

**Breaks plugins**: `GET /api/admin/rooms/{id}/copy` is removed, and exporting a room now needs
`admin.plugins.view` and `admin.plugins.manage` beside `admin.rooms.export`. **Rooms → Import**
and its routes stay as they are. `IContentSection` has two new members, `Updates` and `Listed`;
`WritePack(rows)` is `WritePackAsync(rows, ct)`; and `MissingAsync` takes the install's
`PluginContentOptions`. The migration `AddPluginContentRoomOwner` adds one column at startup.

**Action**: `docs/upgrading.md`, *Rooms are exported as packs*. In short: a section over
`JsonContentSection<TItem>` that overrides `MissingAsync` adds the `options` parameter; one that
implements `IContentSection` itself also answers `true` from `Updates` and `Listed` and returns
its files from `WritePackAsync`.
