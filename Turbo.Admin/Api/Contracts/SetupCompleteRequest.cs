using System.Text.Json;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Finishing a setup link: the passkey just made, what to call it, and the Discord account to link to
/// the player, if they gave one.
/// </summary>
public sealed record SetupCompleteRequest(
    string Token,
    string CeremonyId,
    JsonElement Credential,
    string? PasskeyName,
    string? DiscordId = null
);
