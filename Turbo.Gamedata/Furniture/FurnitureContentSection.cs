using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Furniture as pack content (<c>content/furniture.json</c>, <c>docs/packs.md</c>): floor and
/// wall definitions, each by its kind and classname, with the fields a plain definition lacks
/// (<see cref="FurnitureContentItems"/>). A pack's furni are made through the furni library,
/// all of one install as one change set of its history, and the content that waited for a furni
/// is given once it is made. The bundle a furni is drawn from is an item of its own
/// (<c>content/bundles/furniture/</c>, <see cref="Assets.AssetBundleContentSection"/>), and what
/// a furni does is another (<see cref="Behaviours.FurnitureBehaviourContentSection"/>). Habbo's
/// furni come with Habbo's releases: a pack adds furni, and is never written over one of those.
/// A furni that names clothing, an effect or a pet of the hotel's own names it in braces
/// (<see cref="FurnitureContentNumbers"/>), and waits while the hotel has nothing of that name.
/// </summary>
internal sealed class FurnitureContentSection(
    GamedataFurnitureService furniture,
    IContentNumbers numbers
) : JsonContentSection<JsonObject>
{
    public const string NAME = PackFurniture.SECTION;

    public override string Name => NAME;

    public override string Title => "Furniture";

    /// <summary>After the bundles they are drawn from, before everything that names a furni.</summary>
    public override int Order => 40;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override string KeyOf(JsonObject item) =>
        PackFurniture.KeyOf(
            FurnitureContentItems.TypeOf(item),
            FurnitureContentItems.ClassNameOf(item)
        );

    /// <summary>Whole, and written as the hotel's own definition reads back: only what a plain definition lacks.</summary>
    protected override JsonObject Normalize(JsonObject item) =>
        FurnitureContentNumbers.Write(
            FurnitureContentItems.Of(FurnitureContentItems.Definition(item)),
            ContentNumbers.Tidy()
        );

    protected override IEnumerable<string> Brings(JsonObject item) =>
        [ContentNames.Furni(FurnitureContentItems.ClassNameOf(item))];

    /// <summary>The bundle that draws it, what it does, and the clothing, effect and pets it names.</summary>
    protected override IEnumerable<ContentUse> Uses(JsonObject item)
    {
        var className = FurnitureContentItems.ClassNameOf(item);

        yield return ContentUse.Bundle(
            PackBundles.FURNITURE,
            FurnitureAssetNames.BundleNameOf(className)
        );

        if (FurnitureContentItems.TypeOf(item) == ProductType.Floor)
            yield return ContentUse.Behaviour(className);

        foreach (
            var use in ContentUse.Numbered(numbers => FurnitureContentNumbers.Write(item, numbers))
        )
            yield return use;
    }

    protected override ContentLabel LabelOf(JsonObject item) =>
        new(
            FurnitureValues.ToText(item[FurnitureRecords.NAME_KEY], FurnitureRecords.NAME_KEY)
                is { Length: > 0 } name
                ? name
                : null
        );

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var toPack = (await numbers.ReadAsync(ct).ConfigureAwait(false)).ToPack();
        var behaviours = await furniture.BehavioursAsync(ct).ConfigureAwait(false);

        return
        [
            .. (
                await furniture
                    .HeldDefinitionsAsync(
                        lookup is null
                            ? null
                            :
                            [
                                .. lookup
                                    .Keys.Select(PackFurniture.Named)
                                    .OfType<(ProductType, string)>(),
                            ],
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x =>
                RowOf(FurnitureContentNumbers.Write(FurnitureContentItems.Of(x), toPack), x.Id) with
                {
                    SharedWith = behaviours.IsOn(x) ? FurnitureBehaviourContentSection.NAME : null,
                }
            ),
        ];
    }

    /// <summary>
    /// Without what a pack's behaviour gave the furni, where the item leaves that to it
    /// (<see cref="FurnitureContentItems.LeavingItsBehaviour"/>).
    /// </summary>
    public override string ValueFor(ContentRow row, ContentItem item) =>
        row.SharedWith is null
            ? row.Value
            : ValueOf(
                FurnitureContentItems.LeavingItsBehaviour(ItemOf(row.Value), ItemOf(item.Value))
            );

    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        var held = await numbers.ReadAsync(ct).ConfigureAwait(false);
        var missing = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(
            StringComparer.Ordinal
        );

        foreach (var item in items)
        {
            var toHotel = held.ToHotel();

            FurnitureContentNumbers.Write(ItemOf(item.Value), toHotel);

            if (!toHotel.Missing.IsEmpty)
                missing[item.Key] = toHotel.Missing;
        }

        return missing.ToImmutable();
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var held = await numbers.ReadAsync(ct).ConfigureAwait(false);

        return await GiveAsync(
                batch,
                held,
                (value, toHotel) => FurnitureContentNumbers.Write(ItemOf(value), toHotel),
                given => furniture.GiveDefinitionsAsync(given, batch.Actor, batch.DryRun, ct)
            )
            .ConfigureAwait(false);
    }
}
