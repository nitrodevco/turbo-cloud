using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Players.Grains.Subscriptions;

/// <summary>
/// One player's subscriptions, Habbo Club and Builders Club alike. It is the only way to read or
/// change them; nothing else writes <c>player_subscriptions</c>.
/// </summary>
public interface IPlayerSubscriptionGrain : IGrainWithIntegerKey
{
    public Task<PlayerSubscriptionSnapshot> GetAsync(
        SubscriptionType subscriptionType,
        CancellationToken ct
    );

    /// <summary>The cheap predicate, for callers that only need to know whether it is running.</summary>
    public Task<bool> HasActiveAsync(SubscriptionType subscriptionType, CancellationToken ct);

    /// <summary>
    /// Adds days to a subscription, from now or from its current end, whichever is later, and
    /// tells the player. A Builders Club extension also raises the borrow limit.
    /// </summary>
    public Task ExtendAsync(SubscriptionType subscriptionType, int days, CancellationToken ct);

    /// <summary>
    /// A paid catalog extension, recorded separately from administrative grants. The save that adds
    /// the days also closes the part of the charge <paramref name="cause"/> carries
    /// (docs/purchases.md).
    /// </summary>
    public Task ExtendPurchasedAsync(
        SubscriptionType subscriptionType,
        int days,
        MovementCause cause,
        CancellationToken ct
    );

    /// <summary>
    /// Adds furni to how many the player may borrow from the Builders Club, on top of what they may
    /// now, and tells them. Kept for a player who has never joined, whose limit it adds to once they
    /// do. False when it would pass the hotel's ceiling: nothing is added then.
    /// </summary>
    public Task<bool> RaiseFurniLimitAsync(int furni, CancellationToken ct);

    /// <summary>
    /// <see cref="RaiseFurniLimitAsync"/> for furni the player bought: the save that adds them also
    /// closes the part of the charge <paramref name="cause"/> carries.
    /// </summary>
    public Task<bool> RaisePurchasedFurniLimitAsync(
        int furni,
        MovementCause cause,
        CancellationToken ct
    );

    /// <summary>
    /// Sends the Builders Club countdown. Called on login and again whenever it changes. The club
    /// level travels in <c>UserRights</c>, which the permission grain sends; this grain asks it to
    /// when the club changes.
    /// </summary>
    public Task SendStatusAsync(CancellationToken ct);

    /// <summary>
    /// Tells everything that reads a membership that it changed without a purchase: a
    /// <c>club.*.unlimited</c> node was granted or taken away.
    /// </summary>
    public Task OnChangedAsync(SubscriptionType subscriptionType, CancellationToken ct);

    /// <summary>Sends the Habbo Club membership detail the club centre and purse read.</summary>
    public Task SendClubInfoAsync(ScrUserInfoResponseType responseType, CancellationToken ct);

    /// <summary>The player's coming HC Payday, as the club centre shows it.</summary>
    public Task<HcPaydaySnapshot> GetHcPaydayAsync(CancellationToken ct);

    /// <summary>
    /// Counts catalogue credits the player spent towards the coming HC Payday: as spent while they
    /// are in Habbo Club, as missed while they are not.
    /// </summary>
    public Task RecordCatalogSpendAsync(int credits, CancellationToken ct);
}
