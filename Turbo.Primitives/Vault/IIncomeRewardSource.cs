using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Vault.Enums;

namespace Turbo.Primitives.Vault;

/// <summary>
/// Earnings of one category of the vault (Flash's <c>EarningsView</c>) that their owner keeps
/// itself: what waits there for a player and how it is paid out. A public class implementing it is
/// found as its assembly is scanned, core's (the marketplace's sales) or a plugin's, and is asked
/// until the plugin unloads; several may share a category. An earning known as it happens needs no
/// source: <see cref="IIncomeRewardService.DepositAsync"/> puts it into the vault.
/// </summary>
public interface IIncomeRewardSource
{
    public VaultRewardCategoryType Category { get; }

    /// <summary>
    /// The rows waiting for the player, each of this source's category. One that throws is logged,
    /// and the player sees the other sources' rows.
    /// </summary>
    public Task<ImmutableArray<IncomeRewardSnapshot>> GetRewardsAsync(
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Pays out everything waiting; false when the claim could not be made. Two claims may run at
    /// once and one that failed is made again, so each earning is paid under a reference that is
    /// its own. One that throws is logged and counts as false; the other sources still pay.
    /// </summary>
    public Task<bool> ClaimAsync(PlayerId player, CancellationToken ct);
}
