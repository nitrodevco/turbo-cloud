using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// One item of a plugin's content and what an install does with it. <see cref="Outcome"/> is
/// <c>given</c>, <c>adopted</c>, <c>kept</c>, <c>waiting</c>, <c>refused</c>, <c>removed</c>,
/// <c>updated</c> or <c>unchanged</c>; <see cref="Missing"/> is what a waiting item names that
/// the hotel lacks, and <see cref="Reason"/> why one was refused or kept.
/// </summary>
public sealed record PluginContentItemView(
    string Key,
    string Outcome,
    string? TargetId,
    IReadOnlyList<string> Missing,
    string? Reason
)
{
    public static PluginContentItemView From(PluginContentItemReport item) =>
        new(
            item.Key,
            OutcomeName(item.Outcome),
            item.TargetId,
            item.Missing.IsDefault ? [] : [.. item.Missing],
            item.Reason
        );

    public static string OutcomeName(PluginContentOutcome outcome) =>
        outcome switch
        {
            PluginContentOutcome.Given => "given",
            PluginContentOutcome.Adopted => "adopted",
            PluginContentOutcome.Kept => "kept",
            PluginContentOutcome.Waiting => "waiting",
            PluginContentOutcome.Refused => "refused",
            PluginContentOutcome.Removed => "removed",
            PluginContentOutcome.Updated => "updated",
            PluginContentOutcome.Dropped => "dropped",
            PluginContentOutcome.Pruned => "pruned",
            _ => "unchanged",
        };
}

/// <summary>An item of a section's file that could not be read, and why.</summary>
public sealed record PluginContentFaultView(string Item, string Why);

/// <summary>
/// One section of a plugin's content: its items, the ones that could not be read, and
/// <see cref="Error"/> when the whole section could not be installed.
/// </summary>
public sealed record PluginContentSectionView(
    string Section,
    string Title,
    IReadOnlyList<PluginContentItemView> Items,
    IReadOnlyList<PluginContentFaultView> Faults,
    string? Error
)
{
    public static PluginContentSectionView From(PluginContentSectionReport section) =>
        new(
            section.Section,
            section.Title,
            [.. section.Items.Select(PluginContentItemView.From)],
            [.. section.Faults.Select(x => new PluginContentFaultView(x.Item, x.Why))],
            section.Error
        );
}

/// <summary>
/// What installing a plugin's content does, section by section: a plan, what an install did, or
/// what the hotel holds of the plugin now. <see cref="Summary"/> says it in a line.
/// <see cref="RoomOwner"/> is the player its rooms are built for, as staff named them; null for
/// the hotel's owner.
/// </summary>
public sealed record PluginContentReportView(
    string PluginKey,
    string? Version,
    string Summary,
    IReadOnlyList<PluginContentSectionView> Sections,
    string? RoomOwner
)
{
    public static PluginContentReportView From(PluginContentReport report) =>
        new(
            report.PluginKey,
            report.Version,
            report.Summary(),
            [.. report.Sections.Select(PluginContentSectionView.From)],
            report.RoomOwner
        );
}

/// <summary>
/// A plugin's content in the hotel: what the hotel holds of it (<see cref="Ledger"/>, whose
/// version is the one last installed), the sections its folder brings now, and the plugin's
/// version, so the panel can tell content that was never installed or is behind.
/// </summary>
public sealed record PluginContentStatusView(
    PluginContentReportView Ledger,
    IReadOnlyList<string> Brings,
    string? Version
)
{
    public static PluginContentStatusView From(PluginContentStatus status) =>
        new(PluginContentReportView.From(status.Ledger), [.. status.Brings], status.Version);
}

/// <summary>
/// Installs a plugin's content from its folder again, as its Retry does. With
/// <see cref="Overwrite"/>, rows the hotel keeps as its own take the plugin's values; with
/// <see cref="DryRun"/> nothing is written and the answer is the plan.
/// <see cref="RoomOwner"/> names the player its rooms are built for: left out, whoever was
/// named before, and empty, the hotel's owner again. With
/// <see cref="RoomsWithoutMissingFurni"/>, a room is built without the furni the hotel lacks
/// rather than waiting for them. <see cref="CatalogParentId"/> is the catalog page a new page
/// goes under when its pack names none the hotel has, a tab when left out; with
/// <see cref="PublishCatalog"/> the catalog is published once its pages are saved, every
/// unpublished edit with them. With <see cref="Prune"/>, what it gave of a section that allows
/// it (its catalog pages) and its pack no longer has is deleted.
/// </summary>
public sealed record PluginContentRequest(
    bool? Overwrite,
    bool? DryRun,
    string? RoomOwner = null,
    bool? RoomsWithoutMissingFurni = null,
    int? CatalogParentId = null,
    bool? PublishCatalog = null,
    bool? Prune = null
);

/// <summary>
/// A kind of content this server installs from plugins, and whether the staff member may install
/// a plugin that brings it and put the hotel's rows of it into a new plugin. The rows of one
/// that is not <see cref="Listed"/> (rooms) are not offered to choose from: a new plugin is
/// given their ids.
/// </summary>
public sealed record PluginContentSectionInfoView(
    string Name,
    string Title,
    bool CanInstall,
    bool CanExport,
    bool Listed
);

/// <summary>The keys of the hotel's rows of one section, to choose from for a new plugin.</summary>
public sealed record PluginContentKeysResponse(string Section, IReadOnlyList<string> Keys);
