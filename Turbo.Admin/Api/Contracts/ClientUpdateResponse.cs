using System;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Where the hotel's packet ids stand: the revision spoken, the revision of rotated ids waiting
/// for a client built with them, when those are spoken while the warning counts down, whether the
/// hotel has a deploy address and a build token, and whether the caller may change any of it.
/// </summary>
public sealed record ClientUpdateResponse(
    string Revision,
    string? PendingRevision,
    DateTime? ActivatesAtUtc,
    bool DeployConfigured,
    bool BuildTokenConfigured,
    bool CanManage
);
