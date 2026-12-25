using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Grains.Systems;

public sealed partial class RoomWiredSystem
{
    // The dialog Habbo sends, as recorded.
    private const string PLACEMENT_FAILURE_TYPE = "wired.error";
    private const string PLACEMENT_FAILURE_IMAGE = "${image.library.url}album1584/WIRD2.png";
    private const string PLACEMENT_FAILURE_MESSAGE = "${room.error.wired.placement_failure}";

    private readonly Dictionary<PlayerId, long> _placementFailureToldAtMs = [];

    /// <summary>
    /// Tells the triggering users that a copy could not be placed, as Habbo does: a "wired.error"
    /// notification dialog (official client capture, WIN63-202610131318, owner's room): once per
    /// run however many copies failed, and to the same user at most once per
    /// <see cref="WiredConfig.PlacementFailureNotificationCooldownMs"/> (runs 2.6, 3.6 and 4.4 s
    /// after the last dialog got none, 6.6 s and later got one). Inference: the triggering user
    /// is the one told (the room owner triggered every recorded run), and a run started by no
    /// user tells nobody.
    /// </summary>
    internal void TellPlacementFailed(IEnumerable<PlayerId> players)
    {
        var now = _roomGrain.NowMs();
        var cooldown = WiredConfig.PlacementFailureNotificationCooldownMs;

        // Only who is still waiting is kept, so the list does not grow with every visitor.
        foreach (
            var playerId in _placementFailureToldAtMs
                .Where(x => now - x.Value >= cooldown)
                .Select(x => x.Key)
                .ToList()
        )
            _placementFailureToldAtMs.Remove(playerId);

        foreach (var playerId in players)
        {
            if (!_placementFailureToldAtMs.TryAdd(playerId, now))
                continue;

            // Told, not awaited: this runs in the room tick.
            GrainFactory
                .SendComposerToPlayerAsync(
                    playerId,
                    new NotificationDialogMessageComposer
                    {
                        NotificationType = PLACEMENT_FAILURE_TYPE,
                        Parameters = ImmutableDictionary<string, string>
                            .Empty.Add("image", PLACEMENT_FAILURE_IMAGE)
                            .Add("message", PLACEMENT_FAILURE_MESSAGE),
                    },
                    CancellationToken.None
                )
                .LogAndForget(
                    Logger,
                    "tell player {PlayerId} that wired could not place furni in room {RoomId}",
                    playerId,
                    _roomGrain.RoomId
                );
        }
    }
}
