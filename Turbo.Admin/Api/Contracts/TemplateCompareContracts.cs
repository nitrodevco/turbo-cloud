using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// What taking in a waiting library of Habbo's HTML client would change of the hotel's window
/// templates: <c>change</c> is the preview's (added, updated or removed), and the rest is as
/// <see cref="AssetCompareItem"/> has it, from the hotel's bundle to the release's.
/// </summary>
public sealed record TemplateCompareItem(
    string Library,
    HabboClientTemplateChange Change,
    string Result,
    string? Problem,
    string? StampBefore,
    string? StampAfter,
    AssetCompareWindow[] Windows,
    AssetCompareEntry[] Entries,
    int EntriesChanged
)
{
    public static TemplateCompareItem From(HabboClientTemplateComparison compared) =>
        new(
            compared.Library,
            compared.Change,
            AssetCompareNames.Of(compared.Result),
            compared.Problem,
            compared.StampBefore,
            compared.StampAfter,
            [.. compared.Windows.Select(AssetCompareWindow.From)],
            [.. compared.Entries.Select(AssetCompareEntry.From)],
            compared.EntriesChanged
        );
}

/// <summary>Every library waiting, compared.</summary>
public sealed record TemplateCompareResponse(TemplateCompareItem[] Items)
{
    public static TemplateCompareResponse From(
        ImmutableArray<HabboClientTemplateComparison> comparisons
    ) => new([.. comparisons.Select(TemplateCompareItem.From)]);
}
