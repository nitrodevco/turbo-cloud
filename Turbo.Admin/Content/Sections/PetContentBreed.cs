namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A palette of a pack's pet (<see cref="PetContentItem"/>): the palette and the breed it is of,
/// as the pet's bundle numbers them, what the client calls that breed, how rare it is, whether
/// the catalog sells it, and the colour tag its bundle has for it.
/// </summary>
internal sealed record PetContentBreed(
    int? Palette,
    int? Breed,
    string? Name,
    int? Rarity,
    bool? Sellable,
    bool? Rare,
    int? ColorTag
);
