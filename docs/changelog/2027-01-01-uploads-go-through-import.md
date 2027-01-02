---
title: "Every upload goes through the Import page"
date: 2027-01-01
pr: turbo-cloud@ba24f96e2
breaks: yes
who: "scripts that upload through the admin API, and plugins that keep a bundle with `IAssetBundleService.UploadAsync`."
---

**What**: the panel's **Import** page is the one place a file is brought in. It takes rooms and the chat
bubbles' library beside packs, bundles, pictures, sounds and captures. The upload windows of the Library,
Catalog > Images, the media library and the broken assets are gone, and so are the import pages of rooms, the
catalog and the reward tracks. Their buttons lead to Import, which is told what the missing file is to be kept
as. A file of Habbo's is only replaced when staff tick it: the old windows replaced it without asking.

**Breaks plugins**: removed are `IAssetBundleService.UploadAsync`, `IGamedataFurnitureService.DraftFromBundleAsync`, and
the admin routes `POST /assets/bundles`, `POST /assets/broken/badge-picture`, `POST /catalog/images`,
`POST /catalog/icons`, `POST /media` and `GET /gamedata/furniture/draft/{bundle}`. `GET /packs` no longer answers
`maxUploadBytes`.

**Action**: `docs/upgrading.md`, *Uploads go through Import*. In short: a bundle goes to
`POST /api/admin/assets/upload`, a picture or a sound to `POST /api/admin/import/files` with its path.
