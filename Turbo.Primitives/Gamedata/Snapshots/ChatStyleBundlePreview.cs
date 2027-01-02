using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// What taking in the chat styles of a habbo-free-flow-chat-com bundle file would do now, before
/// anything is written: the styles it has that the hotel lacks, and those whose look it would change.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ChatStyleBundlePreview
{
    /// <summary>The styles the bundle defines.</summary>
    [Id(0)]
    public required int Styles { get; init; }

    [Id(1)]
    public required int Added { get; init; }

    [Id(2)]
    public required int Updated { get; init; }

    /// <summary>The hotel has all of it as it is - the looks, their order and the library's other bitmaps.</summary>
    [Id(3)]
    public required bool IsUnchanged { get; init; }

    /// <summary>The styles added and updated, in the bundle's order.</summary>
    [Id(4)]
    public required ImmutableArray<ChatStyleClientChange> Items { get; init; }
}
