using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Room.Chat;

/// <summary>
/// One purchasable chat style (10000 to 99999) the player has just been given or has lost: the
/// client adds it to, or takes it from, the list <see cref="UserPurchasableChatStylesMessageComposer"/>
/// gave it (<c>added:bool, styleId:int</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record UserPurchasableChatStyleChangedMessageComposer : IComposer
{
    [Id(0)]
    public required bool Added { get; init; }

    [Id(1)]
    public required int ChatStyleId { get; init; }
}
