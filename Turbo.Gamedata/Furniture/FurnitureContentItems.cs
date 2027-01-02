using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// A definition as pack content holds it (<c>content/furniture.json</c>): its kind, its
/// classname, and each field that is not a plain definition's (<see cref="FurnitureRecords.Blank"/>),
/// by its furnidata key. A field left out is the plain definition's, so a field the server
/// learns later leaves every item written before it as it was. The extra data is an object of
/// its sections, without the one its logic's behaviour is in: that is the furniture behaviours
/// section's to give (<see cref="FurnitureBehaviourContentSection"/>).
/// </summary>
internal static class FurnitureContentItems
{
    public const string TYPE_KEY = "type";
    public const string EXTRA_DATA_KEY = "extradata";

    /// <summary>The kind an item is of.</summary>
    public static ProductType TypeOf(JsonObject item) =>
        PackFurniture.TypeOf(item[TYPE_KEY]?.GetValue<string>()) ?? ProductType.Floor;

    /// <summary>The classname an item names.</summary>
    public static string ClassNameOf(JsonObject item) =>
        item[FurnitureRecords.CLASS_NAME_KEY]!.GetValue<string>();

    /// <summary>The definition as an item.</summary>
    public static JsonObject Of(FurnitureDefinitionEntity definition)
    {
        var isWall = definition.ProductType == ProductType.Wall;
        var plain = Plain(definition.ProductType, definition.Name);
        var item = new JsonObject
        {
            [TYPE_KEY] = PackFurniture.NameOf(definition.ProductType),
            [FurnitureRecords.CLASS_NAME_KEY] = definition.Name,
        };

        foreach (var field in FurnitureFields.All)
        {
            if (
                !field.AppliesTo(isWall)
                || field.Key is FurnitureRecords.CLASS_NAME_KEY or FurnitureRecords.SPRITE_ID_KEY
            )
                continue;

            if (field.Key == EXTRA_DATA_KEY)
            {
                if (OwnSections(definition) is { Count: > 0 } sections)
                    item[EXTRA_DATA_KEY] = sections;

                continue;
            }

            var value = field.Read(definition);

            if (!FurnitureField.Same(value, field.Read(plain)))
                item[field.Key] = value;
        }

        return item;
    }

    /// <summary>
    /// The definition an item says: a plain one of its kind and classname, with the item's
    /// fields. Throws <see cref="ArgumentException"/>, saying why, for an item without a
    /// classname, a key a definition of its kind does not hold, or a value its field can't take.
    /// </summary>
    public static FurnitureDefinitionEntity Definition(JsonObject item)
    {
        var fields = (JsonObject)item.DeepClone();

        fields.Remove(TYPE_KEY, out var kind);
        fields.Remove(EXTRA_DATA_KEY, out var extraData);

        var type = kind is null
            ? ProductType.Floor
            : PackFurniture.TypeOf(
                kind.GetValueKind() == JsonValueKind.String ? kind.GetValue<string>() : null
            )
                ?? throw new ArgumentException(
                    $"Its {TYPE_KEY} is {PackFurniture.FLOOR} or {PackFurniture.WALL}."
                );

        if (fields.ContainsKey(FurnitureRecords.SPRITE_ID_KEY))
            throw new ArgumentException(
                $"It names an {FurnitureRecords.SPRITE_ID_KEY}: the hotel gives a pack's furni their numbers."
            );

        if (extraData is not (null or JsonObject))
            throw new ArgumentException($"Its {EXTRA_DATA_KEY} is an object of named sections.");

        Dictionary<string, JsonNode?> values;

        try
        {
            values = GamedataFurnitureService.Checked(fields, type);
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException(MessageOf(ex));
        }

        if (
            !values.Remove(FurnitureRecords.CLASS_NAME_KEY, out var name)
            || name?.GetValue<string>() is not { Length: > 0 } className
        )
            throw new ArgumentException("It has no classname.");

        var definition = Plain(type, className);

        foreach (var (key, value) in values)
            FurnitureFields.ByKey[key].Write(definition, value);

        definition.ExtraData = extraData is JsonObject { Count: > 0 } sections
            ? InOrder(sections).ToJsonString()
            : null;

        return definition;
    }

