namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Habbo's pictures to take in, by name: a catalog picture's as the pages give it, the image
/// library's by its path under it.
/// </summary>
public sealed record HabboPicturesRequest(string[]? Names);
