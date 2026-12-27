using System.Collections.Generic;
using Turbo.Database.Entities.ClientReleases;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>What one job does to the hotel's client.</summary>
internal sealed record ClientDeployPlan
{
    /// <summary>The release to publish; null when the hotel's client is only built elsewhere.</summary>
    public required ClientReleaseEntity? Release { get; init; }

    /// <summary>Every target, each published to; empty without a release.</summary>
    public required IReadOnlyList<ClientPublishTargetEntity> Targets { get; init; }

    /// <summary>Draw new ids and a new key first.</summary>
    public bool Shuffle { get; init; }

    /// <summary>Change to the waiting ids when some wait; without it the client gets the ones spoken now.</summary>
    public bool TakeWaiting { get; init; } = true;

    /// <summary>Have the client that is built elsewhere built, and wait until it says it is published.</summary>
    public bool CallHook { get; init; }
}
