using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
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
using Turbo.Habbo.Client;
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
    /// <summary>The longest side a style's bitmap may have; the client's are a few dozen pixels.</summary>
    public const int BITMAP_MAX_SIDE = 512;

    /// <summary>Static styles (the picker's) are numbered under this; 1000-9999 are NFT styles.</summary>
    public const int STATIC_ID_LIMIT = 1000;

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
            .FirstOrDefaultAsync(
                x => x.Kind == AssetBundleKind.Template && x.Name == ChatStyleLibrary.LIBRARY,
                ct
            )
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
            Bundle = bundle?.ToSnapshot(true),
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
        // Everything that can be checked without the database is, before anything is read.
        var assetId = edit.AssetId?.Trim();

        if (assetId is not null && !ChatStyleLibrary.IsAssetId(assetId))
            throw new ArgumentException(
                "A chat style's name is the client's asset id for it: letters, digits, _ and -, 64 at most."
            );

        var regPoints = edit.RegPoints is null
            ? null
            : ChatStyleLibrary.NormalizeRegPoints(edit.RegPoints);
        var files = (edit.Files ?? new Dictionary<string, byte[]?>()).ToDictionary(
            x => x.Key,
            x => x.Value is null ? null : NormalizeBitmap(x.Key, x.Value)
        );

        await _writes.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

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

            if (
                await others
                    .AnyAsync(x => x.ClientStyleId == clientStyleId, ct)
                    .ConfigureAwait(false)
            )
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
                row.ClientStyleId == ChatStyleLibrary.DEFAULT_STYLE_ID
                && (
                    row.ClubOnly
                    || row.AmbassadorOnly
                    || row.StaffOnly
                    || row.Purchasable
                    || row.System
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

            logger.LogInformation(
                "Player {PlayerId} saved chat style {ClientStyleId} ({AssetId}) with {Bitmaps} bitmaps",
                player,
                row.ClientStyleId,
                row.Name,
                bitmaps.Count
            );

            await AfterChangeAsync(dbCtx, ct).ConfigureAwait(false);

            return row.Id;
        }
        finally
        {
            _writes.Release();
        }
    }

    public async Task<bool> DeleteAsync(int id, PlayerId player, CancellationToken ct)
    {
        await _writes.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbCtxScope = dbCtx.ConfigureAwait(false);

            var row = await dbCtx
                .PlayerChatStyles.FirstOrDefaultAsync(x => x.Id == id, ct)
                .ConfigureAwait(false);

            if (row is null)
                return false;

            if (row.ClientStyleId == ChatStyleLibrary.DEFAULT_STYLE_ID)
                throw new ArgumentException(
                    "The normal bubble (0) can't be removed: lines fall back to it."
                );

            var owners = await dbCtx
                .PlayerOwnedChatStyles.CountAsync(x => x.ChatStyleId == id, ct)
                .ConfigureAwait(false);

            if (owners > 0)
                throw new ArgumentException(
                    $"{owners} {(owners == 1 ? "player owns" : "players own")} it; make it a system style instead to stop it being used."
                );

            dbCtx.PlayerChatStyles.Remove(row);
            await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

            logger.LogInformation(
                "Player {PlayerId} removed chat style {ClientStyleId} ({AssetId})",
                player,
                row.ClientStyleId,
                row.Name
            );

            await AfterChangeAsync(dbCtx, ct).ConfigureAwait(false);

            return true;
        }
        finally
        {
            _writes.Release();
        }
    }

    public Task<ChatStyleImportResult> ImportBundleAsync(
        byte[] bundle,
        PlayerId player,
        CancellationToken ct
    ) =>
        ApplyImportAsync(
            ChatStyleLibrary.ReadBundle(bundle),
            "a chat style bundle",
            null,
            false,
            player,
            ct
        );

    /// <summary>
    /// Styles taken in: each style read gets its look, and one the hotel lacks is added with who may
    /// use it as the source says; the hotel's own say on the ones it has stays. The library's other
    /// bitmaps are replaced by the source's. With <paramref name="looks"/> - the looks last taken from
    /// Habbo's client, by client id - a style whose look the hotel changed since is left as it is
    /// unless <paramref name="replaceChanged"/>, and the looks taken now are written into it.
    /// </summary>
    private async Task<ChatStyleImportResult> ApplyImportAsync(
        Turbo.Habbo.Client.ChatStyles read,
        string source,
        Dictionary<int, string>? looks,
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

                if (rows.TryGetValue(style.Id, out var existing) && looks is not null)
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

                if (looks is not null)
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

                // Another row with this asset id gives it up: the bundle's is the look it names.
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

    /// <summary>
    /// Who may speak with a style, as the chat library says. Habbo's never says staff only, and has
    /// its staff bubble off in the client's variables instead; a hotel's bundle does say it.
    /// </summary>
    private static void ClientAccess(PlayerChatStyleEntity row, ChatStyle style)
    {
        row.ClubOnly = style.Flag("hcOnly");
        row.AmbassadorOnly = style.Flag("ambassadorOnly");
        row.Purchasable = style.Flag("purchasable") || style.Id is >= STATIC_ID_LIMIT and < 10000;
        row.System = style.Flag("systemStyle");
        row.StaffOnly = style.Flag("staffOnly") || style.AssetId == "staff";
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

        var files = ChatStyleLibrary.Build(
            [.. drawn.Select(StyleOf)],
            library.Select(x => (x.Name, x.Data))
        );
        var data = NitroBundle.Create(files).Write();
        var hash = await store
            .WriteAsync(AssetBundleKind.Template, ChatStyleLibrary.LIBRARY, data, ct)
            .ConfigureAwait(false);
        var bundle = await dbCtx
            .AssetBundles.FirstOrDefaultAsync(
                x => x.Kind == AssetBundleKind.Template && x.Name == ChatStyleLibrary.LIBRARY,
                ct
            )
            .ConfigureAwait(false);

        if (bundle is null)
        {
            bundle = new AssetBundleEntity
            {
                Kind = AssetBundleKind.Template,
                Name = ChatStyleLibrary.LIBRARY,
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
            ChatStyleLibrary.LIBRARY,
            drawn.Count,
            data.LongLength,
            hash
        );

        return true;
    }

    /// <summary>A row as the bundle is built from it.</summary>
    private static ChatStyle StyleOf(PlayerChatStyleEntity row) =>
        new(
            row.ClientStyleId,
            row.Name!,
            new JsonObject
            {
                ["systemStyle"] = row.System,
                ["purchasable"] = row.Purchasable,
                ["hcOnly"] = row.ClubOnly,
                ["staffOverrideable"] = row.StaffOverrideable,
                ["allowHTML"] = row.AllowHtml,
                ["ambassadorOnly"] = row.AmbassadorOnly,
                ["staffOnly"] = row.StaffOnly,
                ["notification"] = row.Notification,
            },
            row.RegPoints!,
            (row.Bitmaps ?? []).ToDictionary(x => x.File, x => x.Data, StringComparer.Ordinal)
        );

    private static bool IsDrawable(PlayerChatStyleEntity row, IReadOnlyCollection<string> files) =>
        !string.IsNullOrEmpty(row.Name)
        && row.RegPoints is not null
        && ChatStyleLibrary.REQUIRED_BITMAPS.All(files.Contains);

    /// <summary>A bitmap as the bundle keeps it: an image of a style's own files, read and written again as PNG.</summary>
    private static byte[] NormalizeBitmap(string file, byte[] data)
    {
        if (!ChatStyleLibrary.BITMAPS.Contains(file))
            throw new ArgumentException(
                $"{file} is not a chat style's bitmap: {string.Join(", ", ChatStyleLibrary.BITMAPS)}."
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

        return image.EncodePng();
    }
}
