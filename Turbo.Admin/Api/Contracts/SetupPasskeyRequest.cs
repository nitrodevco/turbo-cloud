namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Asking for the passkey prompt of a setup link: its token, and the Discord account to link when it
/// is finished, if any, so one that can't be is refused before the prompt.
/// </summary>
public sealed record SetupPasskeyRequest(string Token, string? DiscordId = null);
