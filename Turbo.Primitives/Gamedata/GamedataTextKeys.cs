using System.Globalization;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The external texts the client names something the hotel numbers by: an avatar effect, a pet
/// type and its breeds.
/// </summary>
public static class GamedataTextKeys
{
    /// <summary>An effect's name, before its number.</summary>
    public const string EFFECT_PREFIX = "fx_";

    /// <summary>A pet type's name, before its number.</summary>
    public const string PET_TYPE_PREFIX = "pet.type.";

    /// <summary>A breed's name, before its pet type and its own number.</summary>
    public const string PET_BREED_PREFIX = "pet.breed.";

    private const string DESCRIPTION_SUFFIX = "_desc";

    public static string Effect(int effect) =>
        string.Create(CultureInfo.InvariantCulture, $"{EFFECT_PREFIX}{effect}");

    public static string EffectDescription(int effect) => Effect(effect) + DESCRIPTION_SUFFIX;

    public static string PetType(int type) =>
        string.Create(CultureInfo.InvariantCulture, $"{PET_TYPE_PREFIX}{type}");

    /// <summary>Every breed of a pet type, before the breed's number.</summary>
    public static string PetBreeds(int type) =>
        string.Create(CultureInfo.InvariantCulture, $"{PET_BREED_PREFIX}{type}.");

    public static string PetBreed(int type, int breed) =>
        string.Create(CultureInfo.InvariantCulture, $"{PetBreeds(type)}{breed}");
}
