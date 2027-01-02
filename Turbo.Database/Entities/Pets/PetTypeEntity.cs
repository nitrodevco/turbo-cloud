using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Assets;

namespace Turbo.Database.Entities.Pets;

/// <summary>
/// A pet type the hotel has. Its id is the type's number: its place in the client's list of pet
/// types (<c>renderer.petTypes</c>), which every pet, breed and pet product names it by. It is
/// chosen when the row is made (the place the type arrives with when no type has it, else the
/// next free one) and never generated.
/// </summary>
[Table("pet_types")]
[Index(nameof(Library))]
[Index(nameof(HabboId), IsUnique = true)]
public class PetTypeEntity : TurboEntity
{
    /// <summary>
    /// The pet bundle that draws it (<see cref="AssetBundleEntity.Name"/>). One library may draw
    /// several types: Habbo's gnome is types 26 and 27.
    /// </summary>
    [Column("library")]
    [MaxLength(AssetBundleEntity.NAME_MAX_LENGTH)]
    public required string Library { get; set; }

    /// <summary>
    /// Habbo's number for the type (its place in Habbo's <c>pet.configuration</c>); null for one
    /// of the hotel's own. It differs from the id when the hotel had taken Habbo's place first.
    /// </summary>
    [Column("habbo_id")]
    public int? HabboId { get; set; }
}
