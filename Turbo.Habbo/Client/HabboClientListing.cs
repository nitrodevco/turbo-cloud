namespace Turbo.Habbo.Client;

/// <summary>
/// A release's <c>native-release.json</c>: the id it gives the release, and its <c>app.asar</c> -
/// the address, beside the listing, and the size and SHA-256 the file must have.
/// </summary>
public sealed record HabboClientListing(
    string? ReleaseId,
    string Archive,
    long Size,
    string Sha256
);
