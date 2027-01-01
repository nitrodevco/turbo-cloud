using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Updates;
using Turbo.Primitives.Updates.Enums;
using Turbo.Primitives.Updates.Snapshots;

namespace Turbo.Admin.Api;

/// <summary>
/// Updating the hotel from the panel, for staff with <c>admin.server.update</c>: what is live and what is newer,
/// the update under way and the log of one, asking for an update, and whether it updates by itself. The updater beside
/// the server does the work (<see cref="IHotelUpdates"/>); a request never says where a version comes from. What staff
/// ask for or change is in the command log (<see cref="AdminActionLog.UPDATE"/>).
/// </summary>
internal sealed class UpdateEndpoints(IHotelUpdates updates, AdminActionLog audit)
{
    private const string NO_ACCESS = "You can't update the hotel.";
    private const string NO_UPDATER =
        "No updater on this server listens to the panel. On a server the installer set up, run the installer once more.";
    private const string BUSY = "The updater is busy. Ask again when it is done.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/updates")
            .RequirePermission(PermissionNodes.Admin.SERVER_UPDATE, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Admin.SERVER_UPDATE, NO_ACCESS);

        group.MapGet("", StatusAsync);
        group.MapPost("", UpdateAsync);
        group.MapPost("/check", CheckAsync);
        group.MapPut("/automatic", SetAutomaticAsync);
        group.MapGet("/logs/{name}", LogAsync);
    }

    private async Task<IResult> StatusAsync(CancellationToken ct) =>
        Results.Ok(UpdatesResponse.From(await updates.StatusAsync(ct).ConfigureAwait(false)));

    private async Task<IResult> UpdateAsync(
        HttpContext http,
        UpdateRequest request,
        CancellationToken ct
    )
    {
        var identity = AdminIdentity.Of(http);
        var result = await updates
            .UpdateAsync(request.Anyway, identity.Name, ct)
            .ConfigureAwait(false);

        await LoggedAsync(
                identity,
                request.Anyway ? "anyway" : string.Empty,
                result == HotelUpdateRequestResult.Asked,
                ct
            )
            .ConfigureAwait(false);

        return await AnswerAsync(result, ct).ConfigureAwait(false);
    }

    private async Task<IResult> CheckAsync(CancellationToken ct) =>
        await AnswerAsync(await updates.CheckAsync(ct).ConfigureAwait(false), ct)
            .ConfigureAwait(false);

    private async Task<IResult> SetAutomaticAsync(
        HttpContext http,
        UpdateAutomaticRequest request,
        CancellationToken ct
    )
    {
        TimeOnly? at = null;

        if (!string.IsNullOrEmpty(request.At))
        {
            if (
                !TimeOnly.TryParseExact(
                    request.At,
                    UpdatesResponse.TIME_FORMAT,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var time
                )
            )
                return AdminResults.Error(
                    StatusCodes.Status400BadRequest,
                    "Give a time of day, such as 05:00."
                );

            at = time;
        }

        var set = await updates
            .SetAutomaticAsync(new HotelUpdateAutomaticSnapshot(request.Enabled, at), ct)
            .ConfigureAwait(false);

        await LoggedAsync(AdminIdentity.Of(http), Automatic(request.Enabled, request.At), set, ct)
            .ConfigureAwait(false);

        return await AnswerAsync(
                set ? HotelUpdateRequestResult.Asked : HotelUpdateRequestResult.NoUpdater,
                ct
            )
            .ConfigureAwait(false);
    }

    private async Task<IResult> LogAsync(string name, CancellationToken ct) =>
        await updates.LogAsync(name, ct).ConfigureAwait(false) is { } text
            ? Results.Ok(new UpdateLogResponse(text))
            : AdminResults.Error(StatusCodes.Status404NotFound, "That log isn't kept any more.");

    private async Task<IResult> AnswerAsync(
        HotelUpdateRequestResult result,
        CancellationToken ct
    ) =>
        result switch
        {
            HotelUpdateRequestResult.Asked => await StatusAsync(ct).ConfigureAwait(false),
            HotelUpdateRequestResult.Busy => AdminResults.Error(
                StatusCodes.Status409Conflict,
                BUSY
            ),
            _ => AdminResults.Error(StatusCodes.Status409Conflict, NO_UPDATER),
        };

    private static string Automatic(bool enabled, string? at) =>
        !enabled
            ? "automatic off"
            : $"automatic on{(string.IsNullOrEmpty(at) ? string.Empty : $" at {at}")}";

    private Task LoggedAsync(
        AdminIdentity identity,
        string arguments,
        bool done,
        CancellationToken ct
    ) =>
        audit.WriteAsync(
            AdminActionLog.UPDATE,
            identity.PlayerId,
            arguments,
            done ? CommandOutcome.Completed : CommandOutcome.Failed,
            ct
        );
}
