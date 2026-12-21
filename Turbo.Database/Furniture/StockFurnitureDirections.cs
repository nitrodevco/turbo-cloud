using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Turbo.Database.Furniture;

/// <summary>
/// The directions Habbo's server lets a stock furni face where they are not the ones its asset
/// file draws (<c>FurnitureAssetInfo.Directions</c>), which no file says, by the file's name. The
/// letter E draws 0, 2 and 3, and the client turns it to 3, but Habbo's server takes only 0 and 2,
/// as for every other letter: a move to 3 left it at 0, Builders Club refused to place it at 3,
/// and Move And Rotate flipped it between 0 and 2 (official client capture 2026-12-21, WIRED
/// TEST). An import and Use Habbo's values give a definition these in place of its file's, and so
/// does a draft from a bundle. A furni Habbo's server turns other than its file says is one line
/// here, found on Habbo.
/// </summary>
public static class StockFurnitureDirections
{
    private static readonly FrozenDictionary<string, int[]> BY_FILE = new Dictionary<string, int[]>(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["bc_alpha1_e"] = [0, 2],
        ["bc_alpha1_e_recolorable"] = [0, 2],
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The room directions Habbo's server lets the furni of this asset file face, where they are
    /// not the file's; null for any other file.
    /// </summary>
    public static IReadOnlyList<int>? Of(string assetName) =>
        BY_FILE.TryGetValue(assetName, out var directions) ? directions : null;
}
