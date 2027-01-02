using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Assets.Conversion;
using Turbo.Database.Entities.Players;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.ChatStyles;

/// <summary>
/// Chat styles as pack content (<c>content/chat-styles.json</c>, <c>docs/packs.md</c>): each
/// style by the id the client knows its bubble by, with its bitmaps beside the list, in
/// <c>content/chat-styles/&lt;assetId&gt;/&lt;bitmap&gt;.png</c>. A pack's styles are saved through
/// the chat style service as the panel's are, all of one install as one batch, so the bundle the
/// client draws them from is built once. A style Habbo's client draws is Habbo's: a pack adds
/// styles and is never written over one of those, whatever the install was asked to replace.
/// </summary>
internal sealed class ChatStyleContentSection(ChatStyleService styles)
    : JsonContentSection<ChatStyleContentItem>
{
    public const string NAME = ContentSections.CHAT_STYLES;

    private const string BITMAP_TYPE = ".png";
    private const string GONE = "The style it was is gone.";

    public override string Name => NAME;

    public override string Title => "Chat styles";

    /// <summary>After the furniture a style may be sold with, before what names a style.</summary>
    public override int Order => 60;

    public override string InstallNode => PermissionNodes.Content.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CONTENT_VIEW;

    protected override string KeyOf(ChatStyleContentItem item) =>
        item.ClientStyleId!.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whole: who may speak with it said out, the reg points as the client reads them, and no bitmaps but its files'.</summary>
    protected override ChatStyleContentItem Normalize(ChatStyleContentItem item)
    {
        if (item.ClientStyleId is not >= 0)
            throw new ArgumentException(
                "It has no clientStyleId: the number the client knows its bubble by, from 0."
            );

        return item with
        {
            AssetId = ChatStyleService.AssetIdOf(item.AssetId)
                ?? throw new ArgumentException(
                    "It has no assetId: the folder of its bitmaps is named after it."
                ),
            ClubOnly = item.ClubOnly ?? false,
            AmbassadorOnly = item.AmbassadorOnly ?? false,
            StaffOnly = item.StaffOnly ?? false,
            Purchasable = item.Purchasable ?? false,
            System = item.System ?? false,
            StaffOverrideable = item.StaffOverrideable ?? false,
            AllowHtml = item.AllowHtml ?? false,
            Notification = item.Notification ?? false,
            RegPoints = item.RegPoints is null
                ? null
                : InOrder(ChatStyleLibrary.NormalizeRegPoints(item.RegPoints.ToJsonString())),
            Bitmaps = null,
        };
    }

    protected override async Task<ChatStyleContentItem> ReadFilesAsync(
        ChatStyleContentItem item,
        string folder,
        CancellationToken ct
    )
    {
        var bitmaps = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var file in ChatStyleLibrary.BITMAPS)
            if (await BitmapAsync(folder, item.AssetId!, file, ct).ConfigureAwait(false) is { } png)
                bitmaps[file] = ChatStyleService.PixelsOf(ChatStyleService.DecodeBitmap(file, png));

        return item with
        {
            Bitmaps = bitmaps.Count == 0 ? null : bitmaps,
        };
    }

    protected override string FileValueOf(string value) =>
        ValueOf(ItemOf(value) with { Bitmaps = null });

    protected override async Task<IReadOnlyDictionary<string, byte[]>> FilesOfAsync(
        ImmutableArray<ContentRow> rows,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (
            var style in await styles
                .HeldAsync([], [.. rows.Select(x => IdOf(x.TargetId)).OfType<int>()], ct)
                .ConfigureAwait(false)
        )
        foreach (var bitmap in BitmapsOf(style))
            files[$"{NAME}/{style.Name}/{bitmap.File}{BITMAP_TYPE}"] = bitmap.Data;

        return files;
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await styles
                    .HeldAsync(
                        lookup is null ? null : [.. lookup.Keys.Select(IdOf).OfType<int>()],
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            )
                // A style without an asset id is none a pack can hold: it is found, never listed.
                .Where(x => lookup is not null || !string.IsNullOrEmpty(x.Name))
                .Select(x => RowOf(Held(x), x.Id)),
        ];

    protected override ContentLabel LabelOf(ChatStyleContentItem item) => new(item.AssetId);

    /// <summary>Without those Habbo's client draws, which are on every hotel.</summary>
    public override async Task<ImmutableArray<ContentRow>> OwnAsync(CancellationToken ct)
    {
        var habbo = await styles.HabboStyleIdsAsync(ct).ConfigureAwait(false);

        return
        [
            .. (await ReadAsync(null, ct).ConfigureAwait(false)).Where(x =>
                !habbo.Contains(ItemOf(x.Value).ClientStyleId!.Value)
            ),
        ];
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        IReadOnlySet<int> habbo = batch.Items.Any(x => x.TargetId is not null)
            ? await styles.HabboStyleIdsAsync(ct).ConfigureAwait(false)
            : ImmutableHashSet<int>.Empty;
        var answers = new ContentWritten?[batch.Items.Length];
        var saves = new List<(int Index, int Id, ChatStyleEdit Edit)>();

        for (var i = 0; i < batch.Items.Length; i++)
        {
            var write = batch.Items[i];
            var item = ItemOf(write.Value);
            var id = IdOf(write.TargetId);

            if (write.TargetId is not null && id is null)
                answers[i] = ContentWritten.Refused(write.Key, GONE);
            else if (id is not null && habbo.Contains(item.ClientStyleId!.Value))
                answers[i] = ContentWritten.Refused(
                    write.Key,
                    "Habbo's client draws this style: a pack adds styles and never replaces Habbo's."
                );
            else
                try
                {
                    saves.Add(
                        (
                            i,
                            id ?? 0,
                            await EditOfAsync(item, batch.Folder, ct).ConfigureAwait(false)
                        )
                    );
                }
                catch (ArgumentException ex)
                {
                    answers[i] = ContentWritten.Refused(write.Key, ex.Message);
                }
        }

        var saved = await styles
            .SaveManyAsync(
                [.. saves.Select(x => (x.Id, x.Edit))],
                batch.Actor.Player,
                batch.Actor.PackKey,
                batch.DryRun,
                ct
            )
            .ConfigureAwait(false);

        for (var i = 0; i < saves.Count; i++)
        {
            var key = batch.Items[saves[i].Index].Key;

            answers[saves[i].Index] = saved[i].Refusal is { } why
                ? ContentWritten.Refused(key, why)
                // A dry run has no id for a style it would add.
                : ContentWritten.Done(key, saved[i].Id == 0 ? string.Empty : TargetOf(saved[i].Id));
        }

        return [.. answers.Select(x => x!)];
    }

    /// <summary>One of the hotel's styles as a pack would hold it.</summary>
    private static ChatStyleContentItem Held(PlayerChatStyleEntity style)
    {
        var bitmaps = BitmapsOf(style)
            .ToDictionary(
                x => x.File,
                x => ChatStyleService.PixelsOf(RgbaImage.Decode(x.Data)),
                StringComparer.Ordinal
            );

        return new ChatStyleContentItem
        {
            ClientStyleId = style.ClientStyleId,
            AssetId = string.IsNullOrEmpty(style.Name) ? null : style.Name,
            ClubOnly = style.ClubOnly,
            AmbassadorOnly = style.AmbassadorOnly,
            StaffOnly = style.StaffOnly,
            Purchasable = style.Purchasable,
            System = style.System,
            StaffOverrideable = style.StaffOverrideable,
            AllowHtml = style.AllowHtml,
            Notification = style.Notification,
            RegPoints = style.RegPoints is null ? null : InOrder(style.RegPoints),
            Bitmaps = bitmaps.Count == 0 ? null : bitmaps,
        };
    }

    /// <summary>The bitmaps of a style that a pack holds, in the client's order: those the client draws a style from.</summary>
    private static IEnumerable<PlayerChatStyleBitmapEntity> BitmapsOf(
        PlayerChatStyleEntity style
    ) =>
        ChatStyleLibrary
            .BITMAPS.Select(file => (style.Bitmaps ?? []).FirstOrDefault(x => x.File == file))
            .OfType<PlayerChatStyleBitmapEntity>();

    /// <summary>Reg points with their keys in order, so two that say the same are the same value.</summary>
    private static JsonObject InOrder(string regPoints) =>
        new(
            JsonNode
                .Parse(regPoints)!
                .AsObject()
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => KeyValuePair.Create(x.Key, x.Value?.DeepClone()))
        );

    /// <summary>
    /// The save an item is: the style as the item says it, each of its bitmaps from the pack's
    /// folder, and none of the bitmaps it does not have. Throws for a bitmap the pack lost since
    /// the item was read.
    /// </summary>
    private static async Task<ChatStyleEdit> EditOfAsync(
        ChatStyleContentItem item,
        string folder,
        CancellationToken ct
    )
    {
        var files = new Dictionary<string, byte[]?>(StringComparer.Ordinal);

        foreach (var file in ChatStyleLibrary.BITMAPS)
            files[file] =
                item.Bitmaps?.ContainsKey(file) != true
                    ? null
                    : await BitmapAsync(folder, item.AssetId!, file, ct).ConfigureAwait(false)
                        ?? throw new ArgumentException(
                            $"The pack no longer has its {file}{BITMAP_TYPE}."
                        );

        return new ChatStyleEdit
        {
            ClientStyleId = item.ClientStyleId,
            AssetId = item.AssetId,
            ClubOnly = item.ClubOnly,
            AmbassadorOnly = item.AmbassadorOnly,
            StaffOnly = item.StaffOnly,
            Purchasable = item.Purchasable,
            System = item.System,
            StaffOverrideable = item.StaffOverrideable,
            AllowHtml = item.AllowHtml,
            Notification = item.Notification,
            RegPoints = item.RegPoints?.ToJsonString(),
            Files = files,
        };
    }

    /// <summary>One bitmap of a style in a pack's <c>content/</c>; null when the pack has none of that name.</summary>
    private static async Task<byte[]?> BitmapAsync(
        string folder,
        string assetId,
        string file,
        CancellationToken ct
    )
    {
        var path = Path.Combine(folder, NAME, assetId, file + BITMAP_TYPE);

        return File.Exists(path)
            ? await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false)
            : null;
    }
}
