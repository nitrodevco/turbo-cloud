---
title: "Chat styles are plugin content: content/chat-styles.json replaces a plugin's chatstyles/ folder, and the bundle file import is removed"
date: 2026-12-21
pr: turbo-cloud@027df0ccb
breaks: yes
who: "plugins and themes with a chatstyles/ folder, staff who take in a habbo-free-flow-chat-com bundle file on Sync & publish, and plugins that call IChatStyleService.ImportBundleAsync."
---

**What**: a plugin's chat bubbles are `content/chat-styles.json`, with each style's bitmaps in
`content/chat-styles/<assetId>/` (`docs/plugin-data.md`, *Chat bubbles*). They are saved when
the plugin is installed, with the ledger's rules: a style the hotel has as the plugin drew it is
adopted, one staff changed is kept as the hotel's, and the plugin's bubbles are taken back with
its data. A style whose look came from Habbo's client is never written over by a plugin. A
bitmap that is no image is reported in the install's plan.

**Breaks plugins**: the `chatstyles/` folder is no longer read, on load or at install.
`POST /api/admin/content/chat-styles/import` and **Take in a bundle file** are removed, and so is
`IChatStyleService.ImportBundleAsync`. Installing a plugin with chat styles needs
`content.manage`.

**Action**: `docs/upgrading.md`, *Chat styles are plugin content*. In short: move
`chatstyles/chatstyles.json` to `content/chat-styles.json` and each `chatstyles/<assetId>/` to
`content/chat-styles/<assetId>/`, raise the plugin's version and install it. Styles from another
hotel come as a pack made with **Make a pack**.
