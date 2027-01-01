using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Players;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// How often wired may invite one user to a group: ten a minute, whichever groups they are
/// (<c>wiredmenu.error_info.9</c>). Counted for the room, as the rest of its wired is.
/// </summary>
public sealed partial class RoomWiredSystem
{
    private const int MAX_GROUP_INVITATIONS = 10;
    private const int GROUP_INVITATION_WINDOW_MS = 60_000;

    private readonly Dictionary<PlayerId, Queue<long>> _groupInvitations = [];

    /// <summary>Counts one more invitation; false, with the room's error, when it is one too many.</summary>
    internal bool TryTakeGroupInvitation(PlayerId playerId)
    {
        var now = NowMs();

        // Kept past a user leaving, or walking out and in again would start the count over.
        foreach (var (invited, times) in _groupInvitations.ToList())
        {
            while (times.Count > 0 && now - times.Peek() >= GROUP_INVITATION_WINDOW_MS)
                times.Dequeue();

            if (times.Count == 0)
                _groupInvitations.Remove(invited);
        }

        if (!_groupInvitations.TryGetValue(playerId, out var sent))
            _groupInvitations[playerId] = sent = new Queue<long>();

        if (sent.Count >= MAX_GROUP_INVITATIONS)
        {
            WiredMonitorSystem.RecordError(WiredErrorKind.GroupInvitationLimit, now);

            return false;
        }

        sent.Enqueue(now);

        return true;
    }
}
