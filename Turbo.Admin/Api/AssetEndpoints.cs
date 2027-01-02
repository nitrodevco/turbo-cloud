using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The hotel's asset bundles (<c>docs/asset-bundles.md</c>): their counts, list and files, the
/// checks against the hotel, and the sync from Habbo - for staff with <c>admin.gamedata.view</c>.
/// Uploading, deleting and syncing need <c>gamedata.manage</c> as well. Publish targets
/// (<c>/assets/targets</c>) are mapped on their own.
/// </summary>
internal sealed class AssetEndpoints(
    IGrainFactory grainFactory,
    IAssetBundleService bundles,
    IAssetSyncService sync,
    IAssetJobs jobs,
    ILogger<AssetEndpoints> logger
)
{
    private const string NO_ACCESS = "You can't see the asset bundles.";
    private const string NO_MANAGE = "You can't change the asset bundles.";
    private const string NO_BUNDLE = "There is no such bundle.";
    private const string NO_EFFECT = "The hotel has no such effect.";
    private const string BAD_KIND = "The kind is furniture, effect, pet, figure or template.";
    private const string BAD_STATUS = "The status is all, ok, failed or unused.";
    private const string NITRO_CONTENT_TYPE = "application/octet-stream";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/assets")
            .RequirePermission(PermissionNodes.Admin.GAMEDATA_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Gamedata.MANAGE, NO_MANAGE);

        group.MapGet("/", OverviewAsync);
        group.MapGet(
            "/bundles",
            (string? kind, string? q, string? status, int? page, CancellationToken ct) =>
                ListAsync(kind, q, status, page, ct)
        );
        group.MapGet("/bundles/{kind}/{name}", DetailAsync);
        group.MapGet("/bundles/{kind}/{name}/file", FileAsync);
        group.MapGet("/effect-icons", async (CancellationToken ct) =>
            Results.Ok(
                EffectIconsResponse.From(
                    await bundles.GetEffectIconsAsync(ct).ConfigureAwait(false)
                )
            )
        );
        group.MapPost("/bundles", UploadAsync);
        group.MapPost("/upload", UploadFileAsync);
        group.MapGet("/pending", (bool? relist, CancellationToken ct) => PendingAsync(relist, ct));
        group.MapDelete("/bundles/{kind}/{name}", DeleteAsync);
        group.MapPut("/effects/{id:int}/duration", SetEffectDurationAsync);
        group.MapPost("/sync", Sync);
        group.MapGet("/job", () =>
            jobs.Current is { } job ? Results.Ok(AssetJobResponse.From(job)) : Results.NoContent()
        );
        group.MapPost("/job/cancel", CancelAsync);
        group.MapGet("/checks", ChecksAsync);
    }

    private async Task<IResult> OverviewAsync(HttpContext http, CancellationToken ct) =>
        Results.Ok(
            AssetOverviewResponse.From(
                await bundles.GetOverviewAsync(ct).ConfigureAwait(false),
                await grainFactory
                    .HoldsAsync(http, PermissionNodes.Gamedata.MANAGE, ct)
                    .ConfigureAwait(false),
                jobs.Current
            )
        );

    private async Task<IResult> ListAsync(
        string? kind,
        string? q,
        string? status,
        int? page,
        CancellationToken ct
    )
    {
        AssetBundleKind? only = null;

        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!AssetContractNames.TryParseKind(kind, out var parsed))
                return AdminResults.Error(StatusCodes.Status400BadRequest, BAD_KIND);

            only = parsed;
        }

        if (!AssetContractNames.TryParseStatus(status, out var filter))
            return AdminResults.Error(StatusCodes.Status400BadRequest, BAD_STATUS);

        return Results.Ok(
            AssetBundlesResponse.From(
                await bundles.ListAsync(only, q, filter, page ?? 0, ct).ConfigureAwait(false)
            )
        );
    }

    private async Task<IResult> DetailAsync(string kind, string name, CancellationToken ct)
    {
        if (!AssetContractNames.TryParseKind(kind, out var parsed))
            return AdminResults.Error(StatusCodes.Status400BadRequest, BAD_KIND);

        return await bundles.GetAsync(parsed, name, ct).ConfigureAwait(false) is { } detail
            ? Results.Ok(AssetBundleDetailResponse.From(detail))
            : AdminResults.Error(StatusCodes.Status404NotFound, NO_BUNDLE);
    }

    private async Task<IResult> FileAsync(string kind, string name, CancellationToken ct)
    {
        if (!AssetContractNames.TryParseKind(kind, out var parsed))
            return AdminResults.Error(StatusCodes.Status400BadRequest, BAD_KIND);

        return await bundles.GetFilePathAsync(parsed, name, ct).ConfigureAwait(false) is { } path
            ? TypedResults.PhysicalFile(path, NITRO_CONTENT_TYPE, Path.GetFileName(path))
            : AdminResults.Error(StatusCodes.Status404NotFound, NO_BUNDLE);
    }

    private Task<IResult> UploadAsync(HttpContext http, CancellationToken ct) =>
        WithFileAsync(http, ct, file =>
        {
            if (!AssetContractNames.TryParseKind(file.Form["kind"], out var kind))
                return Task.FromResult(
                    AdminResults.Error(StatusCodes.Status400BadRequest, BAD_KIND)
                );

            return RefusedAsync(http, file.FileName, async () =>
                Results.Ok(
                    AssetBundleResponse.From(
                        await bundles
                            .UploadAsync(
                                kind,
                                file.Form["name"].FirstOrDefault(),
                                file.FileName,
                                file.Data,
                                AdminIdentity.Of(http).PlayerId,
                                ct
                            )
                            .ConfigureAwait(false)
                    )
                )
            );
        });

    /// <summary>
    /// Any file, found by its content: a library kept as the kind of bundle it is, a gamedata file
    /// named. One whose content says what it is no way is 422, so the panel can tell it apart from
    /// a file it could not take. Over one of Habbo's it takes the form's <c>replaceHabbo</c>.
    /// </summary>
    private Task<IResult> UploadFileAsync(HttpContext http, CancellationToken ct) =>
        WithFileAsync(http, ct, file =>
            RefusedAsync(http, file.FileName, async () =>
                Results.Ok(
                    AssetUploadResponse.From(
                        await bundles
                            .UploadFileAsync(
                                file.Form["name"].FirstOrDefault(),
                                file.FileName,
                                file.Data,
                                file.Form["replaceHabbo"] == "true",
                                AdminIdentity.Of(http).PlayerId,
                                ct
                            )
                            .ConfigureAwait(false)
                    )
                )
            )
        );

    private async Task<IResult> PendingAsync(bool? relist, CancellationToken ct)
    {
        try
        {
            return Results.Ok(
                AssetSyncPreviewResponse.From(
                    await sync.PreviewAsync(relist == true, ct).ConfigureAwait(false)
                )
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Habbo's lists of libraries could not be read for the panel");

            return AdminResults.Error(
                StatusCodes.Status502BadGateway,
                $"Habbo could not be read: {ex.Message}"
            );
        }
    }

    /// <summary>An upload's refusal, with why: 422 when its kind can't be told, 400 otherwise.</summary>
    private async Task<IResult> RefusedAsync(
        HttpContext http,
        string fileName,
        Func<Task<IResult>> upload
    )
    {
        try
        {
            return await upload().ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            logger.LogWarning(
                "Player {PlayerId} uploaded {FileName}, refused: {Reason}",
                AdminIdentity.Of(http).PlayerId,
                fileName,
                ex.Message
            );

            return AdminResults.Error(
                ex is AssetKindUnknownException
                    ? StatusCodes.Status422UnprocessableEntity
                    : StatusCodes.Status400BadRequest,
                ex.Message
            );
        }
    }

    /// <summary>The form's <c>file</c>, read whole within the upload limit, handed on with the form.</summary>
    private async Task<IResult> WithFileAsync(
        HttpContext http,
        CancellationToken ct,
        Func<AdminFileForm, Task<IResult>> take
    )
    {
        var (form, refusal) = await AdminFileForm
            .ReadAsync(http, bundles.UploadMaxBytes, logger, ct)
            .ConfigureAwait(false);

        return form is null ? refusal! : await take(form).ConfigureAwait(false);
    }

    private async Task<IResult> DeleteAsync(
        string kind,
        string name,
        HttpContext http,
        CancellationToken ct
    )
    {
        if (!AssetContractNames.TryParseKind(kind, out var parsed))
            return AdminResults.Error(StatusCodes.Status400BadRequest, BAD_KIND);

        return await bundles
            .DeleteAsync(parsed, name, AdminIdentity.Of(http).PlayerId, ct)
            .ConfigureAwait(false)
            ? Results.NoContent()
            : AdminResults.Error(StatusCodes.Status404NotFound, NO_BUNDLE);
    }

    private async Task<IResult> SetEffectDurationAsync(
        int id,
        EffectDurationRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        try
        {
            return await bundles
                .SetEffectDurationAsync(id, request.Seconds, AdminIdentity.Of(http).PlayerId, ct)
                .ConfigureAwait(false)
                ? Results.NoContent()
                : AdminResults.Error(StatusCodes.Status404NotFound, NO_EFFECT);
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }
    }

    private IResult Sync(HttpContext http) =>
        AdminResults.StartJob(() => sync.Start(AdminIdentity.Of(http).PlayerId));

    private Task<IResult> CancelAsync(HttpContext http, CancellationToken ct) =>
        Task.FromResult(
            jobs.Cancel()
                ? Results.NoContent()
                : AdminResults.Error(StatusCodes.Status409Conflict, "No asset job is running.")
        );

    private async Task<IResult> ChecksAsync(CancellationToken ct) =>
        Results.Ok(
            new AssetChecksResponse([
                .. (await bundles.GetChecksAsync(ct).ConfigureAwait(false)).Select(
                    AssetCheckResponse.From
                ),
            ])
        );
}
