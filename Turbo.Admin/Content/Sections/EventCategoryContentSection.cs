using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Api.Contracts;
using Turbo.Primitives.Packs;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The navigator's event categories as pack content (<c>content/event-categories.json</c>), by
/// number, saved through <see cref="AdminNavigatorEditor"/>.
/// </summary>
/// <remarks>
/// By number and not by name, unlike the other navigator sections: the client never shows an
/// event category's name. It titles one by the text of its number, so the number a category has
/// in the hotel is the row's id, and a pack's category takes the number it names when the
/// hotel has none there.
/// </remarks>
internal sealed class EventCategoryContentSection(AdminNavigatorEditor editor)
    : EditorContentSection<EventCategoryContentItem, NavigatorEventCategoryRequest>
{
    public override string Name => "event-categories";

    public override string Title => "Event categories";

    public override int Order => 32;

    protected override string KeyOf(EventCategoryContentItem item) =>
        item.Number!.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The text the client titles it by.</summary>
    protected override IEnumerable<ContentUse> Uses(EventCategoryContentItem item) =>
        [ContentUse.Text($"navigator.searchcode.title.eventcategory__{KeyOf(item)}")];

    protected override ContentLabel LabelOf(EventCategoryContentItem item) => new(item.Name);

    protected override EventCategoryContentItem Normalize(EventCategoryContentItem item) =>
        new(
            item.Number is >= 1 and var number
                ? number
                : throw new ArgumentException("It has no number, which is 1 or more."),
            (item.Name ?? string.Empty).Trim() is { Length: > 0 } name
                ? name
                : throw new ArgumentException("It has no name."),
            item.Visible ?? true
        );

    protected override NavigatorEventCategoryRequest RequestOf(EventCategoryContentItem item) =>
        new(item.Name, item.Visible, item.Number);

    protected override async Task<IReadOnlyList<(int Id, EventCategoryContentItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    ) =>
        [
            .. (await editor.GetAsync(ct).ConfigureAwait(false)).EventCategories.Select(x =>
                (x.Id, new EventCategoryContentItem(x.Id, x.Name, x.Visible))
            ),
        ];

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<NavigatorEventCategoryRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SaveEventCategoriesAsync(items, dryRun, ct);
}
