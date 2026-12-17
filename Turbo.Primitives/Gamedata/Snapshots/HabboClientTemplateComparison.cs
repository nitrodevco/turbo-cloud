using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// What taking in one waiting library of Habbo's HTML client would change of the hotel's window
/// templates: the hotel's bundle of it against the one the release would be built into. A library
/// waits because Habbo changed anything in it, so one may change nothing here
/// (<see cref="AssetCompareResult.StampOnly"/>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record HabboClientTemplateComparison
{
    [Id(0)]
    public required string Library { get; init; }

    [Id(1)]
    public required HabboClientTemplateChange Change { get; init; }

    [Id(2)]
    public required AssetCompareResult Result { get; init; }

    /// <summary>Why a copy could not be read: the hotel's bundle, or the release's library.</summary>
    [Id(3)]
    public string? Problem { get; init; }

    /// <summary>The release the hotel's bundle was built from, when it says.</summary>
    [Id(4)]
    public string? StampBefore { get; init; }

    [Id(5)]
    public string? StampAfter { get; init; }

    [Id(6)]
    public ImmutableArray<AssetWindowDiff> Windows { get; init; } = [];

    /// <summary>The other files that differ (its images), up to a limit: <see cref="EntriesChanged"/> counts them all.</summary>
    [Id(7)]
    public ImmutableArray<AssetEntryDiff> Entries { get; init; } = [];

    [Id(8)]
    public int EntriesChanged { get; init; }
}
