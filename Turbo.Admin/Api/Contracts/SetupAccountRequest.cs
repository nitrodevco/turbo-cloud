namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Picking the username of the hotel's owner, on their setup link: its token, the name, and whether
/// they are the player the hotel already has of it.
/// </summary>
public sealed record SetupAccountRequest(string Token, string? Name, bool IsExisting = false);
