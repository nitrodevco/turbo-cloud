using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Admin.Configuration;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The catalog editor: reading the tree, a page, the front page's featured items, the furniture
/// and the backups, for staff with <c>admin.catalog.view</c>; changing pages, offers and featured
/// items, publishing, taking, rolling back to and deleting backups, restoring the catalog from a
/// file, and resetting the catalog, for
/// those who also hold <c>catalog.manage</c>. The changes are <see cref="ICatalogEditService"/>'s,
/// which checks them.
/// </summary>
internal sealed class CatalogEndpoints(
    IGrainFactory grainFactory,
    AdminCatalogQueries catalog,
    ICatalogEditService editor,
    AdminCatalogBuilder builder,
    AdminCatalogAudit audit,
    AdminCatalogImport importer,
    AdminJobs jobs,
    AdminCatalogPageMerge merger,
    AdminCatalogAddFurni furni,
    IFurnitureDefinitionProvider definitions,
    IRecolorablePalettes palettes,
    IOptions<AdminConfig> config,
    ILogger<CatalogEndpoints> logger
)
{
    private const string NO_ACCESS = "You can't see the catalog.";
    private const string NO_MANAGE = "You can't change the catalog.";
    private const string NO_IMPORT = "You can't import a catalog.";
    private const string PREVIEW = "A preview works out what would change and changes nothing.";

    /// <summary>The form's files an import takes its logs from: the normal catalogue's, then the Builders Club's.</summary>
    private static readonly string[] LogFields = ["normal", "buildersClub"];

    /// <summary>What a form carries besides its files.</summary>
    private const long FORM_OVERHEAD_BYTES = 64 * 1024;

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/catalog")
            .RequirePermission(PermissionNodes.Admin.CATALOG_VIEW, NO_ACCESS)
            .RequirePermissionToChange(PermissionNodes.Catalog.MANAGE, NO_MANAGE);

        group.MapGet("/", TreeAsync);
        group.MapGet("/pages/{id:int}", PageAsync);
        group.MapGet("/furniture", (string? q) => Results.Ok(catalog.SearchFurniture(q)));
        group.MapGet("/recolorable-palettes", (string? names) =>
            Results.Ok(RecolorablePalettes(names))
        );
        group.MapPost("/pages", CreatePageAsync);
        group.MapPut("/pages/{id:int}", UpdatePageAsync);
        group.MapPost("/pages/{id:int}/move", MovePageAsync);
        group.MapDelete("/pages/{id:int}", DeletePageAsync);
        group.MapPost("/offers", CreateOfferAsync);
        group.MapPut("/offers/{id:int}", UpdateOfferAsync);
        group.MapPost("/offers/{id:int}/move", MoveOfferAsync);
        group.MapDelete("/offers/{id:int}", DeleteOfferAsync);
        group.MapPut("/offers/{id:int}/limited", SaveLimitedAsync);
        group.MapDelete("/offers/{id:int}/limited", RemoveLimitedAsync);
        group.MapGet("/featured", FeaturedAsync);
        group.MapPut("/featured", SaveFeaturedAsync);
        group.MapPost("/publish", PublishAsync);
        group.MapGet("/builders/furni-lines", FurniLinesAsync);
        group.MapPost("/pages/{id:int}/build/preview", PreviewBuildAsync).ViewIsEnough(PREVIEW);
        group.MapPost("/pages/{id:int}/build", BuildAsync);
        group
            .MapPost(
                "/pages/{id:int}/furni/preview",
                async (int id, CatalogAddFurniRequest request, CancellationToken ct) =>
                    Built(await furni.PlanAsync(id, request, ct).ConfigureAwait(false))
            )
            .ViewIsEnough(PREVIEW);
        group.MapPost("/pages/{id:int}/furni", AddFurniAsync);
        group
            .MapPost(
                "/pages/{id:int}/resort/preview",
                async (int id, CatalogResortRequest request, CancellationToken ct) =>
                    Built(await furni.PlanResortAsync(id, request.SortBy, ct).ConfigureAwait(false))
            )
            .ViewIsEnough(PREVIEW);
        group.MapPost(
            "/pages/{id:int}/resort",
            async (int id, CatalogResortRequest request, HttpContext http, CancellationToken ct) =>
                Built(
                    await furni
                        .ResortAsync(AdminIdentity.Of(http).PlayerId, id, request.SortBy, ct)
                        .ConfigureAwait(false)
                )
        );
        group.MapPost("/offers/delete", DeleteOffersAsync);
        group.MapPost("/frontpage", CreateFrontPageAsync);
        group.MapGet("/history", () => Results.Ok(HistoryResponse()));
        group.MapPost("/undo", (HttpContext http, CancellationToken ct) =>
            HistoryStepAsync(http, ct, editor.UndoAsync)
        );
        group.MapPost("/redo", (HttpContext http, CancellationToken ct) =>
            HistoryStepAsync(http, ct, editor.RedoAsync)
        );
        group.MapPost("/discard", (HttpContext http, CancellationToken ct) =>
            HistoryStepAsync(http, ct, editor.DiscardAsync)
        );
        group.MapGet("/backups", BackupsAsync);
        group.MapPost("/backups", BackupAsync);
        group.MapGet("/backups/{id:int}/file", BackupFileAsync);
        group.MapPost("/backups/restore", RestoreFileAsync);
        group.MapPost("/backups/{id:int}/rollback", RollbackAsync);
        group.MapDelete("/backups/{id:int}", DeleteBackupAsync);
        group.MapPost("/reset", ResetAsync);
        group.MapGet("/audit/unoffered", UnofferedAsync);
        group.MapGet(
            "/audit/unoffered/ids",
            async (
                string? scope,
                string? q,
                string? line,
                string? category,
                CancellationToken ct
            ) =>
                Results.Ok(
                    await audit
                        .GetUnofferedIdsAsync(scope, q, line, category, ct)
                        .ConfigureAwait(false)
                )
        );
        group.MapGet("/audit/duplicate-pages", async (CancellationToken ct) =>
            Results.Ok(await audit.GetDuplicatePagesAsync(ct).ConfigureAwait(false))
        );
        group
            .MapPost(
                "/pages/{id:int}/merge/preview",
                async (int id, CatalogPageMergeRequest request, CancellationToken ct) =>
                    Built(
                        await merger
                            .PreviewAsync(id, request.PageIds ?? [], request.PriorityPageId, ct)
                            .ConfigureAwait(false)
                    )
            )
            .ViewIsEnough(PREVIEW);
        group.MapPost("/pages/{id:int}/merge", MergeAsync);
        group.MapGet("/audit/duplicates", async (CancellationToken ct) =>
            Results.Ok(await audit.GetDuplicatesAsync(ct).ConfigureAwait(false))
        );
        group.MapPost("/generate/preview", PreviewGenerateAsync).ViewIsEnough(PREVIEW);
        group.MapPost("/generate", GenerateAsync);
        group
            .MapPost("/import/preview", PreviewImportAsync)
            .RequirePermission(PermissionNodes.Admin.CATALOG_IMPORT, NO_IMPORT)
            .ViewIsEnough(PREVIEW);
        group
            .MapPost("/import", ImportAsync)
            .RequirePermission(PermissionNodes.Admin.CATALOG_IMPORT, NO_IMPORT);
        group
            .MapPost("/import/logs/preview", PreviewLogImportAsync)
            .RequirePermission(PermissionNodes.Admin.CATALOG_IMPORT, NO_IMPORT)
            .ViewIsEnough(PREVIEW);
        group
            .MapPost("/import/logs", LogImportAsync)
            .RequirePermission(PermissionNodes.Admin.CATALOG_IMPORT, NO_IMPORT);
    }

    /// <summary>
    /// The colours each named furni may be placed in from a <c>recolorable_furniture</c> page, as
    /// <c>RRGGBB</c> in palette order, for those of the names that are recolorable (by their
    /// logic or their <c>*_recolorable</c> class); the others are left out.
    /// </summary>
    private Dictionary<string, string[]> RecolorablePalettes(string? names)
    {
        var found = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var name in (names ?? string.Empty).Split(',', StringSplitOptions.TrimEntries))
        {
            if (name.Length == 0 || found.ContainsKey(name))
                continue;

            var recolorable =
                RecolorableData.IsRecolorableClass(name)
                || definitions.TryGetDefinitionByName(name)?.LogicName
                    == RecolorableData.LOGIC_NAME;

            if (recolorable)
                found[name] =
                [
                    .. palettes
                        .PaletteOf(name)
                        .Select(x => x.ToString("X6", CultureInfo.InvariantCulture)),
                ];
        }

        return found;
    }

    private async Task<IResult> TreeAsync(HttpContext http, CancellationToken ct) =>
        Results.Ok(
            await catalog
                .GetTreeAsync(
                    await grainFactory
                        .HoldsAsync(http, PermissionNodes.Catalog.MANAGE, ct)
                        .ConfigureAwait(false),
                    ct
                )
                .ConfigureAwait(false)
        );

    private async Task<IResult> PageAsync(int id, CancellationToken ct) =>
        await catalog.GetPageAsync(id, ct).ConfigureAwait(false) is { } page
            ? Results.Ok(page)
            : AdminResults.Error(StatusCodes.Status404NotFound, "That page is gone.");

    private Task<IResult> CreatePageAsync(
        CatalogPageRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            request.ParentId is not { } parentId
                ? Task.FromResult(CatalogEditResult.Refused("Say which page to put it under."))
            : Draft(request) is { } draft ? editor.CreatePageAsync(who, parentId, draft, ct)
            : Task.FromResult(UnknownDisplay)
        );

    private Task<IResult> UpdatePageAsync(
        int id,
        CatalogPageRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            Draft(request) is { } draft
                ? editor.UpdatePageAsync(who, id, draft, ct)
                : Task.FromResult(UnknownDisplay)
        );

    private Task<IResult> MovePageAsync(
        int id,
        CatalogMoveRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            editor.MovePageAsync(who, id, request.ParentId, request.Index, ct)
        );

    private Task<IResult> DeletePageAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(http, who => editor.DeletePageAsync(who, id, ct));

    private Task<IResult> CreateOfferAsync(
        CatalogOfferRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            Draft(request) is { } draft
                ? editor.CreateOfferAsync(who, draft, ct)
                : Task.FromResult(UnknownType)
        );

    private Task<IResult> UpdateOfferAsync(
        int id,
        CatalogOfferRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            Draft(request) is { } draft
                ? editor.UpdateOfferAsync(who, id, draft, ct)
                : Task.FromResult(UnknownType)
        );

    private Task<IResult> MoveOfferAsync(
        int id,
        CatalogOfferMoveRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who => editor.MoveOfferAsync(who, id, request.PageId, request.Index, ct));

    private Task<IResult> DeleteOfferAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(http, who => editor.DeleteOfferAsync(who, id, ct));

    private async Task<IResult> FeaturedAsync(CancellationToken ct) =>
        Results.Ok(await catalog.GetFeaturedAsync(ct).ConfigureAwait(false));

    private Task<IResult> SaveFeaturedAsync(
        CatalogFeaturedRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            Draft(request) is { } items
                ? editor.SaveFeaturedItemsAsync(who, items, ct)
                : Task.FromResult(UnknownFeaturedType)
        );

    private Task<IResult> SaveLimitedAsync(
        int id,
        CatalogLimitedRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        ChangeAsync(http, who =>
            editor.SaveLimitedAsync(
                who,
                id,
                new CatalogLimitedDraft(
                    request.TotalQuantity,
                    request.RaffleWindowSeconds,
                    Utc(request.StartsAtUtc),
                    Utc(request.EndsAtUtc),
                    request.Active
                ),
                ct
            )
        );

    /// <summary>A series taken off an offer; <paramref name="withSales"/> takes its raffle entries and sales too.</summary>
    private Task<IResult> RemoveLimitedAsync(
        int id,
        bool? withSales,
        HttpContext http,
        CancellationToken ct
    ) => ChangeAsync(http, who => editor.RemoveLimitedAsync(who, id, withSales == true, ct));

    /// <summary>A time from the panel as UTC: it sends ISO times with their offset.</summary>
    private static DateTime? Utc(DateTime? at) => at?.ToUniversalTime();

    private Task<IResult> PublishAsync(HttpContext http, CancellationToken ct)
    {
        var who = AdminIdentity.Of(http).PlayerId;

        return jobs.RunAsync(
            who,
            "Publishing the catalog",
            async jobCt =>
            {
                var result = await editor.PublishAsync(who, jobCt).ConfigureAwait(false);

                return Results.Ok(
                    new CatalogPublishResponse(result.Pages, result.Offers, result.PlayersTold)
                );
            },
            ct
        );
    }

    private async Task<IResult> FurniLinesAsync(CancellationToken ct) =>
        Results.Ok(await builder.GetFurniLinesAsync(ct).ConfigureAwait(false));

    private async Task<IResult> PreviewBuildAsync(
        int id,
        CatalogBuildRequest request,
        CancellationToken ct
    ) => Built(await builder.PreviewAsync(id, request, ct).ConfigureAwait(false));

    private Task<IResult> BuildAsync(
        int id,
        CatalogBuildRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var who = AdminIdentity.Of(http).PlayerId;

        return jobs.RunAsync(
            who,
            "Building the page",
            async jobCt =>
                Built(await builder.ApplyAsync(who, id, request, jobCt).ConfigureAwait(false)),
            ct
        );
    }

    /// <summary>The editor's history: what can be undone and redone, and what waits to go live.</summary>
    private CatalogHistoryResponse HistoryResponse()
    {
        var history = editor.History;

        return new CatalogHistoryResponse(
            [.. history.Undo.Select(Item)],
            [.. history.Redo.Select(Item)],
            history.Truncated,
            editor.UnpublishedChanges
        );

        static CatalogHistoryItem Item(CatalogHistoryEntry x) =>
            new(x.Label, x.Editor.Value, x.AtUtc, x.Edits);
    }

    /// <summary>An undo, a redo or throwing the unpublished changes away; the history as it is after.</summary>
    private Task<IResult> HistoryStepAsync(
        HttpContext http,
        CancellationToken ct,
        Func<PlayerId, CancellationToken, Task<CatalogEditResult>> step
    )
    {
        var who = AdminIdentity.Of(http).PlayerId;

        // An undo can be a whole catalog's rows: undoing a reset or a rollback.
        return jobs.RunAsync(
            who,
            "Changing the catalog's history",
            async jobCt => HistoryAnswer(await step(who, jobCt).ConfigureAwait(false)),
            ct
        );
    }

    /// <summary>The history after a step through it, or why it could not be taken (409, the catalog having moved on).</summary>
    private IResult HistoryAnswer(CatalogEditResult result) =>
        result.Saved
            ? Results.Ok(HistoryResponse())
            : AdminResults.Error(StatusCodes.Status409Conflict, result.Error ?? "Not done.");

    private async Task<IResult> BackupsAsync(CancellationToken ct)
    {
        var backups = await editor.GetBackupsAsync(ct).ConfigureAwait(false);
        var takers = backups.Select(x => x.TakenBy).Distinct().ToList();
        var names =
            takers.Count == 0
                ? null
                : await grainFactory
                    .GetPlayerDirectoryGrain()
                    .GetPlayerNamesAsync(takers, ct)
                    .ConfigureAwait(false);

        return Results.Ok(
            new CatalogBackupsResponse([
                .. backups.Select(x => new CatalogBackupItem(
                    x.Id,
                    x.Name,
                    x.TakenBy.Value,
                    names?.GetValueOrDefault(x.TakenBy),
                    x.TakenAtUtc,
                    x.Automatic,
                    x.Pages,
                    x.Offers,
                    x.Products,
                    x.FeaturedItems,
                    BackupFileName(x.Id, x.TakenAtUtc)
                )),
            ])
        );
    }

    /// <summary>A backup's rows as it keeps them, gzipped JSON, to download; 404 when it is gone.</summary>
    private async Task<IResult> BackupFileAsync(int id, CancellationToken ct) =>
        await editor.GetBackupFileAsync(id, ct).ConfigureAwait(false) is { } file
            ? Results.File(file.Data, "application/gzip", BackupFileName(file.Id, file.TakenAtUtc))
            : AdminResults.Error(StatusCodes.Status404NotFound, "That backup is gone.");

    /// <summary>The name a backup's file downloads under: its id and when it was taken.</summary>
    private static string BackupFileName(int id, DateTime takenAtUtc) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"catalog-backup-{id}-{takenAtUtc:yyyyMMdd-HHmm}.json.gz"
        );

    private Task<IResult> BackupAsync(
        CatalogBackupRequest request,
        HttpContext http,
        CancellationToken ct
    ) => ChangeAsync(http, who => editor.BackupAsync(who, request.Name, ct));

    /// <summary>A rollback; refused with 409, as an undo is, when the catalog has moved on from under it.</summary>
    private Task<IResult> RollbackAsync(int id, HttpContext http, CancellationToken ct)
    {
        var who = AdminIdentity.Of(http).PlayerId;

        return jobs.RunAsync(
            who,
            "Rolling the catalog back",
            async jobCt =>
                HistoryAnswer(await editor.RollbackAsync(who, id, jobCt).ConfigureAwait(false)),
            ct
        );
    }

    /// <summary>Pages made one with the page, as one step; a page with many offers takes a while.</summary>
    private Task<IResult> MergeAsync(
        int id,
        CatalogPageMergeRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var who = AdminIdentity.Of(http).PlayerId;
        var pageIds = request.PageIds ?? [];

        return jobs.RunAsync(
            who,
            "Merging the pages",
            async jobCt =>
                Built(
                    await merger
                        .MergeAsync(who, id, pageIds, request.PriorityPageId, jobCt)
                        .ConfigureAwait(false)
                ),
            ct
        );
    }

    /// <summary>A reset; refused with 409, as a rollback is, when it would take away what something leans on.</summary>
    private Task<IResult> ResetAsync(
        CatalogResetRequest? request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var who = AdminIdentity.Of(http).PlayerId;
        var removeLimited = request?.RemoveLimited == true;

        return jobs.RunAsync(
            who,
            "Resetting the catalog",
            async jobCt =>
                HistoryAnswer(
                    await editor.ResetAsync(who, removeLimited, jobCt).ConfigureAwait(false)
                ),
            ct
        );
    }

    private Task<IResult> DeleteBackupAsync(int id, HttpContext http, CancellationToken ct) =>
        ChangeAsync(http, who => editor.DeleteBackupAsync(who, id, ct));

    /// <summary>
    /// The catalog put back as a form's <c>file</c> has it: a backup's downloaded file, or SQL
    /// that puts the catalog's tables back. Refused with 409, as a rollback is, when it can't be.
    /// </summary>
    private async Task<IResult> RestoreFileAsync(HttpContext http, CancellationToken ct)
    {
        var who = AdminIdentity.Of(http).PlayerId;

        // The file is read whole first: the job can't read the request once it has answered.
        return await ReadRestoreFileAsync(http, ct).ConfigureAwait(false) switch
        {
            RestoreUpload upload => await jobs.RunAsync(
                    who,
                    "Restoring the catalog",
                    async jobCt =>
                        HistoryAnswer(
                            await editor
                                .RestoreFromFileAsync(who, upload.Name, upload.Data, jobCt)
                                .ConfigureAwait(false)
                        ),
                    ct
                )
                .ConfigureAwait(false),
            string error => AdminResults.Error(StatusCodes.Status400BadRequest, error),
        };
    }

    /// <summary>A file sent to restore the catalog from: its name and what it holds.</summary>
    private sealed record RestoreUpload(string Name, byte[] Data);

    /// <summary>A form's file to restore the catalog from, or why it could not be read.</summary>
    private union RestoreForm(RestoreUpload, string);

    private async Task<RestoreForm> ReadRestoreFileAsync(HttpContext http, CancellationToken ct)
    {
        if (!http.Request.HasFormContentType)
            return "Send the file as a form.";

        var cap = Math.Max(1, config.Value.CatalogRestoreMaxMegabytes) * 1024L * 1024;
        var tooLarge = string.Create(
            CultureInfo.InvariantCulture,
            $"The file is larger than {cap / (1024 * 1024)} MB. Back up only the catalog's tables."
        );

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = cap + FORM_OVERHEAD_BYTES;

        // A form is otherwise cut off at 128 MB, whatever the option says.
        http.Features.Set<IFormFeature>(
            new FormFeature(
                http.Request,
                new FormOptions { MultipartBodyLengthLimit = cap + FORM_OVERHEAD_BYTES }
            )
        );

        IFormCollection form;

        try
        {
            form = await http.Request.ReadFormAsync(ct).ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return tooLarge;
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "A catalog restore's file could not be read from the form");

            return $"The form could not be read: {ex.Message}";
        }

        if (form.Files.GetFile("file") is not { } file)
            return "Choose a file.";

        if (file.Length > cap)
            return tooLarge;

        using var memory = new MemoryStream((int)Math.Min(file.Length, int.MaxValue));
        var stream = file.OpenReadStream();

        await using (stream.ConfigureAwait(false))
            await stream.CopyToAsync(memory, ct).ConfigureAwait(false);

        return new RestoreUpload(file.FileName, memory.ToArray());
    }

    private async Task<IResult> UnofferedAsync(
        string? scope,
        string? q,
        string? line,
        string? category,
        int? page,
        int? size,
        CancellationToken ct
    ) =>
        Results.Ok(
            await audit
                .GetUnofferedAsync(scope, q, line, category, page ?? 0, size ?? 120, ct)
                .ConfigureAwait(false)
        );

    /// <summary>Floor and wall items put on a page, an offer each at one price, as one step.</summary>
    private async Task<IResult> AddFurniAsync(
        int id,
        CatalogAddFurniRequest request,
        HttpContext http,
        CancellationToken ct
    ) =>
        Built(
            await furni
                .AddAsync(AdminIdentity.Of(http).PlayerId, id, request, ct)
                .ConfigureAwait(false)
        );

    /// <summary>Offers deleted at once, as one step; those the service refuses are listed with why.</summary>
    private async Task<IResult> DeleteOffersAsync(
        CatalogOffersDeleteRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var ids = (request.OfferIds ?? []).Distinct().ToList();
        var who = AdminIdentity.Of(http).PlayerId;
        var failures = new List<CatalogBuildFailure>();
        var done = await editor
            .GroupAsync(
                who,
                $"deleted {ids.Count} {(ids.Count == 1 ? "offer" : "offers")}",
                async () =>
                {
                    var deleted = 0;

                    foreach (var offerId in ids)
                    {
                        var result = await editor
                            .DeleteOfferAsync(who, offerId, ct)
                            .ConfigureAwait(false);

                        if (result.Saved)
                            deleted++;
                        else
                            failures.Add(
                                new CatalogBuildFailure(
                                    offerId.ToString(CultureInfo.InvariantCulture),
                                    result.Error ?? "Not deleted."
                                )
                            );
                    }

                    return deleted;
                }
            )
            .ConfigureAwait(false);

        return Results.Ok(new CatalogBulkResponse(done, editor.UnpublishedChanges, [.. failures]));
    }

    /// <summary>A front page made first among the tabs, with the voucher box's line, where the catalogue opens.</summary>
    private async Task<IResult> CreateFrontPageAsync(HttpContext http, CancellationToken ct)
    {
        var tree = await catalog.GetTreeAsync(true, ct).ConfigureAwait(false);

        if (tree.RootId == 0)
            return AdminResults.Error(
                StatusCodes.Status400BadRequest,
                "This catalog has no root page."
            );

        if (
            tree.Pages.FirstOrDefault(x => x.Layout == AdminCatalogQueries.FRONT_PAGE_LAYOUT) is
            { } existing
        )
            return AdminResults.Error(
                StatusCodes.Status409Conflict,
                $"{existing.Localization} is the front page already."
            );

        var result = await editor
            .BuildTreeAsync(
                AdminIdentity.Of(http).PlayerId,
                "added the front page",
                new CatalogTreeDraft(
                    [
                        new CatalogNewPage(
                            CatalogPageRef.Saved(tree.RootId),
                            new CatalogPageDraft(
                                "Front Page",
                                AdminCatalogQueries.FRONT_PAGE_NAME,
                                AdminCatalogQueries.FRONT_PAGE_ICON,
                                AdminCatalogQueries.FRONT_PAGE_LAYOUT,
                                AdminCatalogQueries.FRONT_PAGE_IMAGES,
                                [string.Empty, AdminCatalogQueries.FRONT_PAGE_VOUCHER_TEXT],
                                CatalogPageDisplay.Regular
                            ),
                            Index: 0
                        ),
                    ],
                    [],
                    [],
                    []
                ),
                ct
            )
            .ConfigureAwait(false);

        return result.Saved
            ? Results.Ok(new CatalogSavedResponse(result.PageIds[0], editor.UnpublishedChanges))
            : AdminResults.Error(StatusCodes.Status400BadRequest, result.Error!);
    }

    private async Task<IResult> PreviewGenerateAsync(
        CatalogGenerateRequest request,
        CancellationToken ct
    ) => Built(await builder.PlanCatalogAsync(request, ct).ConfigureAwait(false));

    private Task<IResult> GenerateAsync(
        CatalogGenerateRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var who = AdminIdentity.Of(http).PlayerId;

        return jobs.RunAsync(
            who,
            "Generating the catalog",
            async jobCt =>
                Built(
                    await builder.GenerateCatalogAsync(who, request, jobCt).ConfigureAwait(false)
                ),
            ct
        );
    }

    /// <summary>What importing a capture would add and change; nothing is changed.</summary>
    private async Task<IResult> PreviewImportAsync(HttpContext http, CancellationToken ct)
    {
        return await ReadCaptureAsync(http, ct).ConfigureAwait(false) switch
        {
            CatalogImportRequest request => Built(
                await importer.PlanAsync(request, ct).ConfigureAwait(false)
            ),
            string error => AdminResults.Error(StatusCodes.Status400BadRequest, error),
        };
    }

    private async Task<IResult> ImportAsync(HttpContext http, CancellationToken ct)
    {
        var who = AdminIdentity.Of(http).PlayerId;

        // The capture is read whole first: the job can't read the request once it has answered.
        return await ReadCaptureAsync(http, ct).ConfigureAwait(false) switch
        {
            CatalogImportRequest request => await jobs.RunAsync(
                    who,
                    "Importing the capture",
                    async jobCt =>
                        Built(await importer.ApplyAsync(who, request, jobCt).ConfigureAwait(false)),
                    ct
                )
                .ConfigureAwait(false),
            string error => AdminResults.Error(StatusCodes.Status400BadRequest, error),
        };
    }

    /// <summary>A request's capture, or why it could not be read.</summary>
    private union CaptureBody(CatalogImportRequest, string);

    /// <summary>
    /// The capture a request sends as JSON, read here rather than bound so that it may be as
    /// large as <see cref="AdminCatalogImport.CAPTURE_MAX_BYTES"/>: Habbo's two catalogues
    /// capture to more than the server takes of a request otherwise.
    /// </summary>
    private async Task<CaptureBody> ReadCaptureAsync(HttpContext http, CancellationToken ct)
    {
        if (!http.Request.HasJsonContentType())
            return "Send the capture as JSON.";

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = AdminCatalogImport.CAPTURE_MAX_BYTES;

        CatalogImportRequest? request;

        try
        {
            request = await http
                .Request.ReadFromJsonAsync<CatalogImportRequest>(ct)
                .ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return $"A capture is at most {AdminCatalogImport.CAPTURE_MAX_BYTES / (1024 * 1024)} MB.";
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "A catalogue import's capture could not be read as JSON");

            return $"That is not a capture: {ex.Message}";
        }

        if (request is null)
            return "Send the capture as JSON.";

        return request;
    }

    /// <summary>What importing the packet logs would add and change; nothing is changed.</summary>
    private async Task<IResult> PreviewLogImportAsync(HttpContext http, CancellationToken ct)
    {
        return await ReadLogsAsync(http, ct).ConfigureAwait(false) switch
        {
            CatalogLogImportRequest request => Built(
                await importer.PlanLogsAsync(request, ct).ConfigureAwait(false)
            ),
            string error => AdminResults.Error(StatusCodes.Status400BadRequest, error),
        };
    }

    private async Task<IResult> LogImportAsync(HttpContext http, CancellationToken ct)
    {
        var who = AdminIdentity.Of(http).PlayerId;

        // The form is read whole first: the job can't read the request once it has answered.
        return await ReadLogsAsync(http, ct).ConfigureAwait(false) switch
        {
            CatalogLogImportRequest request => await jobs.RunAsync(
                    who,
                    "Importing the packet logs",
                    async jobCt =>
                        Built(
                            await importer.ApplyLogsAsync(who, request, jobCt).ConfigureAwait(false)
                        ),
                    ct
                )
                .ConfigureAwait(false),
            string error => AdminResults.Error(StatusCodes.Status400BadRequest, error),
        };
    }

    /// <summary>A form's packet logs, or why they could not be read.</summary>
    private union LogsForm(CatalogLogImportRequest, string);

    /// <summary>
    /// The packet logs of a form: <c>normal</c> and <c>buildersClub</c> files, either left out,
    /// with <c>takeOthersOut</c> and <c>publish</c> as <c>true</c> or not, and
    /// <c>normalSavedAt</c> when the normal log was last written (milliseconds since 1970).
    /// </summary>
    private async Task<LogsForm> ReadLogsAsync(HttpContext http, CancellationToken ct)
    {
        if (!http.Request.HasFormContentType)
            return "Send the packet logs as a form.";

        var tooLarge =
            $"A packet log is at most {AdminCatalogImport.LOG_MAX_BYTES / (1024 * 1024)} MB.";

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize =
                LogFields.Length * AdminCatalogImport.LOG_MAX_BYTES + FORM_OVERHEAD_BYTES;

        IFormCollection form;

        try
        {
            form = await http.Request.ReadFormAsync(ct).ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return tooLarge;
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(
                ex,
                "A catalogue import's packet logs could not be read from the form"
            );

            return $"The form could not be read: {ex.Message}";
        }

        var logs = new string?[LogFields.Length];

        for (var i = 0; i < LogFields.Length; i++)
        {
            if (form.Files.GetFile(LogFields[i]) is not { } file)
                continue;

            if (file.Length > AdminCatalogImport.LOG_MAX_BYTES)
                return tooLarge;

            using var memory = new MemoryStream((int)file.Length);
            var stream = file.OpenReadStream();

            await using (stream.ConfigureAwait(false))
                await stream.CopyToAsync(memory, ct).ConfigureAwait(false);

            logs[i] = PacketLog.TextOf(memory.ToArray());
        }

        // When the normal catalogue's log was last written, as the panel reads it off the file:
        // a featured item's end is counted from it, a log saying nothing of when its packets came.
        DateTime? loggedAt =
            long.TryParse(
                form["normalSavedAt"],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var savedAt
            )
            && savedAt <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
                ? DateTimeOffset.FromUnixTimeMilliseconds(savedAt).UtcDateTime
                : null;

        return new CatalogLogImportRequest(
            logs[0],
            logs[1],
            form["takeOthersOut"] == "true",
            form["publish"] == "true",
            loggedAt
        );
    }

    /// <summary>Whether the staff member holds <c>admin.catalog.import</c>, and to make it <c>catalog.manage</c> too.</summary>
    /// <summary>A page builder's plan or result, or why there is none.</summary>
    private static IResult Built<T>(CatalogBuildOutcome<T> outcome)
        where T : class =>
        outcome.Value is { } value
            ? Results.Ok(value)
            : AdminResults.Error(StatusCodes.Status400BadRequest, outcome.Error ?? "Not built.");

    private static readonly CatalogEditResult UnknownDisplay = CatalogEditResult.Refused(
        "A page is shown in the regular catalog, the Builders Club catalog, both, or neither."
    );

    private static readonly CatalogEditResult UnknownType = CatalogEditResult.Refused(
        "An offer gives floor and wall items, badges, effects, bots, pets or a membership."
    );

    private static readonly CatalogEditResult UnknownFeaturedType = CatalogEditResult.Refused(
        "A featured item opens a page, an offer or a product."
    );

    /// <summary>An edit: saved, or why it was not.</summary>
    private async Task<IResult> ChangeAsync(
        HttpContext http,
        Func<PlayerId, Task<CatalogEditResult>> edit
    )
    {
        var result = await edit(AdminIdentity.Of(http).PlayerId).ConfigureAwait(false);

        return result.Saved
            ? Results.Ok(new CatalogSavedResponse(result.Id, editor.UnpublishedChanges))
            : AdminResults.Error(StatusCodes.Status400BadRequest, result.Error ?? "Not saved.");
    }

    /// <summary>The page as the service takes it; null when the display is not one it knows.</summary>
    private static CatalogPageDraft? Draft(CatalogPageRequest request) =>
        CatalogPageDisplayExtensions.FromName(request.Display) is { } display
            ? new(
                request.Localization ?? string.Empty,
                request.Name,
                request.Icon,
                request.Layout ?? string.Empty,
                AdminCatalogQueries.Lines(request.ImageData),
                AdminCatalogQueries.Lines(request.TextData),
                display,
                request.FolderOnly,
                request.MinRank,
                request.RequiredNode
            )
            : null;

    /// <summary>The offer as the service takes it; null when a product type is not one it knows.</summary>
    private static CatalogOfferDraft? Draft(CatalogOfferRequest request)
    {
        CatalogProductDraft? product = null;
        List<CatalogProductDraft>? products = null;

        // The list replaces what the offer gives, so the one product is not read beside it.
        if (request.Products is { } list)
        {
            products = [.. list.Select(x => Draft(x)).OfType<CatalogProductDraft>()];

            if (products.Count != list.Length)
                return null;
        }
        else if (request.Product is { } given)
        {
            if (Draft(given) is not { } one)
                return null;

            product = one;
        }

        return new CatalogOfferDraft(
            request.PageId,
            request.LocalizationId ?? string.Empty,
            request.CostCredits,
            request.CostCurrency,
            request.CurrencyTypeId,
            request.CanGift,
            request.CanBundle,
            request.ClubLevel,
            request.Visible,
            product,
            request.ClubGiftDaysRequired,
            products
        );
    }

    /// <summary>A product as the service takes it; null when its type is not one it knows.</summary>
    private static CatalogProductDraft? Draft(CatalogProductRequest? given)
    {
        if (given is null || AdminCatalogQueries.TypeOf(given.Type) is not { } type)
            return null;

        SubscriptionType? subscription = Enum.TryParse<SubscriptionType>(
            given.Subscription,
            ignoreCase: true,
            out var parsed
        )
            ? parsed
            : null;

        return new CatalogProductDraft(
            type,
            given.DefinitionId,
            given.ExtraParam,
            given.Quantity,
            subscription,
            given.SubscriptionDays
        );
    }

    /// <summary>The featured items as the service takes them; null when one opens nothing it knows.</summary>
    private static List<CatalogFeaturedItemDraft>? Draft(CatalogFeaturedRequest request)
    {
        var items = new List<CatalogFeaturedItemDraft>();

        foreach (var item in request.Items ?? [])
        {
            if (AdminCatalogQueries.FeaturedTypeOf(item?.Type) is not { } type)
                return null;

            items.Add(
                new CatalogFeaturedItemDraft(
                    item!.Title ?? string.Empty,
                    item.Image ?? string.Empty,
                    type,
                    item.Value ?? string.Empty,
                    Utc(item.ExpiresAtUtc)
                )
            );
        }

        return items;
    }
}
