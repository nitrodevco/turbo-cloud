using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Furniture;

namespace Turbo.Gamedata.Effects;

/// <summary>
/// Habbo's effects in the hotel's numbers. Habbo's files name an effect by Habbo's number: its
/// texts (<c>fx_33</c>, <c>fx_33_desc</c>), its product (<c>avatar_effect33</c>), the furni that
/// put it on (<see cref="EffectCustomParams"/>). One of Habbo's whose number the hotel had given
/// to its own is a row under another (<c>avatar_effects.habbo_id</c>), and what came with it must
/// name that one: the client and the server find an effect's name, product and furni by the
/// number it has here. So each import reads Habbo's in the hotel's numbers before it compares
/// and keeps them, as it does the pieces a clothing furni gives
/// (<see cref="HabboClothingFurni"/>). The effect's own library and the avatar actions table are
/// renamed where they are built (<see cref="EffectLibraries"/>, the client's render library).
/// </summary>
internal static partial class HabboEffectNumbers
{
    /// <summary>The hotel's number for each of Habbo's effects that has another than Habbo's.</summary>
    public static Task<Dictionary<int, int>> MovedAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    ) =>
        dbCtx
            .AvatarEffects.AsNoTracking()
            .Where(x => x.HabboId != null && x.HabboId != x.Id)
            .ToDictionaryAsync(x => x.HabboId!.Value, x => x.Id, ct);

    /// <summary>
    /// How many of Habbo's effects have another number here. A row keeps its numbers and is
    /// never removed, so the count changes whenever what <see cref="MovedAsync"/> answers does:
    /// what was worked out from Habbo's files in one count holds for as long as it is the count.
    /// </summary>
    public static Task<int> MovedCountAsync(TurboDbContext dbCtx, CancellationToken ct) =>
        dbCtx
            .AvatarEffects.AsNoTracking()
            .CountAsync(x => x.HabboId != null && x.HabboId != x.Id, ct);

    /// <summary>One of Habbo's text keys, an effect's under the hotel's number.</summary>
    public static string TextKey(string key, IReadOnlyDictionary<int, int> moved) =>
        Renamed(key, TextKeyPattern(), moved);

    /// <summary>One of Habbo's product codes, an effect's under the hotel's number.</summary>
    public static string ProductCode(string code, IReadOnlyDictionary<int, int> moved) =>
        Renamed(code, ProductCodePattern(), moved);

    /// <summary>
    /// Habbo's entries by the keys the hotel knows them by: each as it is, but an effect's under
    /// the hotel's number. Where a renamed one lands on a key Habbo has too, the effect's wins.
    /// </summary>
    public static IReadOnlyDictionary<string, T> InHotelNumbers<T>(
        IReadOnlyDictionary<string, T> habbo,
        IReadOnlyDictionary<int, int> moved,
        Func<string, IReadOnlyDictionary<int, int>, string> rename
    )
    {
        if (moved.Count == 0)
            return habbo;

        var renamed = new Dictionary<string, T>(habbo.Count, StringComparer.Ordinal);
        var effects = new List<(string Key, T Value)>();

        foreach (var (key, value) in habbo)
        {
            var ours = rename(key, moved);

            if (ReferenceEquals(ours, key))
                renamed[key] = value;
            else
                effects.Add((ours, value));
        }

        foreach (var (key, value) in effects)
            renamed[key] = value;

        return renamed;
    }

    /// <summary>
    /// One of Habbo's furni with the effects its params name by the hotel's numbers, for a furni
    /// of a logic that reads them. The item is changed where it is; any other is left as it is.
    /// <paramref name="logic"/> is the one the server knows the furni's classname by
    /// (<c>StockFurnitureLogics.LogicOf</c>), not its definition's: what Habbo's file says is
    /// then read the same way by every import, whatever staff made of the definition since.
    /// </summary>
    public static void InHotelNumbers(
        JsonObject habbo,
        string? logic,
        IReadOnlyDictionary<int, int> moved
    )
    {
        if (
            moved.Count == 0
            || !EffectCustomParams.Names(logic)
            || FurnitureValues.ToText(
                habbo[FurnitureRecords.CUSTOM_PARAMS_KEY],
                FurnitureRecords.CUSTOM_PARAMS_KEY
            )
                is not { } given
        )
            return;

        var ours = EffectCustomParams.InHotelNumbers(logic, given, moved);

        if (!ReferenceEquals(ours, given))
            habbo[FurnitureRecords.CUSTOM_PARAMS_KEY] = ours;
    }

    private static string Renamed(string name, Regex pattern, IReadOnlyDictionary<int, int> moved)
    {
        if (moved.Count == 0 || pattern.Match(name) is not { Success: true } match)
            return name;

        var number = match.Groups["n"];

        return
            int.TryParse(
                number.ValueSpan,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var habbo
            ) && moved.TryGetValue(habbo, out var ours)
            ? string.Concat(
                name.AsSpan(0, number.Index),
                ours.ToString(CultureInfo.InvariantCulture),
                name.AsSpan(number.Index + number.Length)
            )
            : name;
    }

    // fx_33, fx_33_desc, fx_223_name.
    [GeneratedRegex("^fx_(?<n>[0-9]{1,9})(_.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex TextKeyPattern();

    [GeneratedRegex("^avatar_effect(?<n>[0-9]{1,9})$", RegexOptions.CultureInvariant)]
    private static partial Regex ProductCodePattern();
}
