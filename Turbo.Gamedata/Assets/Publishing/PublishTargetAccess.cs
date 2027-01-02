using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Assets;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Gamedata.Assets.Publishing;

/// <summary>
/// What every kind of publish target needs, whatever is sent there: checking and saving what staff
/// entered, its secrets sealed (<see cref="AssetPasswordSealer"/>), and connecting to it with the
/// SFTP host key trusted on the first connection.
/// </summary>
internal sealed class PublishTargetAccess(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    AssetPasswordSealer sealer,
    PublishConnections connections,
    CloudflarePurge cloudflare,
    ILogger<PublishTargetAccess> logger
)
{
    /// <summary>
    /// Refuses a target that could not be saved or reached as entered, or whose folder holds one
    /// of <paramref name="serverFolders"/>: those hold the key the passwords are sealed with, and
    /// each file would be copied onto itself.
    /// </summary>
    public static void Validate(PublishTargetEdit edit, params ReadOnlySpan<string> serverFolders)
    {
        var name = edit.Name.Trim();

        if (name.Length == 0)
            throw new ArgumentException("Give the target a name.");

        if (name.Length > PublishTargetEntity.NAME_MAX_LENGTH)
            throw new ArgumentException(
                $"A name can be at most {PublishTargetEntity.NAME_MAX_LENGTH} characters."
            );

        if (!Enum.IsDefined(edit.Protocol))
            throw new ArgumentException("That protocol isn't one this server knows.");

        if (edit.Protocol == PublishProtocol.Folder)
        {
            if (!Path.IsPathFullyQualified(edit.RemotePath.Trim()))
                throw new ArgumentException(
                    "A folder target needs the folder's full path on this server."
                );

            foreach (var folder in serverFolders)
            {
                if (IsInside(folder, edit.RemotePath.Trim()))
                    throw new ArgumentException(
                        $"The server keeps its own files in {folder}. Give the target a folder of its own."
                    );
            }
        }
        else if (edit.Host.Trim().Length == 0)
            throw new ArgumentException("Give the server's host name.");

        if (edit.Port is < 0 or > ushort.MaxValue)
            throw new ArgumentException($"A port is between 0 and {ushort.MaxValue}.");

        if (edit.Host.Trim().Length > PublishTargetEntity.HOST_MAX_LENGTH)
            throw new ArgumentException(
                $"A host can be at most {PublishTargetEntity.HOST_MAX_LENGTH} characters."
            );

        if (edit.User.Trim().Length > PublishTargetEntity.USER_MAX_LENGTH)
            throw new ArgumentException(
                $"A user can be at most {PublishTargetEntity.USER_MAX_LENGTH} characters."
            );

        if (
            edit.RemotePath.Trim().Length > PublishTargetEntity.PATH_MAX_LENGTH
            || edit.PublicUrl.Trim().Length > PublishTargetEntity.PATH_MAX_LENGTH
        )
            throw new ArgumentException(
                $"A path or address can be at most {PublishTargetEntity.PATH_MAX_LENGTH} characters."
            );

        var zone = edit.CloudflareZoneId.Trim();

        if (zone.Length == 0)
            return;

        if (zone.Length != 32 || !zone.All(char.IsAsciiHexDigit))
            throw new ArgumentException(
                "A Cloudflare zone id is the 32 letters and digits (0-9, a-f) its dashboard shows."
            );

        if (edit.PublicUrl.Trim().Length == 0)
            throw new ArgumentException(
                "Purging Cloudflare needs the public URL, to know the addresses to purge."
            );
    }

    /// <summary>
    /// Writes a valid edit onto the target. Its saved password goes to the server it was saved for
    /// and no other, so a target pointed at another one starts without.
    /// </summary>
    public void Apply(PublishTargetEntity target, PublishTargetEdit edit)
    {
        var host = edit.Protocol == PublishProtocol.Folder ? "" : edit.Host.Trim();

        // Pointed somewhere else, it trusts the key it is shown there afresh.
        if (
            target.Protocol != edit.Protocol
            || !string.Equals(target.Host, host, StringComparison.OrdinalIgnoreCase)
            || target.Port != edit.Port
        )
        {
            target.HostKey = null;
            target.Password = null;
        }

        target.Name = edit.Name.Trim();
        target.Protocol = edit.Protocol;
        target.Host = host;
        target.Port = edit.Port;
        target.User = edit.User.Trim();
        target.RemotePath = edit.RemotePath.Trim();
        target.PublicUrl = edit.PublicUrl.Trim();
        target.AllowSelfSigned = edit.Protocol == PublishProtocol.Ftps && edit.AllowSelfSigned;

        if (edit.Password is { } password)
            target.Password = password.Length == 0 ? null : sealer.Seal(password);

        var zone = edit.CloudflareZoneId.Trim().ToLowerInvariant();

        target.CloudflareZoneId = zone.Length == 0 ? null : zone;

        if (edit.CloudflareToken is { } token)
            target.CloudflareToken = token.Trim().Length == 0 ? null : sealer.Seal(token.Trim());
    }

    /// <summary>The target's password, unsealed; empty when it has none.</summary>
    public string PasswordOf(PublishTargetEntity target) =>
        target.Password is { Length: > 0 } sealedBytes ? sealer.Unseal(sealedBytes) : "";

    /// <summary>
    /// What the target's publishes ask Cloudflare to purge, when it has a zone and a token; null
    /// when it purges nothing.
    /// </summary>
    public AssetPublishPurge? PurgeOf(PublishTargetEntity target) =>
        target.CloudflareZoneId is { Length: > 0 } zone
        && target.CloudflareToken is { Length: > 0 } sealedToken
        && target.PublicUrl.Length > 0
            ? new AssetPublishPurge(cloudflare, zone, sealer.Unseal(sealedToken))
            : null;

    /// <summary>A connection to the target, connected, its host key trusted when it had none.</summary>
    public async Task<IPublishConnection> ConnectAsync<T>(
        T target,
        string password,
        CancellationToken ct
    )
        where T : PublishTargetEntity
    {
        var connection = await connections.ConnectAsync(target, password, ct).ConfigureAwait(false);
        var trusted = false;

        try
        {
            await TrustHostKeyAsync(target, connection.HostKey, ct).ConfigureAwait(false);
            trusted = true;

            return connection;
        }
        finally
        {
            if (!trusted)
                await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Connects and lists the target's folder.</summary>
    public async Task<PublishTestResult> TestAsync<T>(T target, CancellationToken ct)
        where T : PublishTargetEntity
    {
        try
        {
            var connection = await ConnectAsync(target, PasswordOf(target), ct)
                .ConfigureAwait(false);

            await using (connection.ConfigureAwait(false))
            {
                var names = await connection.ListAsync("", ct).ConfigureAwait(false);

                return new PublishTestResult(
                    true,
                    $"Connected to {PublishConnections.Where(target)}: {names.Count} entries there."
                );
            }
        }
        catch (Exception ex)
            when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(
                ex,
                "Testing publish target {TargetId} ({Where}) failed",
                target.Id,
                PublishConnections.Where(target)
            );

            return new PublishTestResult(false, ex.Message);
        }
    }

    /// <summary>Forgets the SFTP host key trusted; false when there is no such target.</summary>
    public async Task<bool> ForgetHostKeyAsync<T>(int targetId, CancellationToken ct)
        where T : PublishTargetEntity
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var changed = await dbCtx
            .Set<T>()
            .Where(x => x.Id == targetId)
            .ExecuteUpdateAsync(x => x.SetProperty(t => t.HostKey, (string?)null), ct)
            .ConfigureAwait(false);

        if (changed > 0)
            logger.LogInformation("Publish target {TargetId} forgot its host key", targetId);

        return changed > 0;
    }

    /// <summary>Saves the host key the target's server showed, when none is trusted yet.</summary>
    private async Task TrustHostKeyAsync<T>(T target, string? seen, CancellationToken ct)
        where T : PublishTargetEntity
    {
        if (target.HostKey is not null || seen is null)
            return;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        await dbCtx
            .Set<T>()
            .Where(x => x.Id == target.Id && x.HostKey == null)
            .ExecuteUpdateAsync(x => x.SetProperty(t => t.HostKey, seen), ct)
            .ConfigureAwait(false);

        target.HostKey = seen;
        logger.LogInformation(
            "Publish target {TargetId} now trusts the host key {HostKey}",
            target.Id,
            seen
        );
    }

    /// <summary>Whether the path is the folder, or somewhere under it.</summary>
    private static bool IsInside(string path, string folder) =>
        Path.GetRelativePath(folder, path) is var relative
        && relative != ".."
        && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        && !Path.IsPathFullyQualified(relative);
}
