namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What staff decided about a release's clashes: the ids of the hotel's definitions that are
/// Habbo's furni of the same classname, to take Habbo's values. Any other clash is left out.
/// The body may be missing.
/// </summary>
public sealed record FurnitureImportRequest(int[]? TakeAsHabbo);
