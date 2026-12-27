using Turbo.Database.Entities.ClientReleases;
using Turbo.Primitives.ClientReleases.Snapshots;

namespace Turbo.Database.Extensions;

/// <summary>Client release and client target rows to snapshots.</summary>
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
}
