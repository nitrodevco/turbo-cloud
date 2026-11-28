using Orleans;

namespace Turbo.Primitives.Rooms.Snapshots.Avatars;

/// <summary>
/// A numbered collectible piece of clothing a user wears. The client's info stand lists it by
/// the name of the clothing furni whose custom params hold <see cref="FigureSetId"/>, as
/// "name #serial" and, when <see cref="SeriesSize"/> is above zero, "/size"; an entry whose
/// <see cref="SerialNumber"/> is not above zero is not listed
/// (<c>InfoStandUserView</c>, build 116).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AvatarCollectibleSnapshot
{
    [Id(0)]
    public required int FigureSetId { get; init; }

    [Id(1)]
    public required int SerialNumber { get; init; }

    [Id(2)]
    public required int SeriesSize { get; init; }
}
