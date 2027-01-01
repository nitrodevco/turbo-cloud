using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Pets;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Pets;

/// <summary>
/// The pet libraries and the pet types they are (<c>pet_types</c>). A type's number is its place
/// in the client's list of pet types, which a publish writes from these rows
/// (<see cref="Assets.Publishing.PublishedPets"/>): Habbo's place for one of Habbo's, the next
/// free place for one of the hotel's own - and for one of Habbo's whose place a pet of the
/// hotel's has. A place is never given twice, so a pet keeps its type whatever is added or
/// removed around it. The list the hotel published before counts too: a place it names a pet
/// at is that pet's, also while the hotel has no library of it.
/// </summary>
internal sealed class PetLibraries(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    ILogger<PetLibraries> logger
)
{
    /// <summary>The first place in the client's list.</summary>
    private const int FIRST = 0;

    // Places are given one caller at a time: a sync and an upload may run together.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _adopted;

    /// <summary>
    /// What Habbo's list of pets names: each place is a row, found by Habbo's place, and a new
    /// one takes Habbo's place unless a pet of the hotel's has it. A library of the hotel's own
    /// under the name Habbo lists is the type Habbo means, and keeps its place.
    /// </summary>
    /// <param name="listed">Each place of Habbo's list, with the library that draws it.</param>
    public async Task ListHabboAsync(
        IReadOnlyList<(int Type, string Library)> listed,
        CancellationToken ct
    )
    {
        var habbo = listed
            .Where(x => x.Type >= FIRST)
            .OrderBy(x => x.Type)
            .DistinctBy(x => x.Type)
            .ToList();

        if (habbo.Count == 0)
            return;

        var moved = new List<(int Habbo, int Type, string Library)>();

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            await AdoptHeldAsync(dbCtx, ct).ConfigureAwait(false);

            var rows = await dbCtx
                .PetTypes.OrderBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            var byHabbo = rows.Where(x => x.HabboId is not null)
                .ToDictionary(x => x.HabboId!.Value);
            var own = rows.Where(x => x.HabboId is null).ToList();
            // The next free place passes over those Habbo lists, so one of Habbo's that gives
            // way does not take another of Habbo's in turn.
            var places = new Places(
                rows.Select(x => x.Id),
                await PublishedAsync(dbCtx, ct).ConfigureAwait(false),
                habbo.Select(x => x.Type).ToHashSet()
            );

            foreach (var (type, library) in habbo)
            {
                if (byHabbo.TryGetValue(type, out var row))
                {
                    // Habbo draws the type from another library now.
                    row.Library = library;

                    continue;
                }

                row = own.FirstOrDefault(x => AssetBundleNumbers.NAMES.Equals(x.Library, library));

                if (row is not null)
                {
                    own.Remove(row);
                    row.HabboId = type;
                    byHabbo[type] = row;

                    continue;
                }

                row = new PetTypeEntity
                {
                    Id = places.Take(library, type),
                    Library = library,
                    HabboId = type,
                };
                dbCtx.PetTypes.Add(row);
                byHabbo[type] = row;

                if (row.Id != type)
                    moved.Add((type, row.Id, library));
            }

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        // The server's own pet behaviours, and Habbo's texts and products, know a pet by Habbo's
        // number: one that could not have it is drawn, and no more.
        foreach (var (was, type, library) in moved)
            logger.LogWarning(
                "Habbo's pet type {Habbo} ({Library}) is type {Type} here: a pet of the hotel's own has its place. Habbo's texts and products for it, and what the server does for a pet of type {Habbo}, name the other",
                was,
                library,
                type,
                was
            );
    }

    /// <summary>
    /// An uploaded library is a pet type: at the next free place, unless it is one already.
    /// </summary>
    public async Task KeepUploadAsync(string name, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            await AdoptHeldAsync(dbCtx, ct).ConfigureAwait(false);
            await GiveAsync(dbCtx, [name], ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Gives the pet libraries the hotel had before pet types were rows a place, where the
    /// migration found none for them (a pet never published): the first start after it, and
    /// before any place is given out.
    /// </summary>
    public async Task AdoptAsync(CancellationToken ct)
    {
        if (_adopted)
            return;

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            await AdoptHeldAsync(dbCtx, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task AdoptHeldAsync(TurboDbContext dbCtx, CancellationToken ct)
    {
        if (_adopted)
            return;

        var names = await dbCtx
            .AssetBundles.AsNoTracking()
            .Where(x =>
                x.Kind == AssetBundleKind.Pet
                && x.Hash != null
                && !dbCtx.PetTypes.Any(p => p.Library == x.Name)
            )
            .OrderBy(x => x.Id)
            .Select(x => x.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var adopted = await GiveAsync(dbCtx, names, ct).ConfigureAwait(false);

        _adopted = true;

        if (adopted > 0)
            logger.LogInformation("Gave {Count} pet libraries a pet type of their own", adopted);
    }

    /// <summary>
    /// A row at the next free place for each library that is no pet type yet, in the order
    /// given; how many it made. Under the gate.
    /// </summary>
    private static async Task<int> GiveAsync(
        TurboDbContext dbCtx,
        IReadOnlyList<string> names,
        CancellationToken ct
    )
    {
        if (names.Count == 0)
            return 0;

        var rows = await dbCtx
            .PetTypes.AsNoTracking()
            .Select(x => new { x.Id, x.Library })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var have = rows.Select(x => x.Library).ToHashSet(AssetBundleNumbers.NAMES);
        var places = new Places(
            rows.Select(x => x.Id),
            await PublishedAsync(dbCtx, ct).ConfigureAwait(false)
        );
        var made = 0;

        foreach (var name in names)
        {
            if (!have.Add(name))
                continue;

            dbCtx.PetTypes.Add(new PetTypeEntity { Id = places.Take(name), Library = name });
            made++;
        }

        if (made > 0)
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        return made;
    }

    /// <summary>
    /// The list of pet types the hotel published (<c>renderer.petTypes</c>): the library at each
    /// place, nothing at an empty one; empty when it has none, or one that does not read.
    /// </summary>
    public static async Task<List<string>> PublishedAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var stored = await dbCtx
            .GamedataVariables.AsNoTracking()
            .Where(x => x.Key == PublishedPets.PET_TYPES_VARIABLE)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(stored))
            return [];

        try
        {
            return JsonNode.Parse(stored) is JsonArray array
                ?
                [
                    .. array.Select(x =>
                        x is JsonValue value && value.TryGetValue<string>(out var name)
                            ? name
                            : string.Empty
                    ),
                ]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// The places a new pet type can take. A place a row has is taken, and so is one the
    /// published list names a pet at - but for that pet's own library, which takes it.
    /// </summary>
    private sealed class Places
    {
        private readonly RowNumbers _numbers;
        private readonly Dictionary<string, SortedSet<int>> _listed = new(AssetBundleNumbers.NAMES);

        /// <param name="rows">The places the pet types have.</param>
        /// <param name="published">The hotel's published list.</param>
        /// <param name="aside">The places the next free one passes over.</param>
        public Places(
            IEnumerable<int> rows,
            IReadOnlyList<string> published,
            IReadOnlySet<int>? aside = null
        )
        {
            var taken = rows.ToHashSet();
            var held = new List<int>();

            for (var place = 0; place < published.Count; place++)
            {
                if (published[place].Length == 0 || taken.Contains(place))
                    continue;

                held.Add(place);

                if (!_listed.TryGetValue(published[place], out var places))
                    _listed[published[place]] = places = [];

                places.Add(place);
            }

            _numbers = new RowNumbers(CustomNumbers.PETS, taken, held, aside);
        }

        /// <summary>
        /// The place a library's new type takes: one the published list names it at
        /// (<paramref name="wanted"/> among them first); else <paramref name="wanted"/> when it
        /// is free; else the next free one of the hotel's own range.
        /// </summary>
        public int Take(string library, int? wanted = null)
        {
            if (_listed.TryGetValue(library, out var places) && places.Count > 0)
            {
                var place = wanted is { } asked && places.Contains(asked) ? asked : places.Min;

                places.Remove(place);

                return place;
            }

            return wanted is { } habbo ? _numbers.Take(habbo) : _numbers.TakeNext();
        }
    }
}
