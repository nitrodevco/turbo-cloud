using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// One of the chat styles of Habbo's HTML client, or of a bundle file, that taking them in adds,
/// updates or leaves as the hotel changed it.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record ChatStyleClientChange
{
    /// <summary>The id the client draws it by.</summary>
    [Id(0)]
    public required int ClientStyleId { get; init; }

    /// <summary>Its asset id in the client's chat library.</summary>
    [Id(1)]
    public required string AssetId { get; init; }

    [Id(2)]
    public required FurnitureImportAction Action { get; init; }

    /// <summary>
    /// What of its look differs from the hotel's (<c>assetId</c>, a flag, <c>regPoints</c>, a
    /// bitmap's file), in that order; empty for a style being added.
    /// </summary>
    [Id(3)]
    public required ImmutableArray<string> Changes { get; init; }
}
