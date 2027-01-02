---
title: "Chat styles come in content packs: a plugin's chatstyles/ folder is no longer read"
date: 2027-01-01
pr: turbo-cloud@027df0ccb, turbo-cloud@e40e4e4a6
breaks: yes
who: "plugins and themes with a chatstyles/ folder."
---

**What**: chat bubbles are a section of a content pack, `content/chat-styles.json`, with each style's bitmaps
in `content/chat-styles/<assetId>/` (`docs/packs.md`, *Chat styles*). They are saved when the pack is
installed: a style the hotel has drawn the same is adopted, and one that differs is staff's to choose over.
A style whose look came from Habbo's client is never written over by a pack. A bitmap that is no
image is reported in the plan.

**Breaks plugins**: the `chatstyles/` folder is no longer read, and a plugin brings no chat bubbles. Those it
gave the hotel before stay.

**Action**: `docs/upgrading.md`, *Chat styles come in packs*. In short: move `chatstyles/chatstyles.json` to
`content/chat-styles.json` and each `chatstyles/<assetId>/` to `content/chat-styles/<assetId>/` in a folder
with a `pack.json`, and install its zip on the Packs page. Styles from another hotel come as a pack made with
**Make a pack**.
