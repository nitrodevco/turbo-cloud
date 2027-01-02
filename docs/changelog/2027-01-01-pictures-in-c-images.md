---
title: "Catalog pictures and badges are in c_images"
date: 2027-01-01
pr: turbo-cloud@50d12aadb, nitro-next@84a66c30e
breaks: yes
who: "plugins that name a catalog picture's or a badge's file or address themselves, or call IAssetBundleStore."
---

**What**: catalog pictures and icons are kept and published in `c_images/catalogue`, and badges in
`c_images/album1584`. They were in `images/catalog`, `images/catalog-icons` and `images/badges`; the
server moves a hotel's files when it starts. `ImageLibraryPaths` has the folders, and its `OwnerOf`
says which kind keeps a path under `c_images/`. `ClientImageVariables` names the variables of the
library's folders.

**Breaks plugins**: a path or address with one of the old folders in it finds nothing.
`IAssetBundleStore` takes a name only for the kind that keeps it: a badge's ends in `.gif`, and a
`LibraryImage` can't be one of the catalog's pictures or a badge.

**Action**: see `docs/upgrading.md`, "Catalog pictures and badges".
