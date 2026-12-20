using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// What furni do that Habbo's furni data does not say, as plugin content
/// (<c>content/furniture-behaviours.json</c>): a crackable's contents, a vending furni's hand
/// items, a crafting table's recipes, each by the furni's classname
/// (<see cref="FurnitureBehaviourItem"/>). A behaviour lives on the furni's definition (its
/// logic, its usage and states, a section of its extra data), so an item is given to the floor
/// definition of that name, through the furni library's own history
/// (<see cref="GamedataFurnitureService.GiveBehavioursAsync"/>), and waits while the hotel has
/// no such furni. The furni an item only names inside (a reward, an ingredient, a product) is
/// looked up when it is used, so the item is given without it. A definition made after the pack
/// was installed takes its behaviour as it is made (<see cref="FurnitureBehaviourLibrary"/>).
/// </summary>
internal sealed class FurnitureBehaviourContentSection(GamedataFurnitureService furniture)
    : JsonContentSection<FurnitureBehaviourItem>
{
    public const string NAME = "furniture-behaviours";

    public override string Name => NAME;

    public override string Title => "Furniture behaviours";

    /// <summary>After the achievements a crackable or a recipe counts towards.</summary>
    public override int Order => 80;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    /// <summary>The behaviour a value of this section says, as <see cref="IContentSection.ReadPackAsync"/> answers it.</summary>
    internal static FurnitureBehaviour BehaviourOf(string value) =>
        FurnitureBehaviour.Of(ItemOf(value));

    protected override string KeyOf(FurnitureBehaviourItem item) => item.Furni!;

    /// <summary>Whole, and written as the hotel's own definition reads back: the defaults are the behaviour's.</summary>
    protected override FurnitureBehaviourItem Normalize(FurnitureBehaviourItem item) =>
        FurnitureBehaviour.Of(item).ToItem();

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await furniture
                    .HeldBehavioursAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(x.Behaviour.ToItem(), x.Id)),
        ];

    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    ) =>
        (
            await furniture
                .MissingFloorAsync([.. items.Select(x => x.Key)], ct)
                .ConfigureAwait(false)
        ).ToImmutableDictionary(
            x => x,
            x => ImmutableArray.Create(ContentNames.Furni(x)),
            StringComparer.Ordinal
        );

    public override Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    ) =>
        furniture.GiveBehavioursAsync(
            [.. batch.Items.Select(x => (x.Key, IdOf(x.TargetId), BehaviourOf(x.Value)))],
            batch.Actor,
            batch.DryRun,
            ct
        );

    public override async Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var held = rows.Select(x => (x.Key, Id: IdOf(x.TargetId)))
            .Where(x => x.Id is not null)
            .Select(x => (x.Key, x.Id!.Value))
            .ToList();
        var taken = (
            await furniture.TakeBehavioursAsync(held, actor, dryRun, ct).ConfigureAwait(false)
        ).ToDictionary(x => x.Key, StringComparer.Ordinal);

        return
        [
            .. rows.Select(row =>
                taken.GetValueOrDefault(row.Key) ?? ContentWritten.Done(row.Key, row.TargetId)
            ),
        ];
    }
}
