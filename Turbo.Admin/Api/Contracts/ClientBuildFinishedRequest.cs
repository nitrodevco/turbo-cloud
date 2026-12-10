namespace Turbo.Admin.Api.Contracts;

/// <summary>A client build saying it is published, and the manifest revision it was built with.</summary>
public sealed record ClientBuildFinishedRequest(string? Revision);
