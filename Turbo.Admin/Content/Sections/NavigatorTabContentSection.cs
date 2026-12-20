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
/// The navigator's tabs as plugin content (<c>content/navigator-tabs.json</c>), by search code,
/// saved through <see cref="AdminNavigatorEditor"/>.
/// </summary>
internal sealed class NavigatorTabContentSection(AdminNavigatorEditor editor)
    : EditorContentSection<NavigatorTabContentItem, NavigatorContextRequest>
{
    public override string Name => "navigator-tabs";

    public override string Title => "Navigator tabs";

    public override int Order => 30;

    protected override string KeyOf(NavigatorTabContentItem item) => item.SearchCode!;

    protected override NavigatorTabContentItem Normalize(NavigatorTabContentItem item) =>
        new(
            (item.SearchCode ?? string.Empty).Trim() is { Length: > 0 } code
                ? code
                : throw new ArgumentException("It has no search code."),
            item.Visible ?? true,
            item.Order ?? 0
        );

    protected override NavigatorContextRequest RequestOf(NavigatorTabContentItem item) =>
        new(item.SearchCode, item.Visible, item.Order);

    protected override async Task<IReadOnlyList<(int Id, NavigatorTabContentItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    ) =>
        [
            .. (await editor.GetAsync(ct).ConfigureAwait(false)).Contexts.Select(x =>
                (x.Id, new NavigatorTabContentItem(x.SearchCode, x.Visible, x.OrderNum))
            ),
        ];

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<NavigatorContextRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SaveContextsAsync(items, dryRun, ct);

    protected override Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.DeleteContextsAsync(ids, dryRun, ct);
}
