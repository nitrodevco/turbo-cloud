using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Pets;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Where a furni of a pack (<see cref="FurnitureContentItems"/>) names what the hotel numbers:
/// the pieces a clothing furni gives, the effect a furni puts on and the pet a product is for, in
/// its custom params, and the pets its extra data names.
/// </summary>
internal static class FurnitureContentNumbers
{
    /// <summary>The item with each of them written over by <paramref name="numbers"/>; the one given is left as it is.</summary>
    public static JsonObject Write(JsonObject item, ContentTranslation numbers)
    {
        var written = (JsonObject)item.DeepClone();

        if (
            FurnitureValues.ToText(
                written[FurnitureRecords.CUSTOM_PARAMS_KEY],
                FurnitureRecords.CUSTOM_PARAMS_KEY
            ) is
            { Length: > 0 } given
        )
        {
            var logic = written[FurnitureRecords.LOGIC_KEY]?.GetValue<string>();
            var category = (FurnitureCategory)(
                FurnitureValues.ToInt(
                    written[FurnitureRecords.SPECIAL_TYPE_KEY],
                    FurnitureRecords.SPECIAL_TYPE_KEY
                )
            );
            var ours = EffectCustomParams.Write(logic, given, effect =>
                numbers.Token(ContentNumberKind.Effect, effect)
            )!;

            if (category == FurnitureCategory.FigurePurchasableSet)
                ours = PurchasableClothing.Write(ours, piece =>
                    numbers.Token(ContentNumberKind.Piece, piece)
                );
            else if (PetProductParams.IsProduct(category, logic))
                ours = numbers.FirstField(ContentNumberKind.Pet, ours);

            written[FurnitureRecords.CUSTOM_PARAMS_KEY] = ours;
        }

        if (FurnitureContentItems.ExtraDataOf(written) is { } sections)
        {
            if (sections[PetPackageData.SECTION] is JsonObject package)
                Write(package, nameof(PetPackageData.TypeId), ContentNumberKind.Pet, numbers);

            if (sections[PetDyeData.SECTION] is JsonObject dye)
                Write(dye, nameof(PetDyeData.PetTypeIds), ContentNumberKind.Pet, numbers);

            if (sections[PetCustomPartData.SECTION] is JsonObject part)
                Write(part, nameof(PetCustomPartData.PetTypeIds), ContentNumberKind.Pet, numbers);
        }

        return written;
    }

    /// <summary>
    /// Writes over the number, or each of the numbers, a section has under
    /// <paramref name="property"/>, in whatever case it is written: a number stays one, and a name
    /// is text in its place.
    /// </summary>
    public static void Write(
        JsonObject section,
        string property,
        ContentNumberKind kind,
        ContentTranslation numbers
    )
    {
        var key = section
            .Select(x => x.Key)
            .FirstOrDefault(x => string.Equals(x, property, StringComparison.OrdinalIgnoreCase));

        if (key is null)
            return;

        section[key] = section[key] is JsonArray list
            ? new JsonArray([.. list.Select(Written)])
            : Written(section[key]);

        JsonNode? Written(JsonNode? node)
        {
            var token =
                node is not JsonValue value ? null
                : value.TryGetValue<int>(out var number)
                    ? number.ToString(CultureInfo.InvariantCulture)
                : value.TryGetValue<string>(out var text) ? text
                : null;

            if (token is null)
                return node?.DeepClone();

            var written = numbers.Token(kind, token);

            return int.TryParse(
                written,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out var ours
            )
                ? JsonValue.Create(ours)
                : JsonValue.Create(written);
        }
    }
}
