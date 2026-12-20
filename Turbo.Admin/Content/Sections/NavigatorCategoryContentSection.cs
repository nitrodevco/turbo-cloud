using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Api.Contracts;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The navigator's room categories as plugin content (<c>content/navigator-categories.json</c>),
/// by name, saved through <see cref="AdminNavigatorEditor"/>. A category rooms are in is not
/// taken back with its plugin.
/// </summary>
internal sealed class NavigatorCategoryContentSection(AdminNavigatorEditor editor)
    : EditorContentSection<NavigatorCategoryContentItem, NavigatorFlatCategoryRequest>
{
    public override string Name => "navigator-categories";

    public override string Title => "Room categories";

    public override int Order => 31;

    protected override string KeyOf(NavigatorCategoryContentItem item) => item.Name!;

    protected override NavigatorCategoryContentItem Normalize(NavigatorCategoryContentItem item) =>
        new(
            (item.Name ?? string.Empty).Trim() is { Length: > 0 } name
                ? name
                : throw new ArgumentException("It has no name."),
            item.Visible ?? true,
            item.StaffOnly ?? false,
            item.MinRank ?? 1,
            Optional(item.RequiredNode),
            item.Order ?? 0,
            item.Automatic ?? false,
            Optional(item.AutomaticCategory),
            Optional(item.GlobalCategory)
        );

    protected override NavigatorFlatCategoryRequest RequestOf(NavigatorCategoryContentItem item) =>
        new(
            item.Name,
            item.Visible,
            item.StaffOnly,
            item.MinRank,
            item.RequiredNode,
            item.Order,
            item.Automatic,
            item.AutomaticCategory,
            item.GlobalCategory
        );

    protected override async Task<
        IReadOnlyList<(int Id, NavigatorCategoryContentItem Item)>
    > RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    ) =>
        [
            .. (await editor.GetAsync(ct).ConfigureAwait(false)).FlatCategories.Select(x =>
                (
                    x.Id,
                    new NavigatorCategoryContentItem(
                        x.Name,
                        x.Visible,
                        x.StaffOnly,
                        x.MinRank,
                        Optional(x.RequiredNode),
                        x.OrderNum,
                        x.Automatic,
                        Optional(x.AutomaticCategory),
                        Optional(x.GlobalCategory)
                    )
                )
            ),
        ];

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<NavigatorFlatCategoryRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SaveFlatCategoriesAsync(items, dryRun, ct);

    protected override Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.DeleteFlatCategoriesAsync(ids, dryRun, ct);

    private static string? Optional(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
