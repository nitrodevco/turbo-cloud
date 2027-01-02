---
title: "Packs bring any file the client loads: badges, every picture of c_images and sounds"
date: 2027-01-01
pr: turbo-cloud@df551e803
breaks: no
who: "authors of packs with badges or pictures, and plugins that implement IContentSection."
---

**What**: a pack's `content/c_images/` holds any file of the client's image library at its path there: badges
(`album1584/<code>.gif`), catalog pictures and icons (`catalogue/`), quests', notices' and every other picture.
`content/sounds/` holds trax samples, and `content/bundles/` takes the room's own libraries (`room`, `template`)
beside furniture (`docs/packs.md`, *Pictures and sounds*). A file the hotel has, Habbo's included, stays until staff
choose the pack's. Catalog pictures need `catalog.manage`, every other picture `gamedata.manage`.

An achievement that waited for its badge's picture is given when the picture arrives, in a pack or as an
upload. A badge in the hotel's own asset folder counts, whatever `Turbo:Achievements:BadgeAssetUrl` answers.

**Breaks plugins**: none. An `IContentSection` may override the new `InstallNodes` and `InstallNodesOf` when its
items are changed with more than one node.

**Action**: none.
