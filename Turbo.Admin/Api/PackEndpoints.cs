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
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// The hotel's content packs (<c>docs/packs.md</c>), for staff with <c>admin.content.view</c>.
/// Installing one needs the nodes of each section it brings, which are what changing that data on
/// its own page needs (<see cref="IContentSection.InstallNodesOf"/>); so does its plan, which shows
/// the hotel's rows beside the pack's. Making one of the hotel's rows needs the node that seeing
/// each section's data does (<see cref="IContentSection.ExportNode"/>). Installs, made packs and
/// everything refused go to the command log (<see cref="AdminActionLog.PACK"/>).
/// </summary>
internal sealed class PackEndpoints(
    IGrainFactory grainFactory,
    IPacks packs,
    AdminActionLog audit,
    ILogger<PackEndpoints> logger
)
{
    private const string NO_ACCESS = "You can't see the hotel's content packs.";
    private const string NO_INSTALL = "You can't install content packs.";
    private const string NO_PACK = "The hotel has no pack with that key.";

    /// <summary>Room for the form's boundaries and fields around the package.</summary>
    private const long FORM_OVERHEAD_BYTES = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions READ = new(JsonSerializerDefaults.Web);

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/packs")
            .RequirePermission(PermissionNodes.Admin.CONTENT_VIEW, NO_ACCESS)
            .ChecksInHandler(
                "What a pack needs is the node of each section it brings, known once it is read."
            );

        group.MapGet("/", ListAsync);
        group.MapGet("/sections", SectionsAsync);
        group.MapGet("/sections/{name}", PackableRowsAsync);
        group.MapPost("/plan", (HttpContext http, CancellationToken ct) =>
            UploadAsync(http, plan: true, ct)
        );
        group.MapPost("/install", (HttpContext http, CancellationToken ct) =>
            UploadAsync(http, plan: false, ct)
        );
        group.MapPost("/make", MakeAsync);
        group.MapPost("/make/plan", DraftAsync);
        group.MapGet("/installed/{key}", async (string key, CancellationToken ct) =>
            await packs.FindAsync(key, ct).ConfigureAwait(false) is { } found
                ? Results.Ok(
                    new PackDetailResponse(
                        PackView.From(found.Pack),
                        PackReportView.From(found.Ledger)
                    )
                )
                : AdminResults.Error(StatusCodes.Status404NotFound, NO_PACK)
        );
        group.MapPost(
            "/installed/{key}/plan",
            (string key, PackInstallRequest request, HttpContext http, CancellationToken ct) =>
                AgainAsync(key, request, http, plan: true, ct)
        );
        group.MapPost(
            "/installed/{key}/install",
            (string key, PackInstallRequest request, HttpContext http, CancellationToken ct) =>
                AgainAsync(key, request, http, plan: false, ct)
        );
    }

    private async Task<IResult> ListAsync(HttpContext http, CancellationToken ct)
    {
        var installed = await packs.ListAsync(ct).ConfigureAwait(false);
        var held = await HeldAsync(http, packs.Sections.SelectMany(x => x.InstallNodes), ct)
            .ConfigureAwait(false);

        return Results.Ok(
            new PackListResponse([.. installed.Select(PackView.From)], held.Count > 0)
        );
    }

    /// <summary>
    /// The kinds of content this server installs from packs, each with whether the staff member
    /// may install a pack bringing it and put the hotel's rows of it into a new one.
    /// </summary>
    private async Task<IResult> SectionsAsync(HttpContext http, CancellationToken ct)
    {
        var sections = packs.Sections;
        var held = await HeldAsync(
                http,
                sections.SelectMany(x => x.InstallNodes.Append(x.ExportNode)),
                ct
            )
            .ConfigureAwait(false);

        return Results.Ok(
            sections.Select(x => new PackSectionInfoView(
                x.Name,
                x.Title,
                x.InstallNodes.Any(held.Contains),
                held.Contains(x.ExportNode),
                x.Listed
            ))
        );
    }

    /// <summary>The hotel's rows of one section, for staff who may see that content.</summary>
    private async Task<IResult> PackableRowsAsync(
        string name,
        HttpContext http,
        CancellationToken ct
    )
    {
        if (packs.Sections.FirstOrDefault(x => x.Name == name) is not { } section)
            return AdminResults.Error(
                StatusCodes.Status404NotFound,
                "This server has no such content section."
            );

        if (!await grainFactory.HoldsAsync(http, section.ExportNode, ct).ConfigureAwait(false))
            return AdminResults.Error(
                StatusCodes.Status403Forbidden,
                $"Seeing the hotel's {section.Title.ToLowerInvariant()} needs {section.ExportNode}."
            );

        return Results.Ok(
            new PackableRowsResponse(
                section.Name,
                [
                    .. (await packs.PackableRowsAsync(name, ct).ConfigureAwait(false) ?? []).Select(
                        PackableRowView.From
                    ),
                ]
            )
        );
    }

    /// <summary>
    /// Installs the uploaded pack, or with <paramref name="plan"/> answers what installing it
    /// would do, item by item, with nothing kept or written. The form has the zip in <c>file</c>
    /// and a <see cref="PackInstallRequest"/> as JSON in <c>options</c>.
    /// </summary>
    private async Task<IResult> UploadAsync(HttpContext http, bool plan, CancellationToken ct)
    {
        var verb = plan ? "plan" : "install";
        var held = await HeldAsync(http, packs.Sections.SelectMany(x => x.InstallNodes), ct)
            .ConfigureAwait(false);

        // Before the upload is read: someone who can install no section can install no pack.
        if (held.Count == 0)
        {
            await WriteAsync(http, verb, CommandOutcome.Refused).ConfigureAwait(false);

            return AdminResults.Error(StatusCodes.Status403Forbidden, NO_INSTALL);
        }

        var (form, problem) = await ReadFormAsync(http, ct).ConfigureAwait(false);

        if (form is null)
            return AdminResults.Error(StatusCodes.Status400BadRequest, problem);

        if (form.Files.GetFile("file") is not { } file)
            return AdminResults.Error(StatusCodes.Status400BadRequest, "Choose a content pack.");

        PackInstallRequest? request;

        try
        {
            request = form["options"].ToString() is { Length: > 0 } json
                ? JsonSerializer.Deserialize<PackInstallRequest>(json, READ)
                : null;
        }
        catch (JsonException)
        {
            return AdminResults.Error(
                StatusCodes.Status400BadRequest,
                "The install's options could not be read."
            );
        }

        var options = (request ?? new PackInstallRequest()).ToOptions(
            AdminIdentity.Of(http).PlayerId
        );
        var refused = false;
        PackResult result;
        var stream = file.OpenReadStream();

        string? Refuse(PackContents pack)
        {
            var why = Refusal(pack, held);

            refused = why is not null;

            return why;
        }

        await using (stream.ConfigureAwait(false))
            // Not the request's token: a section is saved whole or not at all, but the sections
            // after it would be left for another try. A plan writes nothing.
            result = plan
                ? await packs.PlanAsync(stream, Refuse, options, ct).ConfigureAwait(false)
                : await packs
                    .InstallAsync(stream, Refuse, options, CancellationToken.None)
                    .ConfigureAwait(false);

        return await AnswerAsync(http, verb, file.FileName, result, refused, plan)
            .ConfigureAwait(false);
    }

    /// <summary>Installs a pack again from the files the server keeps of it, or answers the plan.</summary>
    private async Task<IResult> AgainAsync(
        string key,
        PackInstallRequest request,
        HttpContext http,
        bool plan,
        CancellationToken ct
    )
    {
        var held = await HeldAsync(http, packs.Sections.SelectMany(x => x.InstallNodes), ct)
            .ConfigureAwait(false);
        var options = request.ToOptions(AdminIdentity.Of(http).PlayerId);
        var refused = false;

        string? Refuse(PackContents pack)
        {
            var why = Refusal(pack, held);

            refused = why is not null;

            return why;
        }

        var result = plan
            ? await packs.PlanAsync(key, Refuse, options, ct).ConfigureAwait(false)
            : await packs
                .InstallAsync(key, Refuse, options, CancellationToken.None)
                .ConfigureAwait(false);

        return result is null
            ? AdminResults.Error(StatusCodes.Status404NotFound, NO_PACK)
            : await AnswerAsync(http, plan ? "plan" : "install", key, result, refused, plan)
                .ConfigureAwait(false);
    }

    /// <summary>What a pack of the rows the request chooses would hold; nothing is made.</summary>
    private async Task<IResult> DraftAsync(
        PackDraftRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        var (draft, refusal) = await DraftOfAsync(request.Content, "make plan", http, ct)
            .ConfigureAwait(false);

        return draft is null ? refusal! : Results.Ok(PackDraftResponse.From(draft));
    }

    /// <summary>The rows the request chooses and what they use, as the zip of a new pack.</summary>
    private async Task<IResult> MakeAsync(
        PackMakeRequest request,
        HttpContext http,
        CancellationToken ct
    )
    {
        PackManifest manifest;

        try
        {
            manifest = PackManifest.Create(
                request.Key,
                request.Name,
                request.Version,
                request.Author
            );
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }

        var arguments = $"make {manifest.Key} {manifest.Version}";
        var (draft, refusal) = await DraftOfAsync(request.Content, arguments, http, ct)
            .ConfigureAwait(false);

        if (draft is null)
            return refusal!;

        byte[] zip;

        try
        {
            zip = await packs.MakeAsync(manifest, draft, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message);
        }

        await WriteAsync(http, arguments, CommandOutcome.Completed).ConfigureAwait(false);

        return Results.File(zip, "application/zip", $"{manifest.Key}-{manifest.Version}.zip");
    }

    /// <summary>
    /// What a pack of the chosen rows holds, or why the staff member gets none: whoever makes one
    /// needs the node of every section in it, those its rows brought along too.
    /// </summary>
    private async Task<(PackDraft? Draft, IResult? Refusal)> DraftOfAsync(
        IReadOnlyList<PackSelectionRequest>? content,
        string arguments,
        HttpContext http,
        CancellationToken ct
    )
    {
        var chosen = (content ?? []).Where(x => x is not null).ToList();

        // Asked before anything is read. A section this server has not is refused below, with why.
        if (
            await ClosedAsync(packs.Sections.Where(x => chosen.Any(c => c.Section == x.Name)))
                .ConfigureAwait(false) is
            { } closed
        )
            return (null, closed);

        PackDraft draft;

        try
        {
            draft = await packs
                .DraftAsync(
                    [
                        .. chosen.Select(x => new ContentSelection(
                            x.Section,
                            x.Keys is { } keys ? [.. keys] : null
                        )),
                    ],
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return (null, AdminResults.Error(StatusCodes.Status400BadRequest, ex.Message));
        }

        return
            await ClosedAsync(draft.Sections.Select(x => x.Section)).ConfigureAwait(false)
                is { } added
            ? (null, added)
            : (draft, null);

        async Task<IResult?> ClosedAsync(IEnumerable<ContentSectionInfo> sections)
        {
            var asked = sections.ToList();
            var held = await HeldAsync(http, asked.Select(x => x.ExportNode), ct)
                .ConfigureAwait(false);

            if (asked.FirstOrDefault(x => !held.Contains(x.ExportNode)) is not { } closed)
                return null;

            await WriteAsync(http, arguments, CommandOutcome.Refused).ConfigureAwait(false);

            return AdminResults.Error(
                StatusCodes.Status403Forbidden,
                $"Packing the hotel's {closed.Title.ToLowerInvariant()} needs {closed.ExportNode}."
            );
        }
    }

    /// <summary>
    /// Why staff who hold only these nodes may not install the pack; null when they may. A
    /// section this server has not is installed by nobody, and the report says so.
    /// </summary>
    private static string? Refusal(PackContents pack, HashSet<string> held) =>
        pack.Needs.FirstOrDefault(x => !held.Contains(x.Node)) is { } need
            ? $"{pack.Manifest.Name} brings {need.Title.ToLowerInvariant()}: installing it needs {need.Node}."
            : null;

    private async Task<IResult> AnswerAsync(
        HttpContext http,
        string verb,
        string asked,
        PackResult result,
        bool refused,
        bool plan
    )
    {
        // A plan changes nothing, so only one that was refused is on record.
        if (!plan || refused)
            await WriteAsync(
                    http,
                    $"{verb} {result.Pack?.Key ?? asked} {result.Pack?.Version}".TrimEnd(),
                    refused ? CommandOutcome.Refused
                        : result.Ok ? CommandOutcome.Completed
                        : CommandOutcome.Failed
                )
                .ConfigureAwait(false);

        return refused ? AdminResults.Error(StatusCodes.Status403Forbidden, result.Message)
            : result.Ok ? Results.Ok(PackResultView.From(result))
            : AdminResults.Error(StatusCodes.Status400BadRequest, result.Message);
    }

    /// <summary>The request's form with a pack in it, or why it could not be read.</summary>
    private async Task<(IFormCollection? Form, string Problem)> ReadFormAsync(
        HttpContext http,
        CancellationToken ct
    )
    {
        if (!http.Request.HasFormContentType)
            return (null, "Send the pack as a form.");

        var cap = packs.MaxUploadBytes + FORM_OVERHEAD_BYTES;

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = cap;

        // A form is otherwise cut off at 128 MB, whatever the option says.
        http.Features.Set<IFormFeature>(
            new FormFeature(http.Request, new FormOptions { MultipartBodyLengthLimit = cap })
        );

        try
        {
            return (await http.Request.ReadFormAsync(ct).ConfigureAwait(false), string.Empty);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (
                null,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The pack is larger than {packs.MaxUploadBytes / (1024 * 1024)} MB."
                )
            );
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "A content pack's form could not be read");

            return (null, $"The form could not be read: {ex.Message}");
        }
    }

    /// <summary>Which of these nodes the staff member holds, each asked once and all at once.</summary>
    private async Task<HashSet<string>> HeldAsync(
        HttpContext http,
        IEnumerable<string> nodes,
        CancellationToken ct
    )
    {
        var asked = nodes.Distinct(StringComparer.Ordinal).ToList();
        var holds = await Task.WhenAll(asked.Select(x => grainFactory.HoldsAsync(http, x, ct)))
            .ConfigureAwait(false);

        return asked.Where((_, i) => holds[i]).ToHashSet(StringComparer.Ordinal);
    }

    private Task WriteAsync(HttpContext http, string arguments, CommandOutcome outcome) =>
        audit.WriteAsync(
            AdminActionLog.PACK,
            AdminIdentity.Of(http).PlayerId,
            arguments,
            outcome,
            CancellationToken.None
        );
}
