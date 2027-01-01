using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Players.Grains;

public interface IPlayerGrain : IGrainWithIntegerKey
{
    public Task SetOnlineStatusAsync(bool flag, CancellationToken ct);
    public Task SetFigureAsync(string figure, AvatarGenderType gender, CancellationToken ct);

    /// <summary>
    /// Fits what the player wears to what they may wear now - after their club ran out, or
    /// clothing was taken from them - changing it only when it must. It also reads again which
    /// of it is numbered clothing, and tells whoever sees the player when that changed with the
    /// look staying the same (a limited clothing furni bound while its set is worn).
    /// </summary>
    public Task RefitFigureAsync(CancellationToken ct);
    public Task SetMottoAsync(string text, CancellationToken ct);

    /// <summary>
    /// The name a new player chose in the new user flow, once: written only while that step is
    /// still to do, which it then is not. Checking the name is the caller's; the database's unique
    /// name key is what refuses one taken meanwhile. The player's own name is accepted as is.
    /// </summary>
    public Task<NameCheckResult> ChooseNameAsync(string name, CancellationToken ct);

    /// <summary>
    /// A paid name change (client build 116): the player takes a new name, or one of their own
    /// reserved ones back, and their old name becomes one of their reserved names. The hotel's
    /// rules (<c>Turbo:Players:NameChange</c>: the wait between changes, the reserved names a
    /// player keeps) and who holds the name are checked in the same transaction as the write; the
    /// name's spelling, the price and the player's standing are the caller's
    /// (<c>IPlayerNameChangeService</c>), whose charge (<paramref name="cause"/>) that transaction
    /// closes. Whatever keeps the name is told on success.
    /// </summary>
    public Task<PaidNameChangeResultType> ChangeNameAsync(
        string name,
        MovementCause cause,
        CancellationToken ct
    );

    /// <summary>
    /// Frees one of the player's reserved names for anyone to take. False when they keep no
    /// reserved name of that id.
    /// </summary>
    public Task<bool> ReleaseReservedNameAsync(int reservedNameId, CancellationToken ct);

    public Task<PlayerSummarySnapshot> GetSummaryAsync(CancellationToken ct);

    /// <summary>Consumes one daily respect; false when none are left today.</summary>
    public Task<bool> TryUseRespectAsync(CancellationToken ct);

    /// <summary>Spends one of today's pet scratches; false when none are left.</summary>
    public Task<bool> TryUsePetRespectAsync(CancellationToken ct);

    /// <summary>Records a received respect and returns the new total.</summary>
    public Task<int> ReceiveRespectAsync(CancellationToken ct);

    /// <summary>Durably reserves a respect with an idempotent participant receipt.</summary>
    public Task<bool> SpendRespectOperationAsync(string operationId, CancellationToken ct);
    public Task<bool> SpendPetRespectOperationAsync(string operationId, CancellationToken ct);

    /// <summary>Durably applies the recipient's part of a respect operation once.</summary>
    public Task<int> ReceiveRespectOperationAsync(string operationId, CancellationToken ct);

    /// <summary>Refills today's respects if a replenish is available; false otherwise.</summary>
    public Task<bool> ReplenishRespectAsync(CancellationToken ct);

    /// <summary>
    /// The player's place on the total badges board, told by their inventory, which is where the
    /// badges are. A change is passed on to the room they are in.
    /// </summary>
    public Task SetBadgesRankAsync(int badgesRank, CancellationToken ct);

    /// <summary>Refreshes completed-award projections without calling back into achievements.</summary>
    [global::Orleans.Concurrency.AlwaysInterleave]
    public Task SetAchievementTotalsAsync(int score, int earnedLevels, CancellationToken ct);

    public Task<PlayerExtendedProfileSnapshot> GetExtendedProfileSnapshotAsync(
        CancellationToken ct
    );
}
