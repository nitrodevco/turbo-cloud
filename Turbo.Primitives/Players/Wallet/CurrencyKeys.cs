using System;
using System.Collections.Frozen;
using System.Globalization;
using Turbo.Primitives.Players.Enums.Wallet;

namespace Turbo.Primitives.Players.Wallet;

/// <summary>
/// How data names a currency by what it is, whatever a hotel calls it: its type (<c>credits</c>,
/// <c>silver</c>, <c>emeralds</c>, <c>activity_points</c>), and for activity points their number
/// after a colon (<c>activity_points:0</c> is duckets, <c>activity_points:5</c> diamonds). The
/// panel names a currency's type this way, and a plugin's content names a currency by this key
/// (<c>docs/packs.md</c>).
/// </summary>
public static class CurrencyKeys
{
    private const char SEPARATOR = ':';

    /// <summary>
    /// The currencies every hotel has (<c>scripts/sql/fresh-start/currencies.sql</c>): credits,
    /// duckets and diamonds.
    /// </summary>
    public static readonly FrozenSet<string> EVERY_HOTELS = new[]
    {
        "credits",
        "activity_points:0",
        "activity_points:5",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A currency's type as data names it.</summary>
    public static string NameOf(CurrencyType type) =>
        type switch
        {
            CurrencyType.Credits => "credits",
            CurrencyType.Silver => "silver",
            CurrencyType.Emeralds => "emeralds",
            CurrencyType.ActivityPoints => "activity_points",
            _ => type.ToString().ToLowerInvariant(),
        };

    /// <summary>The type a name is of, whatever its case; null for a name that is no type.</summary>
    public static CurrencyType? TypeOf(string? name) =>
        name?.Trim().ToLowerInvariant() switch
        {
            "credits" => CurrencyType.Credits,
            "silver" => CurrencyType.Silver,
            "emeralds" => CurrencyType.Emeralds,
            "activity_points" => CurrencyType.ActivityPoints,
            _ => null,
        };

    /// <summary>The key of a currency of this kind.</summary>
    public static string KeyOf(CurrencyKind kind) =>
        kind.ActivityPointType is { } number
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{NameOf(kind.CurrencyType)}{SEPARATOR}{number}"
            )
            : NameOf(kind.CurrencyType);

    /// <summary>
    /// The kind a key names; null for one that is no key. Only activity points have a number.
    /// </summary>
    public static CurrencyKind? KindOf(string? key)
    {
        var parts = (key ?? string.Empty).Trim().Split(SEPARATOR);

        if (parts.Length > 2 || TypeOf(parts[0]) is not { } type)
            return null;

        if (parts.Length == 1)
            return new CurrencyKind { CurrencyType = type };

        return
            type == CurrencyType.ActivityPoints
            && int.TryParse(
                parts[1],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var number
            )
            ? CurrencyKind.ActivityPoints(number)
            : null;
    }
}
