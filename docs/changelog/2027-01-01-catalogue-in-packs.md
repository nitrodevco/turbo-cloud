---
title: "The catalogue and furniture can come in packs: catalog pages, their pictures, the front page, furni and their bundles"
date: 2027-01-01
pr: turbo-cloud@027df0ccb
breaks: no
who: "authors of packs with furni or catalog pages, and plugins that implement IAssetBundleStore."
---

**What**: a content pack may hold furni (`content/furniture.json`), the bundles they are
drawn from (`content/bundles/furniture/<name>.nitro`), catalog pages with their offers
(`content/catalog-pages.json`), the pictures those pages show (`content/c_images/catalogue/`) and
the front page's featured items (`content/catalog-front-page.json`); `docs/packs.md`,
*Furniture* and *Catalog pages*. A furni or bundle Habbo has is never written by a pack. A
page is found by its link key and saved whole with its offers; one that sells furni the hotel
lacks waits and is made with the last of them. A new page goes under the page it names, else
the page staff pick in the plan, else a new tab. The plan can publish the catalog at the end of
the install, and delete the pages the pack gave before and no longer has, when they are still
as given (after a catalog backup).

**Breaks plugins**: only one that implements `IAssetBundleStore`, which has a new member,
`HashOf`.

**Action**: none. To bring a catalogue from another hotel, make a pack of it with **Make a pack**
on the Packs page. Importing Habbo's from a capture, and a page's **Safe from imports**, stay as they are.
