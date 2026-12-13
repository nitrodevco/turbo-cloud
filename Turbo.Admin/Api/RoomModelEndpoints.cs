using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Admin.Rooms;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The room models (<c>/api/admin/content/room-models</c>): the floor plans rooms are built on. Seeing
/// them is the content view and changing them needs <c>content.manage</c>, as the rest of the
/// game's content does; every change, a refused one too, is in the command log.
/// </summary>
internal sealed class RoomModelEndpoints(
    AdminRoomModelEditor editor,
    AdminActionLog actions,
    IGrainFactory grainFactory
)
{
    private static readonly IResult GONE = AdminResults.Error(
        StatusCodes.Status404NotFound,
        "That room model is gone."
    );

    public void Map(RouteGroupBuilder secured)
    {
        var group = ContentAccess.Require(secured.MapGroup("/content/room-models"));

        group.MapGet("", ListAsync);
        group.MapGet("/export", ExportAsync);
        group.MapPost("/import", ImportAsync);
        group.MapGet("/{id:int}", GetAsync);
        group.MapPost("", (RoomModelRequest request, HttpContext http, CancellationToken ct) =>
            SaveAsync(0, request, http, ct)
        );
        group.MapPut("/{id:int}", SaveAsync);
        group.MapDelete("/{id:int}", DeleteAsync);
    }

    private async Task<IResult> ListAsync(
        string? q,
        string? kind,
        int? page,
        string? sort,
        string? dir,
        HttpContext http,
        CancellationToken ct
    ) =>
        Results.Ok(
            (await editor.ListAsync(q, kind, page ?? 1, sort, dir, ct).ConfigureAwait(false)) with
            {
                CanManage = await grainFactory
                    .HoldsAsync(http, PermissionNodes.Content.MANAGE, ct)
                    .ConfigureAwait(false),
            }
        );

    private async Task<IResult> GetAsync(int id, CancellationToken ct) =>
        await editor.GetAsync(id, ct).ConfigureAwait(false) is { } model ? Results.Ok(model) : GONE;

    private Task<IResult> SaveAsync(
        int id,
        RoomModelRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            saved => $"{(id == 0 ? "add" : "save")} {saved ?? id} {request.Name}",
            () => editor.SaveAsync(id, request, ct),
            async saved =>
                saved is { } savedId
                && await editor.GetAsync(savedId, ct).ConfigureAwait(false) is { } model
                    ? Results.Ok(model)
                    : GONE
        );

    private async Task<IResult> ExportAsync(CancellationToken ct) =>
        Results.Ok(await editor.ExportAsync(ct).ConfigureAwait(false));

    private Task<IResult> ImportAsync(
        RoomModelImportRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(
            http,
            done =>
                done is null
                    ? $"import {request.Models?.Count ?? 0}"
                    : $"import {done.Added} added {done.Updated} changed {done.Skipped} kept {done.Refused.Count} refused",
            () => editor.ImportAsync(request, ct),
            done => Task.FromResult(Results.Ok(done))
        );

    private Task<IResult> DeleteAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(
            http,
            _ => $"delete {id}",
            () => editor.DeleteAsync(id, ct),
            removed => Task.FromResult(removed ? Results.NoContent() : GONE)
        );

    /// <summary>A change, in the command log whatever came of it: what it answers, or 400 with why it was refused.</summary>
    private async Task<IResult> ChangeAsync<T>(
        HttpContext http,
        Func<T?, string> arguments,
        Func<Task<T>> change,
        Func<T, Task<IResult>> answer
    )
    {
        var staff = AdminIdentity.Of(http).PlayerId;

        try
        {
            var result = await change().ConfigureAwait(false);

            await actions
                .WriteAsync(
                    AdminActionLog.ROOM,
                    staff,
                    $"model {arguments(result)}".TrimEnd(),
                    CommandOutcome.Completed,
                    CancellationToken.None
                )
                .ConfigureAwait(false);

            return await answer(result).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            await actions
                .WriteAsync(
                    AdminActionLog.ROOM,
                    staff,
                    $"model {arguments(default)}".TrimEnd(),
                    CommandOutcome.Refused,
                    CancellationToken.None
                )
                .ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }
    }
}
