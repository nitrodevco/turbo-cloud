namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The furnidata fields to put Habbo's values back in (<c>canputstuffon</c>, <c>recyclable</c>,
/// ...), on the definitions of <c>ids</c>; without ids, on every definition Habbo has.
/// </summary>
public sealed record HabboValuesRequest(string[]? Fields, int[]? Ids);
