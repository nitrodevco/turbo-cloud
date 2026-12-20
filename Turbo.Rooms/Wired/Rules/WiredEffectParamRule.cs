using Turbo.Primitives.Gamedata;

namespace Turbo.Rooms.Wired.Rules;

/// <summary>
/// An avatar effect by its number: one the hotel has (<see cref="IAvatarEffectProvider"/>), asked
/// when a box is saved, or <see cref="NONE"/>, which takes an effect off.
/// </summary>
public sealed class WiredEffectParamRule(IAvatarEffectProvider effects, int defaultValue)
    : WiredParamRule(defaultValue)
{
    /// <summary>No effect: what an avatar without one wears.</summary>
    public const int NONE = 0;

    public override bool IsValid(int value) => value == NONE || effects.Has(value);
}
