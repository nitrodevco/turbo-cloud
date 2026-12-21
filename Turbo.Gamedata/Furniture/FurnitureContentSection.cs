using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Furniture as plugin content (<c>content/furniture.json</c>, <c>docs/packs.md</c>): floor and
/// wall definitions, each by its kind and classname, with the fields a plain definition lacks
/// (<see cref="FurnitureContentItems"/>). A pack's furni are made through the furni library,
/// all of one install as one change set of its history, and the content that waited for a furni
/// is given once it is made. The bundle a furni is drawn from is an item of its own
/// (<c>content/bundles/furniture/</c>, <see cref="Assets.AssetBundleContentSection"/>), and what
/// a furni does is another (<see cref="Behaviours.FurnitureBehaviourContentSection"/>). Habbo's
/// furni come with Habbo's releases: a plugin adds furni, and is never written over one of those.
/// </summary>
internal sealed class FurnitureContentSection(GamedataFurnitureService furniture)
    : JsonContentSection<JsonObject>
{
    public const string NAME = "furniture";

    public override string Name => NAME;

    public override string Title => "Furniture";

    /// <summary>After the bundles they are drawn from, before everything that names a furni.</summary>
    public override int Order => 40;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override string KeyOf(JsonObject item) =>
        FurnitureContentItems.KeyOf(
            FurnitureContentItems.TypeOf(item),
            FurnitureContentItems.ClassNameOf(item)
        );

    /// <summary>Whole, and written as the hotel's own definition reads back: only what a plain definition lacks.</summary>
    protected override JsonObject Normalize(JsonObject item) =>
        FurnitureContentItems.Of(FurnitureContentItems.Definition(item));

    protected override IEnumerable<string> Brings(JsonObject item) =>
        [ContentNames.Furni(FurnitureContentItems.ClassNameOf(item))];

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await furniture
                    .HeldDefinitionsAsync(
                        lookup is null
                            ? null
                            :
                            [
                                .. lookup
                                    .Keys.Select(FurnitureContentItems.Named)
                                    .OfType<(ProductType, string)>(),
                            ],
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(FurnitureContentItems.Of(x), x.Id)),
        ];

    public override Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    ) =>
        furniture.GiveDefinitionsAsync(
            [.. batch.Items.Select(x => (x.Key, IdOf(x.TargetId), ItemOf(x.Value)))],
            batch.Actor,
            batch.DryRun,
            ct
        );

    public override Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => RemoveByIdAsync(rows, held => furniture.TakeDefinitionsAsync(held, actor, dryRun, ct));

    /// <summary>A furni sold or given as a prize only by what goes before it is free to go.</summary>
    public override Task<ImmutableArray<ContentWritten>> PlanRemovalAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        IReadOnlySet<string> leaving,
        CancellationToken ct
    ) =>
        RemoveByIdAsync(rows, held =>
            furniture.TakeDefinitionsAsync(held, actor, dryRun: true, ct, leaving)
        );
}
