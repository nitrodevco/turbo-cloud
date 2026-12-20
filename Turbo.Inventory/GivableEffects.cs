using Microsoft.Extensions.Options;
using Turbo.Inventory.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Inventory;

namespace Turbo.Inventory;

/// <summary>
/// <see cref="IGivableEffects"/>: an effect the hotel has that is not one of the reserved
/// (<see cref="EffectConfig.ReservedEffectIds"/>). The effect grain grants by it.
/// </summary>
public sealed class GivableEffects(IOptions<EffectConfig> config, IAvatarEffectProvider effects)
    : IGivableEffects
{
    public bool CanGive(int effectId) =>
        effects.Has(effectId) && !config.Value.ReservedEffectIds.Contains(effectId);
}