    /// <summary>
    /// The extra data a definition holds once it is given <paramref name="item"/>'s: the item's
    /// sections, and beside them the section its logic's behaviour is in, which no item says.
    /// </summary>
    public static string? ExtraDataWith(FurnitureDefinitionEntity definition, JsonObject? item)
    {
        var sections = item is null ? [] : (JsonObject)item.DeepClone();

        if (
            FurnitureBehaviour.SectionOf(definition.Logic) is { } section
            && Sections(definition.ExtraData)[section] is { } behaviour
        )
            sections[section] = behaviour.DeepClone();

        return sections.Count == 0 ? null : InOrder(sections).ToJsonString();
    }

    /// <summary>
    /// What the hotel holds of a furni on which a pack's behaviour is, as <paramref name="said"/>,
    /// a pack's item of it, sees it: the fields the behaviour gives are as that item has them, when
    /// it says no logic or the behaviour's own. An item that says another logic wants the furni to
    /// run that one, and sees what the hotel holds.
    /// </summary>
    public static JsonObject LeavingItsBehaviour(JsonObject held, JsonObject said)
    {
        var logic = LogicOf(held);

        if (!FurnitureBehaviours.MayTake(LogicOf(said), logic))
            return held;

        var given = FurnitureBehaviour.FieldsOf(logic);
        var seen = new JsonObject
        {
            [TYPE_KEY] = held[TYPE_KEY]?.DeepClone(),
            [FurnitureRecords.CLASS_NAME_KEY] = held[FurnitureRecords.CLASS_NAME_KEY]?.DeepClone(),
        };

        // In the order Of writes them, so two that say the same are the same value.
        foreach (var key in FurnitureFields.All.Select(x => x.Key).Where(x => !seen.ContainsKey(x)))
            if ((given.Contains(key) ? said : held)[key] is { } value)
                seen[key] = value.DeepClone();

        return seen;
    }

    private static string LogicOf(JsonObject item) =>
        item[FurnitureRecords.LOGIC_KEY]?.GetValue<string>() ?? string.Empty;

    /// <summary>Whether two extra datas hold the same sections, however each is written.</summary>
    public static bool SameExtraData(string? a, string? b) =>
        InOrder(Sections(a)).ToJsonString() == InOrder(Sections(b)).ToJsonString();

    /// <summary>The sections of an item's extra data; null for an item without any.</summary>
    public static JsonObject? ExtraDataOf(JsonObject item) => item[EXTRA_DATA_KEY] as JsonObject;

    /// <summary>A definition of the kind before any field is given: what an item's left out fields are.</summary>
    private static FurnitureDefinitionEntity Plain(ProductType type, string className) =>
        FurnitureRecords.Blank(type, 0, className, DefaultFurnitureLogic.For(type));

    /// <summary>The definition's extra data without its behaviour's section, its sections in order.</summary>
    private static JsonObject OwnSections(FurnitureDefinitionEntity definition)
    {
        var sections = Sections(definition.ExtraData);

        if (FurnitureBehaviour.SectionOf(definition.Logic) is { } section)
            sections.Remove(section);

        return InOrder(sections);
    }

    /// <summary>Extra data's sections; none for extra data that is no JSON object.</summary>
    private static JsonObject Sections(string? extraData)
    {
        try
        {
            return JsonNode.Parse(extraData ?? string.Empty) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The sections by name, so two extra datas that say the same are the same value.</summary>
    private static JsonObject InOrder(JsonObject sections) =>
        new(
            sections
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => KeyValuePair.Create(x.Key, x.Value?.DeepClone()))
        );

    /// <summary>What an argument error says, without the parameter it names: an item has fields, not parameters.</summary>
    private static string MessageOf(ArgumentException ex)
    {
        var named = $" (Parameter '{ex.ParamName}')";

        return ex.ParamName is not null && ex.Message.EndsWith(named, StringComparison.Ordinal)
            ? ex.Message[..^named.Length]
            : ex.Message;
    }
}
