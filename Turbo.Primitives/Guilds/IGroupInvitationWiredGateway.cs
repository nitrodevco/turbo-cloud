using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Guilds;

/// <summary>
/// What wired does to a group's roster. The caller has checked that the group is one the wired's
/// owner owns; what is checked here is the group and the player. A room awaits these safely: no
/// grain behind them awaits a room.
/// </summary>
public interface IGroupInvitationWiredGateway
{
    /// <summary>
    /// Invites the player to the group from <paramref name="roomId"/>, as "Invited by Wired". Their
    /// invitation settings do not count. False when they are in the group or invited already,
    /// blocked from it, the group is full or gone, they are in as many groups as they may be, or
    /// wired has invited them too often this minute.
    /// </summary>
    public Task<bool> InviteByWiredAsync(
        GuildId groupId,
        PlayerId userId,
        RoomId roomId,
        CancellationToken ct
    );

    /// <summary>
    /// Takes the player out of the group, unless they own it; with
    /// <paramref name="cancelInvitation"/> an open invitation goes too. Whether anything changed.
    /// </summary>
    public Task<bool> RemoveByWiredAsync(
        GuildId groupId,
        PlayerId userId,
        bool cancelInvitation,
        CancellationToken ct
    );
}
