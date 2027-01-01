using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// A publish target as the panel shows it (<c>AssetTarget</c>): never its password or Cloudflare
/// token, only whether it has one; <c>pending</c> is how many bundles it lacks or holds an older copy of.
/// </summary>
public sealed record AssetPublishTargetResponse(
    int Id,
    string Name,
    string Protocol,
    string Host,
    int Port,
    string User,
    bool HasPassword,
    string RemotePath,
    string PublicUrl,
    bool AllowSelfSigned,
    string CloudflareZoneId,
    bool HasCloudflareToken,
    string? HostKey,
    int Pending,
    AssetPublishHistoryItem? LastPublish
)
{
    public static AssetPublishTargetResponse From(
        AssetPublishTargetSnapshot target,
        IReadOnlyDictionary<int, string>? names
    ) =>
        new(
            target.Id,
            target.Name,
            PublishProtocols.NameOf(target.Protocol),
            target.Host,
            target.Port,
            target.User,
            target.HasPassword,
            target.RemotePath,
            target.PublicUrl,
            target.AllowSelfSigned,
            target.CloudflareZoneId,
            target.HasCloudflareToken,
            target.HostKey,
            target.Pending,
            target.LastPublish is { } last ? AssetPublishHistoryItem.From(last, names) : null
        );
}

/// <summary>
/// A bundle a publish would send (<c>AssetPendingFile</c>): <c>change</c> is <c>new</c> (never sent
/// to the target) or <c>changed</c> (the hotel's copy changed since it was sent).
/// </summary>
public sealed record AssetPublishPendingItem(
    string Kind,
    string Name,
    string Path,
    long Size,
    string Change
)
{
    public static AssetPublishPendingItem From(AssetPublishPendingFile pending) =>
        new(
            AssetContractNames.Of(pending.File.Kind),
            pending.File.Name,
            pending.File.Path,
            pending.File.Size,
            AssetPublishChanges.NameOf(pending.Change)
        );
}

/// <summary>
/// A page of what a target lacks or holds an older copy of, largest first (<c>AssetPending</c>):
/// <c>matched</c> files hold the search; <c>count</c>, <c>bytes</c>, <c>new</c> and <c>changed</c>
/// are of every file pending.
/// </summary>
public sealed record AssetPublishPendingResponse(
    AssetPublishPendingItem[] Items,
    int Matched,
    int PageSize,
    int Count,
    long Bytes,
    int New,
    int Changed
)
{
    public static AssetPublishPendingResponse From(AssetPublishPending pending) =>
        new(
            [.. pending.Items.Select(AssetPublishPendingItem.From)],
            pending.Matched,
            pending.PageSize,
            pending.Count,
            pending.Bytes,
            pending.New,
            pending.Changed
        );
}

/// <summary>The publish targets.</summary>
public sealed record AssetPublishTargetsResponse(AssetPublishTargetResponse[] Items);

/// <summary>A publish to start: a dry run only counts and names what it would send; <c>deleteRemoved</c> also deletes what the hotel no longer has.</summary>
public sealed record AssetPublishRequest(bool DryRun, bool DeleteRemoved);

/// <summary>A publish in a target's history, with the name of who started it when it is known.</summary>
public sealed record AssetPublishHistoryItem(
    int Id,
    DateTime StartedAt,
    DateTime? FinishedAt,
    int PlayerId,
    string? PlayerName,
    bool DryRun,
    int Uploaded,
    int Skipped,
    int Deleted,
    long Bytes,
    string? Error,
    int Purged,
    string? PurgeError
)
{
    public static AssetPublishHistoryItem From(
        AssetPublishSnapshot publish,
        IReadOnlyDictionary<int, string>? names
    ) =>
        new(
            publish.Id,
            publish.StartedAt,
            publish.FinishedAt,
            publish.PlayerId,
            names?.GetValueOrDefault(publish.PlayerId),
            publish.DryRun,
            publish.Uploaded,
            publish.Skipped,
            publish.Deleted,
            publish.Bytes,
            publish.Error,
            publish.Purged,
            publish.PurgeError
        );
}

/// <summary>A target's publishes, newest first.</summary>
public sealed record AssetPublishHistoryResponse(AssetPublishHistoryItem[] Items);

/// <summary>
/// The publish job started (<c>AssetJob</c>), its kind and status as the panel names them.
/// </summary>
public sealed record AssetPublishJobResponse(
    Guid Id,
    string Kind,
    string Title,
    string Status,
    string Phase,
    int Total,
    int Done,
    int Failed,
    string[] Log,
    string? Error,
    string? Result,
    int PlayerId,
    DateTime StartedAt,
    DateTime? FinishedAt
)
{
    public static AssetPublishJobResponse From(AssetJobSnapshot job) =>
        new(
            job.Id,
            job.Kind.ToString().ToLowerInvariant(),
            job.Title,
            job.Status.ToString().ToLowerInvariant(),
            job.Phase,
            job.Total,
            job.Done,
            job.Failed,
            [.. job.Log],
            job.Error,
            job.Result,
            job.PlayerId,
            job.StartedAt,
            job.FinishedAt
        );
}

/// <summary>Why a bundle is sent, by the names the panel uses: <c>new</c>, <c>changed</c>, <c>gone</c>.</summary>
public static class AssetPublishChanges
{
    public static string NameOf(AssetPublishChange change) =>
        change switch
        {
            AssetPublishChange.New => "new",
            AssetPublishChange.Changed => "changed",
            AssetPublishChange.Gone => "gone",
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
        };
}
