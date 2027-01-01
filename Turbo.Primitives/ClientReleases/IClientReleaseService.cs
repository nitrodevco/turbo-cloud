using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.ClientReleases;

/// <summary>
/// The hotel's client (<c>docs/client-releases.md</c>): the builds made from its repository or
/// sent to it, the places they are published to, and the change to other packet ids and another
/// key. Publishing writes the hotel's ids and key into a build, so a shuffle needs no new one. What
/// changes the client runs as a job, one at a time. Bad input is refused with
/// <see cref="System.ArgumentException"/>, and what can't be done now with
/// <see cref="System.InvalidOperationException"/>; both carry words the panel can show.
/// </summary>
public interface IClientReleaseService
{
    /// <summary>The largest build taken, in bytes.</summary>
    long UploadMaxBytes { get; }

    /// <summary>How long players are warned before the packet ids change, in seconds.</summary>
    int ReloadNoticeSeconds { get; }

    /// <summary>Requests one address may make a minute to what the build token opens.</summary>
    int BuildRequestsPerMinute { get; }

    /// <summary>Whether <paramref name="presented"/> is the hotel's build token; never when it has none.</summary>
    bool IsBuildToken(string? presented);

    /// <summary>
    /// Makes a new build token, saves it in place of the one before and gives it, this once.
    /// Refused while the environment sets the token.
    /// </summary>
    Task<string> MakeBuildTokenAsync(PlayerId player, CancellationToken ct);

    Task<ClientReleaseStatusSnapshot> GetStatusAsync(CancellationToken ct);

    /// <summary>
    /// The last releases that were published, newest first, after the one a build sent that waits
    /// to be. Only that one's files and those of the live one are here.
    /// </summary>
    Task<IReadOnlyList<ClientReleaseSnapshot>> ListReleasesAsync(CancellationToken ct);

    /// <summary>
    /// Keeps a build sent to the hotel, a zip of what the client's build leaves in <c>dist</c>, in
    /// place of one that still waited to be published.
    /// </summary>
    Task<ClientReleaseSnapshot> AddReleaseAsync(Stream zip, CancellationToken ct);

    /// <summary>Forgets a release that was never published; false when there is no such release.</summary>
    Task<bool> DeleteReleaseAsync(int releaseId, CancellationToken ct);

    /// <summary>
    /// Starts publishing a release whose files are here to every target and changing to the waiting
    /// ids, or to newly shuffled ones with <paramref name="shuffle"/>. A null
    /// <paramref name="releaseId"/> publishes the live one again. Null when there is no such release.
    /// </summary>
    Task<ClientJobSnapshot?> DeployAsync(
        int? releaseId,
        bool shuffle,
        PlayerId player,
        CancellationToken ct
    );

    /// <summary>
    /// Starts building the newest commit of the repository's branch, and deploying what comes out
    /// to every target as <see cref="DeployAsync"/> does. With a <paramref name="commit"/>, the
    /// hash of one of the branch's or the start of it, that one is built, and pushes are deployed
    /// by themselves no more: the next would replace it.
    /// </summary>
    Task<ClientJobSnapshot> BuildAsync(
        string? commit,
        bool shuffle,
        PlayerId player,
        CancellationToken ct
    );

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

    /// <summary>
    /// Deploys a release a build just sent, when the hotel is set to, and says in a sentence for
    /// that build's log what became of it.
    /// </summary>
    Task<string> DeployArrivedAsync(int releaseId, CancellationToken ct);

    /// <summary>Asks the job running to stop; false when none is. Once it is switching clients it finishes.</summary>
    bool CancelJob();

    /// <summary>Draws new packet ids and, while clients encrypt, a new key. Both wait for the next deploy.</summary>
    Task ShuffleAsync(CancellationToken ct);

    /// <summary>Forgets the ids and key waiting; false when none wait.</summary>
    Task<bool> DiscardPendingAsync(CancellationToken ct);

    /// <summary>Starts changing to the waiting ids, on staff's word that players can load a client with them.</summary>
    Task<ClientJobSnapshot> ActivateAsync(PlayerId player, CancellationToken ct);

    /// <summary>A client built elsewhere with the ids of <paramref name="revision"/> is published.</summary>
    Task<ClientBuildReport> ReportBuildAsync(string revision, CancellationToken ct);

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
