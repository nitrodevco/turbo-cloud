namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Whose setup link it is, whether finishing it replaces passkeys they already have, and whether they
/// have a Discord account linked; without one, the page offers to link theirs.
/// <paramref name="NeedsAccount"/> on the link of the hotel's owner, who is nobody yet: they pick
/// their username first.
/// </summary>
public sealed record SetupInfoResponse(
    string PlayerName,
    bool ReplacesExisting,
    bool DiscordLinked,
    bool NeedsAccount
);
