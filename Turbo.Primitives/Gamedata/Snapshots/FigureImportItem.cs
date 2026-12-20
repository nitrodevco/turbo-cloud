using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>One of Habbo's figure records an import adds, updates or leaves at the hotel's values.</summary>
[GenerateSerializer, Immutable]
public sealed record FigureImportItem
{
    [Id(0)]
    public required FigureRecordKind Kind { get; init; }

    [Id(1)]
    public required string Key { get; init; }

    [Id(2)]
    public required FurnitureImportAction Action { get; init; }

    /// <summary>The fields that differ; for a record being added, every one.</summary>
    [Id(3)]
    public required ImmutableArray<FurnitureFieldChange> Fields { get; init; }

    /// <summary>
    /// The key the record has in the hotel, when that is not <see cref="Key"/>: the hotel had
    /// taken Habbo's number for a colour or a piece of its own, so Habbo's is a row under the next
    /// free one. Null when the two are the same.
    /// </summary>
    [Id(4)]
    public string? HotelKey { get; init; }
}
