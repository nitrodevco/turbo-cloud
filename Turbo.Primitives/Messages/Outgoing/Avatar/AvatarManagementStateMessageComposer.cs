using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Messages.Outgoing.Avatar;

/// <summary>
/// Whether the player may use client build 153's avatar switcher, which shows or hides its button.
/// Only for a session that named <c>avatar_management_state</c>.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record AvatarManagementStateMessageComposer : IComposer
{
    [Id(0)]
    public required PlayerId AvatarId { get; init; }

    [Id(1)]
    public required bool IsAvailable { get; init; }
}
