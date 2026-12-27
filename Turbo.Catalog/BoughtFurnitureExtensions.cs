using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;

namespace Turbo.Catalog;

/// <summary>Furni a catalog transaction made straight in a player's inventory.</summary>
internal static class BoughtFurnitureExtensions
{
    /// <summary>
    /// Has the player's inventory list the item. It is theirs by now, so a failure is logged and
    /// they find it when the inventory next loads.
    /// </summary>
    public static async Task ListBoughtFurnitureAsync(
        this IGrainFactory grainFactory,
        PlayerId player,
        int itemId,
        ILogger logger
    )
    {
        try
        {
            // Not the caller's token: the purchase is made, whoever has left.
            await grainFactory
                .GetInventoryGrain(player)
                .ListMadeFurnitureAsync([itemId], CancellationToken.None)
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Item {ItemId} was bought by player {PlayerId} but could not be listed",
                itemId,
                player.Value
            );
        }
    }
}
