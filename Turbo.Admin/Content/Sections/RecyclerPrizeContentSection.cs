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
/// The recycler's prizes as plugin content (<c>content/recycler-prizes.json</c>), by their level
/// and the furni's classname, saved through <see cref="AdminRecyclerEditor"/>. A prize waits for
/// neither: it is installed under its level's number and the furni's name, and the recycler
/// gives it from the day the table has that level (the plugin's own
/// <c>recycler-levels.json</c>, another plugin's or one staff enter) and the hotel a furni
/// called that.
/// </summary>
internal sealed class RecyclerPrizeContentSection(AdminRecyclerEditor editor)
    : EditorContentSection<RecyclerPrizeContentItem, RecyclerPrizeRequest>
{
    public const string NAME = "recycler-prizes";

    public override string Name => NAME;

    public override string Title => "Recycler prizes";

    /// <summary>Right after the levels (<see cref="RecyclerLevelContentSection"/>) they are of.</summary>
    public override int Order => 91;

    /// <summary>The recycler is a page of the catalog, and is changed by who changes that.</summary>
    public override string InstallNode => PermissionNodes.Catalog.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CATALOG_VIEW;

    protected override string KeyOf(RecyclerPrizeContentItem item) =>
        string.Create(CultureInfo.InvariantCulture, $"{item.Level!.Value}:{item.Furni}");

    protected override RecyclerPrizeContentItem Normalize(RecyclerPrizeContentItem item)
    {
        var furni = (item.Furni ?? string.Empty).Trim();

        if (item.Level is not >= 1)
            throw new ArgumentException("It has no level number.");

        if (furni.Length == 0)
            throw new ArgumentException("It has no furni.");

        return new RecyclerPrizeContentItem(item.Level, furni);
    }

    protected override RecyclerPrizeRequest RequestOf(RecyclerPrizeContentItem item) =>
        new(item.Level, item.Furni);

    protected override async Task<IReadOnlyList<(int Id, RecyclerPrizeContentItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var table = await editor.ListAsync(ct).ConfigureAwait(false);

        return
        [
            .. table
                .Levels.SelectMany(x => x.Prizes)
                .Concat(table.Unlevelled)
                .Select(x => (x.Id, new RecyclerPrizeContentItem(x.Level, x.Furni))),
        ];
    }

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<RecyclerPrizeRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SavePrizesAsync(items, actor.Name, dryRun, ct);

    protected override Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.DeletePrizesAsync(ids, actor.Name, dryRun, ct);
}
