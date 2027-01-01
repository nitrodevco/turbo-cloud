using System;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The hotel's client as the panel shows it (<c>ClientOverview</c>): the packet ids spoken, what a
/// deploy does by itself, the job, the release that is live, the targets, the repository it is
/// built from and its imager, and whether the caller may change any of it.
/// <c>buildProblem</c> says what the server lacks to build a client; <c>canChangeRepository</c> is
/// whether the caller may choose what it builds.
/// </summary>
public sealed record ClientOverviewResponse(
    string Revision,
    bool Encrypts,
    bool ShuffleOnRelease,
    bool DeployOnPush,
    ClientJobResponse? Job,
    ClientReleaseResponse? Release,
    ClientTargetResponse[] Targets,
    ClientRepositoryResponse? Repository,
    ClientImagerResponse Imager,
    string? BuildProblem,
    bool CanManage,
    bool CanChangeRepository
);

/// <summary>
/// The release players load (<c>ClientRelease</c>): <c>source</c> is <c>upload</c>, <c>build</c> or
/// <c>repository</c>; every new one is the last, and only that has a <c>branch</c> and
/// <c>commitTitle</c>. <c>problem</c> says why this server can't publish it, and is null when it can.
/// </summary>
public sealed record ClientReleaseResponse(
    int Id,
    string Build,
    string Source,
    long Size,
    int PlayerId,
    string? PlayerName,
    string? Branch,
    string? CommitTitle,
    DateTime CreatedAt,
    DateTime? PublishedAt,
    string? Revision,
    bool Encrypted,
    string? Problem
)
{
    public static ClientReleaseResponse From(ClientReleaseSnapshot release, string? playerName) =>
        new(
            release.Id,
            release.Build,
            release.Source switch
            {
                ClientReleaseSource.Upload => "upload",
                ClientReleaseSource.Build => "build",
                ClientReleaseSource.Repository => "repository",
                _ => throw new ArgumentOutOfRangeException(nameof(release)),
            },
            release.Size,
            release.PlayerId,
            playerName,
            release.Branch,
            release.CommitTitle,
            release.CreatedAt,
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
/// The repository the client is built from (<c>ClientRepository</c>): never its access token, only
/// whether it has one; <c>headCommit</c> is where its branch was at <c>checkedAt</c>, and
/// <c>error</c> why it could not be read then.
/// </summary>
public sealed record ClientRepositoryResponse(
    string Url,
    string Branch,
    string User,
    bool HasToken,
    string? HeadCommit,
    DateTime? CheckedAt,
    string? Error
)
{
    public static ClientRepositoryResponse From(ClientRepositorySnapshot repository) =>
        new(
            repository.Url,
            repository.Branch,
            repository.User,
            repository.HasToken,
            repository.HeadCommit,
            repository.CheckedAtUtc,
            repository.Error
        );
}

/// <summary>
/// A repository as staff enter it (<c>ClientRepositoryInput</c>). <c>token</c> null keeps the saved
/// one while the address stays on the same host, and empty removes it.
/// </summary>
public sealed record ClientRepositoryInput(string? Url, string? Branch, string? User, string? Token)
{
    public ClientRepositoryEdit ToEdit() =>
        new()
        {
            Url = Url ?? "",
            Branch = Branch ?? "",
            User = User ?? "",
            Token = Token,
        };
}

/// <summary>The branches of the repository being entered (<c>ClientBranches</c>), and its default one.</summary>
public sealed record ClientBranchesResponse(string[] Branches, string? Default);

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
/// The service that draws avatars, badges, pets and furniture (<c>ClientImager</c>). <c>status</c> is
/// <c>absent</c> (it does not run on this server), <c>waiting</c> (for a first build), <c>starting</c>,
/// <c>running</c> or <c>down</c>; <c>wanted</c> and <c>running</c> are commits, <c>problem</c> why the one
/// wanted does not run, and <c>address</c> where browsers find it, empty when none is set.
/// </summary>
public sealed record ClientImagerResponse(
    string Status,
    string? Wanted,
    string? Running,
    DateTime? RunningSince,
    string? ListensAt,
    string? Problem,
    string[] Log,
    string Address
)
{
    public static ClientImagerResponse From(ClientImagerSnapshot imager, string address) =>
        new(
            imager.Status switch
            {
                ClientImagerStatus.Off => "off",
                ClientImagerStatus.Absent => "absent",
                ClientImagerStatus.Waiting => "waiting",
                ClientImagerStatus.Starting => "starting",
                ClientImagerStatus.Running => "running",
                ClientImagerStatus.Down => "down",
                _ => throw new ArgumentOutOfRangeException(nameof(imager)),
            },
            imager.Wanted,
            imager.Running,
            imager.RunningSinceUtc,
            imager.ListensAt,
            imager.Problem,
            [.. imager.Log],
            address
        );
}

/// <summary>Where browsers find the imager, for the client and the panel; empty for nowhere.</summary>
public sealed record ClientImagerAddressInput(string? Url);

/// <summary>A commit to build from (<c>ClientCommit</c>).</summary>
public sealed record ClientCommitResponse(string Hash, string Title, DateTime CommittedAt)
{
    public static ClientCommitResponse From(ClientCommitSnapshot commit) =>
        new(commit.Hash, commit.Title, commit.CommittedAtUtc);
}

/// <summary>
/// A build of the repository's branch to start, deployed once it is made. With a <c>commit</c>, its
/// hash or the start of it, that one is built in place of the newest, and auto deploy is turned off.
/// </summary>
public sealed record ClientBuildRequest(string? Commit);
