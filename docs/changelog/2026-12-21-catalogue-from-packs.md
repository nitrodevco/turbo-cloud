---
title: "The catalogue and furniture come from packs: catalog pages, their pictures, the front page, furni and their bundles are plugin content, and the Catalog page's Import tab is removed"
date: 2026-12-21
pr: turbo-cloud@027df0ccb
breaks: yes
who: "staff who import Habbo's catalogue on the panel, scripts that call /api/admin/catalog/import or send safeFromImports, and plugins that set CatalogPageDraft.SafeFromImports, name admin.catalog.import, call HabboClassNamesByNumberAsync or implement IAssetBundleStore."
---

**What**: a plugin's content may hold furni (`content/furniture.json`), the bundles they are
drawn from (`content/bundles/furniture/<name>.nitro`), catalog pages with their offers
(`content/catalog-pages.json`), the pictures those pages show (`content/catalog-images/`) and
the front page's featured items (`content/catalog-front-page.json`); `docs/packs.md`,
*Furniture* and *Catalog pages*. A furni or bundle Habbo has is never written by a plugin. A
page is found by its link key and saved whole with its offers; one that sells furni the hotel
lacks waits and is made with the last of them. A new page goes under the page it names, else
the page staff pick in the plan, else a new tab. The plan can publish the catalog at the end of
the install, and delete the pages the plugin gave before and no longer has, when they are still
as given (after a catalog backup). A section may end an install in `InstalledAsync`, called once
every section is done.

**Breaks plugins**: the Catalog page's **Import** tab is removed, with
`POST /api/admin/catalog/import` and `/import/preview`; a capture file is no longer read. The
node `admin.catalog.import` is removed, and so is **Safe from imports**:
`CatalogPageDraft.SafeFromImports`, `safeFromImports` in `/api/admin/catalog/pages`, and the
column `catalog_pages.safe_from_imports`, dropped by the migration
`DropCatalogPageSafeFromImports` at startup. `TurboDbContext.HabboClassNamesByNumberAsync` is
removed. `IAssetBundleStore` has a new member, `HashOf`. `IContentSection` has new members
(`Prunes`, `Compared`, `PlanRemovalAsync`, `InstalledAsync`), each with a default, so a section
that implements it compiles as it is.

**Action**: `docs/upgrading.md`, *The catalogue comes from packs*. In short: bring a catalogue
from Habbo or another hotel as a pack, made with **Make a pack** on the Plugins page; drop the
`SafeFromImports` argument and the `admin.catalog.import` node; look a classname up in
`habbo_furniture` instead of `HabboClassNamesByNumberAsync`; raise
`Turbo:Plugin:MaxUploadBytes` for a whole catalogue with its pictures.
