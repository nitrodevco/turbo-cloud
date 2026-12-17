using Orleans;

namespace Turbo.Primitives.Furniture.Interactions;

/// <summary>
/// Ask the room's sound machine for its songs and how long it has been playing them; the client
/// plays the list itself from that point.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record RequestSoundMachinePlaylistInteraction : FurnitureInteraction
{
    /// <summary>
    /// Every machine that is switched on answers, not one of them: the client reads which machine
    /// a list is for (<see cref="Networking.Features.ClientFeatures.TRAX_PLAYLIST_MACHINE_ID"/>)
    /// and keeps its own, and the request does not say which that is.
    /// </summary>
    [Id(0)]
    public bool EveryMachine { get; init; }
}
