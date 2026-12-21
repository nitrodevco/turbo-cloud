using System;
using Orleans;

namespace Turbo.Primitives.Rooms.Wired.Variable;

/// <summary>
/// A variable's value: a 64-bit signed integer, as Habbo keeps them (the Wired Faculty's "Intro
/// to Bitwise Operations": "Habbo saves numbers as 64-bit signed integers"). The client is sent
/// it held within 32 bits (<see cref="ToClient"/>); calculations - a time in milliseconds, a bit
/// at position 40 - keep all 64.
/// </summary>
[GenerateSerializer, Immutable]
public readonly record struct WiredVariableValue(long Value) : IComparable<WiredVariableValue>
{
    public int CompareTo(WiredVariableValue other) => Value.CompareTo(other.Value);

    public static WiredVariableValue Parse(long value) => new(value);

    /// <summary>
    /// The value as a client packet carries it: held within 32 bits, so 2^32, 2^40 and 2^63-1 all
    /// read 2147483647 and -2^63 reads -2147483648 while the variable keeps the whole value
    /// (official client capture 2026-10-24, WIN63-202610201032, wired matrix action.41.B4/B4c/B4d).
    /// </summary>
    public int ToClient() => ClampToInt();

    /// <summary>The value for a 32-bit game field (a state, a tile, a score): held within its range.</summary>
    public int ClampToInt() => (int)Math.Clamp(Value, int.MinValue, int.MaxValue);

    public static implicit operator long(WiredVariableValue value) => value.Value;

    public static explicit operator int(WiredVariableValue value) => unchecked((int)value.Value);

    public static implicit operator WiredVariableValue(long value) => new(value);

    public static WiredVariableValue Default => new(1);

    /// <summary>
    /// What Habbo reports where there is no number: -1. A held flag variable (one without a value
    /// of its own) reads it, as Habbo's inspection answers for <c>@is_stackable</c> and
    /// <c>@can_stand_on</c> (official client capture, WIN63-202610121624); the client draws no
    /// value for such a variable, but the menu and Web API read the number. So does a variable
    /// made without a value once given, a Send Link Dataframe row whose variable nobody holds, and
    /// a context variable a received dataframe maps to a key it does not carry or that is no whole
    /// number (official client capture 2026-12-21, stack lab ctx25 and ctx26).
    /// </summary>
    public static WiredVariableValue NoNumber => new(-1);
}
