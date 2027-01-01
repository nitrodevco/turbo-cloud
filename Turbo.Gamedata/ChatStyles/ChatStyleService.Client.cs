using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Assets.Hab;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.ChatStyles;

/// <summary>
/// The chat styles of Habbo's HTML client, as nitro-studio reads them
/// (<c>server/habbo-client-data.ts</c>, <c>clientChatStyles</c>): <c>chatstyles_xml</c> in the
/// release's <c>generated/habbo-free-flow-chat-com.hab</c> lists them, each with its
/// <c>style_&lt;assetId&gt;_regpoints</c> and its bitmaps; the library's other bitmaps (its tray,
/// scrollbar) go into the bundle beside them.
/// </summary>
internal sealed partial class ChatStyleService
{
    /// <summary>The looks last taken from the client, beside its releases: the chat library's hash, and each style's look by client id.</summary>
    private const string CLIENT_LOOKS_FILE = "chat-styles.json";

    public async Task<ChatStyleImportResult> ImportFromClientAsync(
        PlayerId player,
        bool replaceChanged,
        CancellationToken ct
    ) =>
        await ImportFromAsync(
                await OpenReleaseAsync(ct).ConfigureAwait(false),
                replaceChanged,
                player,
                ct
            )
            .ConfigureAwait(false);

    public async Task<ChatStyleImportResult> ResetToClientAsync(
        PlayerId player,
        CancellationToken ct
    ) =>
        await ImportFromAsync(
                await OpenReleaseAsync(ct).ConfigureAwait(false),
                replaceChanged: true,
                player,
                ct,
                resetAccess: true
            )
            .ConfigureAwait(false);

    public async Task<ChatStyleClientPreview> PreviewClientAsync(CancellationToken ct)
    {
        var release = await OpenReleaseAsync(ct).ConfigureAwait(false);
        var read = ReadClientLibrary(release);
        var taken = await ReadClientLooksAsync(ct).ConfigureAwait(false);
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = (
            await dbCtx
                .PlayerChatStyles.AsNoTracking()
                .Include(x => x.Bitmaps)
                .ToListAsync(ct)
                .ConfigureAwait(false)
        ).ToDictionary(x => x.ClientStyleId);
        var items = ImmutableArray.CreateBuilder<ChatStyleClientChange>();
        var unchanged = 0;
        var changedHere = 0;

        foreach (var style in read.Styles)
        {
            if (!rows.TryGetValue(style.Id, out var row))
            {
                items.Add(ChangeOf(style, null, FurnitureImportAction.Add));

                continue;
            }

            var current = LookOf(row);
            var incoming = LookOf(style);

            if (current == incoming)
            {
                unchanged++;

                continue;
            }

            // Changed here since it was last taken from the client: taking in keeps it, as ApplyImportAsync does.
            if (taken.Looks.TryGetValue(style.Id, out var last) && last != current)
            {
                changedHere++;

                // Habbo still draws it as it was taken: only the hotel's own change differs.
                if (incoming == last)
                {
                    unchanged++;

                    continue;
                }

                items.Add(ChangeOf(style, row, FurnitureImportAction.Keep));

                continue;
            }

            items.Add(ChangeOf(style, row, FurnitureImportAction.Update));
        }

        return new ChatStyleClientPreview
        {
            Version = release.Version,
            TakenVersion = taken.Version,
            // Only a take writes the looks file, so when it was written is when they were taken.
            TakenAt = taken.Version is null ? null : File.GetLastWriteTimeUtc(ClientLooksPath),
            Styles = read.Styles.Count,
            Added = items.Count(x => x.Action == FurnitureImportAction.Add),
            Updated = items.Count(x => x.Action == FurnitureImportAction.Update),
            Kept = items.Count(x => x.Action == FurnitureImportAction.Keep),
            Unchanged = unchanged,
            ChangedHere = changedHere,
            Items = items.ToImmutable(),
        };
    }

    /// <summary>The release of Habbo's HTML client the hotel builds from, opened; throws when none is downloaded.</summary>
    private async Task<HabboClientRelease> OpenReleaseAsync(CancellationToken ct) =>
        await client.OpenFollowedAsync(ct).ConfigureAwait(false)
        ?? throw new InvalidOperationException(
            "No release of Habbo's HTML client is downloaded: check the client under Sources on Sync & publish first."
        );

