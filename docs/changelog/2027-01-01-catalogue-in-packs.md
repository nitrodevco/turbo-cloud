---
title: "The catalogue and furniture can come in packs: catalog pages, their pictures, the front page, furni and their bundles are plugin content"
date: 2027-01-01
pr: turbo-cloud@027df0ccb
breaks: no
who: "authors of packs with furni or catalog pages, and plugins that implement IAssetBundleStore."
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

**Breaks plugins**: only one that implements `IAssetBundleStore`, which has a new member,
`HashOf`. `IContentSection` has new members (`Prunes`, `Compared`, `PlanRemovalAsync`,
`InstalledAsync`), each with a default, so a section that implements it compiles as it is.

**Action**: none. To bring a catalogue from another hotel, make a pack of it with **Make a pack**
on the Plugins page, and raise `Turbo:Plugin:MaxUploadBytes` for a whole catalogue with its
pictures. Importing Habbo's from a capture, and a page's **Safe from imports**, stay as they are.
