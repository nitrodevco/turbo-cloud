---
title: "Rooms move between hotels in content packs, and a room's Export makes a pack of it"
date: 2027-01-01
pr: turbo-cloud@1c8a31f29, turbo-cloud@e40e4e4a6
breaks: yes
who: "staff who export rooms on the panel, and scripts that call the room copy route."
---

**What**: a room is a file in a pack's `content/rooms/` folder (`docs/packs.md`, *Rooms*), in
the room copy format the panel exported before. Installing the pack builds each room once,
for the player the plan names or else the hotel's owner, and never writes over it: a newer
version and a second install leave a built room alone, and one staff deleted stays deleted unless
they ask for it back. A room that names furni the hotel lacks waits and is built as the last of them
is made, or at once without them when the plan's tick says so. Whose the rooms are is kept with the
pack, so a room built weeks later goes to the same player. A room's **Export** button opens Make a
pack with the room chosen, and Make a pack takes rooms by id. The file names the room's navigator
category (`room.categoryName`), and a pack may bring that category itself.

**Breaks plugins**: `GET /api/admin/rooms/{id}/copy` is removed, and exporting a room now needs
`admin.content.view` beside `admin.rooms.export`. **Rooms → Import** and its routes stay as they are.

**Action**: `docs/upgrading.md`, *Rooms are exported as packs*. In short: a script that called the copy
route uses `POST /api/admin/packs/make` with the section `rooms` and the room's id.
