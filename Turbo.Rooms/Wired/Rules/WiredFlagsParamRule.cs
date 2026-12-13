using System;
using System.Linq;

namespace Turbo.Rooms.Wired.Rules;

/// <summary>
/// A mask of a <c>[Flags]</c> enum's members, as a set of checkboxes saves it: any combination
/// of them, none included, and no bit the enum does not name.
/// </summary>
public sealed class WiredFlagsParamRule<TEnum> : WiredParamRule
    where TEnum : struct, Enum
{
    private readonly int _mask;

    public WiredFlagsParamRule(TEnum defaultValue)
        : base(Convert.ToInt32(defaultValue))
    {
        _mask = Enum.GetValues<TEnum>().Aggregate(0, (mask, e) => mask | Convert.ToInt32(e));
    }

    public override Type? ValueType => typeof(TEnum);

    public override bool IsValid(int value) => (value & ~_mask) == 0;

    public override object FromInt(int value) => Enum.ToObject(typeof(TEnum), value);

    public override int ToInt(object value)
    {
        if (value is TEnum e)
            return Convert.ToInt32(e);

        throw new InvalidCastException($"Expected {typeof(TEnum).Name}.");
    }
}
