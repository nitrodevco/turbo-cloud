using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Turbo.Primitives.Catalog;

/// <summary>
/// The name keys Habbo's Builders Club offers carry: a membership by its length
/// (<c>builders_club_31_days</c>, <c>loyalty_bc_31_days</c>, <c>builders_club_1_month</c>) and a
/// furni limit upgrade by its size (<c>builders_club_addon_250furnis</c>). Habbo sends these offers
/// with no products, so the key is all that says what one gives, and the client shows an offer with
/// no products only when its key starts as one of these does (<c>HabboCatalogUtils.buildersClub</c>).
/// </summary>
public static partial class BuildersClubProductCodes
{
    public const string PREFIX = "builders_club";
    public const string LOYALTY_PREFIX = "loyalty_bc";

    /// <summary>Days in a month of membership, as the client counts them.</summary>
    private const int DAYS_PER_MONTH = 31;

    [GeneratedRegex(@"^(?:builders_club|loyalty_bc)_(\d{1,6})_(day|month)s?(?:_|$)")]
    private static partial Regex MembershipRegex();

    [GeneratedRegex(@"^builders_club_addon_(\d{1,6})furnis?(?:_|$)")]
    private static partial Regex UpgradeRegex();

    /// <summary>Whether the client shows an offer of this name key that comes with no products.</summary>
    public static bool IsShownWithoutProducts(string code) =>
        code.StartsWith(PREFIX, StringComparison.Ordinal)
        || code.StartsWith(LOYALTY_PREFIX, StringComparison.Ordinal);

    /// <summary>
    /// What an offer of this name key gives: days of membership, or furni on top of the limit.
    /// False when the key names neither.
    /// </summary>
    public static bool TryRead(string? code, out int days, out int furniLimitIncrease)
    {
        days = 0;
        furniLimitIncrease = 0;

        if (string.IsNullOrWhiteSpace(code))
            return false;

        if (UpgradeRegex().Match(code.Trim()) is { Success: true } upgrade)
            furniLimitIncrease = Number(upgrade);
        else if (MembershipRegex().Match(code.Trim()) is { Success: true } membership)
            days =
                Number(membership) * (membership.Groups[2].Value == "month" ? DAYS_PER_MONTH : 1);

        return days > 0 || furniLimitIncrease > 0;
    }

    /// <summary>The name key of a furni limit upgrade, as Habbo writes it.</summary>
    public static string ForUpgrade(int furni) =>
        string.Create(CultureInfo.InvariantCulture, $"{PREFIX}_addon_{furni}furnis");

    private static int Number(Match match) =>
        int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
}
