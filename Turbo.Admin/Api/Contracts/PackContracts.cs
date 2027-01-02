using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// One item of a pack and what an install does with it. <see cref="Outcome"/> is <c>given</c>,
/// <c>adopted</c>, <c>kept</c>, <c>waiting</c>, <c>refused</c>, <c>removed</c>, <c>updated</c>,
/// <c>dropped</c>, <c>pruned</c> or <c>unchanged</c>; <see cref="Missing"/> is what a waiting
/// item names that the hotel lacks, and <see cref="Reason"/> why one was refused or kept.
/// <para>
/// <see cref="Conflict"/> is set where staff are to choose between the hotel and the pack:
/// <c>staff-changed</c>, which takes the pack's value unless they say otherwise, and
/// <c>hotels-own</c> and <c>staff-removed</c>, which leave the hotel as it is unless they do.
/// <see cref="HotelValue"/> and <see cref="PackValue"/> are then the two, as JSON or as what
/// stands for a file; both are null for a row that is gone, which has nothing to compare.
/// </para>
/// </summary>
public sealed record PackItemView(
    string Key,
    string Outcome,
    string? TargetId,
    IReadOnlyList<string> Missing,
    string? Reason,
    string? Conflict,
    string? HotelValue,
    string? PackValue
)
{
    public static PackItemView From(PackItemReport item) =>
        new(
            item.Key,
            OutcomeName(item.Outcome),
            item.TargetId,
            item.Missing.IsDefault ? [] : [.. item.Missing],
            item.Reason,
            item.Conflict switch
            {
                PackConflict.StaffChanged => "staff-changed",
                PackConflict.HotelsOwn => "hotels-own",
                PackConflict.StaffRemoved => "staff-removed",
                _ => null,
            },
            item.HotelValue,
            item.PackValue
        );

    private static string OutcomeName(PackOutcome outcome) =>
        outcome switch
        {
            PackOutcome.Given => "given",
            PackOutcome.Adopted => "adopted",
            PackOutcome.Kept => "kept",
            PackOutcome.Waiting => "waiting",
            PackOutcome.Refused => "refused",
            PackOutcome.Removed => "removed",
            PackOutcome.Updated => "updated",
            PackOutcome.Dropped => "dropped",
            PackOutcome.Pruned => "pruned",
            _ => "unchanged",
        };
}

/// <summary>An item of a section's file that could not be read, and why.</summary>
public sealed record PackFaultView(string Item, string Why);

/// <summary>
/// One section of a pack: its items, the ones that could not be read, and <see cref="Error"/>
/// when the whole section could not be installed.
/// </summary>
public sealed record PackSectionView(
    string Section,
    string Title,
    IReadOnlyList<PackItemView> Items,
    IReadOnlyList<PackFaultView> Faults,
    string? Error
)
{
    public static PackSectionView From(PackSectionReport section) =>
        new(
            section.Section,
            section.Title,
            [.. section.Items.Select(PackItemView.From)],
            [.. section.Faults.Select(x => new PackFaultView(x.Item, x.Why))],
            section.Error
        );
}

/// <summary>
/// What installing a pack does, section by section: a plan, what an install did, or what the
/// hotel holds of the pack now. <see cref="Summary"/> says it in a line.
/// <see cref="RoomOwner"/> is the player its rooms are built for, as staff named them; null for
/// the hotel's owner.
/// </summary>
public sealed record PackReportView(
    string? Version,
    string Summary,
    IReadOnlyList<PackSectionView> Sections,
    string? RoomOwner
)
{
    public static PackReportView From(PackReport report) =>
        new(
            report.Version,
            report.Summary(),
            [.. report.Sections.Select(PackSectionView.From)],
            report.RoomOwner
        );
}

/// <summary>
/// What an install did, or its plan: <see cref="Key"/>, <see cref="Name"/> and
/// <see cref="Version"/> are null for a package that is no pack, and <see cref="Replaces"/> the
/// version the hotel had of it.
/// </summary>
public sealed record PackResultView(
    bool Ok,
    string Message,
    string? Key,
    string? Name,
    string? Version,
    string? Author,
    string? Replaces,
    PackReportView? Report
)
{
    public static PackResultView From(PackResult result) =>
        new(
            result.Ok,
            result.Message,
            result.Pack?.Key,
            result.Pack?.Name,
            result.Pack?.Version,
            result.Pack?.Author,
            result.Replaces,
            result.Report is { } report ? PackReportView.From(report) : null
        );
}

/// <summary>
/// A pack the hotel has: the version whose files the server keeps, the one whose install last
/// came to its end (another, or null, when a section failed), and how many of its items the
/// hotel holds, wait, were refused, and were deleted by staff.
/// </summary>
public sealed record PackView(
    string Key,
    string Name,
    string Version,
    string Author,
    string? InstalledVersion,
    DateTime InstalledAt,
    bool HasFiles,
    int Held,
    int Waiting,
    int Refused,
    int Removed
)
{
    public static PackView From(InstalledPack pack) =>
        new(
            pack.Manifest.Key,
            pack.Manifest.Name,
            pack.Manifest.Version,
            pack.Manifest.Author,
            pack.InstalledVersion,
            pack.InstalledAt,
            pack.HasFiles,
            pack.Counts.GetValueOrDefault(PackItemState.Given)
                + pack.Counts.GetValueOrDefault(PackItemState.Adopted),
            pack.Counts.GetValueOrDefault(PackItemState.Waiting),
            pack.Counts.GetValueOrDefault(PackItemState.Refused),
            pack.Counts.GetValueOrDefault(PackItemState.Removed)
        );
}

