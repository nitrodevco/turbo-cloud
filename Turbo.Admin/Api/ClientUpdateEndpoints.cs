using System;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.ClientUpdates;
using Turbo.Admin.Commands;
using Turbo.Admin.Configuration;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Settings;

namespace Turbo.Admin.Api;

/// <summary>
/// The hotel's packet ids from the panel (<c>docs/packet-ids.md</c>): rotating them, asking the
/// client's host for a build, bringing a build into use by hand and discarding ids nobody built
/// for, for staff who may see and change the server's settings. And the two routes a client
/// build calls with the hotel's build token instead of a staff session: the manifest to build
/// with, and "the build is published". Every change is in the command log as <c>client ...</c>.
/// </summary>
internal sealed class ClientUpdateEndpoints(
    ClientUpdateService updates,
    IPacketProtocol protocol,
    IEncryptionKeys encryptionKeys,
    IOptionsMonitor<ClientUpdateConfig> config,
    IServerSettings settings,
    IGrainFactory grainFactory,
    AdminActionLog audit
)
{
    private const string NO_ACCESS = "You can't see the hotel's packet ids.";
    private const string NO_MANAGE = "You can't change the hotel's packet ids.";
    private const string NOTHING_PENDING = "No rotated packet ids are waiting for a client.";
    private const string COUNTING_DOWN =
        "The hotel is already counting down to the waiting packet ids. Discard them to call it off.";
    private const string NO_DEPLOY =
        "The hotel has no deploy address (Turbo:ClientUpdate:DeployUrl).";
    private const string DEPLOY_REFUSED = "The deploy address did not accept the request.";
    private const string DEPLOY_FAILED = "The deploy address could not be reached.";
    private const string BAD_TOKEN = "That is not the hotel's build token.";
    private const string OTHER_BUILD =
        "That build was made with other packet ids than the ones waiting. Build again.";
    private const string BEARER = "Bearer ";

    private const string ROTATE = "rotate";
    private const string DEPLOY = "deploy";
    private const string ACTIVATE = "activate";
    private const string DISCARD = "discard";
    private const string BUILD_FINISHED = "build finished";
    private const string BUILD_TOKEN = "build token";

    /// <summary>The setting a made token is saved as.</summary>
    private const string BUILD_TOKEN_PATH =
        $"{ClientUpdateConfig.SECTION_NAME}:{nameof(ClientUpdateConfig.BuildToken)}";

    /// <summary>How many random bytes a made token holds; it is shown as twice as many hex digits.</summary>
    private const int BUILD_TOKEN_BYTES = 32;

    /// <summary>Whom a build's report is logged as: no player.</summary>
    private static readonly PlayerId NOBODY = new(0);

    public void Map(RouteGroupBuilder secured, IEndpointRouteBuilder open)
    {
        var group = secured
            .MapGroup("/client-update")
            .RequirePermission(PermissionNodes.Admin.SETTINGS_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Settings.MANAGE, NO_MANAGE);

        group.MapGet("", StatusAsync);
        group.MapPost("/rotate", RotateAsync);
        group.MapPost("/deploy", DeployAsync);
        group.MapPost("/activate", ActivateAsync);
        group.MapDelete("/pending", DiscardAsync);
        group.MapPost("/build-token", MakeBuildTokenAsync);

        // Not behind a staff session: the build token is the whole of what these two ask for.
        var build = open.MapGroup("/client-build")
            .RequireRateLimiting(AdminResults.CLIENT_BUILD_POLICY);

        build.MapGet("/manifest", ManifestAsync);
        build.MapPost("/finished", FinishedAsync);
    }

    private async Task<IResult> StatusAsync(HttpContext http, CancellationToken ct) =>
        Results.Ok(await ResponseAsync(http, ct).ConfigureAwait(false));

    private async Task<IResult> RotateAsync(HttpContext http, CancellationToken ct)
    {
        var result = await updates.RotateAsync(ct).ConfigureAwait(false);

        return await AnswerAsync(http, ROTATE, result, ct).ConfigureAwait(false);
    }

    private async Task<IResult> DeployAsync(HttpContext http, CancellationToken ct)
    {
        var result = await updates.DeployAsync(ct).ConfigureAwait(false);

        await audit
            .WriteAsync(
                AdminActionLog.CLIENT,
                AdminIdentity.Of(http).PlayerId,
                DEPLOY,
                result == ClientDeployResult.Sent
                    ? CommandOutcome.Completed
                    : CommandOutcome.Failed,
                ct
            )
            .ConfigureAwait(false);

        return result switch
        {
            ClientDeployResult.Sent => Results.Ok(
                await ResponseAsync(http, ct).ConfigureAwait(false)
            ),
            ClientDeployResult.NotConfigured => AdminResults.Error(
                StatusCodes.Status409Conflict,
                NO_DEPLOY
            ),
            ClientDeployResult.Refused => AdminResults.Error(
                StatusCodes.Status502BadGateway,
                DEPLOY_REFUSED
            ),
            _ => AdminResults.Error(StatusCodes.Status502BadGateway, DEPLOY_FAILED),
        };
    }

    private async Task<IResult> ActivateAsync(HttpContext http, CancellationToken ct)
    {
        var result = await updates.BeginActivationAsync(null, ct).ConfigureAwait(false);

        return await AnswerAsync(http, ACTIVATE, result, ct).ConfigureAwait(false);
    }

    private async Task<IResult> DiscardAsync(HttpContext http, CancellationToken ct)
    {
        var result = await updates.DiscardAsync(ct).ConfigureAwait(false);

        return await AnswerAsync(http, DISCARD, result, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes a new build token, saves it as the hotel's, and answers with it once. The token
    /// before it stops opening the build routes as soon as the setting is saved.
    /// </summary>
    private async Task<IResult> MakeBuildTokenAsync(HttpContext http, CancellationToken ct)
    {
        var player = AdminIdentity.Of(http).PlayerId;
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(BUILD_TOKEN_BYTES));

        try
        {
            await settings
                .SaveAsync(BUILD_TOKEN_PATH, JsonSerializer.Serialize(token), player, ct)
                .ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            // The environment sets the token, so the panel cannot replace it.
            await audit
                .WriteAsync(AdminActionLog.CLIENT, player, BUILD_TOKEN, CommandOutcome.Failed, ct)
                .ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status409Conflict, ex.Message);
        }

        await audit
            .WriteAsync(AdminActionLog.CLIENT, player, BUILD_TOKEN, CommandOutcome.Completed, ct)
            .ConfigureAwait(false);

        return Results.Ok(new ClientBuildTokenResponse(token));
    }

    private async Task<IResult> ManifestAsync(HttpContext http, CancellationToken ct)
    {
        if (!HasBuildToken(http))
            return AdminResults.Error(StatusCodes.Status401Unauthorized, BAD_TOKEN);

        var manifest = await updates.ManifestToBuildAsync(ct).ConfigureAwait(false);

        return Results.Ok(
            new ClientBuildManifestResponse(
                manifest.Revision,
                await encryptionKeys.GetClientKeyAsync(ct).ConfigureAwait(false),
                manifest.Incoming,
                manifest.Outgoing
            )
        );
    }

    private async Task<IResult> FinishedAsync(
        HttpContext http,
        ClientBuildFinishedRequest request,
        CancellationToken ct
    )
    {
        if (!HasBuildToken(http))
            return AdminResults.Error(StatusCodes.Status401Unauthorized, BAD_TOKEN);

        var revision = request.Revision ?? string.Empty;
        var seconds = Math.Max(0, config.CurrentValue.ReloadNoticeSeconds);

        // A build of the ids the server already speaks: a redeploy, nothing to bring into use.
        if (string.Equals(revision, protocol.Revision, StringComparison.Ordinal))
            return Results.Ok(new ClientBuildFinishedResponse(false, seconds));

        var result = await updates.BeginActivationAsync(revision, ct).ConfigureAwait(false);

        await audit
            .WriteAsync(
                AdminActionLog.CLIENT,
                NOBODY,
                BUILD_FINISHED,
                OutcomeOf(result),
                AdminActionLog.CLIENT_BUILD_SOURCE,
                ct
            )
            .ConfigureAwait(false);

        return result switch
        {
            // A second report of the same build, while its countdown runs, is the same answer.
            ClientUpdateResult.Done or ClientUpdateResult.CountingDown => Results.Ok(
                new ClientBuildFinishedResponse(true, seconds)
            ),
            _ => AdminResults.Error(StatusCodes.Status409Conflict, OTHER_BUILD),
        };
    }

    private bool HasBuildToken(HttpContext http)
    {
        var header = http.Request.Headers[HeaderNames.Authorization].ToString();

        return header.StartsWith(BEARER, StringComparison.OrdinalIgnoreCase)
            && updates.IsBuildToken(header[BEARER.Length..].Trim());
    }

    private async Task<IResult> AnswerAsync(
        HttpContext http,
        string action,
        ClientUpdateResult result,
        CancellationToken ct
    )
    {
        await audit
            .WriteAsync(
                AdminActionLog.CLIENT,
                AdminIdentity.Of(http).PlayerId,
                action,
                OutcomeOf(result),
                ct
            )
            .ConfigureAwait(false);

        return result switch
        {
            ClientUpdateResult.Done => Results.Ok(
                await ResponseAsync(http, ct).ConfigureAwait(false)
            ),
            ClientUpdateResult.CountingDown => AdminResults.Error(
                StatusCodes.Status409Conflict,
                COUNTING_DOWN
            ),
            _ => AdminResults.Error(StatusCodes.Status409Conflict, NOTHING_PENDING),
        };
    }

    private static CommandOutcome OutcomeOf(ClientUpdateResult result) =>
        result == ClientUpdateResult.Done ? CommandOutcome.Completed : CommandOutcome.Failed;

    private async Task<ClientUpdateResponse> ResponseAsync(HttpContext http, CancellationToken ct)
    {
        var status = await updates.StatusAsync(ct).ConfigureAwait(false);

        return new ClientUpdateResponse(
            status.Revision,
            status.PendingRevision,
            status.ActivatesAtUtc,
            status.DeployConfigured,
            status.BuildTokenConfigured,
            await grainFactory
                .HoldsAsync(http, PermissionNodes.Settings.MANAGE, ct)
                .ConfigureAwait(false)
        );
    }
}
