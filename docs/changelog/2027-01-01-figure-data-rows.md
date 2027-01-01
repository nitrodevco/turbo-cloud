---
title: "Figure data is rows: gamedata_figure_records is gone, and a taken number is never shared"
date: 2027-01-01
pr: turbo-cloud@4a2b40591, turbo-admin@70cca77
breaks: yes
who: "plugins that call IGamedataFigureService.GetPalettesAsync or read gamedata_figure_records, anything that holds a piece's or a colour's number from Habbo's file, and every hotel (a migration that drops a table)."
---

**What**: the hotel's colours, kinds of clothing, pieces and parts are rows of their own
(`figure_palettes`, `figure_colors`, `figure_set_types`, `figure_sets`, `figure_set_parts`,
`figure_parts`), and every one kept its number (`docs/gamedata.md`, *Numbers*). A piece or a
colour of Habbo's whose number the hotel took for one of its own becomes a row under one of the
hotel's own numbers and is never merged into the hotel's. A part of an uploaded clothing library
gets a number of the hotel's own, and the library is stored with its pictures renamed to it. The figure map is built from the part rows, so no two libraries list the same
part, and a clothing furni's `customparams` are kept in the hotel's numbers.

**Breaks plugins**: `IGamedataFigureService.GetPalettesAsync` returns a `FigurePalettesSnapshot`
(the palettes are its `Palettes`). `gamedata_figure_records` is dropped. `FigureImportItem` has
`HotelKey`. A piece's or a colour's number in the hotel can differ from the number in Habbo's
file.

**Action**: `docs/upgrading.md`, *Figure data is rows*. In short: read `.Palettes`, read figure
data through `IGamedataFigureService` or `IFigureDataProvider`, and take a piece's number from
the hotel, not from Habbo's file. A hotel backs its database up and runs
`Turbo.Main migrate --allow-destructive` (the same run as for `MoveEffectAndPetNumbersToRows`). An
uploaded clothing library that redrew a part another library also draws no longer takes that
part over: upload it under the other library's name to replace it.
