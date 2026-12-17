using System;
using Orleans;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>
/// What a resolution furni shows: told to it by <c>IPlayerResolutionGrain</c>, which holds its
/// owner's resolutions, through <c>IRoomGrain.InteractWithItemRemotelyAsync</c>, never by a
/// client.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ShowResolutionInteraction : FurnitureInteraction
{
    /// <summary>One of <see cref="ResolutionStates"/>.</summary>
    [Id(0)]
    public required int State { get; init; }

    /// <summary>The badge of the level reached, who reached it and when; empty in any other state.</summary>
    [Id(1)]
    public string BadgeCode { get; init; } = "";

    [Id(2)]
    public string PlayerName { get; init; } = "";

    [Id(3)]
    public string Date { get; init; } = "";

    /// <summary>When a resolution it runs is over; null in any other state.</summary>
    [Id(4)]
    public DateTime? EndsAtUtc { get; init; }
}
