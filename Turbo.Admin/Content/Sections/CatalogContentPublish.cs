using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// How the catalog's sections end an install: with one publish, when staff asked for it. The
/// pages' section and the front page's both end with this, and the second finds nothing left
/// to put live.
/// </summary>
internal static class CatalogContentPublish
{
    public static async Task PublishInstalledAsync(
        this ICatalogEditService catalog,
        ContentActor actor,
        PluginContentOptions options,
        CancellationToken ct
    )
    {
        if (options.PublishCatalog && catalog.UnpublishedChanges > 0)
            await catalog.PublishAsync(actor.Player, ct).ConfigureAwait(false);
    }
}
