using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Players.Snapshots;

/// <summary>An account's avatars and the slots it has left for more.</summary>
[GenerateSerializer, Immutable]
public sealed record AvatarRosterSnapshot
{
    /// <summary>Every avatar of the account, the one asking among them, oldest first.</summary>
    [Id(0)]
    public required ImmutableArray<AccountAvatarSnapshot> Avatars { get; init; }

    /// <summary>Free slots the player may make an avatar in now.</summary>
    [Id(1)]
    public required int CreatableSlots { get; init; }

    /// <summary>Free slots nothing can be made in now; the client draws them empty.</summary>
    [Id(2)]
    public required int EmptySlots { get; init; }
}
