using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Packs;
using Turbo.Database.Extensions;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Rooms.Copies;

/// <summary>
/// Whole rooms as pack content (<c>content/rooms/&lt;key&gt;.json</c>, <c>docs/packs.md</c>):
/// each file is a room copy (<see cref="RoomCopy"/>), built through
/// <see cref="IRoomCopyService"/> for the player the install names, or the hotel's owner. A room
/// is built once and is its owner's from then on: a later version of the pack never changes
/// it, and installing again makes no second one unless staff deleted the first and ask for it
/// back. One that names furni, clothing, effects or pets the hotel lacks waits for them, unless
/// staff say to build it without.
/// <para>
/// A room is its file's name inside its pack and nothing outside it, so none of the hotel's is
/// ever taken for a pack's. The hotel's rooms are named by their id, never listed, and written
/// out only as a pack is made.
/// </para>
/// </summary>
internal sealed class RoomContentSection(
    IRoomCopyService copies,
    IFurnitureDefinitionProvider definitions,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGrainFactory grainFactory,
    TimeProvider time,
    ILogger<RoomContentSection> logger
) : IContentSection
{
    public const string NAME = "rooms";

    private const string FILE_TYPE = ".json";

    /// <summary>The largest copy taken in; a room of ten thousand wired boxes is under ten MB.</summary>
    private const long COPY_MAX_BYTES = 32L * 1024 * 1024;

    private const string NOT_A_COPY = "It is not a room copy";
    private const string BUILT_ONCE = "A room is built once.";
    private const string STOPPED = "The install was stopped before the room was built.";
    private const string NO_OWNER = "The hotel has no owner yet, so say whose rooms these become.";

    /// <summary>
    /// How a copy is read: a list or a text the file has as <c>null</c> where the record says there
    /// is always one is refused as the file is read, not found as the room is built.
    /// </summary>
    private static readonly JsonSerializerOptions READ = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
    };

    /// <summary>How a copy is written: what a furni has none of is left out, which <see cref="READ"/> takes for null.</summary>
    private static readonly JsonSerializerOptions WRITE = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Name => NAME;

    public string Title => "Rooms";

    /// <summary>After everything a room stands on: its category, its model, its furni.</summary>
    public int Order => 200;

    public string InstallNode => PermissionNodes.Admin.ROOMS_IMPORT;

    public string ExportNode => PermissionNodes.Admin.ROOMS_EXPORT;

    public bool Updates => false;

    public bool Listed => false;

    public async Task<PackItems> ReadPackAsync(string folder, CancellationToken ct)
    {
        var rooms = Path.Combine(folder, NAME);

        if (!Directory.Exists(rooms))
            return PackItems.Empty;

        var items = ImmutableArray.CreateBuilder<ContentItem>();
        var faults = ImmutableArray.CreateBuilder<ContentFault>();

        foreach (
            var path in Directory
                .EnumerateFiles(rooms)
                .Where(x =>
                    string.Equals(
                        Path.GetExtension(x),
                        FILE_TYPE,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .Order(StringComparer.Ordinal)
        )
        {
            var file = Path.GetFileName(path);
            var key = Path.GetFileNameWithoutExtension(path);

            if (key.Length is 0 or > ContentPackItemEntity.ITEM_KEY_MAX_LENGTH)
            {
                faults.Add(
                    new ContentFault(
                        file,
                        $"Its name is 1 to {ContentPackItemEntity.ITEM_KEY_MAX_LENGTH} characters."
                    )
                );
                continue;
            }

            if (new FileInfo(path).Length > COPY_MAX_BYTES)
            {
                faults.Add(
                    new ContentFault(
                        file,
                        $"It is larger than {COPY_MAX_BYTES / (1024 * 1024)} MB."
                    )
                );
                continue;
            }

            var text = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);

            if (Parse(text).Problem is { } why)
                faults.Add(new ContentFault(file, why));
            else
                items.Add(new ContentItem(key, text));
        }

        return new PackItems(items.ToImmutable(), faults.ToImmutable());
    }

    public async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        // By id alone: a room has no key of its own to be found under, and they are not listed.
        var ids = lookup?.TargetIds.Select(IdOf).OfType<int>().Distinct().ToList() ?? [];

        if (ids.Count == 0)
            return [];

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = dbCtx.ConfigureAwait(false);

        var names = await dbCtx
            .Rooms.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, ct)
            .ConfigureAwait(false);

        // Without a value: a room is never compared, and is written out only for a new pack.
        return
        [
            .. ids.Where(names.ContainsKey)
                .Select(x => new ContentRow(TargetOf(x), TargetOf(x), string.Empty)
                {
                    Name = names[x],
                }),
        ];
    }

    public ContentLabel LabelOf(ContentRow row) => new(row.Name);

    /// <summary>
    /// The furni in each room, and the clothing, effects and pets in it. Not the category it is in
    /// nor its plan: the first is found by name where a hotel has it, and the second is in the room.
    /// </summary>
    public async Task<ImmutableDictionary<string, ImmutableArray<ContentUse>>> UsesAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var uses = ImmutableDictionary.CreateBuilder<string, ImmutableArray<ContentUse>>(
            StringComparer.Ordinal
        );

        foreach (var row in rows)
            if (
                IdOf(row.TargetId) is { } id
                && await copies.ExportAsync(id, ct).ConfigureAwait(false) is { } copy
            )
                uses[row.Key] =
                [
                    .. FurniOf(copy.FloorItems.Select(x => x.Name), ProductType.Floor),
                    .. FurniOf(copy.WallItems.Select(x => x.Name), ProductType.Wall),
                    .. ContentUse.Numbered(numbers =>
                        RoomCopyNumbers.Write(copy, numbers, definitions)
                    ),
                ];

        return uses.ToImmutable();

        static IEnumerable<ContentUse> FurniOf(IEnumerable<string?> names, ProductType type) =>
            names
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .Select(x => ContentUse.Furni(x, type));
    }

    public async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        var missing = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(
            StringComparer.Ordinal
        );

        if (options.RoomsWithoutMissingFurni)
            return missing.ToImmutable();

        foreach (var item in items)
        {
            if (Parse(item.Value).Copy is not { } copy)
                continue;

            // A copy that can't be built at all is refused as it is written, with why.
            var plan = await copies.PlanAsync(copy, ct).ConfigureAwait(false);

            if (!plan.Succeeded)
                continue;

            // A furni the copy has no class name for can never arrive: nothing waits for it.
            var named = copy
                .FloorItems.Select(x => x.Name)
                .Concat(copy.WallItems.Select(x => x.Name))
                .OfType<string>()
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            ImmutableArray<string> lacks =
            [
                .. plan
                    .Value.Missing.Where(x => named.Contains(x.Name))
                    .Select(x => ContentNames.Furni(x.Name)),
                .. plan.Value.MissingContent,
            ];

            if (!lacks.IsEmpty)
                missing[item.Key] = lacks;
        }

        return missing.ToImmutable();
    }

    public ImmutableArray<string> Brings(ContentItem item) => [];

    public async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var written = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);
        var (owner, noOwner) = await OwnerAsync(batch.Options, ct).ConfigureAwait(false);
        var categories = await CategoriesAsync(ct).ConfigureAwait(false);

        foreach (var item in batch.Items)
        {
            // Never asked for: the section does not update.
            if (item.TargetId is not null)
            {
                written.Add(ContentWritten.Refused(item.Key, BUILT_ONCE));
                continue;
            }

            var (copy, unreadable) = Parse(item.Value);

            if (copy is null || owner is not { } ownerId)
            {
                written.Add(ContentWritten.Refused(item.Key, unreadable ?? noOwner ?? NO_OWNER));
                continue;
            }

            var target = new RoomCopyTarget
            {
                OwnerId = ownerId,
                Name = string.Empty,
                CategoryId =
                    copy.Room?.CategoryName?.Trim() is { Length: > 0 } category
                    && categories.TryGetValue(category, out var categoryId)
                        ? categoryId
                        : 0,
                BuilderId = batch.Actor.Player,
            };

            written.Add(
                batch.DryRun
                    ? await PlanAsync(item.Key, copy, target, ct).ConfigureAwait(false)
                    : await BuildAsync(batch.Actor, item.Key, copy, target, ct)
                        .ConfigureAwait(false)
            );
        }

        return written.MoveToImmutable();
    }

    public async Task<IReadOnlyDictionary<string, byte[]>> WritePackAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var row in rows)
            if (
                IdOf(row.TargetId) is { } id
                && await copies.ExportAsync(id, ct).ConfigureAwait(false) is { } copy
            )
                files[$"{NAME}/{row.Key}{FILE_TYPE}"] = JsonSerializer.SerializeToUtf8Bytes(
                    copy,
                    WRITE
                );

        return files;
    }

    private async Task<ContentWritten> PlanAsync(
        string key,
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    )
    {
        var plan = await copies.PlanAsync(copy, target, ct).ConfigureAwait(false);

        // A dry run has no id for a room it would build.
        return plan.Succeeded
            ? ContentWritten.Done(key, string.Empty)
            : ContentWritten.Refused(key, plan.Problem);
    }

    /// <summary>
    /// Builds one room. It never throws for the room: one that fails, or that the install was
    /// stopped before, is refused with why, so the rooms built before it are still answered and
    /// the ledger knows them. A room it did not hear of would be built a second time.
    /// </summary>
    private async Task<ContentWritten> BuildAsync(
        ContentActor actor,
        string key,
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    )
    {
        if (ct.IsCancellationRequested)
            return ContentWritten.Refused(key, STOPPED);

        try
        {
            var built = await copies.BuildAsync(copy, target, ct).ConfigureAwait(false);

            return built.Succeeded
                ? ContentWritten.Done(key, TargetOf(built.Value.RoomId.Value))
                : ContentWritten.Refused(key, built.Problem);
        }
        catch (OperationCanceledException)
        {
            // The copy service took the half-made room away again.
            return ContentWritten.Refused(key, STOPPED);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "The room {Key} of the pack {PackKey} could not be built for player {OwnerId}",
                key,
                actor.PackKey,
                target.OwnerId
            );

            return ContentWritten.Refused(key, $"It could not be built: {ex.Message}");
        }
    }

    /// <summary>
    /// Whose the rooms become: the player the install names, or the hotel's owner. Or why
    /// nobody's.
    /// </summary>
    private async Task<(PlayerId? Owner, string? Problem)> OwnerAsync(
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        if (options.RoomOwner?.Trim() is not { Length: > 0 } name)
            return await FirstOwnerAsync(ct).ConfigureAwait(false) is { } owner
                ? (owner, null)
                : (null, NO_OWNER);

        return
            await grainFactory
                .GetPlayerDirectoryGrain()
                .GetPlayerIdAsync(name, ct)
                .ConfigureAwait(false)
                is { } named
            ? (named, null)
            : (null, $"There is no player called {name}.");
    }

    /// <summary>The hotel's owner, the one made first where it has several.</summary>
    private async Task<PlayerId?> FirstOwnerAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = dbCtx.ConfigureAwait(false);

        var owner = await dbCtx
            .PlayerPermissionNodes.AsNoTracking()
            .OfOwners(now)
            .OrderBy(x => x.Id)
            .Select(x => (int?)x.PlayerEntityId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return owner is { } id ? PlayerId.Parse(id) : null;
    }

    /// <summary>The navigator's room categories by name, whatever its case.</summary>
    private async Task<Dictionary<string, int>> CategoriesAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = dbCtx.ConfigureAwait(false);

        var categories = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (
            var category in await dbCtx
                .NavigatorFlatCategories.AsNoTracking()
                .OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Name })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            categories.TryAdd(category.Name.Trim(), category.Id);

        return categories;
    }

    private static (RoomCopy? Copy, string? Problem) Parse(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<RoomCopy>(text, READ) is { } copy
                ? (copy, null)
                : (null, $"{NOT_A_COPY}.");
        }
        catch (JsonException ex)
        {
            return (null, $"{NOT_A_COPY}: {ex.Message}");
        }
    }

    private static string TargetOf(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static int? IdOf(string? targetId) =>
        int.TryParse(targetId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
}
