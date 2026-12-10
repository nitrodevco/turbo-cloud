using System;

namespace Turbo.Admin.ClientUpdates;

/// <summary>Where a client update stands, as the panel shows it.</summary>
/// <param name="Revision">The revision the server speaks.</param>
/// <param name="PendingRevision">The revision of the rotated ids waiting for a client; null when none wait.</param>
/// <param name="ActivatesAtUtc">When the pending ids are spoken, while the warning counts down.</param>
/// <param name="DeployConfigured">Whether the hotel has a deploy address.</param>
/// <param name="BuildTokenConfigured">Whether a client build has a token to read the manifest with.</param>
internal sealed record ClientUpdateStatus(
    string Revision,
    string? PendingRevision,
    DateTime? ActivatesAtUtc,
    bool DeployConfigured,
    bool BuildTokenConfigured
);
