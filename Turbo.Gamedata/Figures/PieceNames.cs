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
using Turbo.Database.Entities.Gamedata;
using Turbo.Habbo.Files;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// What the hotel's own pieces of clothing are called (<see cref="FigureSetEntity.Name"/>). A
/// piece's number is this hotel's alone, so a pack names it: the one it brings by the key its
/// author gave, and one made here by the bundle it is drawn from, with a number behind it when
/// the hotel has one of that name. One of Habbo's has no name: its number is Habbo's.
/// </summary>
internal sealed partial class PieceNames
{
    /// <summary>What a piece whose parts no bundle draws is called, before its number.</summary>
    private const string UNDRAWN = "clothing";

    private readonly HashSet<string> _taken;
    private readonly HashSet<int> _habbo;

    private PieceNames(HashSet<string> taken, HashSet<int> habbo)
    {
        _taken = taken;
        _habbo = habbo;
    }

    /// <param name="ids">The pieces about to be made, by number: those of Habbo's among them get no name.</param>
    public static async Task<PieceNames> LoadAsync(
        TurboDbContext dbCtx,
        IReadOnlyCollection<int> ids,
        CancellationToken ct
    ) =>
        new(
            (
                await dbCtx
                    .FigureSets.AsNoTracking()
                    .Where(x => x.Name != null)
                    .Select(x => x.Name!)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToHashSet(StringComparer.OrdinalIgnoreCase),
            [
                .. await dbCtx
                    .HabboFigures.AsNoTracking()
                    .Where(x =>
                        x.Kind == FigureRecordKind.Set
                        && x.FigureId != null
                        && ids.Contains(x.FigureId.Value)
                    )
                    .Select(x => x.FigureId!.Value)
                    .ToListAsync(ct)
                    .ConfigureAwait(false),
            ]
        );

    /// <summary>Whether a piece can be called this: what a figure can hold in braces, in one case.</summary>
    public static bool IsValid(string name) =>
        name.Length <= FigureSetEntity.NAME_MAX_LENGTH && NamePattern().IsMatch(name);

    /// <summary>
    /// The name a new piece takes: its first part's bundle's, made one of a kind. Null for one of
    /// Habbo's, which the hotel takes back.
    /// </summary>
    public string? TakeFor(JsonObject record, FigurePartBook parts)
    {
        var id = record[FigureRecords.ID]!.GetValue<int>();

        if (_habbo.Contains(id))
            return null;

        var library = (record[FigureRecords.PARTS] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(x =>
                parts
                    .Named(
                        x[FigureRecords.TYPE]!.GetValue<string>(),
                        x[FigureRecords.ID]!.GetValue<int>()
                    )
                    .Library
            )
            .FirstOrDefault(x => x is not null)
            ?.ToLowerInvariant();

        if (library is null || !IsValid(library))
            library = string.Create(CultureInfo.InvariantCulture, $"{UNDRAWN}-{id}");

        var name = library;

        for (var next = 2; !_taken.Add(name); next++)
            name = string.Create(CultureInfo.InvariantCulture, $"{library}-{next}");

        return name;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
