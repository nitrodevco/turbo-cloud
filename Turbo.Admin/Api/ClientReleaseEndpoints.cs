using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The hotel's client from the panel (<c>docs/client-releases.md</c>): building it from its
/// repository, the releases that were published and where to, for staff who may see and change the
/// server's settings; and the repository itself, which takes a permission of its own to choose.
/// Every change is in the command log as <c>client ...</c>.
/// </summary>
internal sealed class ClientReleaseEndpoints(
    IClientReleaseService client,
    IGrainFactory grainFactory,
    AdminActionLog audit,
    ILogger<ClientReleaseEndpoints> logger
)
{
    private const string NO_ACCESS = "You can't see the hotel's client.";
    private const string NO_MANAGE = "You can't change the hotel's client.";
    private const string NO_REPOSITORY_CHANGE =
        "You can't choose the repository the client is built from.";
    private const string NO_REPOSITORY = "No repository is set.";
    private const string NO_TARGET = "There is no such target.";
    private const string UNKNOWN_PROTOCOL = "The protocol is folder, ftp, ftps or sftp.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/client")
            .RequirePermission(PermissionNodes.Admin.SETTINGS_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Settings.MANAGE, NO_MANAGE);

        group.MapGet("", OverviewAsync);
        group.MapPost("/deploy", DeployAsync);
        group.MapPost("/build", BuildAsync);
        group
            .MapGet("/repository/commits", CommitsAsync)
            .RequirePermission(PermissionNodes.Settings.MANAGE, NO_MANAGE);
        group
            .MapPut("/repository", SaveRepositoryAsync)
            .RequirePermission(PermissionNodes.Admin.CLIENT_REPOSITORY, NO_REPOSITORY_CHANGE);
        group
            .MapDelete("/repository", ForgetRepositoryAsync)
            .RequirePermission(PermissionNodes.Admin.CLIENT_REPOSITORY, NO_REPOSITORY_CHANGE);
        group
            .MapPost("/repository/branches", BranchesAsync)
            .RequirePermission(PermissionNodes.Admin.CLIENT_REPOSITORY, NO_REPOSITORY_CHANGE);
        group.MapPost("/job/cancel", CancelAsync);
        group.MapPost("/targets", CreateTargetAsync);
        group.MapPut("/targets/{id:int}", UpdateTargetAsync);
        group.MapDelete("/targets/{id:int}", DeleteTargetAsync);
        group.MapPost("/targets/{id:int}/test", TestTargetAsync);
        group.MapPost("/targets/{id:int}/forget-host-key", ForgetHostKeyAsync);
    }

    private async Task<IResult> OverviewAsync(HttpContext http, CancellationToken ct) =>
        Results.Ok(await ResponseAsync(http, ct).ConfigureAwait(false));

    private Task<IResult> DeployAsync(HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            "deploy",
            async () =>
            {
                await client
                    .PublishAgainAsync(AdminIdentity.Of(http).PlayerId, ct)
                    .ConfigureAwait(false);

                return null;
            },
            ct
        );

    private Task<IResult> BuildAsync(
        ClientBuildRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            $"build and deploy{(request.Commit is null ? "" : $" commit {request.Commit}")}",
            async () =>
            {
                await client
                    .BuildAsync(request.Commit, AdminIdentity.Of(http).PlayerId, ct)
                    .ConfigureAwait(false);

                return null;
            },
            ct
        );

    private Task<IResult> SaveRepositoryAsync(
        ClientRepositoryInput input,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            "set repository",
            async () =>
            {
                await client.SaveRepositoryAsync(input.ToEdit(), ct).ConfigureAwait(false);

                return null;
            },
            ct
        );

    private Task<IResult> ForgetRepositoryAsync(HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            "forget repository",
            async () =>
                await client.ForgetRepositoryAsync(ct).ConfigureAwait(false) ? null : NO_REPOSITORY,
            ct
        );

    /// <summary>The branches to choose from.</summary>
    private Task<IResult> BranchesAsync(ClientRepositoryInput input, CancellationToken ct) =>
        AnswerAsync(async () =>
        {
            var found = await client.ListBranchesAsync(input.ToEdit(), ct).ConfigureAwait(false);

            return new ClientBranchesResponse([.. found.Branches], found.Default);
        });

    /// <summary>The newest commits of the branch, to build one of them.</summary>
    private Task<IResult> CommitsAsync(CancellationToken ct) =>
        AnswerAsync(async () =>
        {
            var commits = await client.ListCommitsAsync(ct).ConfigureAwait(false);

            return commits.Select(ClientCommitResponse.From).ToArray();
        });

    /// <summary>What the repository was asked; not in the command log, for it changes nothing.</summary>
    private static async Task<IResult> AnswerAsync<T>(Func<Task<T>> ask)
    {
        try
        {
            return Results.Ok(await ask().ConfigureAwait(false));
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return AdminResults.Error(StatusCodes.Status409Conflict, ex.Message);
        }
    }

    private Task<IResult> CancelAsync(HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            "cancel",
            () =>
            {
                client.CancelJob();

                return Task.FromResult<string?>(null);
            },
            ct
        );

    private Task<IResult> CreateTargetAsync(
        PublishTargetInput input,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            "add target",
            async () =>
            {
                await client
                    .CreateTargetAsync(
                        input.ToEdit() ?? throw new ArgumentException(UNKNOWN_PROTOCOL),
                        ct
                    )
                    .ConfigureAwait(false);

                return null;
            },
            ct
        );

    private Task<IResult> UpdateTargetAsync(
        int id,
        PublishTargetInput input,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            $"change target {id}",
            async () =>
                await client
                    .UpdateTargetAsync(
                        id,
                        input.ToEdit() ?? throw new ArgumentException(UNKNOWN_PROTOCOL),
                        ct
                    )
                    .ConfigureAwait(false)
                    is null
                    ? NO_TARGET
                    : null,
            ct
        );

    private Task<IResult> DeleteTargetAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            $"delete target {id}",
            async () =>
                await client.DeleteTargetAsync(id, ct).ConfigureAwait(false) ? null : NO_TARGET,
            ct
        );

    private async Task<IResult> TestTargetAsync(int id, HttpContext http, CancellationToken ct) =>
        await client.TestTargetAsync(id, ct).ConfigureAwait(false) is { } result
            ? Results.Ok(new PublishTestResponse(result.Ok, result.Message))
            : AdminResults.Error(StatusCodes.Status404NotFound, NO_TARGET);

    private Task<IResult> ForgetHostKeyAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            $"forget host key of target {id}",
            async () =>
                await client.ForgetHostKeyAsync(id, ct).ConfigureAwait(false) ? null : NO_TARGET,
            ct
        );

    /// <summary>
    /// A change staff make, logged with how it ended, and answered with the client as it is then.
    /// <paramref name="change"/> gives what there is none of, for a 404.
    /// </summary>
    private async Task<IResult> ChangeAsync(
        HttpContext http,
        string action,
        Func<Task<string?>> change,
        CancellationToken ct
    )
    {
        var player = AdminIdentity.Of(http).PlayerId;
        IResult? refused;

        try
        {
            refused = await change().ConfigureAwait(false) is { } missing
                ? AdminResults.Error(StatusCodes.Status404NotFound, missing)
                : null;
        }
        catch (ArgumentException ex)
        {
            refused = AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
            logger.LogDebug(ex, "Client change refused: {Action}", action);
        }
        catch (InvalidOperationException ex)
        {
            refused = AdminResults.Error(StatusCodes.Status409Conflict, ex.Message);
            logger.LogDebug(ex, "Client change refused: {Action}", action);
        }

        await LogAsync(
                player,
                action,
                refused is null ? CommandOutcome.Completed : CommandOutcome.Failed,
                ct
            )
            .ConfigureAwait(false);

        return refused ?? Results.Ok(await ResponseAsync(http, ct).ConfigureAwait(false));
    }

    private Task LogAsync(
        PlayerId player,
        string action,
        CommandOutcome outcome,
        CancellationToken ct
    ) => audit.WriteAsync(AdminActionLog.CLIENT, player, action, outcome, ct);

    private async Task<ClientOverviewResponse> ResponseAsync(HttpContext http, CancellationToken ct)
    {
        var status = client.GetStatus();
        var releases = await client.ListReleasesAsync(ct).ConfigureAwait(false);
        var targets = await client.ListTargetsAsync(ct).ConfigureAwait(false);
        var repository = await client.GetRepositoryAsync(ct).ConfigureAwait(false);
        var names = await NamesAsync(releases, ct).ConfigureAwait(false);

        return new ClientOverviewResponse(
            status.Revision,
            status.Encrypts,
            status.ShuffleOnRelease,
            status.DeployOnPush,
            status.Job is { } job ? ClientJobResponse.From(job) : null,
            [.. releases.Select(x => ClientReleaseResponse.From(x, names))],
            [.. targets.Select(ClientTargetResponse.From)],
            repository is not null ? ClientRepositoryResponse.From(repository) : null,
            status.BuildProblem,
            await grainFactory
                .HoldsAsync(http, PermissionNodes.Settings.MANAGE, ct)
                .ConfigureAwait(false),
            await grainFactory
                .HoldsAsync(http, PermissionNodes.Admin.CLIENT_REPOSITORY, ct)
                .ConfigureAwait(false)
        );
    }

    /// <summary>The names of the staff who had releases built, by id.</summary>
    private async Task<IReadOnlyDictionary<int, string>?> NamesAsync(
        IReadOnlyList<ClientReleaseSnapshot> releases,
        CancellationToken ct
    )
    {
        var ids = releases
            .Where(x => x.PlayerId > 0)
            .Select(x => new PlayerId(x.PlayerId))
            .Distinct()
            .ToList();

        if (ids.Count == 0)
            return null;

        var names = await grainFactory
            .GetPlayerDirectoryGrain()
            .GetPlayerNamesAsync(ids, ct)
            .ConfigureAwait(false);

        return names?.ToDictionary(x => x.Key.Value, x => x.Value);
    }
}
