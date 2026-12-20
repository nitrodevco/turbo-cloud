using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Players;

namespace Turbo.Database.Entities.Room;

/// <summary>
/// One virtual wired item of a room: a wired box, antenna or Link that runs there without a
/// furni being placed. It is no furniture row: nobody holds it, and it is in no inventory. Its
/// id is from the virtual band and unique within its room; its stack's id is negative, and its place in
/// the stack is the order its boxes are read in.
/// </summary>
[Table("room_virtual_wired_items")]
[PrimaryKey(nameof(RoomEntityId), nameof(ItemId))]
public class RoomVirtualWiredItemEntity
{
    [Column("room_id")]
    public required int RoomEntityId { get; set; }

    [Column("item_id")]
    public required int ItemId { get; set; }

    [Column("stack_id")]
    public required int StackId { get; set; }

    [Column("position")]
    public required int Position { get; set; }

    [Column("definition_id")]
    public required int FurnitureDefinitionEntityId { get; set; }

    /// <summary>Who added it; their wired rights are what it was saved under.</summary>
    [Column("player_id")]
    public required int PlayerEntityId { get; set; }

    [Column("extra_data", TypeName = "longtext")]
    public string? ExtraData { get; set; }

    [ForeignKey(nameof(RoomEntityId))]
    public RoomEntity? RoomEntity { get; set; }

    [ForeignKey(nameof(FurnitureDefinitionEntityId))]
    public FurnitureDefinitionEntity? FurnitureDefinitionEntity { get; set; }

    [ForeignKey(nameof(PlayerEntityId))]
    public PlayerEntity? PlayerEntity { get; set; }
}
