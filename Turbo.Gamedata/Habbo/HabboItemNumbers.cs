using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Context;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Furniture;

namespace Turbo.Gamedata.Habbo;

/// <summary>
/// The hotel's numbers for what Habbo's furni name by Habbo's: the pieces a clothing furni gives
/// (<see cref="HabboClothingFurni"/>) and the effects an effect furni puts on
/// (<see cref="HabboEffectNumbers"/>). Only those that have another number here than Habbo's are in
/// it, which on most hotels is none.
/// </summary>
internal sealed class HabboItemNumbers
{
    private readonly Dictionary<int, int> _pieces;
    private readonly Dictionary<int, int> _effects;

    private HabboItemNumbers(Dictionary<int, int> pieces, Dictionary<int, int> effects)
    {
        _pieces = pieces;
        _effects = effects;
    }

    public static async Task<HabboItemNumbers> LoadAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    ) =>
        new(
            await HabboClothingFurni.MovedSetsAsync(dbCtx, ct).ConfigureAwait(false),
            await HabboEffectNumbers.MovedAsync(dbCtx, ct).ConfigureAwait(false)
        );

    /// <summary>
    /// Puts one of Habbo's items in the hotel's numbers, where it is. An effect furni is one the
    /// server knows as such by its classname, whatever logic its definition has, so every import
    /// reads it the same way.
    /// </summary>
    public void Apply(string className, JsonObject item)
    {
        HabboClothingFurni.InHotelNumbers(item, _pieces);

        if (_effects.Count > 0)
            HabboEffectNumbers.InHotelNumbers(
                item,
                StockFurnitureLogics.LogicOf(className),
                _effects
            );
    }
}
