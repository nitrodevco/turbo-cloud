using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Admin.Assets;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The client's image library as pack content: any file of <c>content/c_images/</c>, at the path
/// Habbo's library has it - a badge (<c>album1584/ACH_Login1.gif</c>), a catalog page's header
/// (<c>catalogue/spring.gif</c>), the hotel view's, quests', notices' and every other picture. The
/// catalog's are changed with the catalog's node, as on its own page.
/// </summary>
internal sealed class ImageContentSection(AssetFiles files, IAssetBundleStore store)
    : AssetFileContentSection(files, store)
{
    public const string NAME = ContentSections.IMAGES;

    public override string Name => NAME;

    public override string Title => "Pictures";

    /// <summary>Before what shows them: achievements their badges', catalog pages their headers.</summary>
    public override int Order => 37;

    public override ImmutableArray<string> InstallNodes =>
        [PermissionNodes.Gamedata.MANAGE, PermissionNodes.Catalog.MANAGE];

    protected override IReadOnlyList<AssetBundleKind> Kinds => ImageLibraryPaths.KINDS;

    public override ImmutableArray<string> InstallNodesOf(string folder) =>
        [
            .. PathsIn(folder)
                .Select(x => IsCatalogs(OwnerOf(x).Kind))
                .Distinct()
                .Select(catalogs =>
                    catalogs ? PermissionNodes.Catalog.MANAGE : PermissionNodes.Gamedata.MANAGE
                ),
        ];

    /// <summary>A badge's picture is what an achievement that awards it waits for.</summary>
    public override ImmutableArray<string> Brings(ContentItem item)
    {
        var (kind, name) = OwnerOf(item.Key);

        return AssetFiles.BadgeOf(kind, name) is { } code ? [ContentNames.BadgePicture(code)] : [];
    }

    protected override (AssetBundleKind Kind, string Name) OwnerOf(string path) =>
        ImageLibraryPaths.OwnerOf(path);

    private static bool IsCatalogs(AssetBundleKind kind) =>
        kind is AssetBundleKind.CatalogImage or AssetBundleKind.CatalogIcon;
}
