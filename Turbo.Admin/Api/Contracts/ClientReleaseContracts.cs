using System;
using System.Collections.Generic;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The hotel's client as the panel shows it (<c>ClientOverview</c>): the packet ids spoken and
/// those waiting, what a deploy does by itself, the job, the releases (newest first) and the
/// targets, and whether the caller may change any of it.
/// </summary>
public sealed record ClientOverviewResponse(
    string Revision,
    string? PendingRevision,
    DateTime? ActivatesAtUtc,
    bool Encrypts,
    bool ShuffleOnRelease,
    bool DeployOnArrival,
    bool HookConfigured,
    bool BuildTokenConfigured,
    ClientJobResponse? Job,
    ClientReleaseResponse[] Releases,
    ClientTargetResponse[] Targets,
    long UploadMaxBytes,
    bool CanManage
);

/// <summary>
/// A release (<c>ClientRelease</c>): <c>source</c> is <c>upload</c> or <c>build</c>;
/// <c>problem</c> says why this server can't publish it, and is null when it can.
/// </summary>
public sealed record ClientReleaseResponse(
    int Id,
    string Build,
    string Source,
    long Size,
    int PlayerId,
    string? PlayerName,
    DateTime CreatedAt,
    bool Live,
    DateTime? PublishedAt,
    string? Revision,
    bool Encrypted,
    string? Problem
)
{
    public static ClientReleaseResponse From(
        ClientReleaseSnapshot release,
        IReadOnlyDictionary<int, string>? names
    ) =>
        new(
            release.Id,
            release.Build,
            release.Source switch
            {
                ClientReleaseSource.Upload => "upload",
                ClientReleaseSource.Build => "build",
                _ => throw new ArgumentOutOfRangeException(nameof(release)),
            },
            release.Size,
            release.PlayerId,
            names?.GetValueOrDefault(release.PlayerId),
            release.CreatedAt,
            release.Live,
            release.PublishedAt,
            release.Revision,
            release.Encrypted,
            release.Problem
        );
}

/// <summary>
/// A place the client is published to (<c>ClientTarget</c>): never its password or Cloudflare
/// token, only whether it has one.
/// </summary>
public sealed record ClientTargetResponse(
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
    DateTime? PublishedAt,
    string? Revision
)
{
    public static ClientTargetResponse From(ClientPublishTargetSnapshot target) =>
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
            target.PublishedAt,
            target.Revision
        );
}

/// <summary>
/// A job that changes the client (<c>ClientJob</c>): <c>status</c> is <c>running</c>, <c>done</c>,
/// <c>failed</c> or <c>canceled</c>.
/// </summary>
public sealed record ClientJobResponse(
    Guid Id,
    string Title,
    string Status,
    string Phase,
    int Total,
    int Done,
    string[] Log,
    string? Result,
    string? Error,
    DateTime StartedAt,
    DateTime? FinishedAt
)
{
    public static ClientJobResponse From(ClientJobSnapshot job) =>
        new(
            job.Id,
            job.Title,
            job.Status switch
            {
                ClientJobStatus.Running => "running",
                ClientJobStatus.Done => "done",
                ClientJobStatus.Failed => "failed",
                ClientJobStatus.Canceled => "canceled",
                _ => throw new ArgumentOutOfRangeException(nameof(job)),
            },
            job.Phase,
            job.Total,
            job.Done,
            [.. job.Log],
            job.Result,
            job.Error,
            job.StartedAt,
            job.FinishedAt
        );
}

/// <summary>
/// A deploy to start. Without a <c>releaseId</c> the live release is published again, and a client
/// built elsewhere is built again; <c>shuffle</c> draws new packet ids and a new key first.
/// </summary>
public sealed record ClientDeployRequest(int? ReleaseId, bool Shuffle);

/// <summary>What became of a release a build sent, for that build's log.</summary>
public sealed record ClientReleaseArrivedResponse(string Message);
