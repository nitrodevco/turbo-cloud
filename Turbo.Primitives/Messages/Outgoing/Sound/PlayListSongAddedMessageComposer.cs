using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Sound.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Sound;

/// <summary>
/// One song a sound machine's playlist gained at its end, appended by the client to the list it
/// plays (Flash <c>SoundMachinePlayListController.onPlayListSongAddedMessage</c>, which also
/// starts it when it is the only song and the machine is on). The room sends it when a disk is
/// added last to a sound machine (<c>FurnitureSoundMachineLogic</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record PlayListSongAddedMessageComposer : IComposer
{
    [Id(0)]
    public required SongSnapshot Song { get; init; }
}
