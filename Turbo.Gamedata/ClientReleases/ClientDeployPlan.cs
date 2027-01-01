using System.Collections.Generic;
using Turbo.Database.Entities.ClientReleases;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>What one job does to the hotel's client.</summary>
internal sealed record ClientDeployPlan
{
    /// <summary>The release to publish.</summary>
    public required ClientReleaseEntity Release { get; init; }

    /// <summary>Every target, each published to.</summary>
    public required IReadOnlyList<ClientPublishTargetEntity> Targets { get; init; }

    /// <summary>Whether it goes live with new ids and a new key; without, with the ones spoken now.</summary>
    public required bool Shuffle { get; init; }
}
