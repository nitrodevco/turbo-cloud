using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Admin.Rooms;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Copies;

namespace Turbo.Admin.Api;

/// <summary>
/// Rooms as JSON files. Exporting one (<c>/api/admin/rooms/{id}/copy</c>) saves a room of this hotel
/// for another to build, and needs <c>admin.rooms.export</c>. Importing one
/// (<c>/api/admin/rooms/copies</c>) takes such a file, or the one the QX script "Room Copy" writes of
/// a room on Habbo: staff see what it would come to first, then say whose room it becomes. That needs
/// <c>admin.rooms.import</c>, since the furni in a copy are made out of nothing. Both need
/// <c>admin.rooms.view</c> besides, and every export and build, a refused one too, is in the command
/// log.
/// </summary>
internal sealed class RoomCopyEndpoints(
    IRoomCopyService copies,
    AdminRoomQueries rooms,
    AdminJobs jobs,
    AdminActionLog actions,
    IGrainFactory grainFactory,
    ILogger<RoomCopyEndpoints> logger
)
{
    /// <summary>The largest copy taken in; a room of ten thousand wired boxes is under ten MB.</summary>
    private const long COPY_MAX_BYTES = 32L * 1024 * 1024;

    private const string NO_ACCESS = "You can't look up rooms.";
    private const string NO_IMPORT = "You can't import rooms.";
    private const string NO_EXPORT = "You can't export rooms.";

    /// <summary>
    /// How a copy is read: a list or a text the file has as <c>null</c> where the record says there
    /// is always one is refused as the file is read, not found as the room is built.
    /// </summary>
    private static readonly JsonSerializerOptions READ = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
    };

    /// <summary>How a copy is written: what a furni has none of is left out, which <see cref="READ"/> takes for null.</summary>
    private static readonly JsonSerializerOptions WRITE = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/rooms")
            .RequirePermission(PermissionNodes.Admin.ROOMS_VIEW, NO_ACCESS);

        group
            .MapPost("/copies/preview", PreviewAsync)
            .RequirePermission(PermissionNodes.Admin.ROOMS_IMPORT, NO_IMPORT);
        group
            .MapPost("/copies", BuildAsync)
            .RequirePermission(PermissionNodes.Admin.ROOMS_IMPORT, NO_IMPORT);
        group
            .MapGet("/{id:int}/copy", ExportAsync)
            .RequirePermission(PermissionNodes.Admin.ROOMS_EXPORT, NO_EXPORT);
    }

    private async Task<IResult> ExportAsync(HttpContext http, int id, CancellationToken ct)
    {
        if (await copies.ExportAsync(id, ct).ConfigureAwait(false) is not { } copy)
            return AdminResults.Error(StatusCodes.Status404NotFound, $"There is no room {id}.");

        var file = JsonSerializer.SerializeToUtf8Bytes(copy, WRITE);

        await actions
            .WriteAsync(
                AdminActionLog.ROOM,
                AdminIdentity.Of(http).PlayerId,
                $"export {id} {copy.Room?.Name}",
                CommandOutcome.Completed,
                ct
            )
            .ConfigureAwait(false);

        return Results.File(file, "application/json");
    }

    private async Task<IResult> PreviewAsync(HttpContext http, CancellationToken ct)
    {
        var (request, problem) = await ReadAsync(http, ct).ConfigureAwait(false);

        if (request?.Copy is not { } copy)
            return Refused(problem);

        var plan = await copies.PlanAsync(copy, ct).ConfigureAwait(false);

        return plan.Succeeded ? Results.Ok(plan.Value) : Refused(plan.Problem);
    }

    private async Task<IResult> BuildAsync(HttpContext http, CancellationToken ct)
    {
        var who = AdminIdentity.Of(http).PlayerId;
        var (request, problem) = await ReadAsync(http, ct).ConfigureAwait(false);

        if (request?.Copy is not { } copy)
            return Refused(problem);

        var ownerName = request.OwnerName?.Trim() ?? string.Empty;

        if (ownerName.Length == 0)
            return Refused("Name the player whose room it becomes.");

        if (
            await grainFactory
                .GetPlayerDirectoryGrain()
                .GetPlayerIdAsync(ownerName, ct)
                .ConfigureAwait(false)
            is not { } ownerId
        )
            return AdminResults.Error(
                StatusCodes.Status404NotFound,
                $"There is no player called {ownerName}."
            );

        var categories = await rooms.GetCategoriesAsync(ct).ConfigureAwait(false);

        if (categories.All(x => x.Id != request.CategoryId))
            return Refused("Pick a navigator category for the room.");

        var target = new RoomCopyTarget
        {
            OwnerId = ownerId,
            Name = request.Name ?? string.Empty,
            CategoryId = request.CategoryId,
            BuilderId = who,
        };

        return await jobs.RunAsync(
                who,
                "Building the room",
                jobCt => BuildForAsync(who, copy, target, jobCt),
                ct
            )
            .ConfigureAwait(false);
    }

    private async Task<IResult> BuildForAsync(
        PlayerId who,
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    )
    {
        BuiltRoomCopy? built = null;

        try
        {
            var outcome = await copies.BuildAsync(copy, target, ct).ConfigureAwait(false);

            if (!outcome.Succeeded)
                return Refused(outcome.Problem);

            built = outcome.Value;

            return Results.Ok(
                new RoomCopyBuiltResponse(built.RoomId.Value, built.Name, built.Plan)
            );
        }
        finally
        {
            await actions
                .WriteAsync(
                    AdminActionLog.ROOM,
                    who,
                    built is null
                        ? $"copy {target.OwnerId.Value} {target.Name}"
                        : $"copy {target.OwnerId.Value} {target.Name} as {built.RoomId.Value}",
                    built is null ? CommandOutcome.Failed : CommandOutcome.Completed,
                    CancellationToken.None
                )
                .ConfigureAwait(false);
        }
    }

    private async Task<(RoomCopyRequest? Request, string Problem)> ReadAsync(
        HttpContext http,
        CancellationToken ct
    ) =>
        await AdminJsonBody
            .ReadAsync<RoomCopyRequest>(http, "room file", COPY_MAX_BYTES, READ, logger, ct)
            .ConfigureAwait(false);

    private static IResult Refused(string problem) =>
        AdminResults.Error(StatusCodes.Status400BadRequest, problem);
}
