using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Configuration;
using Turbo.Admin.Links;
using Turbo.Database.Context;
using Turbo.Database.Entities.Admin;
using Turbo.Primitives.Admin.Enums;
using Turbo.Primitives.Admin.Grains;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Grains;

/// <summary>
/// Setup links, passkey ceremonies and panel sessions, by hash only (see
/// <see cref="IAdminAuthGrain"/>). Sessions are written through to <c>admin_sessions</c> and read
/// back on activation, so a restart signs nobody out; every request is answered from memory.
/// Links are rows alone (<see cref="AdminSetupLinks"/>). Kept alive: ceremonies live only here,
/// and collecting it on idle would void them.
/// </summary>
[KeepAlive]
internal sealed class AdminAuthGrain : Grain, IAdminAuthGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly AdminConfig _config;
    private readonly AdminSetupLinks _setupLinks;
    private readonly TimeProvider _time;

    private readonly Dictionary<string, Pending> _ceremonies = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, AdminSessionSnapshot> _sessions =
    [
        with(StringComparer.Ordinal),
    ];

    public AdminAuthGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<AdminConfig> config,
        AdminSetupLinks setupLinks,
        TimeProvider time
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _config = config.Value;
        _setupLinks = setupLinks;
        _time = time;
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;

        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        await db.AdminSessions.Where(x => x.ExpiresAt <= now).ExecuteDeleteAsync(ct);

        foreach (var row in await db.AdminSessions.AsNoTracking().ToListAsync(ct))
            _sessions[row.TokenHash] = ToSnapshot(row);
    }

    public Task<AdminSetupLinkSnapshot> CreateSetupTokenAsync(
        PlayerId playerId,
        CancellationToken ct
    ) => _setupLinks.CreateAsync(playerId, ct);

    public Task<PlayerId?> GetSetupPlayerAsync(string setupToken, CancellationToken ct) =>
        _setupLinks.FindAsync(setupToken, ct);

    public Task<bool> ClaimSetupTokenAsync(
        string setupToken,
        PlayerId playerId,
        CancellationToken ct
    ) => _setupLinks.ClaimAsync(setupToken, playerId, ct);

    public Task<PlayerId?> RedeemSetupTokenAsync(string setupToken, CancellationToken ct) =>
        _setupLinks.RedeemAsync(setupToken, ct);

    public Task<string> BeginCeremonyAsync(
        PlayerId playerId,
        AdminCeremonyKind kind,
        string optionsJson,
        CancellationToken ct
    )
    {
        var now = Purge();

        return Task.FromResult(
            Issue(new Pending(playerId, now.AddMinutes(_config.CeremonyMinutes), kind, optionsJson))
        );
    }

    public Task<AdminCeremonySnapshot?> TakeCeremonyAsync(
        string ceremonyId,
        AdminCeremonyKind kind,
        CancellationToken ct
    )
    {
        Purge();

        // Taken whatever its kind: an id presented for the wrong step is not left to retry.
        var ceremony = Take(ceremonyId);

        return Task.FromResult(
            ceremony?.Kind == kind
                ? new AdminCeremonySnapshot
                {
                    PlayerId = ceremony.PlayerId,
                    OptionsJson = ceremony.OptionsJson,
                }
                : null
        );
    }

    public async Task<AdminSessionGrant> OpenSessionAsync(PlayerId playerId, CancellationToken ct)
    {
        var now = Purge();

        // Past the limit, the player's oldest sessions end, as a new sign-in elsewhere would.
        var stale = _sessions
            .Where(x => x.Value.PlayerId == playerId)
            .OrderBy(x => x.Value.ExpiresAtUtc)
            .Select(x => x.Key)
            .SkipLast(Math.Max(0, _config.MaxSessionsPerPlayer - 1))
            .ToList();
        var token = AdminTokens.New();
        var row = new AdminSessionEntity
        {
            PlayerEntityId = playerId.Value,
            TokenHash = AdminTokens.Hash(token),
            ExpiresAt = now.AddHours(_config.SessionHours),
            CreatedAt = now,
        };

        await using (var db = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            await db
                .AdminSessions.Where(x => x.ExpiresAt <= now || stale.Contains(x.TokenHash))
                .ExecuteDeleteAsync(ct);

            db.AdminSessions.Add(row);

            await db.SaveChangesAsync(ct);
        }

        foreach (var hash in stale)
            _sessions.Remove(hash);

        // The clock's time, not the column's: what was handed out is what is read back.
        var session = ToSnapshot(row) with { CreatedAtUtc = now };

        _sessions[row.TokenHash] = session;

        return new AdminSessionGrant { SessionToken = token, Session = session };
    }

    public async Task<AdminSessionSnapshot?> GetSessionAsync(
        string sessionToken,
        CancellationToken ct
    )
    {
        if (string.IsNullOrEmpty(sessionToken))
            return null;

        var now = _time.GetUtcNow().UtcDateTime;
        var hash = AdminTokens.Hash(sessionToken);

        if (!_sessions.TryGetValue(hash, out var session))
            return null;

        if (session.ExpiresAtUtc > now)
            return session;

        await EndAsync([hash], ct);

        return null;
    }

    public Task<ImmutableArray<AdminSessionSnapshot>> GetPlayerSessionsAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var now = Purge();

        return Task.FromResult(
            _sessions
                .Values.Where(x => x.PlayerId == playerId && x.ExpiresAtUtc > now)
                .OrderByDescending(x => x.CreatedAtUtc)
                .ThenByDescending(x => x.Id)
                .ToImmutableArray()
        );
    }

    public async Task EndSessionAsync(string sessionToken, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(sessionToken))
            await EndAsync([AdminTokens.Hash(sessionToken)], ct);
    }

    public async Task<int> EndPlayerSessionsAsync(
        PlayerId playerId,
        int? sessionId,
        CancellationToken ct
    )
    {
        var hashes = _sessions
            .Where(x =>
                x.Value.PlayerId == playerId && (sessionId is not { } id || x.Value.Id == id)
            )
            .Select(x => x.Key)
            .ToList();

        await EndAsync(hashes, ct);

        return hashes.Count;
    }

    /// <summary>Ends sessions by hash, in the table first so a restart cannot bring one back.</summary>
    private async Task EndAsync(IReadOnlyCollection<string> hashes, CancellationToken ct)
    {
        if (hashes.Count == 0)
            return;

        await using (var db = await _dbCtxFactory.CreateDbContextAsync(ct))
            await db.AdminSessions.Where(x => hashes.Contains(x.TokenHash)).ExecuteDeleteAsync(ct);

        foreach (var hash in hashes)
            _sessions.Remove(hash);
    }

    /// <summary>A session row as the grain holds it; the database's times are UTC.</summary>
    private static AdminSessionSnapshot ToSnapshot(AdminSessionEntity row) =>
        new()
        {
            Id = row.Id,
            PlayerId = new PlayerId(row.PlayerEntityId),
            CreatedAtUtc = DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc),
            ExpiresAtUtc = DateTime.SpecifyKind(row.ExpiresAt, DateTimeKind.Utc),
        };

    /// <summary>Holds a ceremony under a new token's hash and hands out the token.</summary>
    private string Issue(Pending pending)
    {
        var token = AdminTokens.New();

        _ceremonies[AdminTokens.Hash(token)] = pending;

        return token;
    }

    /// <summary>Removes and returns the ceremony a token stands for; null when it stands for none.</summary>
    private Pending? Take(string token) =>
        !string.IsNullOrEmpty(token) && _ceremonies.Remove(AdminTokens.Hash(token), out var pending)
            ? pending
            : null;

    /// <summary>
    /// Drops everything expired from memory, and returns the time it went by. Expired session
    /// rows go at the next sign-in or start.
    /// </summary>
    private DateTime Purge()
    {
        var now = _time.GetUtcNow().UtcDateTime;

        foreach (
            var key in _ceremonies
                .Where(x => x.Value.ExpiresAtUtc <= now)
                .Select(x => x.Key)
                .ToList()
        )
            _ceremonies.Remove(key);

        foreach (
            var key in _sessions.Where(x => x.Value.ExpiresAtUtc <= now).Select(x => x.Key).ToList()
        )
            _sessions.Remove(key);

        return now;
    }

    /// <summary>A ceremony waiting for the browser's answer.</summary>
    private sealed record Pending(
        PlayerId PlayerId,
        DateTime ExpiresAtUtc,
        AdminCeremonyKind Kind,
        string OptionsJson
    );
}
