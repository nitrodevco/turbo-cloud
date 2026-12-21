using System.Collections.Generic;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The categories of one navigator tab a room may be put in, under the tab's name as the hotel's
/// texts give it: the room categories its owner files it under (All Rooms), or, with
/// <c>Public</c>, the Public tab's categories staff put rooms in. The staff picks block is not one
/// of them: a room is in it by its staff pick switch.
/// </summary>
public sealed record RoomCategoryGroup(
    string Tab,
    bool Public,
    IReadOnlyList<RoomCategoryItem> Categories
);
