using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The levels of the recycler's prize table as plugin content
/// (<c>content/recycler-levels.json</c>), by their number, saved through
/// <see cref="AdminRecyclerEditor"/>. A hotel has one level of each number, so a plugin whose
/// level 3 has other odds than the hotel's leaves the hotel's as it is. A level taken back with
/// the plugin that gave it leaves the prizes that are not that plugin's: they are kept under
/// its number and given again once the table has the level.
/// </summary>
internal sealed class RecyclerLevelContentSection(AdminRecyclerEditor editor)
    : EditorContentSection<RecyclerLevelContentItem, RecyclerLevelRequest>
{
    public const string NAME = "recycler-levels";

    public override string Name => NAME;

    public override string Title => "Recycler levels";

    /// <summary>After the furniture behaviours, and before the prizes that are of these levels.</summary>
    public override int Order => 90;

    /// <summary>The recycler is a page of the catalog, and is changed by who changes that.</summary>
    public override string InstallNode => PermissionNodes.Catalog.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CATALOG_VIEW;

    protected override string KeyOf(RecyclerLevelContentItem item) =>
        item.Level!.Value.ToString(CultureInfo.InvariantCulture);

    protected override RecyclerLevelContentItem Normalize(RecyclerLevelContentItem item)
    {
        if (item.Level is not >= 1)
            throw new ArgumentException("It has no level number.");

        if (item.Odds is null)
            throw new ArgumentException("It has no odds.");

        return item;
    }

    protected override RecyclerLevelRequest RequestOf(RecyclerLevelContentItem item) =>
        new(item.Level, item.Odds);

    protected override async Task<IReadOnlyList<(int Id, RecyclerLevelContentItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    ) =>
        [
            .. (await editor.ListAsync(ct).ConfigureAwait(false)).Levels.Select(x =>
                (x.Id, new RecyclerLevelContentItem(x.Level, x.Odds))
            ),
        ];

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<RecyclerLevelRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SaveLevelsAsync(items, actor.Name, dryRun, ct);

    protected override Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.DeleteLevelsAsync(ids, actor.Name, withPrizes: false, dryRun, ct);
}
