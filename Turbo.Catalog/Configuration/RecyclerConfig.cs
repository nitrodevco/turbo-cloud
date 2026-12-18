namespace Turbo.Catalog.Configuration;

/// <summary>
/// The recycler (the catalogue's <c>recycler</c> page): a player trades in a full set of
/// recyclable furni for one prize. <see cref="NumberOfSlots"/> and <see cref="DucketCost"/> must
/// equal the client's <c>recycler.number_of_slots</c> and <c>recycler.ducket_cost</c>: the client
/// fills that many slots and checks that balance before it asks.
/// </summary>
public sealed class RecyclerConfig
{
    /// <summary>Off closes the recycler: the page draws disabled and a recycle is refused.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Furni one recycle takes; the client's <c>recycler.number_of_slots</c>.</summary>
    public int NumberOfSlots { get; init; } = 8;

    /// <summary>Duckets one recycle costs; the client's <c>recycler.ducket_cost</c>.</summary>
    public int DucketCost { get; init; } = 10;

    /// <summary>Seconds a player waits after a recycle before the next; 0 for no wait.</summary>
    public int CooldownSeconds { get; init; } = 0;

    /// <summary>
    /// The furni a prize comes wrapped in, which the player opens in a room: Habbo's Furni-Matic
    /// Box, <c>ecotron_box</c>. Empty, or a furni this hotel does not have, gives the prize as it is.
    /// </summary>
    public string PrizeBox { get; init; } = "ecotron_box";

    /// <summary>
    /// The hotel's own prize table. Empty for the shipped one (<see cref="RecyclerPrizeDefaults"/>):
    /// a list in configuration is filled on top of what its class starts with, so a table that
    /// started with the shipped levels could only be added to, never replaced.
    /// </summary>
    public RecyclerPrizeLevelConfig[] PrizeLevels { get; init; } = [];

    /// <summary>The table a recycle draws from: the hotel's own, else the shipped one.</summary>
    public RecyclerPrizeLevelConfig[] EffectivePrizeLevels() =>
        PrizeLevels.Length > 0 ? PrizeLevels : RecyclerPrizeDefaults.Levels;
}
