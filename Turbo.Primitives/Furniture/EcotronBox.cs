using System;
using Turbo.Primitives.Texts;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// The box a recycler prize comes wrapped in (Habbo's <c>ecotron_box</c>, the Furni-Matic Box, and
/// the <c>hs_box</c> and <c>matic_box</c> of the same client logic, <c>furniture_ecotron_box</c>).
/// The prize is the furniture row the box holds, as a present's content is. Its legacy stuff data
/// is the date it was wrapped, which the client's box card prints as it is; the client knows
/// nothing of the prize until the box is opened with the gifts' <c>PresentOpen</c>, and draws it
/// from the <c>PresentOpened</c> answer.
/// </summary>
public static class EcotronBox
{
    public const string LOGIC_NAME = "ecotron_box";

    /// <summary>The extra data a box starts with: the date it was wrapped, as its legacy state.</summary>
    public static string ExtraData(DateTime wrappedAt) =>
        ProductStuffData.ExtraData(ClientDates.Format(wrappedAt));
}
