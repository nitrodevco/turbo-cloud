using Orleans;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Messages.Outgoing.Handshake;

[GenerateSerializer, Immutable]
public sealed record UserObjectMessage : IComposer
{
    [Id(0)]
    public required PlayerSummarySnapshot Player { get; init; }

    [Id(1)]
    public required int MaxRespectPerDay { get; init; }

    /// <summary>
    /// <c>nameChangeAllowed</c>: the player may still choose their name - the own avatar menu's
    /// "change name". Habbo sends it true to a new user whose name is still the generated one.
    /// </summary>
    [Id(2)]
    public bool NameChangeAllowed { get; init; }

    /// <summary><c>accountSafetyLocked</c>: the account is safety locked (IPlayerSafetyLockService).</summary>
    [Id(3)]
    public bool AccountSafetyLocked { get; init; }

    /// <summary>
    /// The player may use the avatar switcher (<c>IPlayerAvatarService.IsAvailableAsync</c>): a
    /// client that named <c>avatar_management</c> is then sent the avatar's id, and shows it.
    /// </summary>
    [Id(4)]
    public bool AvatarManagementAvailable { get; init; }
}
