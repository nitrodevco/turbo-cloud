using System.Globalization;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The avatar effects of a tag game, as the furni data of its field gives them
/// (<c>customparams</c> "38,39,45,46,1" for <c>es_skating_ice</c>: a male and a female skater,
/// a male and a female tagger, then the game's number). 0 is no effect: bunny run's runners wear
/// none ("0,0,68,68,3").
/// </summary>
public readonly record struct TagEffects(int Male, int Female, int MaleTagger, int FemaleTagger)
{
    private const int FIELDS = 5;

    public bool Has(int effectId) =>
        effectId != 0
        && (
            effectId == Male
            || effectId == Female
            || effectId == MaleTagger
            || effectId == FemaleTagger
        );

    /// <summary>A field's effects and game number, or false for data that is not five numbers.</summary>
    public static bool TryParse(string? customParams, out TagEffects effects, out int tagGameId)
    {
        effects = default;
        tagGameId = 0;

        var fields = (customParams ?? string.Empty).Split(',');

        if (fields.Length != FIELDS)
            return false;

        var numbers = new int[FIELDS];

        for (var i = 0; i < FIELDS; i++)
        {
            if (
                !int.TryParse(
                    fields[i].Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out numbers[i]
                )
            )
                return false;
        }

        effects = new(numbers[0], numbers[1], numbers[2], numbers[3]);
        tagGameId = numbers[4];

        return true;
    }
}
