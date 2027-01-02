---
title: "The Import page takes any file, and makes clothing of a clothing bundle"
date: 2027-01-01
pr: turbo-cloud@cb20af1d4
breaks: yes
who: "plugins that call IAssetBundleService.UploadFileAsync, and authors of clothing."
---

**What**: the panel's **Import** page takes a pack or any single file, and shows what would become of it before
anything is kept (`docs/admin-panel.md`, *Import*). A clothing bundle dropped in by itself gets a form that makes
the piece players wear. `IGamedataClothingService` does the same for a plugin: `ReadAsync` says what a bundle
draws, `MakeAsync` makes its pieces, and `ListUnwornAsync` lists the bundles without one.
`IAssetBundleService.ReadFileAsync` says what a file is without keeping it.

**Breaks plugins**: `IAssetBundleService.UploadFileAsync` takes `replaceHabbo`. Without it a file of a Habbo
bundle's name is refused with an `ArgumentException`; it used to replace Habbo's.

**Action**: pass `replaceHabbo: true` where replacing Habbo's file is meant, else `false`: `docs/upgrading.md`, "Uploading
over Habbo's files".
