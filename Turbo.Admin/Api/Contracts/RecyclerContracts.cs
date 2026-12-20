using System.Collections.Generic;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The recycler's prize table as staff see it: its levels, lowest first, each with its prizes,
/// and the prizes of levels the table has no odds for (<c>Unlevelled</c>), which no recycle
/// gives until their level is added. <c>CanManage</c> says whether the viewer may change it.
/// </summary>
public sealed record RecyclerTableResponse(
    List<RecyclerLevelItem> Levels,
    List<RecyclerPrizeItem> Unlevelled,
    bool CanManage = false
);

/// <summary>
/// A level of the prize table: its number, which the client names it and picks its star by, and
/// its odds, one recycle in that many (the lowest level takes every recycle no higher one took).
/// </summary>
public sealed record RecyclerLevelItem(int Id, int Level, int Odds, List<RecyclerPrizeItem> Prizes);

/// <summary>
/// A prize of a level: the furni's classname and, when the hotel has that furni, the name
/// players see it by. One the hotel does not have (<c>Known</c> false) is kept and left out of
/// what the recycler gives until it does.
/// </summary>
public sealed record RecyclerPrizeItem(int Id, int Level, string Furni, bool Known, string? Name);

/// <summary>A level to add or change. A level keeps its number; only its odds change.</summary>
public sealed record RecyclerLevelRequest(int? Level, int? Odds);

/// <summary>A prize to add to a level, or to move to another, by the furni's classname.</summary>
public sealed record RecyclerPrizeRequest(int? Level, string? Furni);