    /// <summary>The styles of a release's chat library and its other bitmaps; throws when it has none.</summary>
    private static Turbo.Habbo.Client.ChatStyles ReadClientLibrary(HabboClientRelease release) =>
        ChatStyleLibrary.ReadClient(
            HabLibrary.Read(
                release.Read(ChatStyleLibrary.CLIENT_LIBRARY)
                    ?? throw new InvalidOperationException(
                        $"Habbo's HTML client {release.Version} has no {ChatStyleLibrary.CLIENT_LIBRARY}."
                    ),
                ChatStyleLibrary.LIBRARY
            )
        );

    /// <summary>A style of the client's as a preview lists it, with what of its look differs from the hotel's row.</summary>
    private static ChatStyleClientChange ChangeOf(
        ChatStyle style,
        PlayerChatStyleEntity? row,
        FurnitureImportAction action
    ) =>
        new()
        {
            ClientStyleId = style.Id,
            AssetId = style.AssetId,
            Action = action,
            Changes = row is null ? [] : ChangesOf(row, style),
        };

    /// <summary>
    /// What of a style's look - each part <see cref="LookOf(PlayerChatStyleEntity)"/> weighs - the
    /// client's differs in from the hotel's: its asset id, flags, reg points, then each bitmap file
    /// (the client's order, then any other) that one side lacks or holds otherwise.
    /// </summary>
    private static ImmutableArray<string> ChangesOf(PlayerChatStyleEntity row, ChatStyle style)
    {
        var changes = ImmutableArray.CreateBuilder<string>();
        var bitmaps = (row.Bitmaps ?? []).ToDictionary(
            x => x.File,
            x => x.Data,
            StringComparer.Ordinal
        );

        if (row.Name != style.AssetId)
            changes.Add("assetId");

        if (row.StaffOverrideable != style.Flag("staffOverrideable"))
            changes.Add("staffOverrideable");

        if (row.AllowHtml != style.Flag("allowHTML"))
            changes.Add("allowHTML");

        if (row.Notification != style.Flag("notification"))
            changes.Add("notification");

        if (row.RegPoints != style.RegPoints)
            changes.Add("regPoints");

        var files = ChatStyleLibrary
            .BITMAPS.Concat(bitmaps.Keys.Concat(style.Bitmaps.Keys).Order(StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal);

        foreach (var file in files)
        {
            var mine = bitmaps.GetValueOrDefault(file);
            var theirs = style.Bitmaps.GetValueOrDefault(file);

            if (
                mine is null != theirs is null
                || (mine is not null && !mine.AsSpan().SequenceEqual(theirs))
            )
                changes.Add(file);
        }

        return changes.ToImmutable();
    }

    public async Task<ChatStyleImportResult?> FollowClientAsync(
        PlayerId player,
        CancellationToken ct
    )
    {
        var mode = gamedataConfig.Value.ClientChatStyles.Trim().ToLowerInvariant();

        if (
            mode == "off"
            || await client.OpenFollowedAsync(ct).ConfigureAwait(false) is not { } release
        )
            return null;

        var taken = await ReadClientLooksAsync(ct).ConfigureAwait(false);

        // Taken from this library already: a release that left the chat as it was changes nothing.
        // What was taken is kept beside the releases, not in the database, so a new database on a
        // server that has synced before has no styles and takes them whatever that says.
        if (
            !release.FileHashes.TryGetValue(ChatStyleLibrary.CLIENT_LIBRARY, out var sha256)
            || (taken.Library == sha256 && await HasStylesAsync(ct).ConfigureAwait(false))
        )
            return null;

        return await ImportFromAsync(release, mode == "replace", player, ct).ConfigureAwait(false);
    }

    private async Task<bool> HasStylesAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx.PlayerChatStyles.AnyAsync(ct).ConfigureAwait(false);
    }

