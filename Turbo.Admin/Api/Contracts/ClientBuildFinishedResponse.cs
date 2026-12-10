namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What a finished build's report did: whether the server now counts down to the build's ids
/// (false when it already speaks them), and the seconds players are warned for.
/// </summary>
public sealed record ClientBuildFinishedResponse(bool Activating, int ReloadNoticeSeconds);
