namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A build token the hotel has just made and saved. This answer is the only time it is shown:
/// the setting that holds it is a secret, never read out again.
/// </summary>
public sealed record ClientBuildTokenResponse(string Token);
