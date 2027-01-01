using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.ClientReleases;
using Turbo.Database.Extensions;
using Turbo.Primitives.ClientReleases.Snapshots;

namespace Turbo.Gamedata.ClientReleases.Building;

/// <summary>
/// The repository the client is built from: its row, its sealed access token, and where its branch
/// was when it was last looked at. That look is kept in memory: a server that starts looks again.
/// </summary>
internal sealed class ClientRepositories(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    ClientGit git,
    ClientRepositorySealer sealer,
    TimeProvider time,
    ILogger<ClientRepositories> logger
)
{
    private volatile Look? _look;

    /// <summary>The repository; null when none is set.</summary>
    public async Task<ClientRepositoryEntity?> FindAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .ClientRepositories.AsNoTracking()
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>The repository with what the last look at it found.</summary>
    public ClientRepositorySnapshot ToSnapshot(ClientRepositoryEntity repository) =>
        _look is { } look && look.IsOf(repository)
            ? repository.ToSnapshot(look.Commit, look.AtUtc, look.Error)
            : repository.ToSnapshot(null, null, null);

    /// <summary>What the repository is read with; throws when its token does not unseal.</summary>
    public ClientRepositoryAccess AccessOf(ClientRepositoryEntity repository) =>
        new(
            repository.Url,
            repository.User,
            repository.Token is { Length: > 0 } sealedToken ? sealer.Unseal(sealedToken) : null
        );

    /// <summary>The branches of the repository staff are entering.</summary>
    public async Task<ClientBranchesSnapshot> ListBranchesAsync(
        ClientRepositoryEdit edit,
        CancellationToken ct
    )
    {
        var saved = await FindAsync(ct).ConfigureAwait(false);
        var found = await git.ReadAsync(AccessOf(Merge(saved, edit)), ct).ConfigureAwait(false);

        return new ClientBranchesSnapshot([.. found.Commits.Keys], found.Default);
    }

    /// <summary>
    /// Saves what staff entered, once the repository could be read with it and has the branch.
    /// What the branch is at now is no push. True when it is another repository than before.
    /// </summary>
    public async Task<bool> SaveAsync(ClientRepositoryEdit edit, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var saved = await dbCtx
            .ClientRepositories.OrderBy(x => x.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        var merged = Merge(saved, edit);

        if (merged.Branch.Length == 0)
            throw new ArgumentException("Choose a branch.");

        var found = await git.ReadAsync(AccessOf(merged), ct).ConfigureAwait(false);

        if (!found.Commits.TryGetValue(merged.Branch, out var commit))
            throw new ArgumentException($"The repository has no branch {merged.Branch}.");

        var moved = saved is not null && saved.Url != merged.Url;

        if (saved is null)
            dbCtx.ClientRepositories.Add(saved = merged);
        else
        {
            saved.Url = merged.Url;
            saved.Branch = merged.Branch;
            saved.User = merged.User;
            saved.Token = merged.Token;
        }

        saved.SeenCommit = commit;
        await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);
        _look = new Look(saved.Url, saved.Branch, commit, time.GetUtcNow().UtcDateTime, null);

        logger.LogInformation(
            "The client is built from {Url}, branch {Branch}",
            saved.Url,
            saved.Branch
        );

        return moved;
    }

    /// <summary>Forgets the repository and its token; false when there is none.</summary>
    public async Task<bool> ForgetAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var deleted = await dbCtx.ClientRepositories.ExecuteDeleteAsync(ct).ConfigureAwait(false);

        if (deleted > 0)
            logger.LogInformation("The client's repository was forgotten");

        return deleted > 0;
    }

    /// <summary>
    /// Asks the repository which commit its branch is at. Throws
    /// <see cref="InvalidOperationException"/> in words when it can't be read or has no such
    /// branch any more, which the panel shows until a look succeeds.
    /// </summary>
    public async Task<string> LookAsync(ClientRepositoryEntity repository, CancellationToken ct)
    {
        try
        {
            var found = await git.ReadAsync(AccessOf(repository), ct).ConfigureAwait(false);

            if (!found.Commits.TryGetValue(repository.Branch, out var commit))
                throw new InvalidOperationException(
                    $"The repository has no branch {repository.Branch} any more."
                );

            Found(commit, null);

            return commit;
        }
        catch (InvalidOperationException ex)
        {
            // Once: a host that is down is asked again every minute.
            if (_look is not { } last || !last.IsOf(repository) || last.Error != ex.Message)
                logger.LogWarning(
                    "The client's repository {Url} can't be read: {Reason}",
                    repository.Url,
                    ex.Message
                );

            Found(null, ex.Message);

            throw;
        }

        void Found(string? commit, string? error) =>
            _look = new Look(
                repository.Url,
                repository.Branch,
                commit,
                time.GetUtcNow().UtcDateTime,
                error
            );
    }

    /// <summary>The commit is no push any more: it is being built, or was let pass.</summary>
    public async Task SawAsync(
        ClientRepositoryEntity repository,
        string? commit,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        // Not where staff chose another branch meanwhile: its commits are others.
        await dbCtx
            .ClientRepositories.Where(x =>
                x.Id == repository.Id && x.Url == repository.Url && x.Branch == repository.Branch
            )
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.SeenCommit, commit), ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The row as the edit makes it. The saved token goes to the host it was saved for and no
    /// other, so an address on another one starts without.
    /// </summary>
    private ClientRepositoryEntity Merge(ClientRepositoryEntity? saved, ClientRepositoryEdit edit)
    {
        var url = ClientRepositoryAccess.UrlOf(edit.Url);
        var branch = edit.Branch.Trim();
        var user = edit.User.Trim();

        if (branch.Length > ClientRepositoryEntity.BRANCH_MAX_LENGTH)
            throw new ArgumentException(
                $"A branch can be at most {ClientRepositoryEntity.BRANCH_MAX_LENGTH} characters."
            );

        if (user.Length > ClientRepositoryEntity.USER_MAX_LENGTH || user.Contains(':'))
            throw new ArgumentException(
                $"A user can be at most {ClientRepositoryEntity.USER_MAX_LENGTH} characters, without a colon."
            );

        return new ClientRepositoryEntity
        {
            Url = url,
            Branch = branch,
            User = user,
            Token = edit.Token switch
            {
                null => saved is not null
                && ClientRepositoryAccess.OriginOf(saved.Url)
                    == ClientRepositoryAccess.OriginOf(url)
                    ? saved.Token
                    : null,
                var token when token.Trim().Length == 0 => null,
                var token => sealer.Seal(token.Trim()),
            },
        };
    }

    /// <summary>Where a branch was, or why it could not be read.</summary>
    private sealed record Look(
        string Url,
        string Branch,
        string? Commit,
        DateTime AtUtc,
        string? Error
    )
    {
        public bool IsOf(ClientRepositoryEntity repository) =>
            Url == repository.Url && Branch == repository.Branch;
    }
}
