using Orleans;

namespace Turbo.Primitives.Players.Snapshots;

/// <summary>
/// What a paid name change costs a player and what stands in its way, as client build 116 shows
/// it in its window: the first blocking reason wins (banned, the days left, no Habbo Club, the
/// reserved names at the limit).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PaidNameChangeOfferSnapshot
{
    /// <summary>Whole days until the player may change their name again; 0 when they may now.</summary>
    [Id(0)]
    public required int CooldownDays { get; init; }

    /// <summary>How many old names a player may keep reserved; 0 for any number.</summary>
    [Id(1)]
    public required int ReservedNamesLimit { get; init; }

    [Id(2)]
    public required int CreditsPrice { get; init; }

    [Id(3)]
    public required int ActivityPointsPrice { get; init; }

    [Id(4)]
    public required int ActivityPointType { get; init; }

    /// <summary>The player may not change their name (no <c>name.change</c> permission).</summary>
    [Id(5)]
    public required bool Banned { get; init; }
}
