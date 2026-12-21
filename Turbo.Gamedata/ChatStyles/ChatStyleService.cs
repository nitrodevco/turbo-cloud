using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Providers;

namespace Turbo.Gamedata.ChatStyles;

/// <summary>
/// <see cref="IChatStyleService"/> over <c>player_chat_styles</c>, its bitmaps and the library's
/// other bitmaps. After every change the habbo-free-flow-chat-com bundle is built again as
/// nitro-studio builds it - each style's bitmaps (and the library's others) on one sheet, untrimmed
/// so the reg points still count from each bitmap's edges, and chat-style-definitions.json in the
/// order the client's picker lists them - and kept in the bundle store as a template, where the
/// publish targets take it from.
/// </summary>
internal sealed partial class ChatStyleService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IAssetBundleStore store,
    IChatStyleProvider chatStyles,
    HabboClientService client,
    IOptions<GamedataConfig> gamedataConfig,
    TimeProvider time,
    ILogger<ChatStyleService> logger
) : IChatStyleService
{
    /// <summary>The library the client loads its chat bubbles from (<c>asset.bundles.templates</c>).</summary>
    public const string LIBRARY = "habbo-free-flow-chat-com";

    public const string DEFINITIONS_FILE = "chat-style-definitions.json";

    /// <summary>The bitmaps every style the client draws has.</summary>
    public static readonly ImmutableArray<string> REQUIRED_BITMAPS =
    [
        "chat_bubble_base",
        "selector_preview",
    ];

    /// <summary>
    /// The pointer under a bubble. Most styles have one, but the client draws a style without it
    /// (<c>ChatStyleLibrary</c> asks for it by name, for a style that is not anonymous, and
    /// <c>ChatStyle.pointerTexture</c> may be none): Habbo ships such styles, the bubble alone.
    /// </summary>
    public const string POINTER_BITMAP = "chat_bubble_pointer";

    /// <summary>The bitmaps only some styles have, which the definitions list by name.</summary>
    public static readonly ImmutableArray<string> OPTIONAL_BITMAPS =
    [
        "chat_bubble_color",
        "icon",
        "chat_bubble_emblem",
        "chat_bubble_emblem_multiline",
    ];

    /// <summary>Every bitmap a style can have, in the client's order.</summary>
    public static readonly ImmutableArray<string> BITMAPS =
    [
        REQUIRED_BITMAPS[0],
        POINTER_BITMAP,
        .. REQUIRED_BITMAPS[1..],
        .. OPTIONAL_BITMAPS,
    ];

    /// <summary>The longest side a style's bitmap may have; the client's are a few dozen pixels.</summary>
    public const int BITMAP_MAX_SIDE = 512;

    /// <summary>Static styles (the picker's) are numbered under this; 1000-9999 are NFT styles.</summary>
    public const int STATIC_ID_LIMIT = 1000;

    private const int DEFAULT_STYLE_ID = 0;
    private const string STYLE_PREFIX = LIBRARY + "-style_";

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly SemaphoreSlim _writes = new(1, 1);

    public async Task<ChatStyleList> ListAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .PlayerChatStyles.AsNoTracking()
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.ClientStyleId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var bitmaps = (
            await dbCtx
                .PlayerChatStyleBitmaps.AsNoTracking()
                .Select(x => new { x.ChatStyleId, x.File })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToLookup(x => x.ChatStyleId, x => x.File);
        var owners = await dbCtx
            .PlayerOwnedChatStyles.AsNoTracking()
            .GroupBy(x => x.ChatStyleId)
            .Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct)
            .ConfigureAwait(false);
        var bundle = await dbCtx
            .AssetBundles.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Kind == AssetBundleKind.Template && x.Name == LIBRARY, ct)
            .ConfigureAwait(false);
        var library = await dbCtx
            .ChatStyleLibraryBitmaps.AsNoTracking()
            .CountAsync(ct)
            .ConfigureAwait(false);
        var taken = rows.Select(x => x.ClientStyleId).ToHashSet();
        var looks = await ClientLookStatesAsync(dbCtx, rows, ct).ConfigureAwait(false);

        return new ChatStyleList
        {
            Styles =
            [
                .. rows.Select(x =>
                {
                    var files = bitmaps[x.Id].Order(StringComparer.Ordinal).ToImmutableArray();

                    return new ChatStyleDefinitionSnapshot
                    {
                        Id = x.Id,
                        ClientStyleId = x.ClientStyleId,
                        AssetId = x.Name ?? string.Empty,
                        ClubOnly = x.ClubOnly,
                        AmbassadorOnly = x.AmbassadorOnly,
                        StaffOnly = x.StaffOnly,
                        Purchasable = x.Purchasable,
                        System = x.System,
                        StaffOverrideable = x.StaffOverrideable,
                        AllowHtml = x.AllowHtml,
                        Notification = x.Notification,
                        RegPoints = x.RegPoints,
                        Bitmaps = files,
                        SortOrder = x.SortOrder,
                        Owners = owners.GetValueOrDefault(x.Id),
                        Drawable = IsDrawable(x, files),
                        FromClient = looks.GetValueOrDefault(x.Id).FromClient,
                        ChangedHere = looks.GetValueOrDefault(x.Id).Changed,
                    };
                }),
            ],
            NextId = Enumerable
                .Range(1, STATIC_ID_LIMIT - 1)
                .FirstOrDefault(x => !taken.Contains(x)),
            Bundle = bundle?.ToSnapshot(true, []),
            LibraryBitmaps = library,
        };
    }

    public async Task<byte[]?> GetBitmapAsync(int id, string file, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .PlayerChatStyleBitmaps.AsNoTracking()
            .Where(x => x.ChatStyleId == id && x.File == file)
            .Select(x => x.Data)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<int> SaveAsync(
        int id,
        ChatStyleEdit edit,
        PlayerId player,
        CancellationToken ct
    )
    {
        var saved = (
            await SaveManyAsync([(id, edit)], player, null, dryRun: false, ct).ConfigureAwait(false)
        )[0];

        return saved.Refusal is { } why ? throw new ArgumentException(why) : saved.Id;
    }

    /// <summary>
    /// Several styles saved as one: each as <see cref="SaveAsync"/> saves it, which is a batch of
    /// one, a later style checked against the earlier ones, and the bundle built once after them
    /// all. Each answers its row id, or why it can't be kept; a style that is refused leaves the
    /// others saved. On a dry run everything is checked and nothing is kept, and a style it would
    /// add answers the id 0. <paramref name="pluginKey"/> is the plugin whose content the styles
    /// are, which the log then names.
    /// </summary>
    internal async Task<ImmutableArray<(int Id, string? Refusal)>> SaveManyAsync(
        IReadOnlyList<(int Id, ChatStyleEdit Edit)> saves,
        PlayerId player,
        string? pluginKey,
        bool dryRun,
        CancellationToken ct
    )
    {
        await _writes.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);
            // One transaction: a later style finds the earlier ones, and a dry run leaves nothing.
            var tx = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await using var txScope = tx.ConfigureAwait(false);

            var saved = ImmutableArray.CreateBuilder<(int Id, string? Refusal)>(saves.Count);
            var rows = new List<PlayerChatStyleEntity>();

            foreach (var (id, edit) in saves)
            {
                try
                {
                    var row = await StageAsync(dbCtx, id, edit, ct).ConfigureAwait(false);

                    rows.Add(row);
                    saved.Add((dryRun && id == 0 ? 0 : row.Id, null));
                }
                catch (ArgumentException ex)
                {
                    // What it changed before it was refused is not the next style's to save.
                    dbCtx.ChangeTracker.Clear();
                    saved.Add((0, ex.Message));
                }
            }

            if (dryRun || rows.Count == 0)
                return saved.MoveToImmutable();

            await tx.CommitAsync(ct).ConfigureAwait(false);

            foreach (var row in rows)
                logger.LogInformation(
                    "{Who} saved chat style {ClientStyleId} ({AssetId}) with {Bitmaps} bitmaps",
                    WhoOf(player, pluginKey),
                    row.ClientStyleId,
                    row.Name,
                    row.Bitmaps?.Count ?? 0
                );

            await AfterChangeAsync(dbCtx, ct).ConfigureAwait(false);

            return saved.MoveToImmutable();
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Who a change is logged as made by: the player, or the plugin whose content it is and who installed it.</summary>
    private static string WhoOf(PlayerId player, string? pluginKey) =>
        pluginKey is null ? $"Player {player}" : $"Plugin {pluginKey} (player {player})";

    /// <summary>
    /// One style checked and saved on <paramref name="dbCtx"/>, which the caller's transaction
    /// keeps or drops; throws <see cref="ArgumentException"/>, with why, for one it can't keep.
    /// </summary>
    private static async Task<PlayerChatStyleEntity> StageAsync(
        TurboDbContext dbCtx,
        int id,
        ChatStyleEdit edit,
        CancellationToken ct
    )
    {
        // Everything that can be checked without the database is, before anything is read.
        var assetId = AssetIdOf(edit.AssetId);
        var regPoints = edit.RegPoints is null ? null : NormalizeRegPoints(edit.RegPoints);
        var files = (edit.Files ?? new Dictionary<string, byte[]?>()).ToDictionary(
            x => x.Key,
            x => x.Value is null ? null : DecodeBitmap(x.Key, x.Value).EncodePng()
        );

        PlayerChatStyleEntity row;

        if (id == 0)
        {
            row = new PlayerChatStyleEntity
            {
                ClientStyleId = 0,
                SortOrder =
                    (
                        await dbCtx
                            .PlayerChatStyles.MaxAsync(x => (int?)x.SortOrder, ct)
                            .ConfigureAwait(false)
                        ?? -1
                    ) + 1,
                Bitmaps = [],
            };
            dbCtx.PlayerChatStyles.Add(row);
        }
        else
        {
            row = await dbCtx
                .PlayerChatStyles.Include(x => x.Bitmaps)
                .FirstOrDefaultAsync(x => x.Id == id, ct)
                .ConfigureAwait(false)
                ?? throw new ArgumentException($"There is no chat style {id}.");
        }

        var clientStyleId = edit.ClientStyleId ?? (id == 0 ? null : row.ClientStyleId);

        if (clientStyleId is not >= 0)
            throw new ArgumentException(
                "A chat style needs the id the client knows its bubble by, from 0."
            );

        assetId ??= row.Name;

        if (string.IsNullOrEmpty(assetId))
            throw new ArgumentException(
                "A chat style needs its asset id: its bitmaps are named after it."
            );

        var others = dbCtx.PlayerChatStyles.AsNoTracking().Where(x => x.Id != id);

        if (await others.AnyAsync(x => x.ClientStyleId == clientStyleId, ct).ConfigureAwait(false))
            throw new ArgumentException($"Chat style {clientStyleId} is in the list already.");

        if (await others.AnyAsync(x => x.Name == assetId, ct).ConfigureAwait(false))
            throw new ArgumentException($"Another chat style is called {assetId}.");

        row.ClientStyleId = clientStyleId.Value;
        row.Name = assetId;
        row.ClubOnly = edit.ClubOnly ?? row.ClubOnly;
        row.AmbassadorOnly = edit.AmbassadorOnly ?? row.AmbassadorOnly;
        row.StaffOnly = edit.StaffOnly ?? row.StaffOnly;
        row.Purchasable = edit.Purchasable ?? row.Purchasable;
        row.System = edit.System ?? row.System;
        row.StaffOverrideable = edit.StaffOverrideable ?? row.StaffOverrideable;
        row.AllowHtml = edit.AllowHtml ?? row.AllowHtml;
        row.Notification = edit.Notification ?? row.Notification;
        row.RegPoints = regPoints ?? row.RegPoints;

        if (
            row.ClientStyleId == DEFAULT_STYLE_ID
            && (
                row.ClubOnly || row.AmbassadorOnly || row.StaffOnly || row.Purchasable || row.System
            )
        )
            throw new ArgumentException(
                "The normal bubble (0) is everyone's: a line in a bubble its speaker may not use falls back to it."
            );

        var bitmaps = row.Bitmaps ??= [];

        // A new style starts with the bitmaps of the one it was made from.
        if (id == 0 && edit.CopyFrom is { } from)
        {
            var source = await dbCtx
                .PlayerChatStyleBitmaps.AsNoTracking()
                .Where(x => x.ChatStyleId == from)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            foreach (var bitmap in source.Where(x => !files.ContainsKey(x.File)))
                bitmaps.Add(
                    new PlayerChatStyleBitmapEntity
                    {
                        ChatStyleId = 0,
                        File = bitmap.File,
                        Data = bitmap.Data,
                    }
                );
        }

        foreach (var (file, data) in files)
        {
            var kept = bitmaps.FirstOrDefault(x => x.File == file);

            if (data is null)
            {
                if (kept is not null)
                    bitmaps.Remove(kept);
            }
            else if (kept is not null)
                kept.Data = data;
            else
                bitmaps.Add(
                    new PlayerChatStyleBitmapEntity
                    {
                        ChatStyleId = 0,
                        File = file,
                        Data = data,
                    }
                );
        }

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        return row;
    }

    public async Task<bool> DeleteAsync(int id, PlayerId player, CancellationToken ct)
    {
        var (removed, refusal) = (
            await DeleteManyAsync([id], player, null, dryRun: false, ct).ConfigureAwait(false)
        )[0];

        return refusal is { } why ? throw new ArgumentException(why) : removed;
    }

    /// <summary>
    /// Several styles removed as one, the bundle built once after them: each answers whether it
    /// was there to remove, or why it stays (the normal bubble, a style players own). On a dry
    /// run nothing is removed, and each answers as it would. <see cref="DeleteAsync"/> is a batch
    /// of one.
    /// </summary>
    internal async Task<ImmutableArray<(bool Removed, string? Refusal)>> DeleteManyAsync(
        IReadOnlyList<int> ids,
        PlayerId player,
        string? pluginKey,
        bool dryRun,
        CancellationToken ct
    )
    {
        await _writes.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            var rows = await dbCtx
                .PlayerChatStyles.Where(x => ids.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, ct)
                .ConfigureAwait(false);
            var owners = await dbCtx
                .PlayerOwnedChatStyles.Where(x => ids.Contains(x.ChatStyleId))
                .GroupBy(x => x.ChatStyleId)
                .Select(x => new { x.Key, Count = x.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, ct)
                .ConfigureAwait(false);
            var answers = ImmutableArray.CreateBuilder<(bool Removed, string? Refusal)>(ids.Count);
            var removed = new List<PlayerChatStyleEntity>();

            foreach (var id in ids)
            {
                // Gone already, or named twice.
                if (!rows.Remove(id, out var row))
                    answers.Add((false, null));
                else if (row.ClientStyleId == DEFAULT_STYLE_ID)
                    answers.Add(
                        (false, "The normal bubble (0) can't be removed: lines fall back to it.")
                    );
                else if (owners.GetValueOrDefault(id) is > 0 and var count)
                    answers.Add(
                        (
                            false,
                            $"{count} {(count == 1 ? "player owns" : "players own")} it; make it a system style instead to stop it being used."
                        )
                    );
                else
                {
                    removed.Add(row);
                    answers.Add((true, null));
                }
            }

            if (dryRun || removed.Count == 0)
                return answers.MoveToImmutable();

            dbCtx.PlayerChatStyles.RemoveRange(removed);
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            foreach (var row in removed)
                logger.LogInformation(
                    "{Who} removed chat style {ClientStyleId} ({AssetId})",
                    WhoOf(player, pluginKey),
                    row.ClientStyleId,
                    row.Name
                );

            await AfterChangeAsync(dbCtx, ct).ConfigureAwait(false);

            return answers.MoveToImmutable();
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>
    /// The styles with these client ids or these row ids, each with its bitmaps, in the picker's
    /// order; every style when neither is given.
    /// </summary>
    internal async Task<List<PlayerChatStyleEntity>> HeldAsync(
        IReadOnlyCollection<int>? clientStyleIds,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx.PlayerChatStyles.AsNoTracking().Include(x => x.Bitmaps).AsQueryable();

        if (clientStyleIds is not null || ids is not null)
        {
            var byClientId = clientStyleIds ?? [];
            var byId = ids ?? [];

            query = query.Where(x => byClientId.Contains(x.ClientStyleId) || byId.Contains(x.Id));
        }

        return await query
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.ClientStyleId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Styles taken in from Habbo's client: each style read gets its look, and one the hotel lacks
    /// is added with who may use it as the client says; the hotel's own say on the ones it has
    /// stays. The library's other bitmaps are replaced by the client's. A style whose look the
    /// hotel changed since <paramref name="looks"/> - the looks last taken, by client id - is left
    /// as it is unless <paramref name="replaceChanged"/>, and the looks taken now are written
    /// into it.
    /// </summary>
    private async Task<ChatStyleImportResult> ApplyImportAsync(
        ReadBundleResult read,
        string source,
        Dictionary<int, string> looks,
        bool replaceChanged,
        PlayerId player,
        CancellationToken ct,
        bool resetAccess = false
    )
    {
        await _writes.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);
            var tx = await dbCtx.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await using var txScope = tx.ConfigureAwait(false);

            var rows = (
                await dbCtx
                    .PlayerChatStyles.Include(x => x.Bitmaps)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            ).ToDictionary(x => x.ClientStyleId);
            var added = 0;
            var updated = 0;
            var kept = 0;

            foreach (var (style, order) in read.Styles.Select((x, i) => (x, i)))
            {
                var incoming = LookOf(style);

                if (rows.TryGetValue(style.Id, out var existing))
                {
                    var current = LookOf(existing);

                    // Changed here since it was last taken from the client.
                    if (
                        current != incoming
                        && !replaceChanged
                        && looks.TryGetValue(style.Id, out var taken)
                        && taken != current
                    )
                    {
                        existing.SortOrder = order;
                        kept++;

                        continue;
                    }
                }

                looks[style.Id] = incoming;

                if (!rows.TryGetValue(style.Id, out var row))
                {
                    // A style the hotel hasn't had: who may speak with it is what the client says.
                    row = new PlayerChatStyleEntity { ClientStyleId = style.Id, Bitmaps = [] };
                    ClientAccess(row, style);
                    dbCtx.PlayerChatStyles.Add(row);
                    rows[style.Id] = row;
                    added++;
                }
                else
                {
                    // A reset puts who may speak with it back too; a take-in keeps the hotel's.
                    if (resetAccess)
                        ClientAccess(row, style);

                    updated++;
                }

                // Another row with this asset id gives it up: the client's is the look it names.
                foreach (var other in rows.Values.Where(x => x != row && x.Name == style.AssetId))
                    other.Name = null;

                row.Name = style.AssetId;
                row.StaffOverrideable = style.Flag("staffOverrideable");
                row.AllowHtml = style.Flag("allowHTML");
                row.Notification = style.Flag("notification");
                row.RegPoints = style.RegPoints;
                row.SortOrder = order;

                var bitmaps = row.Bitmaps ??= [];

                bitmaps.Clear();

                foreach (var (file, data) in style.Bitmaps)
                    bitmaps.Add(
                        new PlayerChatStyleBitmapEntity
                        {
                            ChatStyleId = row.Id,
                            File = file,
                            Data = data,
                        }
                    );
            }

            await dbCtx.ChatStyleLibraryBitmaps.ExecuteDeleteAsync(ct).ConfigureAwait(false);

            foreach (var (name, data) in read.Library)
                dbCtx.ChatStyleLibraryBitmaps.Add(
                    new ChatStyleLibraryBitmapEntity { Name = name, Data = data }
                );

            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            logger.LogInformation(
                "Player {PlayerId} took in the chat styles of {Source}: {Added} styles added, {Updated} updated, {Kept} kept as changed here, {Library} library bitmaps",
                player,
                source,
                added,
                updated,
                kept,
                read.Library.Count
            );

            await AfterChangeAsync(dbCtx, ct).ConfigureAwait(false);

            return new ChatStyleImportResult
            {
                Added = added,
                Updated = updated,
                LibraryBitmaps = read.Library.Count,
                Kept = kept,
            };
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>Who may speak with a style, as the client's chat library says.</summary>
    private static void ClientAccess(PlayerChatStyleEntity row, ImportedStyle style)
    {
        row.ClubOnly = style.Flag("hcOnly");
        row.AmbassadorOnly = style.Flag("ambassadorOnly");
        row.Purchasable = style.Flag("purchasable") || style.Id is >= STATIC_ID_LIMIT and < 10000;
        row.System = style.Flag("systemStyle");
        row.StaffOnly = style.AssetId == "staff";
    }

    public async Task<bool> RebuildAsync(CancellationToken ct)
    {
        await _writes.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            return await BuildAsync(dbCtx, ct).ConfigureAwait(false);
        }
        finally
        {
            _writes.Release();
        }
    }

    /// <summary>What a chat changes: who may speak with a style at once, and the bundle the client draws them from.</summary>
    private async Task AfterChangeAsync(TurboDbContext dbCtx, CancellationToken ct)
    {
        await chatStyles.ReloadAsync(ct).ConfigureAwait(false);
        await BuildAsync(dbCtx, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The habbo-free-flow-chat-com bundle, built from every style the client can draw and the
    /// library's other bitmaps, and kept in the bundle store; false, and nothing built, when no
    /// style can be drawn.
    /// </summary>
    private async Task<bool> BuildAsync(TurboDbContext dbCtx, CancellationToken ct)
    {
        var rows = await dbCtx
            .PlayerChatStyles.AsNoTracking()
            .Include(x => x.Bitmaps)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.ClientStyleId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var library = await dbCtx
            .ChatStyleLibraryBitmaps.AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var drawn = rows.Where(x => IsDrawable(x, [.. (x.Bitmaps ?? []).Select(b => b.File)]))
            .ToList();

        if (drawn.Count == 0)
            return false;

        var images = new ImageBundle();

        void Add(string name, byte[] data)
        {
            images.Images[name] = RgbaImage.Decode(data);
            images.Reference(name);
        }

        foreach (var row in drawn)
        foreach (var bitmap in row.Bitmaps!)
            Add($"{STYLE_PREFIX}{row.Name}_{bitmap.File}", bitmap.Data);

        foreach (var bitmap in library)
            Add(bitmap.Name, bitmap.Data);

        var sheet = SpriteSheetPacker.Pack(images, LIBRARY, trim: false)
            ?? throw new InvalidOperationException("The chat styles' bitmaps could not be packed.");
        var definitions = new JsonObject
        {
            ["defaultId"] = DEFAULT_STYLE_ID,
            ["styles"] = new JsonArray([.. drawn.Select(row => (JsonNode)Definition(row))]),
        };
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"{LIBRARY}.json"] = Json(
                new JsonObject
                {
                    ["type"] = LIBRARY,
                    ["assets"] = new JsonArray([
                        .. images
                            .Referenced.Order(StringComparer.Ordinal)
                            .Select(name => (JsonNode)new JsonObject { ["name"] = name }),
                    ]),
                }
            ),
            [$"{LIBRARY}_spritesheet.json"] = Json(sheet.Frames),
            [$"{LIBRARY}.png"] = sheet.Sheet.EncodePng(),
            [DEFINITIONS_FILE] = Json(definitions),
        };
        var data = NitroBundle.Create(files).Write();
        var hash = await store
            .WriteAsync(AssetBundleKind.Template, LIBRARY, data, ct)
            .ConfigureAwait(false);
        var bundle = await dbCtx
            .AssetBundles.FirstOrDefaultAsync(
                x => x.Kind == AssetBundleKind.Template && x.Name == LIBRARY,
                ct
            )
            .ConfigureAwait(false);

        if (bundle is null)
        {
            bundle = new AssetBundleEntity
            {
                Kind = AssetBundleKind.Template,
                Name = LIBRARY,
                Source = AssetBundleSource.Built,
            };
            dbCtx.AssetBundles.Add(bundle);
        }

        bundle.Source = AssetBundleSource.Built;
        bundle.Revision = null;
        bundle.Hash = hash;
        bundle.Size = data.LongLength;
        bundle.Error = null;
        bundle.Retry = false;
        bundle.UpdatedAt = time.GetUtcNow().UtcDateTime;

        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

        logger.LogInformation(
            "Built the {Library} bundle: {Styles} chat styles, {Bytes} bytes ({Hash})",
            LIBRARY,
            drawn.Count,
            data.LongLength,
            hash
        );

        return true;
    }

    /// <summary>A style's entry of chat-style-definitions.json: only the flags that are on, as the client's file has them.</summary>
    private static JsonObject Definition(PlayerChatStyleEntity row)
    {
        var flags = new JsonObject();

        void Flag(string name, bool on)
        {
            if (on)
                flags[name] = true;
        }

        Flag("systemStyle", row.System);
        Flag("purchasable", row.Purchasable);
        Flag("hcOnly", row.ClubOnly);
        Flag("staffOverrideable", row.StaffOverrideable);
        Flag("allowHTML", row.AllowHtml);
        Flag("ambassadorOnly", row.AmbassadorOnly);
        Flag("notification", row.Notification);

        var files = (row.Bitmaps ?? []).Select(x => x.File).ToHashSet(StringComparer.Ordinal);

        return new JsonObject
        {
            ["id"] = row.ClientStyleId,
            ["assetId"] = row.Name,
            ["flags"] = flags,
            ["regPoints"] = JsonNode.Parse(row.RegPoints!),
            ["bitmaps"] = new JsonArray([
                .. OPTIONAL_BITMAPS.Where(files.Contains).Select(x => (JsonNode)x),
            ]),
        };
    }

    private static bool IsDrawable(PlayerChatStyleEntity row, IReadOnlyCollection<string> files) =>
        !string.IsNullOrEmpty(row.Name)
        && row.RegPoints is not null
        && REQUIRED_BITMAPS.All(files.Contains);

    /// <summary>A bitmap as the bundle keeps it: an image of a style's own files, read and written again as PNG.</summary>
    /// <summary>An asset id trimmed, or none; throws for one the client's asset names can't hold.</summary>
    internal static string? AssetIdOf(string? assetId)
    {
        var trimmed = assetId?.Trim();

        return trimmed is null || AssetIdPattern().IsMatch(trimmed)
            ? trimmed
            : throw new ArgumentException(
                "A chat style's name is the client's asset id for it: letters, digits, _ and -, 64 at most."
            );
    }

    /// <summary>
    /// What tells one bitmap from another, whatever wrote its file: a hash of its size and its
    /// pixels. Two PNG files of one picture differ in their bytes and not in this.
    /// </summary>
    internal static string PixelsOf(RgbaImage image)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> size = stackalloc byte[8];

        BinaryPrimitives.WriteInt32LittleEndian(size, image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(size[4..], image.Height);
        hash.AppendData(size);
        hash.AppendData(image.Pixels);

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>One of a style's bitmaps read; throws for a file that is none, is no image or is too large.</summary>
    internal static RgbaImage DecodeBitmap(string file, byte[] data)
    {
        if (!BITMAPS.Contains(file))
            throw new ArgumentException(
                $"{file} is not a chat style's bitmap: {string.Join(", ", BITMAPS)}."
            );

        RgbaImage image;

        try
        {
            image = RgbaImage.Decode(data);
        }
        catch (AssetFormatException ex)
        {
            throw new ArgumentException($"{file} is not an image: {ex.Message}", ex);
        }

        if (image.Width > BITMAP_MAX_SIDE || image.Height > BITMAP_MAX_SIDE)
            throw new ArgumentException(
                $"{file} is {image.Width}x{image.Height}; a chat style's bitmap is {BITMAP_MAX_SIDE} pixels a side at most."
            );

        return image;
    }

    /// <summary>
    /// Reg points as the client reads them (<c>ChatStyleRegPoints</c>), written compactly: the
    /// nine-slice and the text's margins, and any of the others by their kind. A key the client
    /// doesn't read, or a value of the wrong kind, is refused.
    /// </summary>
    internal static string NormalizeRegPoints(string json)
    {
        JsonObject points;

        try
        {
            points =
                JsonNode.Parse(json) as JsonObject
                ?? throw new ArgumentException("Reg points are a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"The reg points are not JSON: {ex.Message}", ex);
        }

        var normalized = new JsonObject();

        foreach (var (key, value) in points)
        {
            if (value is null)
                continue;

            normalized[key] = RegPointKinds.TryGetValue(key, out var kind)
                ? kind switch
                {
                    RegPointKind.Rect => Rect(key, value),
                    RegPointKind.Point => Point(key, value),
                    RegPointKind.Int => Int(key, value),
                    RegPointKind.Ints => new JsonArray([
                        .. (value as JsonArray ?? throw Wrong(key, "a list of numbers")).Select(x =>
                            (JsonNode)Int(key, x!)
                        ),
                    ]),
                    RegPointKind.Bool => value is JsonValue flag
                    && flag.TryGetValue<bool>(out var on)
                        ? JsonValue.Create(on)
                        : throw Wrong(key, "true or false"),
                    _ => value is JsonValue text
                    && text.TryGetValue<string>(out var words)
                    && words.Length <= 64
                        ? JsonValue.Create(words)
                        : throw Wrong(key, "a text of 64 at most"),
                }
                : throw new ArgumentException($"{key} is not a reg point the client reads.");
        }

        foreach (var required in (string[])["scale9", "textFieldMargins"])
            if (!normalized.ContainsKey(required))
                throw new ArgumentException($"A chat style's reg points need {required}.");

        return normalized.ToJsonString(JSON);
    }

    private static JsonObject Rect(string key, JsonNode value) =>
        value is JsonObject rect
            ? new JsonObject
            {
                ["x"] = Int(key, rect["x"]),
                ["y"] = Int(key, rect["y"]),
                ["width"] = Int(key, rect["width"]),
                ["height"] = Int(key, rect["height"]),
            }
            : throw Wrong(key, "a rectangle (x, y, width, height)");

    private static JsonObject Point(string key, JsonNode value) =>
        value is JsonObject point
            ? new JsonObject { ["x"] = Int(key, point["x"]), ["y"] = Int(key, point["y"]) }
            : throw Wrong(key, "a point (x, y)");

    private static JsonValue Int(string key, JsonNode? value) =>
        value is JsonValue number && number.TryGetValue<double>(out var x) && x == Math.Floor(x)
            ? JsonValue.Create((long)x)
            : throw Wrong(key, "whole numbers");

    private static ArgumentException Wrong(string key, string what) =>
        new($"{key} must be {what}.");

    private enum RegPointKind
    {
        Rect,
        Point,
        Int,
        Ints,
        Bool,
        Text,
    }

    private static readonly Dictionary<string, RegPointKind> RegPointKinds = new(
        StringComparer.Ordinal
    )
    {
        ["scale9"] = RegPointKind.Rect,
        ["textFieldMargins"] = RegPointKind.Rect,
        ["overlapRect"] = RegPointKind.Rect,
        ["faceXY"] = RegPointKind.Point,
        ["colorXY"] = RegPointKind.Point,
        ["emblemXY"] = RegPointKind.Point,
        ["emblemMultilineXY"] = RegPointKind.Point,
        ["pointerY"] = RegPointKind.Int,
        ["textColorRGB"] = RegPointKind.Int,
        ["fontSize"] = RegPointKind.Int,
        ["linkColorRGB"] = RegPointKind.Int,
        ["linkHoverColorRGB"] = RegPointKind.Int,
        ["linkActiveColorRGB"] = RegPointKind.Int,
        ["pointerXMargins"] = RegPointKind.Ints,
        ["anonymous"] = RegPointKind.Bool,
        ["usePixelPerfectNineSlice"] = RegPointKind.Bool,
        ["fontFace"] = RegPointKind.Text,
    };

    private static byte[] Json(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(JSON));

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex AssetIdPattern();

    private sealed record ImportedStyle(
        int Id,
        string AssetId,
        JsonObject Flags,
        string RegPoints,
        Dictionary<string, byte[]> Bitmaps
    )
    {
        public bool Flag(string name) =>
            Flags[name] is JsonValue value && value.TryGetValue<bool>(out var on) && on;
    }

    private sealed record ReadBundleResult(
        List<ImportedStyle> Styles,
        List<(string Name, byte[] Data)> Library
    );
}
