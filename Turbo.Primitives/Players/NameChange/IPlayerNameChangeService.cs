using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Players.NameChange;

/// <summary>
/// Client build 116's paid name change: what it costs a player and what stands in its way, the
/// old names they keep reserved, the change itself and the release of a reserved name. The
/// player grain writes the name; this checks the name and the player's standing first and
/// charges the price around the write, so no grain awaits the wallet for it.
/// </summary>
public interface IPlayerNameChangeService
{
    /// <summary>The offer the client shows; null when the hotel has name changes off.</summary>
    public Task<PaidNameChangeOfferSnapshot?> GetOfferAsync(
        PlayerId playerId,
        CancellationToken ct
    );

    /// <summary>The old names the player keeps reserved, oldest first.</summary>
    public Task<ImmutableArray<ReservedNameSnapshot>> GetReservedNamesAsync(
        PlayerId playerId,
        CancellationToken ct
    );

    /// <summary>
    /// Whether nothing stands in the way of a change now, the price aside: on, not banned, past
    /// the wait, in Habbo Club and under the reserved names' limit. A name check answers a free
    /// name as available to such a player.
    /// </summary>
    public Task<bool> MayChangeNowAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>Changes the player's name for the offer's price, which is given back when it fails.</summary>
    public Task<PaidNameChangeResultType> ChangeNameAsync(
        PlayerId playerId,
        string name,
        CancellationToken ct
    );

    /// <summary>Frees one of the player's reserved names; returns what they keep after.</summary>
    public Task<ImmutableArray<ReservedNameSnapshot>> ReleaseReservedNameAsync(
        PlayerId playerId,
        int reservedNameId,
        CancellationToken ct
    );
}
