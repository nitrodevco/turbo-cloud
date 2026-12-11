using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Snapshots;

namespace Turbo.Primitives.WiredTrading;

/// <summary>
/// The client's self donation tool (<c>selfdonation/open</c>): a player hands themselves furni of
/// a type they pick, to fill wired chests with while building. It is <c>:giveitem</c> aimed at
/// oneself, so it asks the same permission and the same limit.
/// </summary>
public interface ISelfDonationService
{
    /// <summary>
    /// Puts <paramref name="amount"/> furni of <paramref name="type"/> in the player's inventory.
    /// Not allowed without <c>command.giveitem</c>; failed for an amount outside 1 to
    /// <c>MaxGiveItemCount</c>, a type the hotel has no furni for, or when none could be given.
    /// </summary>
    Task<SelfDonationResultType> DonateAsync(
        PlayerId playerId,
        ChestItemTypeSnapshot type,
        int amount,
        CancellationToken ct
    );
}
