using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.ClientReleases;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Runtime.Jobs;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// One client on its way to one target, in steps the run takes for every target together:
/// <see cref="PrepareAsync"/> sends what no page there loads yet, <see cref="OpenAsync"/> reads
/// what is about to be replaced, <see cref="SwitchAsync"/> replaces it with the page last, and then
/// either <see cref="FinishAsync"/> or <see cref="PutBackAsync"/>.
/// </summary>
internal sealed class ClientTargetPublish(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    PublishTargetAccess access,
    ClientPageCheck check,
    TimeProvider time,
    ILogger logger,
    ClientPublishTargetEntity target,
    string password,
    AssetPublishPurge? purge,
    TimeSpan keepOldFiles
) : IAsyncDisposable
{
    /// <summary>Built files are named by their content, so a new one is never one a page loads now.</summary>
    private const string NAMED_BY_CONTENT = "assets/";

    // The page last: what it names is there by then.
    private readonly List<string> _replace = [];
    private readonly Dictionary<string, byte[]?> _before = new(StringComparer.Ordinal);
    private readonly List<string> _replaced = [];
    private readonly string? _revisionBefore = target.Revision;
    private IPublishConnection? _connection;
    private StampedClient _client = null!;

    public string Name => target.Name;

    /// <summary>Sends the files that replace none, and works out which are left for the switch.</summary>
    public async Task PrepareAsync(
        StampedClient client,
        IHostJobProgress progress,
        CancellationToken ct
    )
    {
        _client = client;

        var recorded = await RecordedAsync(ct).ConfigureAwait(false);
        var connection = await access.ConnectAsync(target, password, ct).ConfigureAwait(false);
        await using var connectionScope = connection.ConfigureAwait(false);

        var present = await PresentAsync(connection, ct).ConfigureAwait(false);
        var ahead = new List<string>();

        foreach (var (path, hash) in client.Hashes)
        {
            var sent = recorded.GetValueOrDefault(path);

            if (path == ClientBuildArchive.PAGE_FILE)
                continue;

            if (sent == hash && present.Contains(path))
                continue;

            if (
                path.StartsWith(NAMED_BY_CONTENT, StringComparison.Ordinal)
                && (sent is null || sent == hash)
            )
                ahead.Add(path);
            else
                _replace.Add(path);
        }

        _replace.Add(ClientBuildArchive.PAGE_FILE);
        progress.Step($"Sending to {target.Name}", ahead.Count);

        var done = new List<string>();

        try
        {
            foreach (var path in ahead)
            {
                await UploadAsync(connection, path, client.Read(path), ct).ConfigureAwait(false);
                done.Add(path);
                progress.Advance();
            }
        }
        finally
        {
            // Also of a run that stops here: what was sent is the hotel's to delete one day.
            await RecordAsync(done, inUse: false).ConfigureAwait(false);
        }

        progress.Log(
            $"{target.Name}: {ahead.Count} new files sent, {client.Hashes.Count - ahead.Count - _replace.Count} already there, {_replace.Count} to replace"
        );
    }

    /// <summary>Whether players can load the hotel's file there, before any page names it.</summary>
    public Task CheckSentAsync(CancellationToken ct) =>
        target.PublicUrl.Length == 0
            ? Task.CompletedTask
            : check.ExpectAsync(
                CloudflarePurge.UrlsOf(target.PublicUrl, [_client.HotelPath])[0],
                _client.Revision,
                $"{target.Name} was sent the new client, but players can't load it from",
                ct
            );

    /// <summary>Connects for the switch and keeps a copy of what it replaces.</summary>
    public async Task OpenAsync(CancellationToken ct)
    {
        _connection = await access.ConnectAsync(target, password, ct).ConfigureAwait(false);

        foreach (var path in _replace)
        {
            using var copy = new MemoryStream();

            try
            {
                await _connection.DownloadAsync(path, copy, ct).ConfigureAwait(false);
                _before[path] = copy.ToArray();
            }
            catch (FileNotFoundException)
            {
                _before[path] = null;
            }
        }
    }

    /// <summary>Puts the client in place. From here on it is finished or put back, not left.</summary>
    public async Task SwitchAsync()
    {
        await SaveRevisionAsync(null, target.PublishedAt).ConfigureAwait(false);

        foreach (var path in _replace)
        {
            _replaced.Add(path);
            await UploadAsync(_connection!, path, _client.Read(path), CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Whether players are given the new page, once what a cache holds of it is dropped.</summary>
    public async Task CheckSwitchedAsync(IHostJobProgress progress)
    {
        if (target.PublicUrl.Length == 0)
        {
            progress.Log($"{target.Name} has no public URL, so its page was not checked.");

            return;
        }

        await PurgeAsync(progress).ConfigureAwait(false);
        await check
            .ExpectAsync(
                PageUrl,
                _client.HotelPath,
                $"{target.Name} has the new client, but players are still given the one before at",
                CancellationToken.None
            )
            .ConfigureAwait(false);
    }

    /// <summary>Puts back what the switch replaced, the page first.</summary>
    public async Task PutBackAsync(IHostJobProgress progress)
    {
        try
        {
            foreach (var path in Enumerable.Reverse(_replaced))
            {
                if (_before[path] is { } content)
                    await UploadAsync(_connection!, path, content, CancellationToken.None)
                        .ConfigureAwait(false);
                else
                    await _connection!
                        .DeleteAsync(path, CancellationToken.None)
                        .ConfigureAwait(false);
            }

            await PurgeAsync(progress).ConfigureAwait(false);
            await SaveRevisionAsync(_revisionBefore, target.PublishedAt).ConfigureAwait(false);
            progress.Log($"{target.Name}: the client before is back");
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "The client before could not be put back at client target {TargetId}",
                target.Id
            );
            progress.Log(
                $"{target.Name}: the client before could not be put back ({ex.Message}). Deploy again once it can be reached."
            );
        }
    }

    /// <summary>Records what is there now, and deletes what no client there has used for a while.</summary>
    public async Task FinishAsync(IHostJobProgress progress)
    {
        var now = time.GetUtcNow().UtcDateTime;

        await SaveRevisionAsync(_client.Revision, now).ConfigureAwait(false);
        await RecordAsync([.. _client.Hashes.Keys], inUse: true).ConfigureAwait(false);

        try
        {
            var deleted = await DeleteOldAsync(now - keepOldFiles).ConfigureAwait(false);

            if (deleted > 0)
                progress.Log($"{target.Name}: {deleted} files of earlier clients deleted");
        }
        catch (Exception ex)
        {
            // The next deploy tries again.
            logger.LogWarning(
                ex,
                "Old client files could not be deleted at client target {TargetId}",
                target.Id
            );
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync().ConfigureAwait(false);
    }

    private string PageUrl => CloudflarePurge.UrlsOf(target.PublicUrl, [""])[0];

    private static async Task UploadAsync(
        IPublishConnection connection,
        string path,
        byte[] content,
        CancellationToken ct
    )
    {
        using var stream = new MemoryStream(content, writable: false);

        await connection.UploadAsync(stream, path, ct).ConfigureAwait(false);
    }

    private async Task PurgeAsync(IHostJobProgress progress)
    {
        if (purge is null)
            return;

        var result = await purge
            .Purger.PurgeAsync(
                purge.ZoneId,
                purge.Token,
                CloudflarePurge.UrlsOf(target.PublicUrl, _replace.Append("")),
                progress.Log,
                CancellationToken.None
            )
            .ConfigureAwait(false);

        // The check of the page that follows says whether it mattered.
        if (result.Error is { } error)
            progress.Log($"Cloudflare did not purge {target.Name}: {error}");
    }

    /// <summary>The client's files that are there, its folders made on the way.</summary>
    private async Task<HashSet<string>> PresentAsync(
        IPublishConnection connection,
        CancellationToken ct
    )
    {
        var present = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var folder in _client.Hashes.Keys.Select(FolderOf).Distinct(StringComparer.Ordinal)
        )
        {
            if (folder.Length > 0)
                await connection.EnsureDirectoryAsync(folder, ct).ConfigureAwait(false);

            foreach (var name in await connection.ListAsync(folder, ct).ConfigureAwait(false))
                present.Add(folder.Length == 0 ? name : $"{folder}/{name}");
        }

        return present;
    }

    private static string FolderOf(string path) =>
        path.LastIndexOf('/') is var slash and >= 0 ? path[..slash] : "";

    private async Task<Dictionary<string, string>> RecordedAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .ClientPublishedFiles.AsNoTracking()
            .Where(x => x.TargetEntityId == target.Id)
            .ToDictionaryAsync(x => x.Path, x => x.Hash, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Records files as sent. With <paramref name="inUse"/> they are all the client there uses, and
    /// every other one is unused from now on.
    /// </summary>
    private async Task RecordAsync(IReadOnlyCollection<string> paths, bool inUse)
    {
        if (paths.Count == 0)
            return;

        var now = time.GetUtcNow().UtcDateTime;
        var dbCtx = await dbCtxFactory
            .CreateDbContextAsync(CancellationToken.None)
            .ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var rows = await dbCtx
            .ClientPublishedFiles.Where(x => x.TargetEntityId == target.Id)
            .ToDictionaryAsync(x => x.Path, StringComparer.Ordinal, CancellationToken.None)
            .ConfigureAwait(false);

        foreach (var path in paths)
        {
            if (!rows.Remove(path, out var row))
            {
                row = new ClientPublishedFileEntity
                {
                    TargetEntityId = target.Id,
                    Path = path,
                    Hash = "",
                    UnusedSince = now,
                };
                dbCtx.ClientPublishedFiles.Add(row);
            }

            row.Hash = _client.Hashes[path];

            if (inUse)
                row.UnusedSince = null;
        }

        if (inUse)
        {
            foreach (var row in rows.Values)
                row.UnusedSince ??= now;
        }

        await dbCtx.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<int> DeleteOldAsync(DateTime before)
    {
        var dbCtx = await dbCtxFactory
            .CreateDbContextAsync(CancellationToken.None)
            .ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var old = await dbCtx
            .ClientPublishedFiles.Where(x =>
                x.TargetEntityId == target.Id && x.UnusedSince != null && x.UnusedSince < before
            )
            .ToListAsync(CancellationToken.None)
            .ConfigureAwait(false);

        foreach (var row in old)
        {
            await _connection!.DeleteAsync(row.Path, CancellationToken.None).ConfigureAwait(false);
            dbCtx.ClientPublishedFiles.Remove(row);
        }

        await dbCtx.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        return old.Count;
    }

    private async Task SaveRevisionAsync(string? revision, DateTime? publishedAt)
    {
        var dbCtx = await dbCtxFactory
            .CreateDbContextAsync(CancellationToken.None)
            .ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        await dbCtx
            .ClientPublishTargets.Where(x => x.Id == target.Id)
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(t => t.Revision, revision)
                        .SetProperty(t => t.PublishedAt, publishedAt),
                CancellationToken.None
            )
            .ConfigureAwait(false);
    }
}
