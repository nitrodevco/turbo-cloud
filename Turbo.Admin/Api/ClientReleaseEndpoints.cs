using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The hotel's client from the panel (<c>docs/client-releases.md</c>): building it from its
/// repository, the releases that were published and where to, and shuffling the packet ids and key,
/// for staff who may see and change the server's settings; and the repository itself, which takes a
/// permission of its own to choose. And what a client build calls with the hotel's build token instead of a
/// staff session: the manifest to build with, "the build is published", and sending a release.
/// Every change is in the command log as <c>client ...</c>.
/// </summary>
internal sealed class ClientReleaseEndpoints(
    IClientReleaseService client,
    IPacketProtocol protocol,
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
    private const string NO_RELEASE = "There is no such release.";
    private const string NO_TARGET = "There is no such target.";
    private const string NOTHING_PENDING = "No shuffled packet ids are waiting for a client.";
    private const string UNKNOWN_PROTOCOL = "The protocol is folder, ftp, ftps or sftp.";
    private const string BAD_TOKEN = "That is not the hotel's build token.";
    private const string OTHER_BUILD =
        "That build was made with other packet ids than the ones waiting. Build again.";
    private const string BEARER = "Bearer ";

    /// <summary>Whom what a build does is logged as: no player.</summary>
    private static readonly PlayerId NOBODY = new(0);

    public void Map(RouteGroupBuilder secured, IEndpointRouteBuilder open)
    {
        var group = secured
            .MapGroup("/client")
            .RequirePermission(PermissionNodes.Admin.SETTINGS_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Settings.MANAGE, NO_MANAGE);

        group.MapGet("", OverviewAsync);
        group.MapDelete("/releases/{id:int}", DeleteReleaseAsync);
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
        group.MapPost("/shuffle", ShuffleAsync);
        group.MapPost("/activate", ActivateAsync);
        group.MapDelete("/pending", DiscardAsync);
        group.MapPost("/build-token", MakeBuildTokenAsync);
        group.MapPost("/targets", CreateTargetAsync);
        group.MapPut("/targets/{id:int}", UpdateTargetAsync);
        group.MapDelete("/targets/{id:int}", DeleteTargetAsync);
        group.MapPost("/targets/{id:int}/test", TestTargetAsync);
        group.MapPost("/targets/{id:int}/forget-host-key", ForgetHostKeyAsync);

        // Not behind a staff session: the build token is the whole of what these ask for.
        var build = open.MapGroup("/client-build")
            .RequireRateLimiting(AdminResults.CLIENT_BUILD_POLICY);

        build.MapGet("/manifest", ManifestAsync);
        build.MapPost("/finished", FinishedAsync);
        build.MapPost("/release", SendAsync);
    }

    private async Task<IResult> OverviewAsync(HttpContext http, CancellationToken ct) =>
        Results.Ok(await ResponseAsync(http, ct).ConfigureAwait(false));

    private Task<IResult> DeleteReleaseAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            $"delete release {id}",
            async () =>
                await client.DeleteReleaseAsync(id, ct).ConfigureAwait(false) ? null : NO_RELEASE,
            ct
        );

    private Task<IResult> DeployAsync(
        ClientDeployRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            $"deploy{(request.ReleaseId is { } id ? $" release {id}" : "")}{(request.Shuffle ? " and shuffle" : "")}",
            async () =>
                await client
                    .DeployAsync(
                        request.ReleaseId,
                        request.Shuffle,
                        AdminIdentity.Of(http).PlayerId,
                        ct
                    )
                    .ConfigureAwait(false)
                    is null
                    ? NO_RELEASE
                    : null,
            ct
        );

    private Task<IResult> BuildAsync(
        ClientBuildRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            $"build and deploy{(request.Commit is null ? "" : $" commit {request.Commit}")}{(request.Shuffle ? " and shuffle" : "")}",
            async () =>
            {
                await client
                    .BuildAsync(
                        request.Commit,
                        request.Shuffle,
                        AdminIdentity.Of(http).PlayerId,
                        ct
                    )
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

    private Task<IResult> ShuffleAsync(HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            "shuffle",
            async () =>
            {
                await client.ShuffleAsync(ct).ConfigureAwait(false);

                return null;
            },
            ct
        );

    private Task<IResult> ActivateAsync(HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            "activate",
            async () =>
            {
                await client
                    .ActivateAsync(AdminIdentity.Of(http).PlayerId, ct)
                    .ConfigureAwait(false);

                return null;
            },
            ct
        );

    private Task<IResult> DiscardAsync(HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            "discard",
            async () =>
                await client.DiscardPendingAsync(ct).ConfigureAwait(false)
                    ? null
                    : throw new InvalidOperationException(NOTHING_PENDING),
            ct
        );

    /// <summary>
    /// Makes a new build token, saves it as the hotel's, and answers with it once. The token
    /// before it opens nothing any more as soon as the setting is saved.
    /// </summary>
    private async Task<IResult> MakeBuildTokenAsync(HttpContext http, CancellationToken ct)
    {
        const string ACTION = "build token";
        var player = AdminIdentity.Of(http).PlayerId;

        try
        {
            var token = await client.MakeBuildTokenAsync(player, ct).ConfigureAwait(false);

            await LogAsync(player, ACTION, CommandOutcome.Completed, ct).ConfigureAwait(false);

            return Results.Ok(new ClientBuildTokenResponse(token));
        }
        catch (InvalidOperationException ex)
        {
            await LogAsync(player, ACTION, CommandOutcome.Failed, ct).ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status409Conflict, ex.Message);
        }
    }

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

    private async Task<IResult> ManifestAsync(HttpContext http, CancellationToken ct)
    {
        if (!HasBuildToken(http))
            return AdminResults.Error(StatusCodes.Status401Unauthorized, BAD_TOKEN);

        var manifest = await protocol.ReadForClientAsync(waiting: true, ct).ConfigureAwait(false);

        return Results.Ok(
            new ClientBuildManifestResponse(
                manifest.Ids.Revision,
                manifest.Encryption,
                manifest.Ids.Incoming,
                manifest.Ids.Outgoing
            )
        );
    }

    private async Task<IResult> FinishedAsync(
        HttpContext http,
        ClientBuildFinishedRequest request,
        CancellationToken ct
    )
    {
        const string ACTION = "build finished";

        if (!HasBuildToken(http))
            return AdminResults.Error(StatusCodes.Status401Unauthorized, BAD_TOKEN);

        try
        {
            var report = await client
                .ReportBuildAsync(request.Revision ?? string.Empty, ct)
                .ConfigureAwait(false);

            if (report == ClientBuildReport.NothingToDo)
                return Results.Ok(
                    new ClientBuildFinishedResponse(false, client.ReloadNoticeSeconds)
                );

            var begun = report == ClientBuildReport.Changing;

            await LogBuildAsync(
                    ACTION,
                    begun ? CommandOutcome.Completed : CommandOutcome.Failed,
                    ct
                )
                .ConfigureAwait(false);

            return begun
                ? Results.Ok(new ClientBuildFinishedResponse(true, client.ReloadNoticeSeconds))
                : AdminResults.Error(StatusCodes.Status409Conflict, OTHER_BUILD);
        }
        catch (InvalidOperationException ex)
        {
            await LogBuildAsync(ACTION, CommandOutcome.Failed, ct).ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status409Conflict, ex.Message);
        }
    }

    private async Task<IResult> SendAsync(HttpContext http, CancellationToken ct)
    {
        const string ACTION = "release sent";

        if (!HasBuildToken(http))
            return AdminResults.Error(StatusCodes.Status401Unauthorized, BAD_TOKEN);

        try
        {
            var release = await TakeAsync(http, ct).ConfigureAwait(false);
            var message = release.Problem
                ?? await client.DeployArrivedAsync(release.Id, ct).ConfigureAwait(false);

            await LogBuildAsync(ACTION, CommandOutcome.Completed, ct).ConfigureAwait(false);

            return Results.Ok(new ClientReleaseArrivedResponse(message));
        }
        catch (ArgumentException ex)
        {
            await LogBuildAsync(ACTION, CommandOutcome.Failed, ct).ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }
    }

    /// <summary>The request's body as a release, which may be larger than the server takes otherwise.</summary>
    private async Task<ClientReleaseSnapshot> TakeAsync(HttpContext http, CancellationToken ct)
    {
        // One byte more, so that the service says in words what the server would only refuse.
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = client.UploadMaxBytes + 1;

        try
        {
            return await client.AddReleaseAsync(http.Request.Body, ct).ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new ArgumentException(
                $"The client is larger than {client.UploadMaxBytes / (1024 * 1024)} MB.",
                ex
            );
        }
    }

    private bool HasBuildToken(HttpContext http)
    {
        var header = http.Request.Headers[HeaderNames.Authorization].ToString();

        return header.StartsWith(BEARER, StringComparison.OrdinalIgnoreCase)
            && client.IsBuildToken(header[BEARER.Length..].Trim());
    }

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

    private Task LogBuildAsync(string action, CommandOutcome outcome, CancellationToken ct) =>
        audit.WriteAsync(
            AdminActionLog.CLIENT,
            NOBODY,
            action,
            outcome,
            AdminActionLog.CLIENT_BUILD_SOURCE,
            ct
        );

    private async Task<ClientOverviewResponse> ResponseAsync(HttpContext http, CancellationToken ct)
    {
        var status = await client.GetStatusAsync(ct).ConfigureAwait(false);
        var releases = await client.ListReleasesAsync(ct).ConfigureAwait(false);
        var targets = await client.ListTargetsAsync(ct).ConfigureAwait(false);
        var repository = await client.GetRepositoryAsync(ct).ConfigureAwait(false);
        var names = await NamesAsync(releases, ct).ConfigureAwait(false);

        return new ClientOverviewResponse(
            status.Revision,
            status.PendingRevision,
            status.ActivatesAtUtc,
            status.Encrypts,
            status.ShuffleOnRelease,
            status.DeployOnArrival,
            status.DeployOnPush,
            status.HookConfigured,
            status.BuildTokenConfigured,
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
