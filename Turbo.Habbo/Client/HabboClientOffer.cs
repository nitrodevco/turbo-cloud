namespace Turbo.Habbo.Client;

/// <summary>
/// What an environment's <c>clienturls</c> names as its HTML client: the release and its address,
/// both null when it serves none, or why it could not be asked.
/// </summary>
public sealed record HabboClientOffer(string? Version, string? Url, string? Error);
