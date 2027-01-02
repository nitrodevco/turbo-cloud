using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// One item of <c>content/furniture-behaviours.json</c>: what the floor furni called
/// <see cref="Furni"/> does that Habbo's furni data does not say. It holds exactly one of
/// <see cref="Crackable"/>, <see cref="Vending"/> and <see cref="Crafting"/>, written as the
/// definition's extra data section of that name is (<see cref="CrackableData"/>,
/// <see cref="VendingMachineData"/>, <see cref="CraftingData"/>), and that one says which logic
/// the furni runs.
/// </summary>
internal sealed record FurnitureBehaviourItem
{
    /// <summary>The furni's classname, exactly: a colour variant (<c>rare_icecream*3</c>) has an item of its own.</summary>
    public string? Furni { get; init; }

    /// <summary>
    /// Who may use it. A crackable's is <see cref="FurnitureUsageType.Controller"/> and a vending
    /// furni's <see cref="FurnitureUsageType.Everybody"/> when the item does not say; a crafting
    /// table takes none.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<FurnitureUsageType>))]
    public FurnitureUsageType? Usage { get; init; }

    /// <summary>How many states a crackable draws, the last one its opening. Only a crackable has it.</summary>
    public int? States { get; init; }

    public JsonObject? Crackable { get; init; }

    public JsonObject? Vending { get; init; }

    public JsonObject? Crafting { get; init; }
}
