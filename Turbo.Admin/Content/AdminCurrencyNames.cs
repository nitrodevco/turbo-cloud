using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Admin.Assets;
using Turbo.Database.Context;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Texts;

namespace Turbo.Admin.Content;

/// <summary>
/// What to call a kind of activity points the hotel has no currency for: what its client calls
/// it, written as a currency's name is (<c>Easter Eggs</c> is <c>easter_eggs</c>). The client
/// shows the text whose key the variable <c>activitypoint.name.&lt;number&gt;</c> holds, which for
/// a seasonal currency is made of its id (<c>seasonalcurrency.id.104</c>, <c>letter</c>, leads to
/// the text <c>letter.currency.name</c>, <c>Letters</c>). Without a text that can be written so,
/// it is the seasonal id, then the name the server knows the number by, then
/// <c>points_&lt;number&gt;</c>.
/// </summary>
public sealed class AdminCurrencyNames(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGamedataVariableService variables,
    IHotelTextProvider texts
)
{
    /// <summary>The variable holding the key of the text that names an activity point number.</summary>
    private const string NAME_KEY = "activitypoint.name.";

    /// <summary>The variable holding what the client knows a seasonal currency by.</summary>
    private const string SEASONAL_ID = "seasonalcurrency.id.";

    /// <summary>
    /// A name for each number, none of them taken: Habbo gives two seasonal numbers one name at
    /// times, and the second (or one a currency here has) gets its number after it.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, string>> NamesAsync(
        IReadOnlyCollection<int> activityPointTypes,
        CancellationToken ct
    )
    {
        var types = activityPointTypes.Distinct().Order().ToList();
        var stored = await variables
            .GetValuesAsync(
                [.. types.Select(x => $"{NAME_KEY}{x}"), .. types.Select(x => $"{SEASONAL_ID}{x}")],
                ct
            )
            .ConfigureAwait(false);

        // A variable is kept as JSON: a string's node is the string without its quotes.
        var values = stored.ToDictionary(
            x => x.Key,
            x => JsonNode.Parse(x.Value)?.ToString() ?? string.Empty,
            StringComparer.Ordinal
        );
        var keys = types.ToDictionary(
            x => x,
            x =>
                ClientAssets.Interpolate(
                    values,
                    values.GetValueOrDefault($"{NAME_KEY}{x}", string.Empty)
                )
        );
        var shown = await texts.GetTextsAsync(keys.Values, ct).ConfigureAwait(false);

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var taken = (
            await dbCtx
                .CurrencyTypes.AsNoTracking()
                .Select(x => x.Name ?? string.Empty)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<int, string>();

        foreach (var type in types)
        {
            var name = (shown.TryGetText(keys[type], out var text) ? Written(text) : null)
                ?? Written(values.GetValueOrDefault($"{SEASONAL_ID}{type}", string.Empty))
                ?? (
                    Enum.IsDefined((ActivityPointType)type)
                        ? Written(((ActivityPointType)type).ToString())
                        : null
                )
                ?? $"points_{type}";

            if (!taken.Add(name))
            {
                var number = $"_{type}";

                name =
                    name[
                        ..Math.Min(name.Length, AdminCurrencyEditor.NAME_MAX_LENGTH - number.Length)
                    ] + number;
                taken.Add(name);
            }

            names[type] = name;
        }

        return names;
    }

    /// <summary>
    /// A text as a currency's name, which <c>:give</c> takes typed: lowercase letters without
    /// their accents, digits, and _ between words. Null for one with a letter that can't be
    /// written so, rather than a name with letters missing, or with nothing to write.
    /// </summary>
    private static string? Written(string text)
    {
        var name = new StringBuilder();

        foreach (var letter in text.Normalize(NormalizationForm.FormD).ToLowerInvariant())
            if (char.IsAsciiLetterLower(letter) || char.IsAsciiDigit(letter))
                name.Append(letter);
            else if (char.IsLetterOrDigit(letter))
                return null;
            // An accent, apart from its letter now.
            else if (
                CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark
                && name.Length > 0
                && name[^1] != '_'
            )
                name.Append('_');

        if (name.Length > AdminCurrencyEditor.NAME_MAX_LENGTH)
            name.Length = AdminCurrencyEditor.NAME_MAX_LENGTH;

        return name.ToString().TrimEnd('_') is { Length: > 0 } written ? written : null;
    }
}
