using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.ClientReleases;

/// <summary>
/// The hotel's client (<c>docs/client-releases.md</c>): the builds made from its repository and the
/// places they are published to. Publishing writes the hotel's packet ids and key into a build, new
/// ones while the hotel shuffles with each release (<c>Turbo:ClientUpdate:ShuffleOnRelease</c>),
/// which the server speaks once the client is at every target. What changes the client runs as a
/// job, one at a time. Bad input is refused with
/// <see cref="System.ArgumentException"/>, and what can't be done now with
/// <see cref="System.InvalidOperationException"/>; both carry words the panel can show.
/// </summary>
public interface IClientReleaseService
{
    ClientReleaseStatusSnapshot GetStatus();

    /// <summary>
    /// The last releases that were published, newest first. Only the live one's files are here.
    /// </summary>
    Task<IReadOnlyList<ClientReleaseSnapshot>> ListReleasesAsync(CancellationToken ct);

    /// <summary>
    /// Starts publishing the live release to every target again: to one that was added, or for an
    /// encryption key it does not have yet.
    /// </summary>
    Task<ClientJobSnapshot> PublishAgainAsync(PlayerId player, CancellationToken ct);

    /// <summary>
    /// Asks the server that runs, from another process of this hotel, to build and deploy the newest
    /// commit of the repository's branch. It does so the next time it looks at the repository.
    /// </summary>
    Task AskForBuildAsync(CancellationToken ct);

    /// <summary>
    /// Has the live release published again as the server starts, for what a deploy writes into it
    /// and has changed: the hotel's addresses.
    /// </summary>
    Task PublishAgainAtStartAsync(CancellationToken ct);

    /// <summary>
    /// Starts building the newest commit of the repository's branch, and deploying what comes out
    /// to every target. With a <paramref name="commit"/>, the hash of one of the branch's or the
    /// start of it, that one is built, and pushes are deployed by themselves no more: the next
    /// would replace it.
    /// </summary>
    Task<ClientJobSnapshot> BuildAsync(string? commit, PlayerId player, CancellationToken ct);

    /// <summary>The newest commits of the repository's branch, to choose one to build from.</summary>
    Task<IReadOnlyList<ClientCommitSnapshot>> ListCommitsAsync(CancellationToken ct);

    /// <summary>The repository the server builds the client from; null when none is set.</summary>
    Task<ClientRepositorySnapshot?> GetRepositoryAsync(CancellationToken ct);

    /// <summary>The branches of the repository staff are entering.</summary>
    Task<ClientBranchesSnapshot> ListBranchesAsync(ClientRepositoryEdit edit, CancellationToken ct);

    /// <summary>Sets the repository the client is built from, once it could be read and has the branch.</summary>
    Task SaveRepositoryAsync(ClientRepositoryEdit edit, CancellationToken ct);

    /// <summary>Forgets the repository, its access token and its code here; false when none is set.</summary>
    Task<bool> ForgetRepositoryAsync(CancellationToken ct);

    /// <summary>Asks the job running to stop; false when none is. Once it is switching clients it finishes.</summary>
    bool CancelJob();

    Task<IReadOnlyList<ClientPublishTargetSnapshot>> ListTargetsAsync(CancellationToken ct);

    Task<ClientPublishTargetSnapshot> CreateTargetAsync(
        PublishTargetEdit edit,
        CancellationToken ct
    );

    /// <summary>Null when there is no such target.</summary>
    Task<ClientPublishTargetSnapshot?> UpdateTargetAsync(
        int targetId,
        PublishTargetEdit edit,
        CancellationToken ct
    );

    /// <summary>Forgets the target, leaving its files where they are; false when there is no such target.</summary>
    Task<bool> DeleteTargetAsync(int targetId, CancellationToken ct);

    /// <summary>Connects and lists its folder; null when there is no such target.</summary>
    Task<PublishTestResult?> TestTargetAsync(int targetId, CancellationToken ct);

    /// <summary>Forgets the SFTP host key trusted; false when there is no such target.</summary>
    Task<bool> ForgetHostKeyAsync(int targetId, CancellationToken ct);
}
