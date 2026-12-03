using System;
using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// What taking in the chat styles of Habbo's HTML client would do now, before anything is written:
/// the styles its chat library has that the hotel lacks, those whose look it would update, and
/// those the hotel changed itself that Habbo has drawn anew since, which keep the hotel's look
/// unless told to replace it.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ChatStyleClientPreview
{
    /// <summary>The release of Habbo's HTML client the hotel builds from.</summary>
    [Id(0)]
    public required string Version { get; init; }

    /// <summary>The release the chat styles were last taken from; null when they never were.</summary>
    [Id(1)]
    public string? TakenVersion { get; init; }

    /// <summary>When the chat styles were last taken from the client; null when they never were.</summary>
    [Id(2)]
    public DateTime? TakenAt { get; init; }

    /// <summary>The styles the client's chat library has.</summary>
    [Id(3)]
    public required int Styles { get; init; }

    [Id(4)]
    public required int Added { get; init; }

    [Id(5)]
    public required int Updated { get; init; }

    /// <summary>Styles the hotel changed since it took them that Habbo has drawn anew since: they keep the hotel's look.</summary>
    [Id(6)]
    public required int Kept { get; init; }

    /// <summary>Styles whose look is already the client's, or the hotel's own change of a look Habbo left as it was.</summary>
    [Id(7)]
    public required int Unchanged { get; init; }

    /// <summary>Every style changed here whose look is not the client's: what replacing the hotel's changes would replace.</summary>
    [Id(8)]
    public required int ChangedHere { get; init; }

    /// <summary>The styles added, updated and kept, in the client's order.</summary>
    [Id(9)]
    public required ImmutableArray<ChatStyleClientChange> Items { get; init; }
}
