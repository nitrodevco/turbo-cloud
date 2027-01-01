using System;
using Turbo.Database.Entities.ClientReleases;
using Turbo.Primitives.ClientReleases.Snapshots;

namespace Turbo.Database.Extensions;

/// <summary>Client release, target and repository rows to snapshots.</summary>
public static class ClientReleaseEntityExtensions
{
    /// <summary>The release; <paramref name="problem"/> is why this server can't publish it.</summary>
    public static ClientReleaseSnapshot ToSnapshot(
        this ClientReleaseEntity entity,
        string? problem
    ) =>
        new()
        {
            Id = entity.Id,
            Build = entity.Build,
            Source = entity.Source,
            Size = entity.Size,
            PlayerId = entity.PlayerId,
            Branch = entity.Branch,
            CommitTitle = entity.CommitTitle,
            CreatedAt = entity.CreatedAt,
            Live = entity.Live,
            PublishedAt = entity.PublishedAt,
            Revision = entity.Revision,
            Encrypted = entity.Encrypted,
            Problem = problem,
        };

    public static ClientPublishTargetSnapshot ToSnapshot(this ClientPublishTargetEntity entity) =>
        new()
        {
            Id = entity.Id,
            Name = entity.Name,
            Protocol = entity.Protocol,
            Host = entity.Host,
            Port = entity.Port,
            User = entity.User,
            HasPassword = entity.Password is { Length: > 0 },
            RemotePath = entity.RemotePath,
            PublicUrl = entity.PublicUrl,
            AllowSelfSigned = entity.AllowSelfSigned,
            CloudflareZoneId = entity.CloudflareZoneId ?? "",
            HasCloudflareToken = entity.CloudflareToken is { Length: > 0 },
            HostKey = entity.HostKey,
            PublishedAt = entity.PublishedAt,
            Revision = entity.Revision,
        };

    /// <summary>
    /// The repository, with how its branch was found at the last look: the commit it is at, when
    /// that was, and why it could not be read.
    /// </summary>
    public static ClientRepositorySnapshot ToSnapshot(
        this ClientRepositoryEntity entity,
        string? headCommit,
        DateTime? checkedAtUtc,
        string? error
    ) =>
        new()
        {
            Url = entity.Url,
            Branch = entity.Branch,
            User = entity.User,
            HasToken = entity.Token is { Length: > 0 },
            HeadCommit = headCommit,
            CheckedAtUtc = checkedAtUtc,
            Error = error,
        };
}
