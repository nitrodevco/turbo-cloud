using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Assets;
using Turbo.Admin.Commands;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The Import page's own routes (<c>docs/admin-panel.md</c>, <i>Import</i>): what a dropped file is
/// and what it would make, with nothing kept, and keeping a picture or a sound where the client asks
/// for it. What the page does with the rest has a route already: a library is kept by
/// <c>/assets/upload</c>, its furni made by <c>/gamedata/furniture</c> and its clothing by
/// <c>/gamedata/clothing</c>, and the chat bubbles' library taken in by
/// <c>/content/chat-styles/import</c>; a pack, a room, a catalog capture and a reward track capture
/// each have their own preview and import.
/// </summary>
internal sealed class ImportEndpoints(
    IGrainFactory grainFactory,
    IAssetBundleService bundles,
    IGamedataFurnitureService furniture,
    IGamedataClothingService clothing,
    IChatStyleService chatStyles,
    AssetFiles files,
    AdminActionLog audit,
    ILogger<ImportEndpoints> logger
)
{
    private const string NO_ACCESS = "You can't import assets.";
    private const string NO_BUNDLES = "You can't see the asset bundles.";
    private const string NO_CATALOG = "You can't change the catalog.";
    private const string NO_MANAGE = "You can't change the gamedata.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/import")
            .RequireAnyPermission(
                NO_ACCESS,
                PermissionNodes.Admin.GAMEDATA_VIEW,
                PermissionNodes.Admin.CATALOG_VIEW,
                PermissionNodes.Admin.CONTENT_VIEW
            );

        group
            .MapPost("/read", ReadAsync)
            .ChecksInHandler(
                "It keeps nothing. What a library would make needs the gamedata's node and what chat bubbles would change the content's, and only the file says which it is."
            );
        group
            .MapPost("/files", KeepAsync)
            .ChecksInHandler(
                "The catalog's pictures need the catalog's node and every other file the gamedata's, as on their own pages."
            );
    }

    /// <summary>
    /// What the form's <c>file</c> is. Its <c>name</c> is what to keep it as instead of the name it
    /// came with: a bundle's name, or a picture's or sound's path in the asset folder. A file that is
    /// nothing the hotel takes is 422, with why.
    /// </summary>
    private async Task<IResult> ReadAsync(HttpContext http, CancellationToken ct)
    {
        var (file, refusal) = await AdminFileForm
            .ReadAsync(http, Math.Max(bundles.UploadMaxBytes, AssetFiles.MAX_BYTES), logger, ct)
            .ConfigureAwait(false);

        if (file is null)
            return refusal!;

        var name = file.Form["name"].FirstOrDefault();

        if (
            await files.PlaceAsync(name, file.FileName, file.Data, ct).ConfigureAwait(false) is
            { } placing
        )
            return Results.Ok(new ImportReadResponse(File: placing));

        try
        {
            if (
                await chatStyles.PreviewBundleAsync(file.Data, ct).ConfigureAwait(false) is
                { } styles
            )
                return await grainFactory
                    .HoldsAsync(http, PermissionNodes.Admin.CONTENT_VIEW, ct)
                    .ConfigureAwait(false)
                    ? Results.Ok(new ImportReadResponse(ChatStyles: styles))
                    : AdminResults.Error(StatusCodes.Status403Forbidden, ContentAccess.NO_ACCESS);

            if (
                !await grainFactory
                    .HoldsAsync(http, PermissionNodes.Admin.GAMEDATA_VIEW, ct)
                    .ConfigureAwait(false)
            )
                return AdminResults.Error(StatusCodes.Status403Forbidden, NO_BUNDLES);

            var read = await bundles
                .ReadFileAsync(name, file.FileName, file.Data, ct)
                .ConfigureAwait(false);

            return Results.Ok(
                read.Gamedata is { } gamedata
                    ? new ImportReadResponse(Gamedata: AssetUploadNames.Of(gamedata))
                    : new ImportReadResponse(await BundleAsync(read, ct).ConfigureAwait(false))
            );
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status422UnprocessableEntity, ex.Message);
        }
    }

    private async Task<ImportBundleResponse> BundleAsync(
        AssetFileReading read,
        CancellationToken ct
    )
    {
        FurnitureDraftResponse? draft = null;
        ClothingBundleSnapshot? piece = null;
        string? problem = null;

        try
        {
            if (read.Kind == AssetBundleKind.Furniture)
                draft = FurnitureDraftResponse.From(
                    await furniture
                        .DraftFromFileAsync(read.Name, read.Bundle, ct)
                        .ConfigureAwait(false)
                );
            else if (read.Kind == AssetBundleKind.Figure)
                piece = await clothing.ReadAsync(read.Name, read.Bundle, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            logger.LogWarning(ex, "Nothing can be made of the bundle {Name}", read.Name);
            problem = ex.Message;
        }

        return new ImportBundleResponse(
            AssetContractNames.Of(read.Kind!.Value),
            read.Name,
            read.InHotel,
            read.IsUnchanged,
            read.IsHabbo,
            draft,
            piece,
            problem
        );
    }

    /// <summary>
    /// Keeps the form's <c>file</c>, a picture or a sound, at its <c>path</c> in the asset folder;
    /// over one of Habbo's with <c>replaceHabbo</c>.
    /// </summary>
    private async Task<IResult> KeepAsync(HttpContext http, CancellationToken ct)
    {
        var (file, refusal) = await AdminFileForm
            .ReadAsync(http, AssetFiles.MAX_BYTES, logger, ct)
            .ConfigureAwait(false);

        if (file is null)
            return refusal!;

        var path = file.Form["path"].ToString();
        var isCatalogs =
            AssetFiles.OwnerOf(path) is
            { Kind: AssetBundleKind.CatalogImage or AssetBundleKind.CatalogIcon };
        var player = AdminIdentity.Of(http).PlayerId;

        if (
            !await grainFactory
                .HoldsAsync(
                    http,
                    isCatalogs ? PermissionNodes.Catalog.MANAGE : PermissionNodes.Gamedata.MANAGE,
                    ct
                )
                .ConfigureAwait(false)
        )
        {
            await LogAsync(CommandOutcome.Refused).ConfigureAwait(false);

            return AdminResults.Error(
                StatusCodes.Status403Forbidden,
                isCatalogs ? NO_CATALOG : NO_MANAGE
            );
        }

        try
        {
            await files
                .KeepAtAsync(path, file.Data, file.Form["replaceHabbo"] == "true", player, ct)
                .ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            await LogAsync(CommandOutcome.Failed).ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }

        await LogAsync(CommandOutcome.Completed).ConfigureAwait(false);

        return Results.NoContent();

        Task LogAsync(CommandOutcome outcome) =>
            audit.WriteAsync(AdminActionLog.MEDIA, player, $"import {path}", outcome, ct);
    }
}
