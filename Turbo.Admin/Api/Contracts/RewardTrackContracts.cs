using System;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A track in the panel's list: when players get it (<see cref="Live"/> = on and within its
/// dates now) and how much it holds.
/// </summary>
public sealed record RewardTrackListItem(
    string Id,
    string Theme,
    bool Enabled,
    DateTime? StartsAt,
    DateTime? EndsAt,
    bool Live,
    bool HasPremium,
    int Tasks,
    int Levels,
    int Prizes,
    int MaxPoints
);

/// <summary>The tracks in their new order; any not named keep their order after them.</summary>
public sealed record RewardTrackOrderRequest(string[]? TrackIds);

/// <summary>The furni a furni prize gives here: its definition id and class name.</summary>
public sealed record RewardTrackPrizeFurni(string PrizeId, int DefinitionId, string Name);