    private async Task<ChatStyleImportResult> ImportFromAsync(
        HabboClientRelease release,
        bool replaceChanged,
        PlayerId player,
        CancellationToken ct,
        bool resetAccess = false
    )
    {
        var read = ReadClientLibrary(release);
        var taken = await ReadClientLooksAsync(ct).ConfigureAwait(false);
        var looks = new Dictionary<int, string>(taken.Looks);
        var result = await ApplyImportAsync(
                read,
                $"Habbo's HTML client {release.Version}",
                looks,
                replaceChanged,
                player,
                ct,
                resetAccess
            )
            .ConfigureAwait(false);

        await WriteClientLooksAsync(
                new ClientLooks
                {
                    Library = release.FileHashes.GetValueOrDefault(ChatStyleLibrary.CLIENT_LIBRARY),
                    Version = release.Version,
                    Looks = looks,
                },
                ct
            )
            .ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// The client ids of the styles whose look was taken from Habbo's client: Habbo's own, which
    /// a plugin's content is never written over.
    /// </summary>
    internal async Task<IReadOnlySet<int>> HabboStyleIdsAsync(CancellationToken ct) =>
        (await ReadClientLooksAsync(ct).ConfigureAwait(false)).Looks.Keys.ToHashSet();

    /// <summary>
    /// Whether each style's look is the one last taken from the client (<c>FromClient</c>), or was
    /// taken from it and changed here since (<c>Changed</c>).
    /// </summary>
    private async Task<Dictionary<int, (bool FromClient, bool Changed)>> ClientLookStatesAsync(
        TurboDbContext dbCtx,
        List<PlayerChatStyleEntity> rows,
        CancellationToken ct
    )
    {
        var taken = await ReadClientLooksAsync(ct).ConfigureAwait(false);
        var states = new Dictionary<int, (bool, bool)>();

        if (taken.Looks.Count == 0)
            return states;

        var bitmaps = (
            await dbCtx.PlayerChatStyleBitmaps.AsNoTracking().ToListAsync(ct).ConfigureAwait(false)
        ).ToLookup(x => x.ChatStyleId);

        foreach (var row in rows)
        {
            if (!taken.Looks.TryGetValue(row.ClientStyleId, out var look))
                continue;

            var current = LookOf(
                row.Name,
                row.StaffOverrideable,
                row.AllowHtml,
                row.Notification,
                row.RegPoints,
                bitmaps[row.Id].Select(x => (x.File, x.Data))
            );

            states[row.Id] = (true, current != look);
        }

        return states;
    }

    /// <summary>A style's look - its asset id, how it is drawn and its bitmaps - as one hash.</summary>
    private static string LookOf(
        string? name,
        bool staffOverrideable,
        bool allowHtml,
        bool notification,
        string? regPoints,
        IEnumerable<(string File, byte[] Data)> bitmaps
    )
    {
        var text = new StringBuilder()
            .Append(name)
            .Append('\n')
            .Append(staffOverrideable)
            .Append(allowHtml)
            .Append(notification)
            .Append('\n')
            .Append(regPoints)
            .Append('\n');

        foreach (var (file, data) in bitmaps.OrderBy(x => x.File, StringComparer.Ordinal))
            text.Append(file)
                .Append(':')
                .Append(Convert.ToHexStringLower(SHA256.HashData(data)))
                .Append('\n');

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static string LookOf(PlayerChatStyleEntity row) =>
        LookOf(
            row.Name,
            row.StaffOverrideable,
            row.AllowHtml,
            row.Notification,
            row.RegPoints,
            (row.Bitmaps ?? []).Select(x => (x.File, x.Data))
        );

    private static string LookOf(ChatStyle style) =>
        LookOf(
            style.AssetId,
            style.Flag("staffOverrideable"),
            style.Flag("allowHTML"),
            style.Flag("notification"),
            style.RegPoints,
            style.Bitmaps.Select(x => (x.Key, x.Value))
        );

    private string ClientLooksPath => Path.Combine(store.Root, ".habbo-client", CLIENT_LOOKS_FILE);

    private async Task<ClientLooks> ReadClientLooksAsync(CancellationToken ct)
    {
        try
        {
            return File.Exists(ClientLooksPath)
                ? JsonSerializer.Deserialize<ClientLooks>(
                    await File.ReadAllTextAsync(ClientLooksPath, ct).ConfigureAwait(false)
                ) ?? new ClientLooks()
                : new ClientLooks();
        }
        catch (JsonException)
        {
            return new ClientLooks();
        }
    }

    private async Task WriteClientLooksAsync(ClientLooks looks, CancellationToken ct)
    {
        var temp = $"{ClientLooksPath}.{Guid.NewGuid():N}.part";

        Directory.CreateDirectory(Path.GetDirectoryName(ClientLooksPath)!);
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(looks), ct)
            .ConfigureAwait(false);
        File.Move(temp, ClientLooksPath, overwrite: true);
    }

    private sealed record ClientLooks
    {
        /// <summary>The SHA-256 of the chat library they were taken from, as the release lists it.</summary>
        public string? Library { get; init; }

        public string? Version { get; init; }

        public Dictionary<int, string> Looks { get; init; } = [];
    }
}
