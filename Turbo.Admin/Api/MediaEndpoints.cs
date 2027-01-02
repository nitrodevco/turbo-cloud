using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Admin.Media;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The media library (<see cref="MediaLibrary"/>): searched, drawn and its images' uses listed for
/// staff with <c>admin.gamedata.view</c>; renamed, tagged and deleted from by those who also hold
/// <c>gamedata.manage</c>, each change in the command log. An image is brought in on the Import
/// page (<see cref="ImportEndpoints"/>). An image is named by its
/// id in the query (<c>?id=library:web_promo/summer.png</c>), as ids hold slashes.
/// </summary>
internal sealed class MediaEndpoints(
    IGrainFactory grainFactory,
    MediaLibrary media,
    AdminActionLog audit
)
{
    private const string NO_ACCESS = "You can't see the media library.";
    private const string NO_MANAGE = "You can't change the media library.";
    private const string NO_IMAGE = "There is no such image.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/media")
            .RequirePermission(PermissionNodes.Admin.GAMEDATA_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Gamedata.MANAGE, NO_MANAGE);

        group.MapGet("/", SearchAsync);
        group.MapGet("/item", ItemAsync);
        group.MapGet("/file", FileAsync);
        group.MapPatch("/item", EditAsync);
        group.MapDelete("/item", DeleteAsync);
    }

    private async Task<MediaSearchResponse> SearchAsync(
        string? q,
        string? kind,
        string? source,
        string? shape,
        string? used,
        int? minWidth,
        int? maxWidth,
        int? minHeight,
        int? maxHeight,
        string? sort,
        bool? desc,
        int? page,
        int? size,
        bool? catalog,
        HttpContext http,
        CancellationToken ct
    ) =>
        (
            await media
                .SearchAsync(
                    new MediaQuery(
                        q,
                        kind,
                        source,
                        shape,
                        used,
                        minWidth,
                        maxWidth,
                        minHeight,
                        maxHeight,
                        sort,
                        desc ?? false,
                        page ?? 0,
                        size ?? 60,
                        catalog ?? true
                    ),
                    ct
                )
                .ConfigureAwait(false)
        ) with
        {
            CanManage = await grainFactory
                .HoldsAsync(http, PermissionNodes.Gamedata.MANAGE, ct)
                .ConfigureAwait(false),
        };

    private async Task<IResult> ItemAsync(string? id, CancellationToken ct) =>
        await media.GetAsync(id ?? "", ct).ConfigureAwait(false) is { } image
            ? Results.Ok(image)
            : AdminResults.Error(StatusCodes.Status404NotFound, NO_IMAGE);

    private async Task<IResult> FileAsync(string? id, CancellationToken ct) =>
        await media.ReadAsync(id ?? "", ct).ConfigureAwait(false) is { } file
            ? Results.File(file.Data, file.ContentType)
            : AdminResults.Error(StatusCodes.Status404NotFound, NO_IMAGE);

    private async Task<IResult> EditAsync(
        string? id,
        MediaEditRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var player = AdminIdentity.Of(http).PlayerId;
        var outcome = await media.EditAsync(id ?? "", request, player, ct).ConfigureAwait(false);

        await LogAsync($"edit {id} {request.Name}".Trim(), outcome, http, ct).ConfigureAwait(false);

        return Answer(outcome);
    }

    private async Task<IResult> DeleteAsync(string? id, HttpContext http, CancellationToken ct)
    {
        var outcome = await media
            .DeleteAsync(id ?? "", AdminIdentity.Of(http).PlayerId, ct)
            .ConfigureAwait(false);

        await LogAsync($"delete {id}", outcome, http, ct).ConfigureAwait(false);

        return outcome is { Found: true, Error: null } ? Results.NoContent() : Answer(outcome);
    }

    private Task LogAsync(
        string arguments,
        MediaEditOutcome outcome,
        HttpContext http,
        CancellationToken ct
    ) =>
        outcome.Found
            ? audit.WriteAsync(
                AdminActionLog.MEDIA,
                AdminIdentity.Of(http).PlayerId,
                arguments,
                outcome.Error is null ? CommandOutcome.Completed : CommandOutcome.Refused,
                ct
            )
            : Task.CompletedTask;

    private static IResult Answer(MediaEditOutcome outcome) =>
        outcome switch
        {
            { Found: false } => AdminResults.Error(StatusCodes.Status404NotFound, NO_IMAGE),
            { UsedOn: { } uses, Error: { } error } => Results.Json(
                new MediaInUseResponse(error, uses),
                statusCode: StatusCodes.Status409Conflict
            ),
            { Error: { } why } => AdminResults.Error(StatusCodes.Status400BadRequest, why),
            _ => Results.Ok(outcome.Image),
        };
}
