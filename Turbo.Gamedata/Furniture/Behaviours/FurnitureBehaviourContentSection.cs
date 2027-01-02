using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// What furni do that Habbo's furni data does not say, as pack content
/// (<c>content/furniture-behaviours.json</c>): a crackable's contents, a vending furni's hand
/// items, a crafting table's recipes, each by the furni's classname
/// (<see cref="FurnitureBehaviourItem"/>). A behaviour lives on the furni's definition (its
/// logic, its usage and states, a section of its extra data), so an item is given to the floor
/// definition of that name, through the furni library's own history
/// (<see cref="GamedataFurnitureService.GiveBehavioursAsync"/>), and waits while the hotel has
/// no such furni. The furni an item only names inside (a reward, an ingredient, a product) is
/// looked up when it is used, so the item is given without it. An effect of the hotel's own that
/// a crackable takes is named in braces (<see cref="FurnitureBehaviourEffects"/>) and has to be
/// there, since the definition holds its number. A definition made after the pack
/// was installed takes its behaviour as it is made (<see cref="FurnitureBehaviourLibrary"/>).
/// </summary>
internal sealed class FurnitureBehaviourContentSection(
    GamedataFurnitureService furniture,
    IContentNumbers numbers
) : JsonContentSection<FurnitureBehaviourItem>
{
    public const string NAME = ContentSections.FURNITURE_BEHAVIOURS;

    public override string Name => NAME;

    public override string Title => "Furniture behaviours";

    /// <summary>After the achievements a crackable or a recipe counts towards.</summary>
    public override int Order => 80;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    /// <summary>
    /// The behaviour a value of this section says, as <see cref="IContentSection.ReadPackAsync"/>
    /// answers it, its effects in the numbers <paramref name="toHotel"/> writes.
    /// </summary>
    internal static FurnitureBehaviour BehaviourOf(string value, ContentTranslation toHotel) =>
        FurnitureBehaviour.Of(
            FurnitureBehaviourEffects.Write(
                FurnitureBehaviourEffects.Write(ItemOf(value), toHotel),
                NoneForAName
            )
        );

    /// <summary>No effect where the hotel has none of the name: what takes it says so and uses no such behaviour.</summary>
    private static ContentTranslation NoneForAName =>
        new((_, token) => ContentNumberTable.NameIn(token) is null ? token : "0");

    protected override string KeyOf(FurnitureBehaviourItem item) => item.Furni!;

    /// <summary>Whole, and written as the hotel's own definition reads back: the defaults are the behaviour's.</summary>
    protected override FurnitureBehaviourItem Normalize(FurnitureBehaviourItem item) =>
        FurnitureBehaviourEffects.Whole(item);

    /// <summary>The furni that does it, the furni it may give, take or make, and the effects it takes.</summary>
    protected override IEnumerable<ContentUse> Uses(FurnitureBehaviourItem item) =>
        [
            ContentUse.Furni(item.Furni!, ProductType.Floor),
            .. OthersOf(item).Select(x => ContentUse.Furni(x)),
            .. ContentUse.Numbered(numbers => FurnitureBehaviourEffects.Write(item, numbers)),
        ];

    /// <summary>The furni the item names inside; none for a section its logic can't read, which the hotel may hold.</summary>
    private static IEnumerable<string> OthersOf(FurnitureBehaviourItem item)
    {
        try
        {
            return FurnitureBehaviour
                .Of(FurnitureBehaviourEffects.Write(item, NoneForAName))
                .Others()
                .Distinct(StringComparer.Ordinal);
        }
        catch (ArgumentException)
        {
            return [];
        }
    }

    /// <summary>A furni that does what the server knows Habbo's to do, with nothing of it changed.</summary>
    public override bool IsBuiltIn(ContentRow row) =>
        FurnitureBehaviourSet.HabbosOf(row.Key) is { } habbos
        && ValueOf(habbos.ToItem()) == row.Value;

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var toPack = (await numbers.ReadAsync(ct).ConfigureAwait(false)).ToPack();

        return
        [
            .. (
                await furniture
                    .HeldBehavioursAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x =>
                RowOf(FurnitureBehaviourEffects.Write(x.Behaviour.ToItem(), toPack), x.Id)
            ),
        ];
    }

    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        var furni = await furniture
            .MissingFloorAsync([.. items.Select(x => x.Key)], ct)
            .ConfigureAwait(false);
        var held = await numbers.ReadAsync(ct).ConfigureAwait(false);
        var missing = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(
            StringComparer.Ordinal
        );

        foreach (var item in items)
        {
            var toHotel = held.ToHotel();

            FurnitureBehaviourEffects.Write(ItemOf(item.Value), toHotel);

            ImmutableArray<string> names = furni.Contains(item.Key)
                ? [ContentNames.Furni(item.Key), .. toHotel.Missing]
                : toHotel.Missing;

            if (!names.IsEmpty)
                missing[item.Key] = names;
        }

        return missing.ToImmutable();
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var held = await numbers.ReadAsync(ct).ConfigureAwait(false);

        return await GiveAsync(batch, held, BehaviourOf, given =>
                furniture.GiveBehavioursAsync(given, batch.Actor, batch.DryRun, ct)
            )
            .ConfigureAwait(false);
    }
}
