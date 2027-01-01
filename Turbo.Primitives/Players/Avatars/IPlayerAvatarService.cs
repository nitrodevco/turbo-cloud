using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Players.Avatars;

/// <summary>
/// Several avatars for one person, which client build 153 lists, makes and switches between
/// without logging out. An account is a player who signed up and the avatars made from it
/// (<c>players.account_player_id</c>); each avatar is a player of its own, with its own wallet,
/// inventory and friends. The rules are <c>Turbo:Players:Avatars</c>.
/// </summary>
public interface IPlayerAvatarService
{
    /// <summary>
    /// Whether the player may use this at all: the hotel has it on, and the player is neither
    /// safety locked nor a system account. The client shows its button by it.
    /// </summary>
    public Task<bool> IsAvailableAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>Whether the player's account may have one more avatar now.</summary>
    public Task<bool> MayCreateAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>The avatars of the player's account, the player among them, and its free slots.</summary>
    public Task<AvatarRosterSnapshot> GetRosterAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// Makes another avatar in the player's account. <paramref name="address"/> is where the
    /// player plays from, for the registration policies and events.
    /// </summary>
    public Task<NewAvatarResult> CreateAsync(
        PlayerId playerId,
        NewAvatar avatar,
        string address,
        CancellationToken ct
    );

    /// <summary>
    /// A login ticket for another avatar of the player's own account, which works once and for
    /// <c>Turbo:Players:Avatars:TicketMinutes</c>. <paramref name="avatarId"/> is the client's:
    /// anything but another avatar of the account is refused.
    /// </summary>
    public Task<AvatarSwitch> SwitchAsync(
        PlayerId playerId,
        string avatarId,
        string address,
        CancellationToken ct
    );
}
