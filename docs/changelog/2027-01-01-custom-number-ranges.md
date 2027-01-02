---
title: "What is the hotel's own is numbered where Habbo is not: furni from 50000, clothing from 20000, effects from 500"
date: 2027-01-01
pr: turbo-cloud@a46d04054, turbo-cloud@13ba50ce0, turbo-admin@779f717
breaks: yes
who: "plugins that call IGamedataFurnitureService.ImportAsync or IGamedataImportJobs.StartAsync, that read FigureKindsSnapshot.NextSetId, FigurePalettesSnapshot.NextColorId or ChatStyleList.NextId, or that count on an uploaded library keeping its file's number."
---

**What**: what staff make and what packs bring gets a number from a range Habbo does not use, so a
later release of Habbo's finds its own numbers free (`docs/gamedata.md`, *The hotel's own numbers*):
floor and wall furni from 50000, clothing pieces and parts 20000 to 99998, clothing colours 5000 to
9999, effects 500 to 9999, achievements from 50000, pet types 100 to 999 and chat bubbles 500 to
999. A full range refuses what needs a number. What a hotel already has keeps its number.

Taking in Habbo's furniture reports a **clash** for a classname a furni of the hotel's own already
has, and leaves it out until staff say it is Habbo's item. A saved outfit holds as long a figure as
a player may wear, 279 characters; it was 100.

**Breaks plugins**: `IGamedataFurnitureService.ImportAsync` and `IGamedataImportJobs.StartAsync` take
the clashes to merge as Habbo's. `NextSetId`, `NextColorId` and `NextId` are null when their range
is full. An uploaded effect, pet or clothing library is stored renamed to the hotel's numbers, so
its file's number names it no longer. The migration `WidenOutfitFigure` widens one column at
startup.

**Action**: pass the definition ids staff ticked, or an empty list, to the two import calls. Read the
number of an uploaded effect, pet or part from the hotel (its bundle's `Ids`), and name furni by
classname.