/// <summary>
/// The packs the hotel has, and whether the staff member may install one (the node of any one
/// section is enough to try).
/// </summary>
public sealed record PackListResponse(IReadOnlyList<PackView> Packs, bool CanInstall);

/// <summary>One pack with what the hotel holds of it, each item under what it last became.</summary>
public sealed record PackDetailResponse(PackView Pack, PackReportView Ledger);

/// <summary>
/// How a pack is installed or planned. <see cref="Choices"/> is what staff chose where the hotel
/// differs from the pack, by section and then item: true takes the pack's value, false leaves
/// the hotel's. <see cref="RoomOwner"/> names the player its rooms are built for: left out,
/// whoever was named before, and empty, the hotel's owner again. With
/// <see cref="RoomsWithoutMissingFurni"/>, a room is built without the furni the hotel lacks
/// rather than waiting for them. <see cref="CatalogParentId"/> is the catalog page a new page
/// goes under when the pack names none the hotel has, a tab when left out; with
/// <see cref="PublishCatalog"/> the catalog is published once its pages are saved, every
/// unpublished edit with them. With <see cref="Prune"/>, what it gave of a section that allows
/// it (its catalog pages) and the pack no longer has is deleted.
/// </summary>
public sealed record PackInstallRequest(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, bool>>? Choices = null,
    string? RoomOwner = null,
    bool? RoomsWithoutMissingFurni = null,
    int? CatalogParentId = null,
    bool? PublishCatalog = null,
    bool? Prune = null
)
{
    public PackInstallOptions ToOptions(PlayerId actor) =>
        new(actor)
        {
            Choices = (
                Choices ?? ImmutableDictionary<string, IReadOnlyDictionary<string, bool>>.Empty
            )
                .Where(x => x.Value is not null)
                .ToImmutableDictionary(
                    x => x.Key,
                    x => x.Value.ToImmutableDictionary(StringComparer.Ordinal),
                    StringComparer.Ordinal
                ),
            RoomOwner = RoomOwner,
            RoomsWithoutMissingFurni = RoomsWithoutMissingFurni ?? false,
            CatalogParentId = CatalogParentId,
            PublishCatalog = PublishCatalog ?? false,
            Prune = Prune ?? false,
        };
}

/// <summary>
/// A kind of content this server installs from packs, and whether the staff member may install
/// a pack that brings it and put the hotel's rows of it into a new one. The rows of one that is
/// not <see cref="Listed"/> (rooms) are not offered to choose from: a new pack is given their ids.
/// </summary>
public sealed record PackSectionInfoView(
    string Name,
    string Title,
    bool CanInstall,
    bool CanExport,
    bool Listed
);

/// <summary>The hotel's rows of one section, to choose from for a new pack.</summary>
public sealed record PackableRowsResponse(string Section, IReadOnlyList<PackableRowView> Rows);

/// <summary>
/// One row to choose: its key, what it is called where the key does not say, and the key of the
/// row it is under (a catalog page's parent).
/// </summary>
public sealed record PackableRowView(string Key, string? Name, string? Parent)
{
    public static PackableRowView From(PackableRow row) =>
        new(row.Key, row.Label.Name, row.Label.Parent);
}

/// <summary>
/// The hotel's rows of one section for a new pack: those of <see cref="Keys"/>, or all of them
/// when it is left out.
/// </summary>
public sealed record PackSelectionRequest(string Section, IReadOnlyList<string>? Keys = null);

/// <summary>What staff have chosen for a new pack so far, to see what the pack would hold.</summary>
public sealed record PackDraftRequest(IReadOnlyList<PackSelectionRequest>? Content);

/// <summary>
/// What a new pack would hold: the rows chosen with the hotel's own they use, by section in
/// install order, and what they use that the pack only names.
/// </summary>
public sealed record PackDraftResponse(
    IReadOnlyList<PackDraftSectionView> Sections,
    IReadOnlyList<string> Named
)
{
    public static PackDraftResponse From(PackDraft draft) =>
        new(
            [
                .. draft.Sections.Select(x => new PackDraftSectionView(
                    x.Section.Name,
                    x.Section.Title,
                    [
                        .. x.Rows.Select(row => new PackDraftRowView(
                            row.Row.Key,
                            row.Label.Name,
                            row.For
                        )),
                    ]
                )),
            ],
            draft.Named
        );
}

public sealed record PackDraftSectionView(
    string Name,
    string Title,
    IReadOnlyList<PackDraftRowView> Rows
);

/// <summary>One row of it; <see cref="For"/> is the row that uses it, null for one that was chosen.</summary>
public sealed record PackDraftRowView(string Key, string? Name, string? For);

/// <summary>A new pack of the hotel's own rows and what they use, answered as its zip.</summary>
public sealed record PackMakeRequest(
    string? Key,
    string? Name,
    string? Version,
    string? Author,
    IReadOnlyList<PackSelectionRequest>? Content
);
